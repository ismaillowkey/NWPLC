using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Mitsubishi;

namespace NWPLC
{
    /// <summary>
    /// Ethernet client for Mitsubishi MELSEC FX5U PLC using MC Protocol 3E frame (binary) over TCP.
    /// Default device port is 5007.
    /// Device names, device codes, radix, and address limits follow the MELSEC device specification.
    /// </summary>
    /// <example>
    /// <code>
    /// using var plc = new NWMitsubishiFX5UEthernet("192.168.0.10");
    /// plc.AutoReconnect = true;
    ///
    /// PlcResult connectResult = await plc.ConnectAsync();
    /// if (!connectResult.IsSuccess)
    /// {
    ///     Console.WriteLine(connectResult.ErrorMessage);
    ///     return;
    /// }
    ///
    /// PlcResult&lt;bool&gt; readBit = await plc.ReadBoolAsync("M0");
    /// if (readBit.IsSuccess)
    /// {
    ///     Console.WriteLine("M0 = " + readBit.Data);
    /// }
    /// </code>
    /// </example>
    public class NWMitsubishiFX5UEthernet : PlcClientBase
    {
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private bool _disposed;

        /// <summary>
        /// Mitsubishi PLC IP address (Default: "192.168.0.10").
        /// </summary>
        public string IpAddress { get; set; }

        /// <summary>
        /// MC Protocol TCP port (Default: 5007 for FX5U built-in Ethernet).
        /// </summary>
        public int Port { get; set; }

        /// <summary>
        /// Network number used in the MC Protocol 3E header (Default: 0).
        /// </summary>
        public byte NetworkNumber { get; set; }

        /// <summary>
        /// PC number used in the MC Protocol 3E header (Default: 0xFF = own station).
        /// </summary>
        public byte PcNumber { get; set; }

        /// <summary>
        /// Destination module I/O number used in the MC Protocol 3E header (Default: 0x03FF = own station).
        /// </summary>
        public ushort DestinationModuleIo { get; set; }

        /// <summary>
        /// Destination module station number used in the MC Protocol 3E header (Default: 0).
        /// </summary>
        public byte DestinationModuleStation { get; set; }

        /// <summary>
        /// Monitoring timer of the MC Protocol header, in units of 250 ms (Default: 0x0010 = 4 seconds).
        /// </summary>
        public ushort MonitoringTimer { get; set; }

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
        /// Initializes a new instance of <see cref="NWMitsubishiFX5UEthernet"/>
        /// (Default AutoReconnect: true, Default ByteOrder: ABCD).
        /// </summary>
        public NWMitsubishiFX5UEthernet(
            string ipAddress = "192.168.0.10",
            int port = 5007,
            bool autoReconnect = true)
        {
            IpAddress = ipAddress;
            Port = port;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.ABCD;

            NetworkNumber = 0;
            PcNumber = 0xFF;
            DestinationModuleIo = 0x03FF;
            DestinationModuleStation = 0;
            MonitoringTimer = 0x0010;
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
                        "Connection to Mitsubishi PLC at " + IpAddress + ":" + Port +
                        " timed out after " + ConnectTimeout + " ms.", PlcErrorCode.ConnectionTimeout);
                }

                client.EndConnect(ar);
                client.ReceiveTimeout = ReceiveTimeout;
                client.SendTimeout = ReceiveTimeout;

                _tcpClient = client;
                _networkStream = client.GetStream();

                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail("Failed to connect to Mitsubishi PLC: " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        private async Task<PlcResult> ConnectCoreAsync()
        {
            try
            {
                DisconnectCore();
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
                        "Connection to Mitsubishi PLC at " + IpAddress + ":" + Port +
                        " timed out after " + ConnectTimeout + " ms.", PlcErrorCode.ConnectionTimeout);
                }
                await connectTask.ConfigureAwait(false);
#endif

                _tcpClient = client;
                _networkStream = client.GetStream();

                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail("Failed to connect to Mitsubishi PLC: " + ex.Message, PlcErrorCode.ConnectionFailed);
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

        private void DisconnectCore()
        {
            CloseTcpTransport(ref _tcpClient, ref _networkStream);
        }

        #endregion

        #region MC Protocol Transport

        /// <summary>
        /// Sends an MC Protocol 3E binary request and returns the decoded payload (bytes after the end code).
        /// </summary>
        public PlcResult<byte[]> ExecuteRequest(byte[] request, int expectedMinimumPayloadLength)
        {
            if (request == null || request.Length == 0)
            {
                return PlcResult.Fail<byte[]>("Request frame cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            _ioLock.Wait();
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = ConnectCore();
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = TransmitRequest(request, expectedMinimumPayloadLength);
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

                return TransmitRequest(request, expectedMinimumPayloadLength);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult<byte[]> TransmitRequest(byte[] request, int expectedMinimumPayloadLength)
        {
            if (_networkStream == null || !IsConnected)
            {
                return PlcResult.Fail<byte[]>("Client is not connected to Mitsubishi PLC.", PlcErrorCode.NotConnected);
            }

            try
            {
                while (_networkStream.DataAvailable)
                {
                    _networkStream.ReadByte();
                }

                _networkStream.Write(request, 0, request.Length);
                _networkStream.Flush();

                PlcResult<byte[]> frameResult = ReceiveFrame(_networkStream);
                if (!frameResult.IsSuccess)
                {
                    DisconnectCore();
                    return frameResult;
                }

                int minimumLength = MitsubishiMcProtocol.ResponseHeaderLength + 2 + expectedMinimumPayloadLength;
                return MitsubishiMcProtocol.ParseResponse(frameResult.Data, minimumLength);
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>("Communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private async Task<PlcResult<byte[]>> TransmitRequestAsync(byte[] request, int expectedMinimumPayloadLength)
        {
            if (_networkStream == null || !IsConnected)
            {
                return PlcResult.Fail<byte[]>("Client is not connected to Mitsubishi PLC.", PlcErrorCode.NotConnected);
            }

            try
            {
                while (_networkStream.DataAvailable)
                {
                    _networkStream.ReadByte();
                }

                await _networkStream.WriteAsync(request, 0, request.Length).ConfigureAwait(false);
                await _networkStream.FlushAsync().ConfigureAwait(false);

                PlcResult<byte[]> frameResult = await ReceiveFrameAsync(_networkStream).ConfigureAwait(false);
                if (!frameResult.IsSuccess)
                {
                    DisconnectCore();
                    return frameResult;
                }

                int minimumLength = MitsubishiMcProtocol.ResponseHeaderLength + 2 + expectedMinimumPayloadLength;
                return MitsubishiMcProtocol.ParseResponse(frameResult.Data, minimumLength);
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>("Communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        /// <summary>
        /// Asynchronously sends an MC Protocol 3E binary request and returns the decoded payload.
        /// </summary>
        public async Task<PlcResult<byte[]>> ExecuteRequestAsync(byte[] request, int expectedMinimumPayloadLength)
        {
            if (request == null || request.Length == 0)
            {
                return PlcResult.Fail<byte[]>("Request frame cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = await TransmitRequestAsync(request, expectedMinimumPayloadLength).ConfigureAwait(false);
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

                return await TransmitRequestAsync(request, expectedMinimumPayloadLength).ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult<byte[]> ReceiveFrame(NetworkStream stream)
        {
            byte[]? header = ReadExact(stream, MitsubishiMcProtocol.ResponseHeaderLength);
            if (header == null)
            {
                return PlcResult.Fail<byte[]>("Timed out while waiting for the MC Protocol response header.");
            }

            ushort dataLength = (ushort)(header[7] | (header[8] << 8));
            if (dataLength < 2)
            {
                return PlcResult.Fail<byte[]>("Invalid MC Protocol response data length: " + dataLength + ".", PlcErrorCode.InvalidResponse);
            }

            byte[]? body = ReadExact(stream, dataLength);
            if (body == null)
            {
                return PlcResult.Fail<byte[]>("Timed out while waiting for the MC Protocol response body.");
            }

            byte[] frame = new byte[header.Length + body.Length];
            Array.Copy(header, 0, frame, 0, header.Length);
            Array.Copy(body, 0, frame, header.Length, body.Length);
            return PlcResult.Ok(frame);
        }

        private async Task<PlcResult<byte[]>> ReceiveFrameAsync(NetworkStream stream)
        {
            byte[]? header = await ReadExactAsync(stream, MitsubishiMcProtocol.ResponseHeaderLength).ConfigureAwait(false);
            if (header == null)
            {
                return PlcResult.Fail<byte[]>("Timed out while waiting for the MC Protocol response header.");
            }

            ushort dataLength = (ushort)(header[7] | (header[8] << 8));
            if (dataLength < 2)
            {
                return PlcResult.Fail<byte[]>("Invalid MC Protocol response data length: " + dataLength + ".", PlcErrorCode.InvalidResponse);
            }

            byte[]? body = await ReadExactAsync(stream, dataLength).ConfigureAwait(false);
            if (body == null)
            {
                return PlcResult.Fail<byte[]>("Timed out while waiting for the MC Protocol response body.");
            }

            byte[] frame = new byte[header.Length + body.Length];
            Array.Copy(header, 0, frame, 0, header.Length);
            Array.Copy(body, 0, frame, header.Length, body.Length);
            return PlcResult.Ok(frame);
        }

        private byte[]? ReadExact(NetworkStream stream, int count)
                {
                    byte[] buffer = new byte[count];
                    int offset = 0;
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(ReceiveTimeout);

            while (offset < count)
            {
                if (DateTime.UtcNow >= deadline)
                {
                    return null;
                }

                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0)
                {
                    return null;
                }
                offset += read;
            }

            return buffer;
        }

        private async Task<byte[]?> ReadExactAsync(NetworkStream stream, int count)
        {
            byte[] buffer = new byte[count];
            int offset = 0;
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(ReceiveTimeout);

            while (offset < count)
            {
                if (DateTime.UtcNow >= deadline)
                {
                    return null;
                }

                int remaining = count - offset;

#if NET6_0_OR_GREATER
                using (CancellationTokenSource cts = new CancellationTokenSource(ReceiveTimeout))
                {
                    int read = await stream.ReadAsync(buffer, offset, remaining, cts.Token).ConfigureAwait(false);
                    if (read <= 0)
                    {
                        return null;
                    }
                    offset += read;
                }
#else
                Task<int> readTask = stream.ReadAsync(buffer, offset, remaining);
                Task completed = await Task.WhenAny(readTask, Task.Delay(ReceiveTimeout)).ConfigureAwait(false);
                if (completed != readTask)
                {
                    return null;
                }

                int read = await readTask.ConfigureAwait(false);
                if (read <= 0)
                {
                    return null;
                }
                offset += read;
#endif
            }

            return buffer;
        }

        #endregion

        #region Request Builders

        private byte[] BuildReadRequest(MitsubishiAddress address, ushort points, bool bitUnits, byte? slaveId)
        {
            byte station = ResolveDestinationStation(address, slaveId);
            return MitsubishiMcProtocol.BuildBatchRead(
                address,
                points,
                bitUnits,
                NetworkNumber,
                PcNumber,
                DestinationModuleIo,
                station,
                MonitoringTimer);
        }

        private byte[] BuildWriteWordsRequest(MitsubishiAddress address, ushort[] values, byte? slaveId)
        {
            byte station = ResolveDestinationStation(address, slaveId);
            return MitsubishiMcProtocol.BuildBatchWrite(
                address,
                values,
                null,
                NetworkNumber,
                PcNumber,
                DestinationModuleIo,
                station,
                MonitoringTimer);
        }

        private byte[] BuildWriteBitsRequest(MitsubishiAddress address, bool[] values, byte? slaveId)
        {
            byte station = ResolveDestinationStation(address, slaveId);
            return MitsubishiMcProtocol.BuildBatchWrite(
                address,
                null,
                values,
                NetworkNumber,
                PcNumber,
                DestinationModuleIo,
                station,
                MonitoringTimer);
        }

        private byte ResolveDestinationStation(MitsubishiAddress address, byte? slaveId)
        {
            if (slaveId.HasValue == true)
            {
                return slaveId.Value;
            }
            if (address.StationNumber.HasValue == true)
            {
                return address.StationNumber.Value;
            }
            return DestinationModuleStation;
        }

        #endregion

        #region Bit Read / Write

        /// <inheritdoc/>
        public override PlcResult<bool> ReadBool(string address, byte? slaveId = null)
        {
            PlcResult<bool[]> res = ReadBool(address, 1, slaveId);
            if (!res.IsSuccess || res.Data == null || res.Data.Length == 0)
            {
                return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool>> ReadBoolAsync(string address, byte? slaveId = null)
        {
            PlcResult<bool[]> res = await ReadBoolAsync(address, 1, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess || res.Data == null || res.Data.Length == 0)
            {
                return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            // Bit access inside a word device: read the covering words, then extract the bits.
            if (parsed.IsBitInWord)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);

                PlcResult<ushort[]> wordRes = ReadWords(parsed.WordAddressText, wordCount, slaveId);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] extracted = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    int wordIndex = linearBit / 16;
                    int bitIndex = linearBit % 16;
                    extracted[i] = ((wordRes.Data[wordIndex] >> bitIndex) & 1) != 0;
                }

                return PlcResult.Ok(extracted);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail<bool[]>(
                    "Device " + parsed + " is a word device. Use a bit-in-word address such as " +
                    parsed + ".0 for bit access.");
            }

            bool[] results = new bool[quantity];
            int done = 0;

            while (done < quantity)
            {
                int remaining = quantity - done;
                int chunk = remaining;
                if (chunk > MitsubishiMcProtocol.MaxBitPoints)
                {
                    chunk = MitsubishiMcProtocol.MaxBitPoints;
                }

                MitsubishiAddress chunkAddress;
                try
                {
                    chunkAddress = BuildShiftedAddress(parsed, done);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                byte[] request = BuildReadRequest(chunkAddress, (ushort)chunk, true, slaveId);
                int expectedPayload = (chunk + 1) / 2;

                PlcResult<byte[]> res = ExecuteRequest(request, expectedPayload);
                if (!res.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(res.ErrorMessage, res.ErrorCode);
                }

                bool[] chunkBits = MitsubishiMcProtocol.PayloadToBits(res.Data, chunk);
                Array.Copy(chunkBits, 0, results, done, chunk);
                done += chunk;
            }

            return PlcResult.Ok(results);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitInWord)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);

                PlcResult<ushort[]> wordRes = await ReadWordsAsync(
                                    parsed.WordAddressText, wordCount, slaveId).ConfigureAwait(false);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] extracted = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    int wordIndex = linearBit / 16;
                    int bitIndex = linearBit % 16;
                    extracted[i] = ((wordRes.Data[wordIndex] >> bitIndex) & 1) != 0;
                }

                return PlcResult.Ok(extracted);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail<bool[]>(
                    "Device " + parsed + " is a word device. Use a bit-in-word address such as " +
                    parsed + ".0 for bit access.");
            }

            bool[] results = new bool[quantity];
            int done = 0;

            while (done < quantity)
            {
                int remaining = quantity - done;
                int chunk = remaining;
                if (chunk > MitsubishiMcProtocol.MaxBitPoints)
                {
                    chunk = MitsubishiMcProtocol.MaxBitPoints;
                }

                MitsubishiAddress chunkAddress;
                try
                {
                    chunkAddress = BuildShiftedAddress(parsed, done);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                byte[] request = BuildReadRequest(chunkAddress, (ushort)chunk, true, slaveId);
                int expectedPayload = (chunk + 1) / 2;

                PlcResult<byte[]> res = await ExecuteRequestAsync(request, expectedPayload).ConfigureAwait(false);
                if (!res.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(res.ErrorMessage, res.ErrorCode);
                }

                bool[] chunkBits = MitsubishiMcProtocol.PayloadToBits(res.Data, chunk);
                Array.Copy(chunkBits, 0, results, done, chunk);
                done += chunk;
            }

            return PlcResult.Ok(results);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            return WriteBool(address, new bool[] { value }, slaveId);
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return WriteBoolAsync(address, new bool[] { value }, slaveId);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitInWord)
            {
                return WriteBitInWord(parsed, values, slaveId);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail(
                    "Device " + parsed + " is a word device. Use a bit-in-word address such as " +
                    parsed + ".0 for bit access.");
            }

            var range = ValidateWriteRange(parsed, values.Length);
            if (!range.IsSuccess)
            {
                return range;
            }

            int done = 0;
            while (done < values.Length)
            {
                int remaining = values.Length - done;
                int chunk = remaining;
                if (chunk > MitsubishiMcProtocol.MaxBitPoints)
                {
                    chunk = MitsubishiMcProtocol.MaxBitPoints;
                }

                bool[] chunkValues = new bool[chunk];
                Array.Copy(values, done, chunkValues, 0, chunk);

                MitsubishiAddress chunkAddress;
                try
                {
                    chunkAddress = BuildShiftedAddress(parsed, done);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                byte[] request = BuildWriteBitsRequest(chunkAddress, chunkValues, slaveId);
                PlcResult<byte[]> res = ExecuteRequest(request, 0);
                if (!res.IsSuccess)
                {
                    return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
                }

                done += chunk;
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitInWord)
            {
                return await WriteBitInWordAsync(parsed, values, slaveId).ConfigureAwait(false);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail(
                    "Device " + parsed + " is a word device. Use a bit-in-word address such as " +
                    parsed + ".0 for bit access.");
            }

            var range = ValidateWriteRange(parsed, values.Length);
            if (!range.IsSuccess)
            {
                return range;
            }

            int done = 0;
            while (done < values.Length)
            {
                int remaining = values.Length - done;
                int chunk = remaining;
                if (chunk > MitsubishiMcProtocol.MaxBitPoints)
                {
                    chunk = MitsubishiMcProtocol.MaxBitPoints;
                }

                bool[] chunkValues = new bool[chunk];
                Array.Copy(values, done, chunkValues, 0, chunk);

                MitsubishiAddress chunkAddress;
                try
                {
                    chunkAddress = BuildShiftedAddress(parsed, done);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                byte[] request = BuildWriteBitsRequest(chunkAddress, chunkValues, slaveId);
                PlcResult<byte[]> res = await ExecuteRequestAsync(request, 0).ConfigureAwait(false);
                if (!res.IsSuccess)
                {
                    return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
                }

                done += chunk;
            }

            return PlcResult.Ok();
        }

        private PlcResult WriteBitInWord(MitsubishiAddress parsed, bool[] values, byte? slaveId)
        {
            if ((parsed.BitIndex + values.Length) > 16)
            {
                return PlcResult.Fail(
                    "Writing " + values.Length + " bits starting at bit " + parsed.BitIndex +
                    " exceeds the 16 bits of one word. Use a bit device or split the write.");
            }

            string wordAddress = parsed.WordAddressText;

            PlcResult<ushort[]> currentRes = ReadWords(wordAddress, 1, slaveId);
            if (!currentRes.IsSuccess)
            {
                return PlcResult.Fail(currentRes.ErrorMessage, currentRes.ErrorCode);
            }

            ushort word = currentRes.Data[0];
            for (int i = 0; i < values.Length; i++)
            {
                int bitIndex = parsed.BitIndex + i;
                if (values[i])
                {
                    word = (ushort)(word | (1 << bitIndex));
                }
                else
                {
                    word = (ushort)(word & ~(1 << bitIndex));
                }
            }

            return WriteWords(wordAddress, new ushort[] { word }, slaveId);
        }

        private async Task<PlcResult> WriteBitInWordAsync(MitsubishiAddress parsed, bool[] values, byte? slaveId)
        {
            if ((parsed.BitIndex + values.Length) > 16)
            {
                return PlcResult.Fail(
                    "Writing " + values.Length + " bits starting at bit " + parsed.BitIndex +
                    " exceeds the 16 bits of one word. Use a bit device or split the write.");
            }

            string wordAddress = parsed.WordAddressText;

            PlcResult<ushort[]> currentRes = await ReadWordsAsync(wordAddress, 1, slaveId).ConfigureAwait(false);
            if (!currentRes.IsSuccess)
            {
                return PlcResult.Fail(currentRes.ErrorMessage, currentRes.ErrorCode);
            }

            ushort word = currentRes.Data[0];
            for (int i = 0; i < values.Length; i++)
            {
                int bitIndex = parsed.BitIndex + i;
                if (values[i])
                {
                    word = (ushort)(word | (1 << bitIndex));
                }
                else
                {
                    word = (ushort)(word & ~(1 << bitIndex));
                }
            }

            return await WriteWordsAsync(wordAddress, new ushort[] { word }, slaveId).ConfigureAwait(false);
        }

        #endregion

        #region Word Read / Write

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitDevice)
            {
                return PlcResult.Fail<ushort[]>(
                    "Device " + parsed + " is a bit device. Use ReadBool for bit devices.");
            }

            ushort[] results = new ushort[quantity];
            int done = 0;

            while (done < quantity)
            {
                int remaining = quantity - done;
                int chunk = remaining;
                if (chunk > MitsubishiMcProtocol.MaxWordPoints)
                {
                    chunk = MitsubishiMcProtocol.MaxWordPoints;
                }

                MitsubishiAddress chunkAddress;
                try
                {
                    chunkAddress = BuildShiftedAddress(parsed, done);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                byte[] request = BuildReadRequest(chunkAddress, (ushort)chunk, false, slaveId);
                PlcResult<byte[]> res = ExecuteRequest(request, chunk * 2);
                if (!res.IsSuccess)
                {
                    return PlcResult.Fail<ushort[]>(res.ErrorMessage, res.ErrorCode);
                }

                ushort[] chunkWords = MitsubishiMcProtocol.PayloadToWords(res.Data, chunk);
                Array.Copy(chunkWords, 0, results, done, chunk);
                done += chunk;
            }

            return PlcResult.Ok(results);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitDevice)
            {
                return PlcResult.Fail<ushort[]>(
                    "Device " + parsed + " is a bit device. Use ReadBoolAsync for bit devices.");
            }

            ushort[] results = new ushort[quantity];
            int done = 0;

            while (done < quantity)
            {
                int remaining = quantity - done;
                int chunk = remaining;
                if (chunk > MitsubishiMcProtocol.MaxWordPoints)
                {
                    chunk = MitsubishiMcProtocol.MaxWordPoints;
                }

                MitsubishiAddress chunkAddress;
                try
                {
                    chunkAddress = BuildShiftedAddress(parsed, done);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                byte[] request = BuildReadRequest(chunkAddress, (ushort)chunk, false, slaveId);
                PlcResult<byte[]> res = await ExecuteRequestAsync(request, chunk * 2).ConfigureAwait(false);
                if (!res.IsSuccess)
                {
                    return PlcResult.Fail<ushort[]>(res.ErrorMessage, res.ErrorCode);
                }

                ushort[] chunkWords = MitsubishiMcProtocol.PayloadToWords(res.Data, chunk);
                Array.Copy(chunkWords, 0, results, done, chunk);
                done += chunk;
            }

            return PlcResult.Ok(results);
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitDevice)
            {
                return PlcResult.Fail(
                    "Device " + parsed + " is a bit device. Use WriteBool for bit devices.");
            }

            if (parsed.IsBitInWord)
            {
                return PlcResult.Fail(
                    "WriteWords requires a word address. Use WriteBool with " + parsed + " for bit access.");
            }

            var range = ValidateWriteRange(parsed, values.Length);
            if (!range.IsSuccess)
            {
                return range;
            }

            int done = 0;
            while (done < values.Length)
            {
                int remaining = values.Length - done;
                int chunk = remaining;
                if (chunk > MitsubishiMcProtocol.MaxWordPoints)
                {
                    chunk = MitsubishiMcProtocol.MaxWordPoints;
                }

                ushort[] chunkValues = new ushort[chunk];
                Array.Copy(values, done, chunkValues, 0, chunk);

                MitsubishiAddress chunkAddress;
                try
                {
                    chunkAddress = BuildShiftedAddress(parsed, done);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                byte[] request = BuildWriteWordsRequest(chunkAddress, chunkValues, slaveId);
                PlcResult<byte[]> res = ExecuteRequest(request, 0);
                if (!res.IsSuccess)
                {
                    return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
                }

                done += chunk;
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitDevice)
            {
                return PlcResult.Fail(
                    "Device " + parsed + " is a bit device. Use WriteBoolAsync for bit devices.");
            }

            if (parsed.IsBitInWord)
            {
                return PlcResult.Fail(
                    "WriteWordsAsync requires a word address. Use WriteBoolAsync with " + parsed + " for bit access.");
            }

            var range = ValidateWriteRange(parsed, values.Length);
            if (!range.IsSuccess)
            {
                return range;
            }

            int done = 0;
            while (done < values.Length)
            {
                int remaining = values.Length - done;
                int chunk = remaining;
                if (chunk > MitsubishiMcProtocol.MaxWordPoints)
                {
                    chunk = MitsubishiMcProtocol.MaxWordPoints;
                }

                ushort[] chunkValues = new ushort[chunk];
                Array.Copy(values, done, chunkValues, 0, chunk);

                MitsubishiAddress chunkAddress;
                try
                {
                    chunkAddress = BuildShiftedAddress(parsed, done);
                }
                catch (Exception ex)
                {
                    return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
                }

                byte[] request = BuildWriteWordsRequest(chunkAddress, chunkValues, slaveId);
                PlcResult<byte[]> res = await ExecuteRequestAsync(request, 0).ConfigureAwait(false);
                if (!res.IsSuccess)
                {
                    return PlcResult.Fail(res.ErrorMessage, res.ErrorCode);
                }

                done += chunk;
            }

            return PlcResult.Ok();
        }

        #endregion

        #region Address Helpers

        private static PlcResult ValidateWriteRange(MitsubishiAddress address, int count)
        {
            // Validate the last point before sending even the first chunk.
            int available = address.MaxDeviceIndex - address.DeviceIndex + 1;
            if (count > available)
            {
                string lastAddress = address.DeviceName +
                    MitsubishiAddress.FormatDeviceNumber(address.MaxDeviceIndex, address.Radix);
                return PlcResult.Fail(
                    "Cannot write " + count + " points starting at " + address.OriginalAddress +
                    ". Only " + available + " points are available through " + lastAddress + ".",
                    PlcErrorCode.InvalidQuantity);
            }

            return PlcResult.Ok();
        }

        private static MitsubishiAddress BuildShiftedAddress(MitsubishiAddress baseAddress, int offset)
        {
            if (offset == 0)
            {
                return baseAddress;
            }

                    string deviceText = baseAddress.DeviceName +
                                        MitsubishiAddress.FormatDeviceNumber(baseAddress.DeviceIndex + offset, baseAddress.Radix);

                    // Keep the station prefix ("1#D100" / "s=1;D100") when the caller supplied one.
                    string shifted;
                    if (baseAddress.StationNumber.HasValue == true)
                    {
                        shifted = baseAddress.StationNumber.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                                  "#" + deviceText;
                    }
                    else
                    {
                        shifted = deviceText;
                    }

                    return MitsubishiAddress.Parse(shifted);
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
    /// Alias of <see cref="NWMitsubishiFX5UEthernet"/> keeping the MELSEC iQ-F naming convention.
    /// </summary>
    public class NWMitsubishiFx5u : NWMitsubishiFX5UEthernet
    {
        /// <summary>
        /// Initializes a new instance of <see cref="NWMitsubishiFx5u"/>.
        /// </summary>
        public NWMitsubishiFx5u(
            string ipAddress = "192.168.0.10",
            int port = 5007,
            bool autoReconnect = true)
            : base(ipAddress, port, autoReconnect)
        {
        }
    }
}
