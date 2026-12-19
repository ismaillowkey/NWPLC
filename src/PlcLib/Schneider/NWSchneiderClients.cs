using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Schneider;

namespace NWPLC
{
    /// <summary>
    /// Abstract base client for Schneider Modicon PLCs implementing unified <see cref="PlcClientBase"/> and Modbus TCP communication.
    /// Supports IEC 61131-3 addressing (%MW, %MD, %M, %MX, %I, %IX, %Q, %QX, %IW, %QW, %S, %SW, %KW, %X, %TM) and multi-slave gateway overrides.
    /// </summary>
    public abstract class NWSchneiderBase : PlcClientBase
    {
        private readonly object _syncLock = new object();
        private readonly SemaphoreSlim _asyncLock = new SemaphoreSlim(1, 1);
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;

        /// <summary>
        /// IP address of the Schneider Modicon PLC.
        /// </summary>
        public string IpAddress { get; set; } = "192.168.0.1";

        /// <summary>
        /// Modbus TCP communication port (Default: 502).
        /// </summary>
        public int Port { get; set; } = 502;

        /// <summary>
        /// Active Schneider PLC controller model.
        /// </summary>
        public abstract SchneiderPlcModel Model { get; }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                if (_tcpClient == null)
                {
                    return false;
                }
                if (_tcpClient.Client == null)
                {
                    return false;
                }
                return _tcpClient.Connected;
            }
        }

        /// <summary>
        /// Base constructor initializing connection parameters.
        /// </summary>
        protected NWSchneiderBase(string ipAddress, int port = 502, byte unitId = 1, bool autoReconnect = false)
        {
            IpAddress = ipAddress;
            Port = port;
            SlaveId = unitId;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.CDAB;
        }

        #region Connection Management

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            lock (_syncLock)
            {
                try
                {
                    Disconnect();

                    TcpClient client = new TcpClient();
                    IAsyncResult ar = client.BeginConnect(IpAddress, Port, null, null);
                    bool success = ar.AsyncWaitHandle.WaitOne(ConnectTimeout);

                    if (!success)
                    {
                        client.Close();
                        return PlcResult.Fail("Connection to Schneider PLC at " + IpAddress + ":" + Port + " timed out (" + ConnectTimeout + " ms).", PlcErrorCode.ConnectionTimeout);
                    }

                    client.EndConnect(ar);
                    client.ReceiveTimeout = ReceiveTimeout;
                    client.SendTimeout = ReceiveTimeout;

                    _tcpClient = client;
                    _networkStream = client.GetStream();

                    return PlcResult.Ok("Connected successfully to Schneider PLC " + Model + " at " + IpAddress + ":" + Port);
                }
                catch (Exception ex)
                {
                    Disconnect();
                    return PlcResult.Fail("Failed to connect to Schneider PLC: " + ex.Message, PlcErrorCode.ConnectionFailed);
                }
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> ConnectAsync()
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                Disconnect();

                TcpClient client = new TcpClient();
                using (CancellationTokenSource cts = new CancellationTokenSource(ConnectTimeout))
                {
#if NET6_0_OR_GREATER
                    await client.ConnectAsync(IpAddress, Port, cts.Token).ConfigureAwait(false);
#else
                    Task connectTask = client.ConnectAsync(IpAddress, Port);
                    Task timeoutTask = Task.Delay(ConnectTimeout, cts.Token);
                    Task completedTask = await Task.WhenAny(connectTask, timeoutTask).ConfigureAwait(false);

                    if (completedTask != connectTask)
                    {
                        client.Close();
                        return PlcResult.Fail("Async connection to Schneider PLC at " + IpAddress + ":" + Port + " timed out.", PlcErrorCode.ConnectionTimeout);
                    }
                    await connectTask.ConfigureAwait(false);
#endif
                }

                client.ReceiveTimeout = ReceiveTimeout;
                client.SendTimeout = ReceiveTimeout;

                lock (_syncLock)
                {
                    _tcpClient = client;
                    _networkStream = client.GetStream();
                }

                return PlcResult.Ok("Connected successfully to Schneider PLC " + Model + " at " + IpAddress + ":" + Port);
            }
            catch (Exception ex)
            {
                Disconnect();
                return PlcResult.Fail("Failed to connect async to Schneider PLC: " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            lock (_syncLock)
            {
                if (_networkStream != null)
                {
                    try { _networkStream.Dispose(); } catch { }
                    _networkStream = null;
                }

                if (_tcpClient != null)
                {
                    try { _tcpClient.Close(); } catch { }
                    _tcpClient = null;
                }
            }
        }

        #endregion

        #region Low-Level Networking & Auto Reconnect

        private static bool IsConnectionLostError(int errorCode)
        {
            if (errorCode == -101 || errorCode == -103 || errorCode == -104 || errorCode == -105)
            {
                return true;
            }
            return false;
        }

        private PlcResult<byte[]> TransmitOnce(byte[] request)
        {
            try
            {
                if (_networkStream == null)
                {
                    return PlcResult<byte[]>.Fail("NetworkStream is not initialized.", PlcErrorCode.NotConnected);
                }

                while (_networkStream.DataAvailable)
                {
                    _networkStream.ReadByte();
                }

                _networkStream.Write(request, 0, request.Length);
                _networkStream.Flush();

                byte[] buffer = new byte[2048];
                int bytesRead = _networkStream.Read(buffer, 0, buffer.Length);

                if (bytesRead <= 0)
                {
                    Disconnect();
                    return PlcResult<byte[]>.Fail("Connection closed by Schneider PLC remote host.", PlcErrorCode.ConnectionLost);
                }

                byte[] response = new byte[bytesRead];
                Array.Copy(buffer, 0, response, 0, bytesRead);
                return PlcResult<byte[]>.Ok(response);
            }
            catch (IOException ioEx)
            {
                SocketException? sockEx = ioEx.InnerException as SocketException;
                if (sockEx != null && sockEx.SocketErrorCode == SocketError.TimedOut)
                {
                    if (AutoReconnect)
                    {
                        Disconnect();
                    }
                    return PlcResult<byte[]>.Fail("Response timeout communicating with Schneider PLC: " + ioEx.Message, PlcErrorCode.ReceiveTimeout);
                }
                Disconnect();
                return PlcResult<byte[]>.Fail("Data transmission error with Schneider PLC: " + ioEx.Message, PlcErrorCode.CommunicationError);
            }
            catch (Exception ex)
            {
                Disconnect();
                return PlcResult<byte[]>.Fail("Data transmission error with Schneider PLC: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        /// <summary>
        /// Sends request bytes to the PLC and receives response synchronously.
        /// </summary>
        protected virtual PlcResult<byte[]> SendAndReceive(byte[] request)
        {
            lock (_syncLock)
            {
                if (!IsConnected)
                {
                    if (!AutoReconnect)
                    {
                        return PlcResult<byte[]>.Fail("Not connected to Schneider PLC at " + IpAddress + ":" + Port + ". AutoReconnect is disabled, please call Connect() first.", PlcErrorCode.NotConnected);
                    }

                    PlcResult connResult = Connect();
                    if (!connResult.IsSuccess)
                    {
                        return PlcResult<byte[]>.Fail(connResult.ErrorMessage, connResult.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = TransmitOnce(request);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }

                if (!AutoReconnect)
                {
                    return firstResult;
                }
                if (!IsConnectionLostError(firstResult.ErrorCode))
                {
                    return firstResult;
                }

                PlcResult reconnectResult = Connect();
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult<byte[]>.Fail("Connection lost and failed to reconnect: " + reconnectResult.ErrorMessage, reconnectResult.ErrorCode);
                }

                return TransmitOnce(request);
            }
        }

        private async Task<PlcResult<byte[]>> TransmitOnceAsync(byte[] request)
        {
            try
            {
                NetworkStream? stream;
                lock (_syncLock)
                {
                    stream = _networkStream;
                }

                if (stream == null)
                {
                    return PlcResult<byte[]>.Fail("NetworkStream is not initialized.", PlcErrorCode.NotConnected);
                }

                while (stream.DataAvailable)
                {
                    stream.ReadByte();
                }

                using (CancellationTokenSource cts = new CancellationTokenSource(ReceiveTimeout))
                {
                    try
                    {
                        await stream.WriteAsync(request, 0, request.Length, cts.Token).ConfigureAwait(false);
                        await stream.FlushAsync(cts.Token).ConfigureAwait(false);

                        while (!stream.DataAvailable)
                        {
                            cts.Token.ThrowIfCancellationRequested();
                            if (_tcpClient != null && _tcpClient.Client != null)
                            {
                                if (_tcpClient.Client.Poll(0, SelectMode.SelectRead) && _tcpClient.Client.Available == 0)
                                {
                                    Disconnect();
                                    return PlcResult<byte[]>.Fail("Connection closed by Schneider PLC remote host.", PlcErrorCode.ConnectionLost);
                                }
                            }
                            await Task.Delay(5, cts.Token).ConfigureAwait(false);
                        }

                        byte[] buffer = new byte[2048];
                        int bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);

                        if (bytesRead <= 0)
                        {
                            Disconnect();
                            return PlcResult<byte[]>.Fail("Connection closed by Schneider PLC remote host.", PlcErrorCode.ConnectionLost);
                        }

                        byte[] response = new byte[bytesRead];
                        Array.Copy(buffer, 0, response, 0, bytesRead);
                        return PlcResult<byte[]>.Ok(response);
                    }
                    catch (OperationCanceledException)
                    {
                        if (AutoReconnect)
                        {
                            Disconnect();
                        }
                        return PlcResult<byte[]>.Fail("Response timeout communicating async with Schneider PLC at " + IpAddress + ":" + Port + " (" + ReceiveTimeout + " ms).", PlcErrorCode.ReceiveTimeout);
                    }
                }
            }
            catch (Exception ex)
            {
                Disconnect();
                return PlcResult<byte[]>.Fail("Data transmission error communicating async with Schneider PLC: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        /// <summary>
        /// Sends request bytes to the PLC and receives response asynchronously.
        /// </summary>
        protected virtual async Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] request)
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected)
                {
                    if (!AutoReconnect)
                    {
                        return PlcResult<byte[]>.Fail("Not connected to Schneider PLC at " + IpAddress + ":" + Port + ". AutoReconnect is disabled, please call ConnectAsync() first.", PlcErrorCode.NotConnected);
                    }

                    _asyncLock.Release();
                    PlcResult connResult = await ConnectAsync().ConfigureAwait(false);
                    await _asyncLock.WaitAsync().ConfigureAwait(false);

                    if (!connResult.IsSuccess)
                    {
                        return PlcResult<byte[]>.Fail(connResult.ErrorMessage, connResult.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = await TransmitOnceAsync(request).ConfigureAwait(false);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }

                if (!AutoReconnect)
                {
                    return firstResult;
                }
                if (!IsConnectionLostError(firstResult.ErrorCode))
                {
                    return firstResult;
                }

                _asyncLock.Release();
                PlcResult reconnectResult = await ConnectAsync().ConfigureAwait(false);
                await _asyncLock.WaitAsync().ConfigureAwait(false);

                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult<byte[]>.Fail("Connection lost and failed to reconnect async: " + reconnectResult.ErrorMessage, reconnectResult.ErrorCode);
                }

                return await TransmitOnceAsync(request).ConfigureAwait(false);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        private byte ResolveTargetStation(SchneiderAddress addr, byte? slaveId)
        {
            if (slaveId.HasValue)
            {
                return slaveId.Value;
            }
            if (addr.StationOverride.HasValue)
            {
                return addr.StationOverride.Value;
            }
            return SlaveId;
        }

        #endregion

        #region Word / Register Operations

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult<ushort[]>.Fail("Invalid Schneider address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (quantity == 0)
            {
                return PlcResult<ushort[]>.Fail("Word quantity to read must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);
            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusReadFrame(txId, targetUnitId, fc, startAddr, quantity);
            PlcResult<byte[]> netRes = SendAndReceive(req);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult<ushort[]>.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length < 9)
            {
                return PlcResult<ushort[]>.Fail("Modbus TCP response frame is too short.", PlcErrorCode.InvalidResponse);
            }

            if ((resp[7] & 0x80) != 0)
            {
                byte errCode = resp[8];
                return PlcResult<ushort[]>.Fail("Schneider PLC returned Modbus Exception Code: " + errCode, PlcErrorCode.ProtocolError);
            }

            byte byteCount = resp[8];
            int actualWords = byteCount / 2;
            ushort[] words = new ushort[actualWords];

            for (int i = 0; i < actualWords; i++)
            {
                int offset = 9 + (i * 2);
                words[i] = (ushort)((resp[offset] << 8) | resp[offset + 1]);
            }

            return PlcResult<ushort[]>.Ok(words);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult<ushort[]>.Fail("Invalid Schneider address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (quantity == 0)
            {
                return PlcResult<ushort[]>.Fail("Word quantity to read must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);
            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusReadFrame(txId, targetUnitId, fc, startAddr, quantity);
            PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult<ushort[]>.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length < 9)
            {
                return PlcResult<ushort[]>.Fail("Modbus TCP async response frame is too short.", PlcErrorCode.InvalidResponse);
            }

            if ((resp[7] & 0x80) != 0)
            {
                byte errCode = resp[8];
                return PlcResult<ushort[]>.Fail("Schneider PLC returned Modbus Exception Code: " + errCode, PlcErrorCode.ProtocolError);
            }

            byte byteCount = resp[8];
            int actualWords = byteCount / 2;
            ushort[] words = new ushort[actualWords];

            for (int i = 0; i < actualWords; i++)
            {
                int offset = 9 + (i * 2);
                words[i] = (ushort)((resp[offset] << 8) | resp[offset + 1]);
            }

            return PlcResult<ushort[]>.Ok(words);
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array to write cannot be empty.", PlcErrorCode.InvalidValue);
            }

            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Schneider address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);
            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusWriteRegistersFrame(txId, targetUnitId, startAddr, values);
            PlcResult<byte[]> netRes = SendAndReceive(req);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
            {
                return PlcResult.Fail("Schneider PLC returned Modbus Exception writing words: " + resp[8], PlcErrorCode.ProtocolError);
            }

            return PlcResult.Ok("Successfully wrote " + values.Length + " words to " + address);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array to write cannot be empty.", PlcErrorCode.InvalidValue);
            }

            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Schneider address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);
            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusWriteRegistersFrame(txId, targetUnitId, startAddr, values);
            PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
            {
                return PlcResult.Fail("Schneider PLC returned Modbus Exception writing words async: " + resp[8], PlcErrorCode.ProtocolError);
            }

            return PlcResult.Ok("Successfully wrote async " + values.Length + " words to " + address);
        }

        #endregion

        #region Boolean / Bit Operations

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult<bool[]>.Fail("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
            }

            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult<bool[]>.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);

            if (addr.DeviceType == SchneiderDeviceType.MemoryWordBit)
            {
                int totalBitOffset = addr.BitIndex + quantity;
                int wordCount = (totalBitOffset + 15) / 16;
                PlcResult<ushort[]> regRes = ReadWords("%MW" + addr.AddressNumber, (ushort)wordCount, targetUnitId);
                if (!regRes.IsSuccess || regRes.Data == null)
                {
                    return PlcResult<bool[]>.Fail(regRes.ErrorMessage, regRes.ErrorCode);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int currentBit = addr.BitIndex + i;
                    int wordIdx = currentBit / 16;
                    int bitInWord = currentBit % 16;
                    if (wordIdx < regRes.Data.Length)
                    {
                        bits[i] = ((regRes.Data[wordIdx] >> bitInWord) & 0x01) != 0;
                    }
                }
                return PlcResult<bool[]>.Ok(bits);
            }

            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusReadFrame(txId, targetUnitId, fc, startAddr, quantity);
            PlcResult<byte[]> netRes = SendAndReceive(req);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult<bool[]>.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length < 10)
            {
                return PlcResult<bool[]>.Fail("Modbus TCP read bit response frame is too short.", PlcErrorCode.InvalidResponse);
            }

            if ((resp[7] & 0x80) != 0)
            {
                return PlcResult<bool[]>.Fail("Schneider PLC returned Modbus Exception: " + resp[8], PlcErrorCode.ProtocolError);
            }

            bool[] result = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int byteIdx = 9 + (i / 8);
                int bitIdx = i % 8;
                if (byteIdx < resp.Length)
                {
                    result[i] = ((resp[byteIdx] >> bitIdx) & 0x01) != 0;
                }
            }
            return PlcResult<bool[]>.Ok(result);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult<bool[]>.Fail("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
            }

            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult<bool[]>.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);

            if (addr.DeviceType == SchneiderDeviceType.MemoryWordBit)
            {
                int totalBitOffset = addr.BitIndex + quantity;
                int wordCount = (totalBitOffset + 15) / 16;
                PlcResult<ushort[]> regRes = await ReadWordsAsync("%MW" + addr.AddressNumber, (ushort)wordCount, targetUnitId).ConfigureAwait(false);
                if (!regRes.IsSuccess || regRes.Data == null)
                {
                    return PlcResult<bool[]>.Fail(regRes.ErrorMessage, regRes.ErrorCode);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int currentBit = addr.BitIndex + i;
                    int wordIdx = currentBit / 16;
                    int bitInWord = currentBit % 16;
                    if (wordIdx < regRes.Data.Length)
                    {
                        bits[i] = ((regRes.Data[wordIdx] >> bitInWord) & 0x01) != 0;
                    }
                }
                return PlcResult<bool[]>.Ok(bits);
            }

            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusReadFrame(txId, targetUnitId, fc, startAddr, quantity);
            PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult<bool[]>.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length < 10)
            {
                return PlcResult<bool[]>.Fail("Modbus TCP async read bit response frame is too short.", PlcErrorCode.InvalidResponse);
            }

            if ((resp[7] & 0x80) != 0)
            {
                return PlcResult<bool[]>.Fail("Schneider PLC returned Modbus Exception: " + resp[8], PlcErrorCode.ProtocolError);
            }

            bool[] result = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int byteIdx = 9 + (i / 8);
                int bitIdx = i % 8;
                if (byteIdx < resp.Length)
                {
                    result[i] = ((resp[byteIdx] >> bitIdx) & 0x01) != 0;
                }
            }
            return PlcResult<bool[]>.Ok(result);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);

            if (addr.DeviceType == SchneiderDeviceType.MemoryWordBit)
            {
                lock (_syncLock)
                {
                    PlcResult<ushort[]> regRes = ReadWords("%MW" + addr.AddressNumber, 1, targetUnitId);
                    if (!regRes.IsSuccess || regRes.Data == null || regRes.Data.Length == 0)
                    {
                        return PlcResult.Fail("Failed to read word before writing bit: " + regRes.ErrorMessage, regRes.ErrorCode);
                    }

                    ushort current = regRes.Data[0];
                    int mask = 1 << addr.BitIndex;
                    ushort modified;
                    if (value)
                    {
                        modified = (ushort)(current | mask);
                    }
                    else
                    {
                        modified = (ushort)(current & ~mask);
                    }

                    return WriteWords("%MW" + addr.AddressNumber, new ushort[] { modified }, targetUnitId);
                }
            }

            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusWriteSingleCoilFrame(txId, targetUnitId, startAddr, value);
            PlcResult<byte[]> netRes = SendAndReceive(req);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
            {
                return PlcResult.Fail("Schneider PLC returned Modbus Exception writing bit: " + resp[8], PlcErrorCode.ProtocolError);
            }

            return PlcResult.Ok("Successfully wrote bit to " + address);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);

            if (addr.DeviceType == SchneiderDeviceType.MemoryWordBit)
            {
                PlcResult<ushort[]> regRes = await ReadWordsAsync("%MW" + addr.AddressNumber, 1, targetUnitId).ConfigureAwait(false);
                if (!regRes.IsSuccess || regRes.Data == null || regRes.Data.Length == 0)
                {
                    return PlcResult.Fail("Failed to read word before writing bit async: " + regRes.ErrorMessage, regRes.ErrorCode);
                }

                ushort current = regRes.Data[0];
                int mask = 1 << addr.BitIndex;
                ushort modified;
                if (value)
                {
                    modified = (ushort)(current | mask);
                }
                else
                {
                    modified = (ushort)(current & ~mask);
                }

                return await WriteWordsAsync("%MW" + addr.AddressNumber, new ushort[] { modified }, targetUnitId).ConfigureAwait(false);
            }

            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusWriteSingleCoilFrame(txId, targetUnitId, startAddr, value);
            PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
            {
                return PlcResult.Fail("Schneider PLC returned Modbus Exception writing bit async: " + resp[8], PlcErrorCode.ProtocolError);
            }

            return PlcResult.Ok("Successfully wrote async bit to " + address);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be empty.", PlcErrorCode.InvalidValue);
            }
            if (values.Length == 1)
            {
                return WriteBool(address, values[0], slaveId);
            }

            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);

            if (addr.DeviceType == SchneiderDeviceType.MemoryWordBit)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    int currentBit = addr.BitIndex + i;
                    int regOffset = addr.AddressNumber + (currentBit / 16);
                    int bitInReg = currentBit % 16;
                    PlcResult r = WriteBool("%MW" + regOffset + "." + bitInReg, values[i], targetUnitId);
                    if (!r.IsSuccess)
                    {
                        return r;
                    }
                }
                return PlcResult.Ok("Successfully wrote multiple bits to " + address);
            }

            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusWriteMultipleCoilsFrame(txId, targetUnitId, startAddr, values);
            PlcResult<byte[]> netRes = SendAndReceive(req);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
            {
                return PlcResult.Fail("Schneider PLC returned Modbus Exception writing multiple coils: " + resp[8], PlcErrorCode.ProtocolError);
            }

            return PlcResult.Ok("Successfully wrote " + values.Length + " coils to " + address);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be empty.", PlcErrorCode.InvalidValue);
            }
            if (values.Length == 1)
            {
                return await WriteBoolAsync(address, values[0], slaveId).ConfigureAwait(false);
            }

            SchneiderAddress addr;
            try
            {
                addr = SchneiderAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetUnitId = ResolveTargetStation(addr, slaveId);

            if (addr.DeviceType == SchneiderDeviceType.MemoryWordBit)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    int currentBit = addr.BitIndex + i;
                    int regOffset = addr.AddressNumber + (currentBit / 16);
                    int bitInReg = currentBit % 16;
                    PlcResult r = await WriteBoolAsync("%MW" + regOffset + "." + bitInReg, values[i], targetUnitId).ConfigureAwait(false);
                    if (!r.IsSuccess)
                    {
                        return r;
                    }
                }
                return PlcResult.Ok("Successfully wrote async multiple bits to " + address);
            }

            ushort txId = SchneiderModbusProtocol.NextTransactionId();
            byte fc;
            ushort startAddr;
            SchneiderModbusProtocol.MapAddressToModbus(addr, out fc, out startAddr);

            byte[] req = SchneiderModbusProtocol.BuildModbusWriteMultipleCoilsFrame(txId, targetUnitId, startAddr, values);
            PlcResult<byte[]> netRes = await SendAndReceiveAsync(req).ConfigureAwait(false);

            if (!netRes.IsSuccess || netRes.Data == null)
            {
                return PlcResult.Fail(netRes.ErrorMessage, netRes.ErrorCode);
            }

            byte[] resp = netRes.Data;
            if (resp.Length >= 9 && (resp[7] & 0x80) != 0)
            {
                return PlcResult.Fail("Schneider PLC returned Modbus Exception writing multiple coils async: " + resp[8], PlcErrorCode.ProtocolError);
            }

            return PlcResult.Ok("Successfully wrote async " + values.Length + " coils to " + address);
        }

        #endregion
    }

    /// <summary>
    /// Communication client for Schneider Electric Modicon M221 Series PLCs (TM221) over Modbus TCP.
    /// </summary>
    public class NWSchneiderM221Tcp : NWSchneiderBase
    {
        /// <inheritdoc/>
        public override SchneiderPlcModel Model
        {
            get { return SchneiderPlcModel.M221; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWSchneiderM221Tcp"/> class.
        /// </summary>
        public NWSchneiderM221Tcp(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = false)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Communication client for Schneider Electric Modicon M241 Series PLCs over Modbus TCP.
    /// </summary>
    public class NWSchneiderM241Tcp : NWSchneiderBase
    {
        /// <inheritdoc/>
        public override SchneiderPlcModel Model
        {
            get { return SchneiderPlcModel.M241; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWSchneiderM241Tcp"/> class.
        /// </summary>
        public NWSchneiderM241Tcp(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = false)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Communication client for Schneider Electric Modicon M251 Series PLCs over Modbus TCP.
    /// </summary>
    public class NWSchneiderM251Tcp : NWSchneiderBase
    {
        /// <inheritdoc/>
        public override SchneiderPlcModel Model
        {
            get { return SchneiderPlcModel.M251; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWSchneiderM251Tcp"/> class.
        /// </summary>
        public NWSchneiderM251Tcp(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = false)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatible base alias for <see cref="NWSchneiderBase"/>.
    /// </summary>
    public abstract class NWModbusM22x : NWSchneiderBase
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWModbusM22x"/> class.
        /// </summary>
        protected NWModbusM22x(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = false)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWSchneiderM221Tcp"/>.
    /// </summary>
    public class SchneiderM221 : NWSchneiderM221Tcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SchneiderM221"/> class.
        /// </summary>
        public SchneiderM221(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = false)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWSchneiderM241Tcp"/>.
    /// </summary>
    public class SchneiderM241 : NWSchneiderM241Tcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SchneiderM241"/> class.
        /// </summary>
        public SchneiderM241(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = false)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWSchneiderM251Tcp"/>.
    /// </summary>
    public class SchneiderM251 : NWSchneiderM251Tcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SchneiderM251"/> class.
        /// </summary>
        public SchneiderM251(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = false)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }
}
