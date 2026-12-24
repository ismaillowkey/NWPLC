using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Modbus;

namespace NWPLC
{
    /// <summary>
    /// Industry-standard Modbus TCP communication client (supports both Single Slave and Multi-Slave TCP-to-RTU Gateways).
    /// Supports 0x, 1x, 3x, 4x, 6x, bit-in-register, Modicon 5/6-digit, and slave prefixes ("2#4x1" or "s=2;4x1").
    /// </summary>
    public class NWModbusTcp : PlcClientBase
    {
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private bool _disposed;

        /// <summary>
        /// Determines whether addressing is 0-based (Default: false / 1-based, where address 1 = offset 0).
        /// </summary>
        public bool ZeroBasedAddressing { get; set; } = false;

        /// <summary>
        /// IP address of the Modbus TCP device or gateway.
        /// </summary>
        public string IpAddress { get; set; } = "192.168.0.1";

        /// <summary>
        /// Modbus TCP communication port (Default: 502).
        /// </summary>
        public int Port { get; set; } = 502;

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                if (_tcpClient == null)
                {
                    return false;
                }

                if (_networkStream == null)
                {
                    return false;
                }

                return _tcpClient.Connected;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWModbusTcp"/>.
        /// </summary>
        /// <param name="ipAddress">IP address of the Modbus TCP device or gateway.</param>
        /// <param name="port">TCP Port (Default: 502).</param>
        /// <param name="slaveId">Default Slave ID / Unit ID (Default: 1).</param>
        /// <param name="zeroBasedAddressing">Whether to use 0-based addressing (Default: false / 1-based).</param>
        /// <param name="autoReconnect">Whether to automatically reconnect on connection loss (Default: true).</param>
        public NWModbusTcp(
            string ipAddress = "192.168.0.1",
            int port = 502,
            byte slaveId = 1,
            bool zeroBasedAddressing = false,
            bool autoReconnect = true)
        {
            IpAddress = ipAddress;
            Port = port;
            SlaveId = slaveId;
            ZeroBasedAddressing = zeroBasedAddressing;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.CDAB;
        }

        #region Connection Management

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            _ioLock.Wait();
            try
            {
                return ConnectCoreSync();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult ConnectCoreSync()
        {
            DisconnectInternal();
            WaitReconnectCooldown();

            try
            {
                TcpClient client = new TcpClient();
                IAsyncResult ar = client.BeginConnect(IpAddress, Port, null, null);
                bool success = ar.AsyncWaitHandle.WaitOne(ConnectTimeout);

                if (!success)
                {
                    client.Close();
                    return PlcResult.Fail(
                        "Connection timed out after " + ConnectTimeout + " ms while connecting to " + IpAddress + ":" + Port, PlcErrorCode.ConnectionTimeout);
                }

                client.EndConnect(ar);
                client.SendTimeout = ReceiveTimeout;
                client.ReceiveTimeout = ReceiveTimeout;

                _tcpClient = client;
                _networkStream = client.GetStream();

                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectInternal();
                return PlcResult.Fail("Failed to connect to " + IpAddress + ":" + Port + " - " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> ConnectAsync()
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await ConnectCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<PlcResult> ConnectCoreAsync()
        {
            DisconnectInternal();
            await WaitReconnectCooldownAsync().ConfigureAwait(false);

            TcpClient client = new TcpClient();
            using (CancellationTokenSource cts = new CancellationTokenSource(ConnectTimeout))
            {
                try
                {
#if NET6_0_OR_GREATER
                    await client.ConnectAsync(IpAddress, Port, cts.Token).ConfigureAwait(false);
#else
                    Task connectTask = client.ConnectAsync(IpAddress, Port);
                    Task delayTask = Task.Delay(ConnectTimeout, cts.Token);
                    Task completedTask = await Task.WhenAny(connectTask, delayTask).ConfigureAwait(false);

                    if (completedTask != connectTask)
                    {
                        client.Close();
                        return PlcResult.Fail("Connection timed out after " + ConnectTimeout + " ms connecting to " + IpAddress + ":" + Port, PlcErrorCode.ConnectionTimeout);
                    }

                    await connectTask.ConfigureAwait(false);
#endif
                    client.SendTimeout = ReceiveTimeout;
                    client.ReceiveTimeout = ReceiveTimeout;

                    _tcpClient = client;
                    _networkStream = client.GetStream();

                    return PlcResult.Ok();
                }
                catch (OperationCanceledException)
                {
                    client.Close();
                    return PlcResult.Fail("Connection timed out after " + ConnectTimeout + " ms connecting to " + IpAddress + ":" + Port, PlcErrorCode.ConnectionTimeout);
                }
                catch (Exception ex)
                {
                    client.Close();
                    return PlcResult.Fail("Failed to connect to " + IpAddress + ":" + Port + " - " + ex.Message, PlcErrorCode.ConnectionFailed);
                }
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            _ioLock.Wait();
            try
            {
                DisconnectInternal();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private void DisconnectInternal()
        {
            CloseTcpTransport(ref _tcpClient, ref _networkStream);
        }

        #endregion

        #region Socket Transmission & Gateway Multi-Slave Handling

        private static bool IsTimeoutException(Exception ex)
        {
            if (ex is OperationCanceledException)
            {
                return true;
            }

            SocketException? sockEx = ex as SocketException;
            if (sockEx == null && ex.InnerException != null)
            {
                sockEx = ex.InnerException as SocketException;
            }

            if (sockEx != null && sockEx.SocketErrorCode == SocketError.TimedOut)
            {
                return true;
            }

            return false;
        }

        private static void DrainAvailableBytes(NetworkStream stream)
        {
            try
            {
                if (stream.DataAvailable)
                {
                    byte[] discardBuffer = new byte[256];
                    while (stream.DataAvailable)
                    {
                        int read = stream.Read(discardBuffer, 0, discardBuffer.Length);
                        if (read <= 0)
                        {
                            break;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private PlcResult<byte[]> SendAndReceive(byte[] request, ushort expectedTxId, byte expectedFc)
        {
            _ioLock.Wait();
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult initialConn = ConnectCoreSync();
                    if (!initialConn.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(initialConn.ErrorMessage, initialConn.ErrorCode);
                    }
                }

                PlcResult<byte[]> result = SendAndReceiveInternal(request, expectedTxId, expectedFc);

                // Reconnect automatically only if AutoReconnect == true and socket is disconnected
                if (!result.IsSuccess && AutoReconnect && !IsConnected)
                {
                    PlcResult reconnected = ConnectCoreSync();
                    if (reconnected.IsSuccess)
                    {
                        ushort newTxId = ModbusTcpProtocol.NextTransactionId();
                        request[0] = (byte)(newTxId >> 8);
                        request[1] = (byte)(newTxId & 0xFF);

                        result = SendAndReceiveInternal(request, newTxId, expectedFc);
                    }
                }

                return result;
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult<byte[]> SendAndReceiveInternal(byte[] request, ushort expectedTxId, byte expectedFc)
        {
            if (!IsConnected || _networkStream == null)
            {
                return PlcResult.Fail<byte[]>("Modbus TCP socket is not connected.", PlcErrorCode.NotConnected);
            }

            try
            {
                _networkStream.ReadTimeout = ReceiveTimeout;
                _networkStream.WriteTimeout = ReceiveTimeout;

                // Drain residual bytes from previous transactions (important for multi-slave gateways)
                DrainAvailableBytes(_networkStream);

                _networkStream.Write(request, 0, request.Length);
                _networkStream.Flush();

                // Read response frame (skip stale frames with old TxIds)
                int maxStaleFrames = 3;
                for (int attempt = 0; attempt <= maxStaleFrames; attempt++)
                {
                    byte[] mbap = new byte[7];
                    int mbapRead = ReadExactBytes(_networkStream, mbap, 0, 7);
                    if (mbapRead < 7)
                    {
                        DisconnectInternal();
                        return PlcResult.Fail<byte[]>("Incomplete MBAP header received from Modbus device (connection closed).", PlcErrorCode.ConnectionLost);
                    }

                    ushort pduLength = (ushort)((mbap[4] << 8) | mbap[5]);
                    if (pduLength < 2)
                    {
                        return PlcResult.Fail<byte[]>("Invalid Modbus PDU length in header: " + pduLength, PlcErrorCode.InvalidResponse);
                    }

                    int remainingBytes = pduLength - 1;
                    byte[] pdu = new byte[remainingBytes];
                    int pduRead = ReadExactBytes(_networkStream, pdu, 0, remainingBytes);
                    if (pduRead < remainingBytes)
                    {
                        DisconnectInternal();
                        return PlcResult.Fail<byte[]>("Incomplete Modbus PDU received from device (connection closed).", PlcErrorCode.ConnectionLost);
                    }

                    ushort respTxId = (ushort)((mbap[0] << 8) | mbap[1]);
                    if (respTxId != expectedTxId && attempt < maxStaleFrames && _networkStream.DataAvailable)
                    {
                        // Ignore stale packet from previous slave and read next packet
                        continue;
                    }

                    byte[] fullResponse = new byte[7 + remainingBytes];
                    Array.Copy(mbap, 0, fullResponse, 0, 7);
                    Array.Copy(pdu, 0, fullResponse, 7, remainingBytes);

                    byte expectedUnitId = SlaveId;
                    if (request.Length > 6)
                    {
                        expectedUnitId = request[6];
                    }

                    return ModbusTcpProtocol.ValidateAndExtractPayload(fullResponse, expectedTxId, expectedUnitId, expectedFc);
                }

                return PlcResult.Fail<byte[]>("Modbus Transaction ID mismatch after skipping stale frames.", PlcErrorCode.InvalidResponse);
            }
            catch (Exception ex)
            {
                // If timeout occurs on a slave behind gateway, do not disconnect TCP socket to the gateway
                // as long as the TCP socket is still alive.
                bool isTimeout = IsTimeoutException(ex);
                if (!isTimeout || _tcpClient == null || !_tcpClient.Connected)
                {
                    DisconnectInternal();
                }

                return PlcResult.Fail<byte[]>("Socket communication exception: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private async Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] request, ushort expectedTxId, byte expectedFc)
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult initialConn = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!initialConn.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(initialConn.ErrorMessage, initialConn.ErrorCode);
                    }
                }

                PlcResult<byte[]> result = await SendAndReceiveInternalAsync(request, expectedTxId, expectedFc).ConfigureAwait(false);

                if (!result.IsSuccess && AutoReconnect && !IsConnected)
                {
                    PlcResult reconnected = await ConnectCoreAsync().ConfigureAwait(false);
                    if (reconnected.IsSuccess)
                    {
                        ushort newTxId = ModbusTcpProtocol.NextTransactionId();
                        request[0] = (byte)(newTxId >> 8);
                        request[1] = (byte)(newTxId & 0xFF);

                        result = await SendAndReceiveInternalAsync(request, newTxId, expectedFc).ConfigureAwait(false);
                    }
                }

                return result;
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<PlcResult<byte[]>> SendAndReceiveInternalAsync(byte[] request, ushort expectedTxId, byte expectedFc)
        {
            if (!IsConnected || _networkStream == null)
            {
                return PlcResult.Fail<byte[]>("Modbus TCP socket is not connected.", PlcErrorCode.NotConnected);
            }

            try
            {
                using (CancellationTokenSource cts = new CancellationTokenSource(ReceiveTimeout))
                {
                    NetworkStream stream = _networkStream;
                    DrainAvailableBytes(stream);

#if NET6_0_OR_GREATER
                    await stream.WriteAsync(request, cts.Token).ConfigureAwait(false);
#else
                    await stream.WriteAsync(request, 0, request.Length, cts.Token).ConfigureAwait(false);
#endif
                    await stream.FlushAsync(cts.Token).ConfigureAwait(false);

                    int maxStaleFrames = 3;
                    for (int attempt = 0; attempt <= maxStaleFrames; attempt++)
                    {
                        byte[] mbap = new byte[7];
                        int mbapRead = await ReadExactBytesAsync(stream, mbap, 0, 7, cts.Token).ConfigureAwait(false);
                        if (mbapRead < 7)
                        {
                            DisconnectInternal();
                            return PlcResult.Fail<byte[]>("Incomplete MBAP header received from Modbus device.", PlcErrorCode.ConnectionLost);
                        }

                        ushort pduLength = (ushort)((mbap[4] << 8) | mbap[5]);
                        if (pduLength < 2)
                        {
                            return PlcResult.Fail<byte[]>("Invalid Modbus PDU length in header: " + pduLength, PlcErrorCode.InvalidResponse);
                        }

                        int remainingBytes = pduLength - 1;
                        byte[] pdu = new byte[remainingBytes];
                        int pduRead = await ReadExactBytesAsync(stream, pdu, 0, remainingBytes, cts.Token).ConfigureAwait(false);
                        if (pduRead < remainingBytes)
                        {
                            DisconnectInternal();
                            return PlcResult.Fail<byte[]>("Incomplete Modbus PDU received from device.", PlcErrorCode.ConnectionLost);
                        }

                        ushort respTxId = (ushort)((mbap[0] << 8) | mbap[1]);
                        if (respTxId != expectedTxId && attempt < maxStaleFrames && stream.DataAvailable)
                        {
                            continue;
                        }

                        byte[] fullResponse = new byte[7 + remainingBytes];
                        Array.Copy(mbap, 0, fullResponse, 0, 7);
                        Array.Copy(pdu, 0, fullResponse, 7, remainingBytes);

                        byte expectedUnitId = SlaveId;
                        if (request.Length > 6)
                        {
                            expectedUnitId = request[6];
                        }

                        return ModbusTcpProtocol.ValidateAndExtractPayload(fullResponse, expectedTxId, expectedUnitId, expectedFc);
                    }

                    return PlcResult.Fail<byte[]>("Modbus Transaction ID mismatch after skipping stale frames.", PlcErrorCode.InvalidResponse);
                }
            }
            catch (Exception ex)
            {
                bool isTimeout = IsTimeoutException(ex);
                if (!isTimeout || _tcpClient == null || !_tcpClient.Connected)
                {
                    DisconnectInternal();
                }

                return PlcResult.Fail<byte[]>("Socket communication exception: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private static int ReadExactBytes(NetworkStream stream, byte[] buffer, int offset, int count)
        {
            int totalRead = 0;
            while (totalRead < count)
            {
                int read = stream.Read(buffer, offset + totalRead, count - totalRead);
                if (read == 0)
                {
                    break;
                }
                totalRead += read;
            }
            return totalRead;
        }

        private async Task<int> ReadExactBytesAsync(NetworkStream stream, byte[] buffer, int offset, int count, CancellationToken ct)
        {
            int totalRead = 0;
            while (totalRead < count)
            {
                // Wait until data is available or socket is closed before calling ReadAsync,
                // so that cancellation of CancellationToken on RS485 slave timeout does NOT cancel/corrupt TCP socket state to the gateway.
                while (!stream.DataAvailable)
                {
                    ct.ThrowIfCancellationRequested();
                    if (_tcpClient != null && _tcpClient.Client != null)
                    {
                        if (_tcpClient.Client.Poll(0, SelectMode.SelectRead) && _tcpClient.Client.Available == 0)
                        {
                            // Remote host closed TCP connection normally
                            return totalRead;
                        }
                    }
                    await Task.Delay(5, ct).ConfigureAwait(false);
                }

                int read = await stream.ReadAsync(buffer, offset + totalRead, count - totalRead).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }
                totalRead += read;
            }
            return totalRead;
        }

        #endregion

        #region Standard Modbus Function Codes (FC 01, 02, 03, 04, 05, 06, 15, 16)

        /// <summary>
        /// Reads coils using Function Code 01.
        /// </summary>
        public virtual PlcResult<bool[]> ReadCoils(ushort startAddress, ushort quantity, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildReadFrame(txId, targetUnitId, ModbusFunctionCode.ReadCoils, startAddress, quantity);
            PlcResult<byte[]> res = SendAndReceive(frame, txId, (byte)ModbusFunctionCode.ReadCoils);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(res.ErrorMessage, res.ErrorCode);
            }

            return ModbusTcpProtocol.ParseCoilsPayload(res.Data, quantity);
        }

        /// <summary>
        /// Reads coils asynchronously using Function Code 01.
        /// </summary>
        public virtual async Task<PlcResult<bool[]>> ReadCoilsAsync(ushort startAddress, ushort quantity, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildReadFrame(txId, targetUnitId, ModbusFunctionCode.ReadCoils, startAddress, quantity);
            PlcResult<byte[]> res = await SendAndReceiveAsync(frame, txId, (byte)ModbusFunctionCode.ReadCoils).ConfigureAwait(false);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(res.ErrorMessage, res.ErrorCode);
            }

            return ModbusTcpProtocol.ParseCoilsPayload(res.Data, quantity);
        }

        /// <summary>
        /// Reads discrete inputs using Function Code 02.
        /// </summary>
        public virtual PlcResult<bool[]> ReadDiscreteInputs(ushort startAddress, ushort quantity, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildReadFrame(txId, targetUnitId, ModbusFunctionCode.ReadDiscreteInputs, startAddress, quantity);
            PlcResult<byte[]> res = SendAndReceive(frame, txId, (byte)ModbusFunctionCode.ReadDiscreteInputs);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(res.ErrorMessage, res.ErrorCode);
            }

            return ModbusTcpProtocol.ParseCoilsPayload(res.Data, quantity);
        }

        /// <summary>
        /// Reads discrete inputs asynchronously using Function Code 02.
        /// </summary>
        public virtual async Task<PlcResult<bool[]>> ReadDiscreteInputsAsync(ushort startAddress, ushort quantity, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildReadFrame(txId, targetUnitId, ModbusFunctionCode.ReadDiscreteInputs, startAddress, quantity);
            PlcResult<byte[]> res = await SendAndReceiveAsync(frame, txId, (byte)ModbusFunctionCode.ReadDiscreteInputs).ConfigureAwait(false);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(res.ErrorMessage, res.ErrorCode);
            }

            return ModbusTcpProtocol.ParseCoilsPayload(res.Data, quantity);
        }

        /// <summary>
        /// Reads holding registers using Function Code 03.
        /// </summary>
        public virtual PlcResult<ushort[]> ReadHoldingRegisters(ushort startAddress, ushort quantity, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildReadFrame(txId, targetUnitId, ModbusFunctionCode.ReadHoldingRegisters, startAddress, quantity);
            PlcResult<byte[]> res = SendAndReceive(frame, txId, (byte)ModbusFunctionCode.ReadHoldingRegisters);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(res.ErrorMessage, res.ErrorCode);
            }

            return ModbusTcpProtocol.ParseRegistersPayload(res.Data, quantity);
        }

        /// <summary>
        /// Reads holding registers asynchronously using Function Code 03.
        /// </summary>
        public virtual async Task<PlcResult<ushort[]>> ReadHoldingRegistersAsync(ushort startAddress, ushort quantity, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildReadFrame(txId, targetUnitId, ModbusFunctionCode.ReadHoldingRegisters, startAddress, quantity);
            PlcResult<byte[]> res = await SendAndReceiveAsync(frame, txId, (byte)ModbusFunctionCode.ReadHoldingRegisters).ConfigureAwait(false);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(res.ErrorMessage, res.ErrorCode);
            }

            return ModbusTcpProtocol.ParseRegistersPayload(res.Data, quantity);
        }

        /// <summary>
        /// Reads input registers using Function Code 04.
        /// </summary>
        public virtual PlcResult<ushort[]> ReadInputRegisters(ushort startAddress, ushort quantity, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildReadFrame(txId, targetUnitId, ModbusFunctionCode.ReadInputRegisters, startAddress, quantity);
            PlcResult<byte[]> res = SendAndReceive(frame, txId, (byte)ModbusFunctionCode.ReadInputRegisters);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(res.ErrorMessage, res.ErrorCode);
            }

            return ModbusTcpProtocol.ParseRegistersPayload(res.Data, quantity);
        }

        /// <summary>
        /// Reads input registers asynchronously using Function Code 04.
        /// </summary>
        public virtual async Task<PlcResult<ushort[]>> ReadInputRegistersAsync(ushort startAddress, ushort quantity, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildReadFrame(txId, targetUnitId, ModbusFunctionCode.ReadInputRegisters, startAddress, quantity);
            PlcResult<byte[]> res = await SendAndReceiveAsync(frame, txId, (byte)ModbusFunctionCode.ReadInputRegisters).ConfigureAwait(false);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(res.ErrorMessage, res.ErrorCode);
            }

            return ModbusTcpProtocol.ParseRegistersPayload(res.Data, quantity);
        }

        /// <summary>
        /// Writes a single coil using Function Code 05.
        /// </summary>
        public virtual PlcResult WriteSingleCoil(ushort address, bool value, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildWriteSingleCoilFrame(txId, targetUnitId, address, value);
            PlcResult<byte[]> res = SendAndReceive(frame, txId, (byte)ModbusFunctionCode.WriteSingleCoil);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Writes a single coil asynchronously using Function Code 05.
        /// </summary>
        public virtual async Task<PlcResult> WriteSingleCoilAsync(ushort address, bool value, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildWriteSingleCoilFrame(txId, targetUnitId, address, value);
            PlcResult<byte[]> res = await SendAndReceiveAsync(frame, txId, (byte)ModbusFunctionCode.WriteSingleCoil).ConfigureAwait(false);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Writes a single holding register using Function Code 06.
        /// </summary>
        public virtual PlcResult WriteSingleRegister(ushort address, ushort value, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildWriteSingleRegisterFrame(txId, targetUnitId, address, value);
            PlcResult<byte[]> res = SendAndReceive(frame, txId, (byte)ModbusFunctionCode.WriteSingleRegister);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Writes a single holding register asynchronously using Function Code 06.
        /// </summary>
        public virtual async Task<PlcResult> WriteSingleRegisterAsync(ushort address, ushort value, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildWriteSingleRegisterFrame(txId, targetUnitId, address, value);
            PlcResult<byte[]> res = await SendAndReceiveAsync(frame, txId, (byte)ModbusFunctionCode.WriteSingleRegister).ConfigureAwait(false);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Writes multiple coils using Function Code 15 (0x0F).
        /// </summary>
        public virtual PlcResult WriteMultipleCoils(ushort startAddress, bool[] values, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildWriteMultipleCoilsFrame(txId, targetUnitId, startAddress, values);
            PlcResult<byte[]> res = SendAndReceive(frame, txId, (byte)ModbusFunctionCode.WriteMultipleCoils);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Writes multiple coils asynchronously using Function Code 15 (0x0F).
        /// </summary>
        public virtual async Task<PlcResult> WriteMultipleCoilsAsync(ushort startAddress, bool[] values, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildWriteMultipleCoilsFrame(txId, targetUnitId, startAddress, values);
            PlcResult<byte[]> res = await SendAndReceiveAsync(frame, txId, (byte)ModbusFunctionCode.WriteMultipleCoils).ConfigureAwait(false);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Writes multiple holding registers using Function Code 16 (0x10).
        /// </summary>
        public virtual PlcResult WriteMultipleRegisters(ushort startAddress, ushort[] values, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildWriteMultipleRegistersFrame(txId, targetUnitId, startAddress, values);
            PlcResult<byte[]> res = SendAndReceive(frame, txId, (byte)ModbusFunctionCode.WriteMultipleRegisters);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Writes multiple holding registers asynchronously using Function Code 16 (0x10).
        /// </summary>
        public virtual async Task<PlcResult> WriteMultipleRegistersAsync(ushort startAddress, ushort[] values, byte? slaveId = null)
        {
            byte targetUnitId = ResolveSlaveId(slaveId);
            ushort txId = ModbusTcpProtocol.NextTransactionId();
            byte[] frame = ModbusTcpProtocol.BuildWriteMultipleRegistersFrame(txId, targetUnitId, startAddress, values);
            PlcResult<byte[]> res = await SendAndReceiveAsync(frame, txId, (byte)ModbusFunctionCode.WriteMultipleRegisters).ConfigureAwait(false);

            if (!res.IsSuccess)
            {
                return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
            }

            return PlcResult.Ok();
        }

        #endregion

        #region IPlcClient Primitive Overrides (ReadBool, WriteBool, ReadWords, WriteWords)

        private byte ResolveTargetUnitId(ModbusAddress addr, byte? explicitSlaveId)
        {
            if (explicitSlaveId.HasValue)
            {
                return explicitSlaveId.Value;
            }

            if (addr.StationNumber.HasValue)
            {
                return addr.StationNumber.Value;
            }

            return SlaveId;
        }

        /// <inheritdoc/>
        public override PlcResult<bool> ReadBool(string address, byte? slaveId = null)
        {
            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    PlcResult<bool[]> res = ReadCoils(protocolAddr, 1, targetUnitId);
                    if (res.IsSuccess)
                    {
                        return PlcResult.Ok(res.Data[0]);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }
                else if (addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    PlcResult<bool[]> res = ReadDiscreteInputs(protocolAddr, 1, targetUnitId);
                    if (res.IsSuccess)
                    {
                        return PlcResult.Ok(res.Data[0]);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }
                else if (addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    PlcResult<ushort[]> res = ReadInputRegisters(protocolAddr, 1, targetUnitId);
                    if (res.IsSuccess)
                    {
                        bool bitVal = (res.Data[0] & (1 << addr.BitIndex)) != 0;
                        return PlcResult.Ok(bitVal);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }
                else
                {
                    PlcResult<ushort[]> res = ReadHoldingRegisters(protocolAddr, 1, targetUnitId);
                    if (res.IsSuccess)
                    {
                        bool bitVal = (res.Data[0] & (1 << addr.BitIndex)) != 0;
                        return PlcResult.Ok(bitVal);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool>(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool>> ReadBoolAsync(string address, byte? slaveId = null)
        {
            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    PlcResult<bool[]> res = await ReadCoilsAsync(protocolAddr, 1, targetUnitId).ConfigureAwait(false);
                    if (res.IsSuccess)
                    {
                        return PlcResult.Ok(res.Data[0]);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }
                else if (addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    PlcResult<bool[]> res = await ReadDiscreteInputsAsync(protocolAddr, 1, targetUnitId).ConfigureAwait(false);
                    if (res.IsSuccess)
                    {
                        return PlcResult.Ok(res.Data[0]);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }
                else if (addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    PlcResult<ushort[]> res = await ReadInputRegistersAsync(protocolAddr, 1, targetUnitId).ConfigureAwait(false);
                    if (res.IsSuccess)
                    {
                        bool bitVal = (res.Data[0] & (1 << addr.BitIndex)) != 0;
                        return PlcResult.Ok(bitVal);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }
                else
                {
                    PlcResult<ushort[]> res = await ReadHoldingRegistersAsync(protocolAddr, 1, targetUnitId).ConfigureAwait(false);
                    if (res.IsSuccess)
                    {
                        bool bitVal = (res.Data[0] & (1 << addr.BitIndex)) != 0;
                        return PlcResult.Ok(bitVal);
                    }
                    return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool>(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    return ReadCoils(protocolAddr, quantity, targetUnitId);
                }
                else if (addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return ReadDiscreteInputs(protocolAddr, quantity, targetUnitId);
                }
                else
                {
                    int totalBits = addr.BitIndex + quantity;
                    ushort wordCount = (ushort)((totalBits + 15) / 16);

                    PlcResult<ushort[]> wordRes;
                    if (addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                    {
                        wordRes = ReadInputRegisters(protocolAddr, wordCount, targetUnitId);
                    }
                    else
                    {
                        wordRes = ReadHoldingRegisters(protocolAddr, wordCount, targetUnitId);
                    }

                    if (!wordRes.IsSuccess)
                    {
                        return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                    }

                    bool[] bits = new bool[quantity];
                    for (int i = 0; i < quantity; i++)
                    {
                        int bitLinear = addr.BitIndex + i;
                        int wIdx = bitLinear / 16;
                        int bIdx = bitLinear % 16;
                        bits[i] = (wordRes.Data[wIdx] & (1 << bIdx)) != 0;
                    }

                    return PlcResult.Ok(bits);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    return await ReadCoilsAsync(protocolAddr, quantity, targetUnitId).ConfigureAwait(false);
                }
                else if (addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return await ReadDiscreteInputsAsync(protocolAddr, quantity, targetUnitId).ConfigureAwait(false);
                }
                else
                {
                    int totalBits = addr.BitIndex + quantity;
                    ushort wordCount = (ushort)((totalBits + 15) / 16);

                    PlcResult<ushort[]> wordRes;
                    if (addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                    {
                        wordRes = await ReadInputRegistersAsync(protocolAddr, wordCount, targetUnitId).ConfigureAwait(false);
                    }
                    else
                    {
                        wordRes = await ReadHoldingRegistersAsync(protocolAddr, wordCount, targetUnitId).ConfigureAwait(false);
                    }

                    if (!wordRes.IsSuccess)
                    {
                        return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                    }

                    bool[] bits = new bool[quantity];
                    for (int i = 0; i < quantity; i++)
                    {
                        int bitLinear = addr.BitIndex + i;
                        int wIdx = bitLinear / 16;
                        int bIdx = bitLinear % 16;
                        bits[i] = (wordRes.Data[wIdx] & (1 << bIdx)) != 0;
                    }

                    return PlcResult.Ok(bits);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    return WriteSingleCoil(protocolAddr, value, targetUnitId);
                }
                else if (addr.DeviceType == ModbusDeviceType.DiscreteInput || addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    return PlcResult.Fail("Cannot write boolean to read-only Discrete Input (1x) or Input Register (3x).", PlcErrorCode.NotSupported);
                }
                else
                {
                    PlcResult<ushort[]> readRes = ReadHoldingRegisters(protocolAddr, 1, targetUnitId);
                    if (!readRes.IsSuccess)
                    {
                        return PlcResult.Fail("Failed to read current register value for bit modification: " + readRes.ErrorMessage, readRes.ErrorCode);
                    }

                    ushort currentVal = readRes.Data[0];
                    ushort modifiedVal;
                    if (value == true)
                    {
                        modifiedVal = (ushort)(currentVal | (1 << addr.BitIndex));
                    }
                    else
                    {
                        modifiedVal = (ushort)(currentVal & ~(1 << addr.BitIndex));
                    }

                    return WriteSingleRegister(protocolAddr, modifiedVal, targetUnitId);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    return await WriteSingleCoilAsync(protocolAddr, value, targetUnitId).ConfigureAwait(false);
                }
                else if (addr.DeviceType == ModbusDeviceType.DiscreteInput || addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    return PlcResult.Fail("Cannot write boolean to read-only Discrete Input (1x) or Input Register (3x).", PlcErrorCode.NotSupported);
                }
                else
                {
                    PlcResult<ushort[]> readRes = await ReadHoldingRegistersAsync(protocolAddr, 1, targetUnitId).ConfigureAwait(false);
                    if (!readRes.IsSuccess)
                    {
                        return PlcResult.Fail("Failed to read current register value for bit modification: " + readRes.ErrorMessage, readRes.ErrorCode);
                    }

                    ushort currentVal = readRes.Data[0];
                    ushort modifiedVal;
                    if (value == true)
                    {
                        modifiedVal = (ushort)(currentVal | (1 << addr.BitIndex));
                    }
                    else
                    {
                        modifiedVal = (ushort)(currentVal & ~(1 << addr.BitIndex));
                    }

                    return await WriteSingleRegisterAsync(protocolAddr, modifiedVal, targetUnitId).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    if (values.Length == 1)
                    {
                        return WriteSingleCoil(protocolAddr, values[0], targetUnitId);
                    }
                    else
                    {
                        return WriteMultipleCoils(protocolAddr, values, targetUnitId);
                    }
                }
                else
                {
                    return base.WriteBool(address, values, slaveId);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.Coil)
                {
                    if (values.Length == 1)
                    {
                        return await WriteSingleCoilAsync(protocolAddr, values[0], targetUnitId).ConfigureAwait(false);
                    }
                    else
                    {
                        return await WriteMultipleCoilsAsync(protocolAddr, values, targetUnitId).ConfigureAwait(false);
                    }
                }
                else
                {
                    return await base.WriteBoolAsync(address, values, slaveId).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                if (addr.DeviceType == ModbusDeviceType.Coil || addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return PlcResult.Fail<ushort[]>("Word reads require a register address (3x, 4x, or 6x).",
                        PlcErrorCode.NotSupported);
                }
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.InputRegister || addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    return ReadInputRegisters(protocolAddr, quantity, targetUnitId);
                }
                else
                {
                    return ReadHoldingRegisters(protocolAddr, quantity, targetUnitId);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                if (addr.DeviceType == ModbusDeviceType.Coil || addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return PlcResult.Fail<ushort[]>("Word reads require a register address (3x, 4x, or 6x).",
                        PlcErrorCode.NotSupported);
                }
                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (addr.DeviceType == ModbusDeviceType.InputRegister || addr.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    return await ReadInputRegistersAsync(protocolAddr, quantity, targetUnitId).ConfigureAwait(false);
                }
                else
                {
                    return await ReadHoldingRegistersAsync(protocolAddr, quantity, targetUnitId).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                if (addr.DeviceType == ModbusDeviceType.Coil ||
                    addr.DeviceType == ModbusDeviceType.InputRegister ||
                    addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return PlcResult.Fail("Word writes require a writable register address (4x or 6x).",
                        PlcErrorCode.NotSupported);
                }

                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (values.Length == 1)
                {
                    return WriteSingleRegister(protocolAddr, values[0], targetUnitId);
                }
                else
                {
                    return WriteMultipleRegisters(protocolAddr, values, targetUnitId);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.Unknown);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            try
            {
                ModbusAddress addr = ModbusAddress.Parse(address);
                if (addr.DeviceType == ModbusDeviceType.Coil ||
                    addr.DeviceType == ModbusDeviceType.InputRegister ||
                    addr.DeviceType == ModbusDeviceType.DiscreteInput)
                {
                    return PlcResult.Fail("Word writes require a writable register address (4x or 6x).",
                        PlcErrorCode.NotSupported);
                }

                ushort protocolAddr = addr.ToProtocolAddress(ZeroBasedAddressing);
                byte targetUnitId = ResolveTargetUnitId(addr, slaveId);

                if (values.Length == 1)
                {
                    return await WriteSingleRegisterAsync(protocolAddr, values[0], targetUnitId).ConfigureAwait(false);
                }
                else
                {
                    return await WriteMultipleRegistersAsync(protocolAddr, values, targetUnitId).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.Unknown);
            }
        }

        #endregion

        /// <inheritdoc/>
        public override void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Disconnect();
            _ioLock.Dispose();
            _disposed = true;
        }
    }

    /// <summary>
    /// Backward-compatible alias class for <see cref="NWModbusTcp"/>.
    /// </summary>
    [Obsolete("Use NWModbusTcp instead.", false)]
    public class ModbusTcpClient : NWModbusTcp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="ModbusTcpClient"/>.
        /// </summary>
        public ModbusTcpClient(
            string ipAddress = "192.168.0.1",
            int port = 502,
            byte unitId = 1,
            bool zeroBasedAddressing = false,
            bool autoReconnect = true)
            : base(ipAddress, port, unitId, zeroBasedAddressing, autoReconnect)
        {
        }
    }
}
