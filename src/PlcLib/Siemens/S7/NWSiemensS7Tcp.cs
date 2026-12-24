using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Siemens;

namespace NWPLC
{
    /// <summary>
    /// Siemens S7-1200 / S7-1500 PLC client using S7comm over ISO-on-TCP (Default Port: 102).
    /// Supports absolute addressing for the I, Q, M and DB areas (M0.0, MW100, DB1.DBW0).
    /// Data Blocks must be non-optimized in TIA Portal.
    /// </summary>
    public class NWSiemensS7Tcp : PlcClientBase
    {
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private ushort _negotiatedPduSize = 480;
        private int _referenceCounter;
        private bool _disposed;

        /// <summary>
        /// Siemens PLC IP address (Default: "192.168.0.1").
        /// </summary>
        public string IpAddress { get; set; }

        /// <summary>
        /// S7comm communication port (Default: 102).
        /// </summary>
        public int Port { get; set; }

        /// <summary>
        /// PLC rack number used to build the COTP TSAP (Default: 0).
        /// </summary>
        public int Rack { get; set; }

        /// <summary>
        /// PLC slot number used to build the COTP TSAP (Default: 1, typical for S7-1200/S7-1500).
        /// </summary>
        public int Slot { get; set; }

        /// <summary>
        /// PDU size negotiated with the PLC during the S7 Setup Communication handshake.
        /// </summary>
        public ushort NegotiatedPduSize
        {
            get
            {
                return _negotiatedPduSize;
            }
        }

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
        /// Initializes a new instance of <see cref="NWSiemensS7Tcp"/>
        /// (Default AutoReconnect: true, Default ByteOrder: ABCD).
        /// </summary>
        public NWSiemensS7Tcp(
            string ipAddress = "192.168.0.1",
            int port = 102,
            int rack = 0,
            int slot = 1,
            bool autoReconnect = true)
        {
            IpAddress = ipAddress;
            Port = port;
            Rack = rack;
            Slot = slot;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.ABCD;
        }

        #region Connect & Disconnect

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            _ioLock.Wait();
            try
            {
                return ConnectCore();
            }
            finally
            {
                _ioLock.Release();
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

        private PlcResult ConnectCore()
        {
            try
            {
                DisconnectCore();
                WaitReconnectCooldown();

                TcpClient client = new TcpClient();
                IAsyncResult ar = client.BeginConnect(IpAddress, Port, null, null);
                bool success = ar.AsyncWaitHandle.WaitOne(ConnectTimeout);

                if (!success)
                {
                    client.Close();
                    return PlcResult.Fail(
                        "Connection to Siemens PLC at " + IpAddress + ":" + Port +
                        " timed out after " + ConnectTimeout + " ms.",
                        PlcErrorCode.ConnectionTimeout);
                }

                client.EndConnect(ar);
                client.ReceiveTimeout = ReceiveTimeout;
                client.SendTimeout = ReceiveTimeout;

                _tcpClient = client;
                _networkStream = client.GetStream();
                _negotiatedPduSize = 480;

                PlcResult<byte[]> connectionFrame = TransmitFrame(
                    SiemensS7Protocol.BuildConnectionRequest(Rack, Slot));
                if (!connectionFrame.IsSuccess)
                {
                    DisconnectCore();
                    return PlcResult.Fail(
                        "COTP connection to Siemens PLC failed: " + connectionFrame.ErrorMessage,
                        connectionFrame.ErrorCode);
                }

                PlcResult connectionCheck = SiemensS7Protocol.ParseConnectionResponse(connectionFrame.Data);
                if (!connectionCheck.IsSuccess)
                {
                    DisconnectCore();
                    return connectionCheck;
                }

                PlcResult<byte[]> setupFrame = TransmitFrame(
                    SiemensS7Protocol.BuildSetupCommunicationRequest(NextReference(), 960));
                if (!setupFrame.IsSuccess)
                {
                    DisconnectCore();
                    return PlcResult.Fail(
                        "S7 setup communication failed: " + setupFrame.ErrorMessage,
                        setupFrame.ErrorCode);
                }

                PlcResult<ushort> setup = SiemensS7Protocol.ParseSetupCommunicationResponse(setupFrame.Data);
                if (!setup.IsSuccess)
                {
                    DisconnectCore();
                    return PlcResult.Fail(setup.ErrorMessage, setup.ErrorCode);
                }

                _negotiatedPduSize = setup.Data;
                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail("Failed to connect to Siemens PLC: " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        private async Task<PlcResult> ConnectCoreAsync()
        {
            try
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                await WaitReconnectCooldownAsync().ConfigureAwait(false);

                TcpClient client = new TcpClient();
                client.ReceiveTimeout = ReceiveTimeout;
                client.SendTimeout = ReceiveTimeout;

#if NET6_0_OR_GREATER
                using (CancellationTokenSource cts = new CancellationTokenSource(ConnectTimeout))
                {
                    await client.ConnectAsync(IpAddress, Port, cts.Token).ConfigureAwait(false);
                }
#else
                Task connectTask = client.ConnectAsync(IpAddress, Port);
                Task completed = await Task.WhenAny(connectTask, Task.Delay(ConnectTimeout)).ConfigureAwait(false);
                if (completed != connectTask)
                {
                    client.Close();
                    return PlcResult.Fail(
                        "Connection to Siemens PLC at " + IpAddress + ":" + Port +
                        " timed out after " + ConnectTimeout + " ms.",
                        PlcErrorCode.ConnectionTimeout);
                }
                await connectTask.ConfigureAwait(false);
#endif
                _tcpClient = client;
                _networkStream = client.GetStream();
                _negotiatedPduSize = 480;

                PlcResult<byte[]> connectionFrame = await TransmitFrameAsync(
                    SiemensS7Protocol.BuildConnectionRequest(Rack, Slot)).ConfigureAwait(false);
                if (!connectionFrame.IsSuccess)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                    return PlcResult.Fail(
                        "COTP connection to Siemens PLC failed: " + connectionFrame.ErrorMessage,
                        connectionFrame.ErrorCode);
                }

                PlcResult connectionCheck = SiemensS7Protocol.ParseConnectionResponse(connectionFrame.Data);
                if (!connectionCheck.IsSuccess)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                    return connectionCheck;
                }

                PlcResult<byte[]> setupFrame = await TransmitFrameAsync(
                    SiemensS7Protocol.BuildSetupCommunicationRequest(NextReference(), 960)).ConfigureAwait(false);
                if (!setupFrame.IsSuccess)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                    return PlcResult.Fail(
                        "S7 setup communication failed: " + setupFrame.ErrorMessage,
                        setupFrame.ErrorCode);
                }

                PlcResult<ushort> setup = SiemensS7Protocol.ParseSetupCommunicationResponse(setupFrame.Data);
                if (!setup.IsSuccess)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                    return PlcResult.Fail(setup.ErrorMessage, setup.ErrorCode);
                }

                _negotiatedPduSize = setup.Data;
                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                return PlcResult.Fail("Failed to connect to Siemens PLC: " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            _ioLock.Wait();
            try
            {
                DisconnectCore();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult DisconnectCore()
        {
            CloseTcpTransport(ref _tcpClient, ref _networkStream);
            return PlcResult.Ok();
        }

        private Task<PlcResult> DisconnectCoreAsync()
        {
            return Task.FromResult(DisconnectCore());
        }

        #endregion

        #region Transport Pipeline

        private ushort NextReference()
        {
            return (ushort)Interlocked.Increment(ref _referenceCounter);
        }

        private int MaxPayload
        {
            get
            {
                int payload = _negotiatedPduSize - 32;
                if (payload < 16)
                {
                    return 16;
                }
                if (payload > 900)
                {
                    return 900;
                }
                return payload;
            }
        }

        private PlcResult<byte[]> ExecuteFrame(byte[] request)
        {
            _ioLock.Wait();
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconnect = ConnectCore();
                    if (!reconnect.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(
                            "Auto-reconnect failed: " + reconnect.ErrorMessage,
                            reconnect.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = TransmitFrame(request);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }
                if (!AutoReconnect || IsConnected)
                {
                    return firstResult;
                }

                PlcResult reconnectResult = ConnectCore();
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(
                        "Connection lost and failed to reconnect: " + reconnectResult.ErrorMessage,
                        reconnectResult.ErrorCode);
                }

                return TransmitFrame(request);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<PlcResult<byte[]>> ExecuteFrameAsync(byte[] request)
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconnect = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!reconnect.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(
                            "Auto-reconnect failed: " + reconnect.ErrorMessage,
                            reconnect.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = await TransmitFrameAsync(request).ConfigureAwait(false);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }
                if (!AutoReconnect || IsConnected)
                {
                    return firstResult;
                }

                PlcResult reconnectResult = await ConnectCoreAsync().ConfigureAwait(false);
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(
                        "Connection lost and failed to reconnect: " + reconnectResult.ErrorMessage,
                        reconnectResult.ErrorCode);
                }

                return await TransmitFrameAsync(request).ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult<byte[]> TransmitFrame(byte[] request)
        {
            NetworkStream? stream = _networkStream;
            if (stream == null || !IsConnected)
            {
                return PlcResult.Fail<byte[]>("Client is not connected to Siemens PLC.", PlcErrorCode.NotConnected);
            }

            try
            {
                while (stream.DataAvailable)
                {
                    stream.ReadByte();
                }

                stream.Write(request, 0, request.Length);
                stream.Flush();

                byte[] frame = ReadFrame(stream, ReceiveTimeout);
                return PlcResult<byte[]>.Ok(frame);
            }
            catch (TimeoutException tex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>(
                    "Communication timeout with Siemens PLC: " + tex.Message,
                    PlcErrorCode.ReceiveTimeout);
            }
            catch (SocketException sex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>(
                    "Socket error communicating with Siemens PLC: " + sex.Message,
                    PlcErrorCode.ConnectionLost);
            }
            catch (IOException iex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>(
                    "Connection to Siemens PLC was lost: " + iex.Message,
                    PlcErrorCode.ConnectionLost);
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>(
                    "Communication error with Siemens PLC: " + ex.Message,
                    PlcErrorCode.CommunicationError);
            }
        }

        private async Task<PlcResult<byte[]>> TransmitFrameAsync(byte[] request)
        {
            NetworkStream? stream = _networkStream;
            if (stream == null || !IsConnected)
            {
                return PlcResult.Fail<byte[]>("Client is not connected to Siemens PLC.", PlcErrorCode.NotConnected);
            }

            try
            {
                byte[] drainBuffer = new byte[1];
                while (stream.DataAvailable)
                {
                    await stream.ReadAsync(drainBuffer, 0, 1).ConfigureAwait(false);
                }

                await stream.WriteAsync(request, 0, request.Length).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);

                byte[] frame = await ReadFrameAsync(stream, ReceiveTimeout).ConfigureAwait(false);
                return PlcResult<byte[]>.Ok(frame);
            }
            catch (TimeoutException tex)
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                return PlcResult.Fail<byte[]>(
                    "Communication timeout with Siemens PLC: " + tex.Message,
                    PlcErrorCode.ReceiveTimeout);
            }
            catch (SocketException sex)
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                return PlcResult.Fail<byte[]>(
                    "Socket error communicating with Siemens PLC: " + sex.Message,
                    PlcErrorCode.ConnectionLost);
            }
            catch (IOException iex)
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                return PlcResult.Fail<byte[]>(
                    "Connection to Siemens PLC was lost: " + iex.Message,
                    PlcErrorCode.ConnectionLost);
            }
            catch (Exception ex)
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                return PlcResult.Fail<byte[]>(
                    "Communication error with Siemens PLC: " + ex.Message,
                    PlcErrorCode.CommunicationError);
            }
        }

        private static byte[] ReadFrame(NetworkStream stream, int timeoutMs)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);

            byte[] header = new byte[4];
            ReadExact(stream, header, 0, 4, deadline);

            if (header[0] != 0x03)
            {
                throw new InvalidDataException(
                    "Invalid TPKT version 0x" + header[0].ToString("X2") + " received from Siemens PLC.");
            }

            int packetLength = (header[2] << 8) | header[3];
            if (packetLength < 7 || packetLength > 65535)
            {
                throw new InvalidDataException("Invalid TPKT length: " + packetLength + " bytes.");
            }

            byte[] frame = new byte[packetLength];
            Array.Copy(header, 0, frame, 0, 4);
            ReadExact(stream, frame, 4, packetLength - 4, deadline);
            return frame;
        }

        private static async Task<byte[]> ReadFrameAsync(NetworkStream stream, int timeoutMs)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);

            byte[] header = new byte[4];
            await ReadExactAsync(stream, header, 0, 4, deadline).ConfigureAwait(false);

            if (header[0] != 0x03)
            {
                throw new InvalidDataException(
                    "Invalid TPKT version 0x" + header[0].ToString("X2") + " received from Siemens PLC.");
            }

            int packetLength = (header[2] << 8) | header[3];
            if (packetLength < 7 || packetLength > 65535)
            {
                throw new InvalidDataException("Invalid TPKT length: " + packetLength + " bytes.");
            }

            byte[] frame = new byte[packetLength];
            Array.Copy(header, 0, frame, 0, 4);
            await ReadExactAsync(stream, frame, 4, packetLength - 4, deadline).ConfigureAwait(false);
            return frame;
        }

        private static void ReadExact(NetworkStream stream, byte[] buffer, int offset, int count, DateTime deadline)
        {
            while (count > 0)
            {
                if (!stream.DataAvailable)
                {
                    if (DateTime.UtcNow >= deadline)
                    {
                        throw new TimeoutException("No complete S7 response received within the timeout.");
                    }
                    Thread.Sleep(2);
                    continue;
                }

                int read = stream.Read(buffer, offset, count);
                if (read <= 0)
                {
                    throw new IOException("Siemens PLC closed the connection.");
                }

                offset += read;
                count -= read;
            }
        }

        private static async Task ReadExactAsync(
            NetworkStream stream,
            byte[] buffer,
            int offset,
            int count,
            DateTime deadline)
        {
            while (count > 0)
            {
                int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (remaining <= 0)
                {
                    throw new TimeoutException("No complete S7 response received within the timeout.");
                }

                Task<int> readTask = stream.ReadAsync(buffer, offset, count);
                Task completed = await Task.WhenAny(readTask, Task.Delay(remaining)).ConfigureAwait(false);
                if (completed != readTask)
                {
                    throw new TimeoutException("No complete S7 response received within the timeout.");
                }

                int read = await readTask.ConfigureAwait(false);
                if (read <= 0)
                {
                    throw new IOException("Siemens PLC closed the connection.");
                }

                offset += read;
                count -= read;
            }
        }

        #endregion

        #region Byte & Word Transport

        private PlcResult<byte[]> ReadBytesAt(SiemensS7Address parsed, int byteCount)
        {
            byte[] result = new byte[byteCount];
            int offset = 0;

            while (offset < byteCount)
            {
                int chunk = byteCount - offset;
                if (chunk > MaxPayload)
                {
                    chunk = MaxPayload;
                }

                byte[] request = SiemensS7Protocol.BuildReadRequest(
                    parsed.Area,
                    parsed.DbNumber,
                    parsed.ByteOffset + offset,
                    chunk,
                    NextReference());

                PlcResult<byte[]> frameResult = ExecuteFrame(request);
                if (!frameResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(frameResult.ErrorMessage, frameResult.ErrorCode);
                }

                PlcResult<byte[]> dataResult = SiemensS7Protocol.ParseReadResponse(frameResult.Data, chunk);
                if (!dataResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(dataResult.ErrorMessage, dataResult.ErrorCode);
                }

                Array.Copy(dataResult.Data, 0, result, offset, chunk);
                offset += chunk;
            }

            return PlcResult.Ok(result);
        }

        private async Task<PlcResult<byte[]>> ReadBytesAtAsync(SiemensS7Address parsed, int byteCount)
        {
            byte[] result = new byte[byteCount];
            int offset = 0;

            while (offset < byteCount)
            {
                int chunk = byteCount - offset;
                if (chunk > MaxPayload)
                {
                    chunk = MaxPayload;
                }

                byte[] request = SiemensS7Protocol.BuildReadRequest(
                    parsed.Area,
                    parsed.DbNumber,
                    parsed.ByteOffset + offset,
                    chunk,
                    NextReference());

                PlcResult<byte[]> frameResult = await ExecuteFrameAsync(request).ConfigureAwait(false);
                if (!frameResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(frameResult.ErrorMessage, frameResult.ErrorCode);
                }

                PlcResult<byte[]> dataResult = SiemensS7Protocol.ParseReadResponse(frameResult.Data, chunk);
                if (!dataResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(dataResult.ErrorMessage, dataResult.ErrorCode);
                }

                Array.Copy(dataResult.Data, 0, result, offset, chunk);
                offset += chunk;
            }

            return PlcResult.Ok(result);
        }

        private PlcResult WriteBytesAt(SiemensS7Address parsed, byte[] data)
        {
            int offset = 0;

            while (offset < data.Length)
            {
                int chunk = data.Length - offset;
                if (chunk > MaxPayload)
                {
                    chunk = MaxPayload;
                }

                byte[] chunkData = new byte[chunk];
                Array.Copy(data, offset, chunkData, 0, chunk);

                byte[] request = SiemensS7Protocol.BuildWriteRequest(
                    parsed.Area,
                    parsed.DbNumber,
                    parsed.ByteOffset + offset,
                    chunkData,
                    NextReference());

                PlcResult<byte[]> frameResult = ExecuteFrame(request);
                if (!frameResult.IsSuccess)
                {
                    return PlcResult.Fail(frameResult.ErrorMessage, frameResult.ErrorCode);
                }

                PlcResult writeResult = SiemensS7Protocol.ParseWriteResponse(frameResult.Data);
                if (!writeResult.IsSuccess)
                {
                    return PlcResult.Fail(writeResult.ErrorMessage, writeResult.ErrorCode);
                }

                offset += chunk;
            }

            return PlcResult.Ok();
        }

        private async Task<PlcResult> WriteBytesAtAsync(SiemensS7Address parsed, byte[] data)
        {
            int offset = 0;

            while (offset < data.Length)
            {
                int chunk = data.Length - offset;
                if (chunk > MaxPayload)
                {
                    chunk = MaxPayload;
                }

                byte[] chunkData = new byte[chunk];
                Array.Copy(data, offset, chunkData, 0, chunk);

                byte[] request = SiemensS7Protocol.BuildWriteRequest(
                    parsed.Area,
                    parsed.DbNumber,
                    parsed.ByteOffset + offset,
                    chunkData,
                    NextReference());

                PlcResult<byte[]> frameResult = await ExecuteFrameAsync(request).ConfigureAwait(false);
                if (!frameResult.IsSuccess)
                {
                    return PlcResult.Fail(frameResult.ErrorMessage, frameResult.ErrorCode);
                }

                PlcResult writeResult = SiemensS7Protocol.ParseWriteResponse(frameResult.Data);
                if (!writeResult.IsSuccess)
                {
                    return PlcResult.Fail(writeResult.ErrorMessage, writeResult.ErrorCode);
                }

                offset += chunk;
            }

            return PlcResult.Ok();
        }

        #endregion

        #region IPlcClient Primitive Overrides

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            int startBit = 0;
            if (parsed.IsBit)
            {
                startBit = parsed.BitIndex;
            }

            int byteCount = (startBit + quantity + 7) / 8;

            PlcResult<byte[]> readResult = ReadBytesAt(parsed, byteCount);
            if (!readResult.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(readResult.ErrorMessage, readResult.ErrorCode);
            }

            bool[] values = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int linearBit = startBit + i;
                values[i] = ((readResult.Data[linearBit / 8] >> (linearBit % 8)) & 1) != 0;
            }

            return PlcResult.Ok(values);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            int startBit = 0;
            if (parsed.IsBit)
            {
                startBit = parsed.BitIndex;
            }

            int byteCount = (startBit + quantity + 7) / 8;

            PlcResult<byte[]> readResult = await ReadBytesAtAsync(parsed, byteCount).ConfigureAwait(false);
            if (!readResult.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(readResult.ErrorMessage, readResult.ErrorCode);
            }

            bool[] values = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int linearBit = startBit + i;
                values[i] = ((readResult.Data[linearBit / 8] >> (linearBit % 8)) & 1) != 0;
            }

            return PlcResult.Ok(values);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (!parsed.IsBit)
            {
                return PlcResult.Fail(
                    "Bit address required for WriteBool (examples: M0.0, I0.0, Q0.0, DB1.DBX0.0).",
                    PlcErrorCode.InvalidAddress);
            }

            byte[] request = SiemensS7Protocol.BuildWriteBitRequest(
                parsed.Area,
                parsed.DbNumber,
                parsed.ByteOffset,
                parsed.BitIndex,
                value,
                NextReference());

            PlcResult<byte[]> frameResult = ExecuteFrame(request);
            if (!frameResult.IsSuccess)
            {
                return PlcResult.Fail(frameResult.ErrorMessage, frameResult.ErrorCode);
            }

            return SiemensS7Protocol.ParseWriteResponse(frameResult.Data);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (!parsed.IsBit)
            {
                return PlcResult.Fail(
                    "Bit address required for WriteBool (examples: M0.0, I0.0, Q0.0, DB1.DBX0.0).",
                    PlcErrorCode.InvalidAddress);
            }

            byte[] request = SiemensS7Protocol.BuildWriteBitRequest(
                parsed.Area,
                parsed.DbNumber,
                parsed.ByteOffset,
                parsed.BitIndex,
                value,
                NextReference());

            PlcResult<byte[]> frameResult = await ExecuteFrameAsync(request).ConfigureAwait(false);
            if (!frameResult.IsSuccess)
            {
                return PlcResult.Fail(frameResult.ErrorMessage, frameResult.ErrorCode);
            }

            return SiemensS7Protocol.ParseWriteResponse(frameResult.Data);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            if (values.Length == 1)
            {
                return WriteBool(address, values[0], slaveId);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (!parsed.IsBit)
            {
                return PlcResult.Fail(
                    "Batch bit write requires a bit address (examples: M0.0, Q0.1, DB1.DBX0.0).",
                    PlcErrorCode.InvalidAddress);
            }

            int startBit = parsed.BitIndex;
            int byteCount = (startBit + values.Length + 7) / 8;

            PlcResult<byte[]> readResult = ReadBytesAt(parsed, byteCount);
            if (!readResult.IsSuccess)
            {
                return PlcResult.Fail(
                    "Failed to read bytes before bit write: " + readResult.ErrorMessage,
                    readResult.ErrorCode);
            }

            byte[] buffer = readResult.Data;
            for (int i = 0; i < values.Length; i++)
            {
                int linearBit = startBit + i;
                int byteIndex = linearBit / 8;
                int bitMask = 1 << (linearBit % 8);

                if (values[i])
                {
                    buffer[byteIndex] = (byte)(buffer[byteIndex] | bitMask);
                }
                else
                {
                    buffer[byteIndex] = (byte)(buffer[byteIndex] & ~bitMask);
                }
            }

            return WriteBytesAt(parsed, buffer);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            if (values.Length == 1)
            {
                return await WriteBoolAsync(address, values[0], slaveId).ConfigureAwait(false);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (!parsed.IsBit)
            {
                return PlcResult.Fail(
                    "Batch bit write requires a bit address (examples: M0.0, Q0.1, DB1.DBX0.0).",
                    PlcErrorCode.InvalidAddress);
            }

            int startBit = parsed.BitIndex;
            int byteCount = (startBit + values.Length + 7) / 8;

            PlcResult<byte[]> readResult = await ReadBytesAtAsync(parsed, byteCount).ConfigureAwait(false);
            if (!readResult.IsSuccess)
            {
                return PlcResult.Fail(
                    "Failed to read bytes before bit write: " + readResult.ErrorMessage,
                    readResult.ErrorCode);
            }

            byte[] buffer = readResult.Data;
            for (int i = 0; i < values.Length; i++)
            {
                int linearBit = startBit + i;
                int byteIndex = linearBit / 8;
                int bitMask = 1 << (linearBit % 8);

                if (values[i])
                {
                    buffer[byteIndex] = (byte)(buffer[byteIndex] | bitMask);
                }
                else
                {
                    buffer[byteIndex] = (byte)(buffer[byteIndex] & ~bitMask);
                }
            }

            return await WriteBytesAtAsync(parsed, buffer).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            PlcResult<byte[]> readResult = ReadBytesAt(parsed, quantity * 2);
            if (!readResult.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(readResult.ErrorMessage, readResult.ErrorCode);
            }

            ushort[] words = ByteTransformHelper.RawBytesToWords(readResult.Data);
            return PlcResult.Ok(words);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            PlcResult<byte[]> readResult = await ReadBytesAtAsync(parsed, quantity * 2).ConfigureAwait(false);
            if (!readResult.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(readResult.ErrorMessage, readResult.ErrorCode);
            }

            ushort[] words = ByteTransformHelper.RawBytesToWords(readResult.Data);
            return PlcResult.Ok(words);
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte[] data = ByteTransformHelper.WordsToRawBytes(values);
            return WriteBytesAt(parsed, data);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte[] data = ByteTransformHelper.WordsToRawBytes(values);
            return await WriteBytesAtAsync(parsed, data).ConfigureAwait(false);
        }

        #endregion

        #region Raw Bytes

        /// <inheritdoc/>
        public override PlcResult<byte[]> ReadBytes(string address, ushort byteCount, byte? slaveId = null)
        {
            if (byteCount == 0)
            {
                return PlcResult.Ok(new byte[0]);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<byte[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            return ReadBytesAt(parsed, byteCount);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<byte[]>> ReadBytesAsync(string address, ushort byteCount, byte? slaveId = null)
        {
            if (byteCount == 0)
            {
                return PlcResult.Ok(new byte[0]);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<byte[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            return await ReadBytesAtAsync(parsed, byteCount).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBytes(string address, byte[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Byte array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            return WriteBytesAt(parsed, values);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBytesAsync(string address, byte[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Byte array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            return await WriteBytesAtAsync(parsed, values).ConfigureAwait(false);
        }

        #endregion

        #region String (S7 STRING)

        /// <summary>
        /// Reads an S7 STRING. <paramref name="length"/> is the maximum character capacity of the
        /// STRING (header max length); the actual text length comes from the 2-byte header.
        /// </summary>
        public override PlcResult<string> ReadString(string address, ushort length, byte? slaveId = null, Encoding? encoding = null)
        {
            return ReadString(address, length, StringDataFormat.OneRegisterIs2CharacterNonSwap, slaveId, encoding);
        }

        /// <summary>
        /// Reads an S7 STRING. <paramref name="length"/> is the maximum character capacity of the
        /// STRING. <paramref name="dataFormat"/> is accepted for interface compatibility and ignored,
        /// because S7 STRING characters are stored as consecutive bytes after the 2-byte header.
        /// </summary>
        public override PlcResult<string> ReadString(
            string address,
            ushort length,
            StringDataFormat dataFormat,
            byte? slaveId = null,
            Encoding? encoding = null)
        {
            if (length == 0)
            {
                return PlcResult<string>.Ok(string.Empty);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<string>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            PlcResult<byte[]> rawResult = ReadBytesAt(parsed, length + SiemensS7String.HeaderLength);
            if (!rawResult.IsSuccess)
            {
                return PlcResult.Fail<string>(rawResult.ErrorMessage, rawResult.ErrorCode);
            }

            return SiemensS7String.Decode(rawResult.Data, encoding);
        }

        /// <summary>
        /// Reads an S7 STRING asynchronously. <paramref name="length"/> is the maximum character capacity.
        /// </summary>
        public override Task<PlcResult<string>> ReadStringAsync(
            string address,
            ushort length,
            byte? slaveId = null,
            Encoding? encoding = null)
        {
            return ReadStringAsync(address, length, StringDataFormat.OneRegisterIs2CharacterNonSwap, slaveId, encoding);
        }

        /// <summary>
        /// Reads an S7 STRING asynchronously. <paramref name="length"/> is the maximum character capacity.
        /// <paramref name="dataFormat"/> is ignored because S7 STRING is byte-sequential.
        /// </summary>
        public override async Task<PlcResult<string>> ReadStringAsync(
            string address,
            ushort length,
            StringDataFormat dataFormat,
            byte? slaveId = null,
            Encoding? encoding = null)
        {
            if (length == 0)
            {
                return PlcResult<string>.Ok(string.Empty);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<string>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            PlcResult<byte[]> rawResult = await ReadBytesAtAsync(
                parsed,
                length + SiemensS7String.HeaderLength).ConfigureAwait(false);
            if (!rawResult.IsSuccess)
            {
                return PlcResult.Fail<string>(rawResult.ErrorMessage, rawResult.ErrorCode);
            }

            return SiemensS7String.Decode(rawResult.Data, encoding);
        }

        /// <summary>
        /// Writes an S7 STRING using the maximum length already stored in the PLC header.
        /// The existing header is read first to preserve the declared capacity.
        /// </summary>
        public override PlcResult WriteString(string address, string value, byte? slaveId = null, Encoding? encoding = null)
        {
            if (value == null)
            {
                return PlcResult.Fail("String value cannot be null.", PlcErrorCode.InvalidValue);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            PlcResult<byte[]> headerResult = ReadBytesAt(parsed, SiemensS7String.HeaderLength);
            if (!headerResult.IsSuccess)
            {
                return PlcResult.Fail(
                    "Failed to read the S7 STRING header before writing: " + headerResult.ErrorMessage,
                    headerResult.ErrorCode);
            }

            Encoding encoder = encoding;
            if (encoder == null)
            {
                encoder = Encoding.ASCII;
            }

            int maxLength = headerResult.Data[0];
            if (maxLength == 0)
            {
                maxLength = encoder.GetByteCount(value);
            }

            byte[] payload;
            try
            {
                payload = SiemensS7String.Encode(value, maxLength, encoding);
            }
            catch (ArgumentException ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidValue);
            }

            return WriteBytesAt(parsed, payload);
        }

        /// <summary>
        /// Writes an S7 STRING with an explicit maximum character capacity.
        /// <paramref name="dataFormat"/> is accepted for interface compatibility and ignored.
        /// </summary>
        public override PlcResult WriteString(
            string address,
            string value,
            ushort characterLength,
            StringDataFormat dataFormat,
            byte? slaveId = null,
            Encoding? encoding = null)
        {
            if (value == null)
            {
                return PlcResult.Fail("String value cannot be null.", PlcErrorCode.InvalidValue);
            }

            if (characterLength == 0)
            {
                return PlcResult.Fail("Character length must be greater than zero.", PlcErrorCode.InvalidValue);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte[] payload;
            try
            {
                payload = SiemensS7String.Encode(value, characterLength, encoding);
            }
            catch (ArgumentException ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidValue);
            }

            return WriteBytesAt(parsed, payload);
        }

        /// <summary>
        /// Writes an S7 STRING asynchronously using the maximum length stored in the PLC header.
        /// </summary>
        public override async Task<PlcResult> WriteStringAsync(
            string address,
            string value,
            byte? slaveId = null,
            Encoding? encoding = null)
        {
            if (value == null)
            {
                return PlcResult.Fail("String value cannot be null.", PlcErrorCode.InvalidValue);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            PlcResult<byte[]> headerResult = await ReadBytesAtAsync(
                parsed,
                SiemensS7String.HeaderLength).ConfigureAwait(false);
            if (!headerResult.IsSuccess)
            {
                return PlcResult.Fail(
                    "Failed to read the S7 STRING header before writing: " + headerResult.ErrorMessage,
                    headerResult.ErrorCode);
            }

            Encoding encoder = encoding;
            if (encoder == null)
            {
                encoder = Encoding.ASCII;
            }

            int maxLength = headerResult.Data[0];
            if (maxLength == 0)
            {
                maxLength = encoder.GetByteCount(value);
            }

            byte[] payload;
            try
            {
                payload = SiemensS7String.Encode(value, maxLength, encoding);
            }
            catch (ArgumentException ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidValue);
            }

            return await WriteBytesAtAsync(parsed, payload).ConfigureAwait(false);
        }

        /// <summary>
        /// Writes an S7 STRING asynchronously with an explicit maximum character capacity.
        /// <paramref name="dataFormat"/> is ignored because S7 STRING is byte-sequential.
        /// </summary>
        public override async Task<PlcResult> WriteStringAsync(
            string address,
            string value,
            ushort characterLength,
            StringDataFormat dataFormat,
            byte? slaveId = null,
            Encoding? encoding = null)
        {
            if (value == null)
            {
                return PlcResult.Fail("String value cannot be null.", PlcErrorCode.InvalidValue);
            }

            if (characterLength == 0)
            {
                return PlcResult.Fail("Character length must be greater than zero.", PlcErrorCode.InvalidValue);
            }

            SiemensS7Address parsed;
            try
            {
                parsed = SiemensS7Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte[] payload;
            try
            {
                payload = SiemensS7String.Encode(value, characterLength, encoding);
            }
            catch (ArgumentException ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidValue);
            }

            return await WriteBytesAtAsync(parsed, payload).ConfigureAwait(false);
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
}