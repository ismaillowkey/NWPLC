using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Mitsubishi;

namespace NWPLC
{
    /// <summary>
    /// Ethernet client for Mitsubishi MELSEC FX3U PLC using MC Protocol 1E frame (binary) over TCP.
    /// Default port is 5000 (FX3U-ENET / FX3U-ENET-ADP / FX3U-ENET-L).
    /// Supports X, Y (octal), M, SM, S, T/TS, C/CS, TV/TN, CV/CN, CV2, D, SD, R, and bit-in-word (D100.5).
    /// </summary>
    public class NWMitsubishiFX3UEthernet : PlcClientBase
    {
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private bool _disposed;

        /// <summary>
        /// Mitsubishi FX3U PLC IP address (Default: "192.168.0.10").
        /// </summary>
        public string IpAddress { get; set; }

        /// <summary>
        /// MC Protocol 1E TCP port (Default: 5000).
        /// </summary>
        public int Port { get; set; }

        /// <summary>
        /// PC number used in the MC Protocol 1E header (Default: 0xFF = own station).
        /// </summary>
        public byte PcNumber { get; set; }

        /// <summary>
        /// Monitoring timer of the MC Protocol 1E header, in units of 250 ms (Default: 0x0010 = 4 seconds).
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
        /// Initializes a new instance of <see cref="NWMitsubishiFX3UEthernet"/>
        /// (Default AutoReconnect: true, Default ByteOrder: ABCD).
        /// </summary>
        public NWMitsubishiFX3UEthernet(
            string ipAddress = "192.168.0.10",
            int port = 5000,
            bool autoReconnect = true)
        {
            IpAddress = ipAddress;
            Port = port;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.ABCD;

            PcNumber = 0xFF;
            MonitoringTimer = 0x0010;
        }

        #region Connect & Disconnect

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            _ioLock.Wait();
            try
            {
                return ConnectInternal();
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
                return await ConnectInternalAsync().ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            _ioLock.Wait();
            try
            {
                CloseTransport();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult ConnectInternal()
        {
            CloseTransport();
            WaitReconnectCooldown();

            try
            {
                TcpClient client = new TcpClient();
                client.NoDelay = true;

                IAsyncResult connectAr = client.BeginConnect(IpAddress, Port, null, null);
                bool signaled = connectAr.AsyncWaitHandle.WaitOne(ConnectTimeout, false);
                if (!signaled)
                {
                    try { client.Close(); } catch { }
                    return PlcResult.Fail("Connection timed out after " + ConnectTimeout + " ms (" + IpAddress + ":" + Port + ").", PlcErrorCode.ConnectionTimeout);
                }

                client.EndConnect(connectAr);
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = ReceiveTimeout;
                stream.WriteTimeout = ReceiveTimeout;

                _tcpClient = client;
                _networkStream = stream;
                return PlcResult.Ok("Connected to Mitsubishi FX3U Ethernet (" + IpAddress + ":" + Port + ").");
            }
            catch (Exception ex)
            {
                CloseTransport();
                return PlcResult.Fail("Failed to connect to Mitsubishi FX3U Ethernet (" + IpAddress + ":" + Port + "): " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        private async Task<PlcResult> ConnectInternalAsync()
        {
            CloseTransport();
            await WaitReconnectCooldownAsync().ConfigureAwait(false);

            try
            {
                TcpClient client = new TcpClient();
                client.NoDelay = true;

                Task connectTask = client.ConnectAsync(IpAddress, Port);
                Task delayTask = Task.Delay(ConnectTimeout);
                Task completed = await Task.WhenAny(connectTask, delayTask).ConfigureAwait(false);

                if (completed != connectTask)
                {
                    try { client.Close(); } catch { }
                    return PlcResult.Fail("Connection timed out after " + ConnectTimeout + " ms (" + IpAddress + ":" + Port + ").", PlcErrorCode.ConnectionTimeout);
                }

                await connectTask.ConfigureAwait(false);
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = ReceiveTimeout;
                stream.WriteTimeout = ReceiveTimeout;

                _tcpClient = client;
                _networkStream = stream;
                return PlcResult.Ok("Connected to Mitsubishi FX3U Ethernet (" + IpAddress + ":" + Port + ").");
            }
            catch (Exception ex)
            {
                CloseTransport();
                return PlcResult.Fail("Failed to connect to Mitsubishi FX3U Ethernet (" + IpAddress + ":" + Port + "): " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        private void CloseTransport()
        {
            CloseTcpTransport(ref _tcpClient, ref _networkStream);
        }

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

        #endregion

        #region Primitives (Sync)

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            MitsubishiFx3uAddress parsed;
            try
            {
                parsed = MitsubishiFx3uAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>(ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitInWord)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = ReadWordsInternal(parsed, wordCount, slaveId);
                if (!wordRes.IsSuccess || wordRes.Data == null)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage ?? "Failed to read base word.", wordRes.ErrorCode);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    int wIdx = linearBit / 16;
                    int bIdx = linearBit % 16;
                    bits[i] = ((wordRes.Data[wIdx] >> bIdx) & 1) != 0;
                }
                return PlcResult.Ok(bits);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail<bool[]>("Address '" + address + "' is a word device. Use bit-in-word notation (e.g. D100.0) to read bits.", PlcErrorCode.InvalidAddress);
            }

            _ioLock.Wait();
            try
            {
                PlcResult ready = EnsureConnectedSync();
                if (!ready.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(ready.ErrorMessage ?? "Not connected.", ready.ErrorCode);
                }

                byte pcNo = ResolvePcNumber(parsed, slaveId);
                bool[] allBits = new bool[quantity];
                int offset = 0;

                while (offset < quantity)
                {
                    int chunk = Math.Min(MitsubishiFx3uProtocol.MaxBitsPerRequest, quantity - offset);
                    byte[] req = MitsubishiFx3uProtocol.BuildReadRequest(
                        MitsubishiFx3uProtocol.SubheaderReadBits,
                        pcNo,
                        MonitoringTimer,
                        parsed.DeviceCode1E,
                        parsed.DeviceIndex + offset,
                        chunk);

                    int expectedPayload = (chunk + 1) / 2;
                    PlcResult<byte[]> resp = SendAndReceiveSync(req, MitsubishiFx3uProtocol.SubheaderReadBits, expectedPayload);
                    if (!resp.IsSuccess || resp.Data == null)
                    {
                        return PlcResult.Fail<bool[]>(resp.ErrorMessage ?? "Read bits failed.", resp.ErrorCode);
                    }

                    bool[] chunkBits = MitsubishiFx3uProtocol.ParseBitsPayload(resp.Data, chunk);
                    Array.Copy(chunkBits, 0, allBits, offset, chunk);
                    offset += chunk;
                }

                return PlcResult.Ok(allBits);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            return WriteBool(address, new bool[] { value }, slaveId);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MitsubishiFx3uAddress parsed;
            try
            {
                parsed = MitsubishiFx3uAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitInWord)
            {
                int totalBits = parsed.BitIndex + values.Length;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = ReadWordsInternal(parsed, wordCount, slaveId);
                if (!wordRes.IsSuccess || wordRes.Data == null)
                {
                    return PlcResult.Fail(wordRes.ErrorMessage ?? "Failed to read base word.", wordRes.ErrorCode);
                }

                ushort[] updated = wordRes.Data;
                for (int i = 0; i < values.Length; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    int wIdx = linearBit / 16;
                    int bIdx = linearBit % 16;
                    if (values[i])
                    {
                        updated[wIdx] = (ushort)(updated[wIdx] | (1 << bIdx));
                    }
                    else
                    {
                        updated[wIdx] = (ushort)(updated[wIdx] & ~(1 << bIdx));
                    }
                }

                return WriteWordsInternal(parsed, updated, slaveId);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail("Address '" + address + "' is a word device. Use bit-in-word notation (e.g. D100.0) to write bits.", PlcErrorCode.InvalidAddress);
            }

            _ioLock.Wait();
            try
            {
                PlcResult ready = EnsureConnectedSync();
                if (!ready.IsSuccess)
                {
                    return ready;
                }

                byte pcNo = ResolvePcNumber(parsed, slaveId);
                int offset = 0;

                while (offset < values.Length)
                {
                    int chunk = Math.Min(MitsubishiFx3uProtocol.MaxBitsPerRequest, values.Length - offset);
                    byte[] req = MitsubishiFx3uProtocol.BuildWriteBitsRequest(
                        pcNo,
                        MonitoringTimer,
                        parsed.DeviceCode1E,
                        parsed.DeviceIndex + offset,
                        values,
                        offset,
                        chunk);

                    PlcResult<byte[]> resp = SendAndReceiveSync(req, MitsubishiFx3uProtocol.SubheaderWriteBits, 0);
                    if (!resp.IsSuccess)
                    {
                        return PlcResult.Fail(resp.ErrorMessage ?? "Write bits failed.", resp.ErrorCode);
                    }

                    offset += chunk;
                }

                return PlcResult.Ok();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            MitsubishiFx3uAddress parsed;
            try
            {
                parsed = MitsubishiFx3uAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>(ex.Message, PlcErrorCode.InvalidAddress);
            }

            return ReadWordsInternal(parsed, quantity, slaveId);
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MitsubishiFx3uAddress parsed;
            try
            {
                parsed = MitsubishiFx3uAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }

            return WriteWordsInternal(parsed, values, slaveId);
        }

        private PlcResult<ushort[]> ReadWordsInternal(MitsubishiFx3uAddress parsed, ushort quantity, byte? slaveId)
        {
            _ioLock.Wait();
            try
            {
                PlcResult ready = EnsureConnectedSync();
                if (!ready.IsSuccess)
                {
                    return PlcResult.Fail<ushort[]>(ready.ErrorMessage ?? "Not connected.", ready.ErrorCode);
                }

                byte pcNo = ResolvePcNumber(parsed, slaveId);
                ushort[] allWords = new ushort[quantity];
                int offset = 0;

                while (offset < quantity)
                {
                    int chunk = Math.Min(MitsubishiFx3uProtocol.MaxWordsPerRequest, quantity - offset);
                    int headNum;
                    if (parsed.IsBitDevice)
                    {
                        headNum = parsed.DeviceIndex + (offset * 16);
                    }
                    else
                    {
                        headNum = parsed.DeviceIndex + offset;
                    }

                    byte[] req = MitsubishiFx3uProtocol.BuildReadRequest(
                        MitsubishiFx3uProtocol.SubheaderReadWords,
                        pcNo,
                        MonitoringTimer,
                        parsed.DeviceCode1E,
                        headNum,
                        chunk);

                    PlcResult<byte[]> resp = SendAndReceiveSync(req, MitsubishiFx3uProtocol.SubheaderReadWords, chunk * 2);
                    if (!resp.IsSuccess || resp.Data == null)
                    {
                        return PlcResult.Fail<ushort[]>(resp.ErrorMessage ?? "Read words failed.", resp.ErrorCode);
                    }

                    ushort[] chunkWords = MitsubishiFx3uProtocol.ParseWordsPayload(resp.Data, chunk);
                    Array.Copy(chunkWords, 0, allWords, offset, chunk);
                    offset += chunk;
                }

                return PlcResult.Ok(allWords);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult WriteWordsInternal(MitsubishiFx3uAddress parsed, ushort[] values, byte? slaveId)
        {
            _ioLock.Wait();
            try
            {
                PlcResult ready = EnsureConnectedSync();
                if (!ready.IsSuccess)
                {
                    return ready;
                }

                byte pcNo = ResolvePcNumber(parsed, slaveId);
                int offset = 0;

                while (offset < values.Length)
                {
                    int chunk = Math.Min(MitsubishiFx3uProtocol.MaxWordsPerRequest, values.Length - offset);
                    int headNum;
                    if (parsed.IsBitDevice)
                    {
                        headNum = parsed.DeviceIndex + (offset * 16);
                    }
                    else
                    {
                        headNum = parsed.DeviceIndex + offset;
                    }

                    byte[] req = MitsubishiFx3uProtocol.BuildWriteWordsRequest(
                        pcNo,
                        MonitoringTimer,
                        parsed.DeviceCode1E,
                        headNum,
                        values,
                        offset,
                        chunk);

                    PlcResult<byte[]> resp = SendAndReceiveSync(req, MitsubishiFx3uProtocol.SubheaderWriteWords, 0);
                    if (!resp.IsSuccess)
                    {
                        return PlcResult.Fail(resp.ErrorMessage ?? "Write words failed.", resp.ErrorCode);
                    }

                    offset += chunk;
                }

                return PlcResult.Ok();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        #endregion

        #region Primitives (Async)

        /// <inheritdoc/>
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            MitsubishiFx3uAddress parsed;
            try
            {
                parsed = MitsubishiFx3uAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>(ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitInWord)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = await ReadWordsInternalAsync(parsed, wordCount, slaveId).ConfigureAwait(false);
                if (!wordRes.IsSuccess || wordRes.Data == null)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage ?? "Failed to read base word.", wordRes.ErrorCode);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    int wIdx = linearBit / 16;
                    int bIdx = linearBit % 16;
                    bits[i] = ((wordRes.Data[wIdx] >> bIdx) & 1) != 0;
                }
                return PlcResult.Ok(bits);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail<bool[]>("Address '" + address + "' is a word device. Use bit-in-word notation (e.g. D100.0) to read bits.", PlcErrorCode.InvalidAddress);
            }

            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                PlcResult ready = await EnsureConnectedAsync().ConfigureAwait(false);
                if (!ready.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(ready.ErrorMessage ?? "Not connected.", ready.ErrorCode);
                }

                byte pcNo = ResolvePcNumber(parsed, slaveId);
                bool[] allBits = new bool[quantity];
                int offset = 0;

                while (offset < quantity)
                {
                    int chunk = Math.Min(MitsubishiFx3uProtocol.MaxBitsPerRequest, quantity - offset);
                    byte[] req = MitsubishiFx3uProtocol.BuildReadRequest(
                        MitsubishiFx3uProtocol.SubheaderReadBits,
                        pcNo,
                        MonitoringTimer,
                        parsed.DeviceCode1E,
                        parsed.DeviceIndex + offset,
                        chunk);

                    int expectedPayload = (chunk + 1) / 2;
                    PlcResult<byte[]> resp = await SendAndReceiveAsync(req, MitsubishiFx3uProtocol.SubheaderReadBits, expectedPayload).ConfigureAwait(false);
                    if (!resp.IsSuccess || resp.Data == null)
                    {
                        return PlcResult.Fail<bool[]>(resp.ErrorMessage ?? "Read bits failed.", resp.ErrorCode);
                    }

                    bool[] chunkBits = MitsubishiFx3uProtocol.ParseBitsPayload(resp.Data, chunk);
                    Array.Copy(chunkBits, 0, allBits, offset, chunk);
                    offset += chunk;
                }

                return PlcResult.Ok(allBits);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return await WriteBoolAsync(address, new bool[] { value }, slaveId).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MitsubishiFx3uAddress parsed;
            try
            {
                parsed = MitsubishiFx3uAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsBitInWord)
            {
                int totalBits = parsed.BitIndex + values.Length;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = await ReadWordsInternalAsync(parsed, wordCount, slaveId).ConfigureAwait(false);
                if (!wordRes.IsSuccess || wordRes.Data == null)
                {
                    return PlcResult.Fail(wordRes.ErrorMessage ?? "Failed to read base word.", wordRes.ErrorCode);
                }

                ushort[] updated = wordRes.Data;
                for (int i = 0; i < values.Length; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    int wIdx = linearBit / 16;
                    int bIdx = linearBit % 16;
                    if (values[i])
                    {
                        updated[wIdx] = (ushort)(updated[wIdx] | (1 << bIdx));
                    }
                    else
                    {
                        updated[wIdx] = (ushort)(updated[wIdx] & ~(1 << bIdx));
                    }
                }

                return await WriteWordsInternalAsync(parsed, updated, slaveId).ConfigureAwait(false);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail("Address '" + address + "' is a word device. Use bit-in-word notation (e.g. D100.0) to write bits.", PlcErrorCode.InvalidAddress);
            }

            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                PlcResult ready = await EnsureConnectedAsync().ConfigureAwait(false);
                if (!ready.IsSuccess)
                {
                    return ready;
                }

                byte pcNo = ResolvePcNumber(parsed, slaveId);
                int offset = 0;

                while (offset < values.Length)
                {
                    int chunk = Math.Min(MitsubishiFx3uProtocol.MaxBitsPerRequest, values.Length - offset);
                    byte[] req = MitsubishiFx3uProtocol.BuildWriteBitsRequest(
                        pcNo,
                        MonitoringTimer,
                        parsed.DeviceCode1E,
                        parsed.DeviceIndex + offset,
                        values,
                        offset,
                        chunk);

                    PlcResult<byte[]> resp = await SendAndReceiveAsync(req, MitsubishiFx3uProtocol.SubheaderWriteBits, 0).ConfigureAwait(false);
                    if (!resp.IsSuccess)
                    {
                        return PlcResult.Fail(resp.ErrorMessage ?? "Write bits failed.", resp.ErrorCode);
                    }

                    offset += chunk;
                }

                return PlcResult.Ok();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            MitsubishiFx3uAddress parsed;
            try
            {
                parsed = MitsubishiFx3uAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>(ex.Message, PlcErrorCode.InvalidAddress);
            }

            return await ReadWordsInternalAsync(parsed, quantity, slaveId).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            MitsubishiFx3uAddress parsed;
            try
            {
                parsed = MitsubishiFx3uAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }

            return await WriteWordsInternalAsync(parsed, values, slaveId).ConfigureAwait(false);
        }

        private async Task<PlcResult<ushort[]>> ReadWordsInternalAsync(MitsubishiFx3uAddress parsed, ushort quantity, byte? slaveId)
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                PlcResult ready = await EnsureConnectedAsync().ConfigureAwait(false);
                if (!ready.IsSuccess)
                {
                    return PlcResult.Fail<ushort[]>(ready.ErrorMessage ?? "Not connected.", ready.ErrorCode);
                }

                byte pcNo = ResolvePcNumber(parsed, slaveId);
                ushort[] allWords = new ushort[quantity];
                int offset = 0;

                while (offset < quantity)
                {
                    int chunk = Math.Min(MitsubishiFx3uProtocol.MaxWordsPerRequest, quantity - offset);
                    int headNum;
                    if (parsed.IsBitDevice)
                    {
                        headNum = parsed.DeviceIndex + (offset * 16);
                    }
                    else
                    {
                        headNum = parsed.DeviceIndex + offset;
                    }

                    byte[] req = MitsubishiFx3uProtocol.BuildReadRequest(
                        MitsubishiFx3uProtocol.SubheaderReadWords,
                        pcNo,
                        MonitoringTimer,
                        parsed.DeviceCode1E,
                        headNum,
                        chunk);

                    PlcResult<byte[]> resp = await SendAndReceiveAsync(req, MitsubishiFx3uProtocol.SubheaderReadWords, chunk * 2).ConfigureAwait(false);
                    if (!resp.IsSuccess || resp.Data == null)
                    {
                        return PlcResult.Fail<ushort[]>(resp.ErrorMessage ?? "Read words failed.", resp.ErrorCode);
                    }

                    ushort[] chunkWords = MitsubishiFx3uProtocol.ParseWordsPayload(resp.Data, chunk);
                    Array.Copy(chunkWords, 0, allWords, offset, chunk);
                    offset += chunk;
                }

                return PlcResult.Ok(allWords);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<PlcResult> WriteWordsInternalAsync(MitsubishiFx3uAddress parsed, ushort[] values, byte? slaveId)
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                PlcResult ready = await EnsureConnectedAsync().ConfigureAwait(false);
                if (!ready.IsSuccess)
                {
                    return ready;
                }

                byte pcNo = ResolvePcNumber(parsed, slaveId);
                int offset = 0;

                while (offset < values.Length)
                {
                    int chunk = Math.Min(MitsubishiFx3uProtocol.MaxWordsPerRequest, values.Length - offset);
                    int headNum;
                    if (parsed.IsBitDevice)
                    {
                        headNum = parsed.DeviceIndex + (offset * 16);
                    }
                    else
                    {
                        headNum = parsed.DeviceIndex + offset;
                    }

                    byte[] req = MitsubishiFx3uProtocol.BuildWriteWordsRequest(
                        pcNo,
                        MonitoringTimer,
                        parsed.DeviceCode1E,
                        headNum,
                        values,
                        offset,
                        chunk);

                    PlcResult<byte[]> resp = await SendAndReceiveAsync(req, MitsubishiFx3uProtocol.SubheaderWriteWords, 0).ConfigureAwait(false);
                    if (!resp.IsSuccess)
                    {
                        return PlcResult.Fail(resp.ErrorMessage ?? "Write words failed.", resp.ErrorCode);
                    }

                    offset += chunk;
                }

                return PlcResult.Ok();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        #endregion

        #region Wire I/O Helpers

        private byte ResolvePcNumber(MitsubishiFx3uAddress parsed, byte? slaveId)
        {
            if (slaveId.HasValue)
            {
                return slaveId.Value;
            }
            if (parsed.StationNumber.HasValue)
            {
                return parsed.StationNumber.Value;
            }
            return PcNumber;
        }

        private PlcResult EnsureConnectedSync()
        {
            if (IsConnected && _networkStream != null)
            {
                return PlcResult.Ok();
            }

            if (AutoReconnect)
            {
                return ConnectInternal();
            }

            return PlcResult.Fail("Not connected to Mitsubishi FX3U Ethernet. Call Connect() first.", PlcErrorCode.NotConnected);
        }

        private async Task<PlcResult> EnsureConnectedAsync()
        {
            if (IsConnected && _networkStream != null)
            {
                return PlcResult.Ok();
            }

            if (AutoReconnect)
            {
                return await ConnectInternalAsync().ConfigureAwait(false);
            }

            return PlcResult.Fail("Not connected to Mitsubishi FX3U Ethernet. Call ConnectAsync() first.", PlcErrorCode.NotConnected);
        }

        private PlcResult<byte[]> SendAndReceiveSync(byte[] request, byte requestSubheader, int expectedPayloadBytes)
        {
            PlcResult<byte[]> firstResult = TransmitOnceSync(request, requestSubheader, expectedPayloadBytes);
            if (firstResult.IsSuccess)
            {
                return firstResult;
            }
            if (!AutoReconnect || IsConnected)
            {
                return firstResult;
            }

            PlcResult reconnectResult = ConnectInternal();
            if (!reconnectResult.IsSuccess)
            {
                return PlcResult.Fail<byte[]>(
                    "Connection lost and failed to reconnect: " + reconnectResult.ErrorMessage,
                    reconnectResult.ErrorCode);
            }

            return TransmitOnceSync(request, requestSubheader, expectedPayloadBytes);
        }

        private PlcResult<byte[]> TransmitOnceSync(byte[] request, byte requestSubheader, int expectedPayloadBytes)
        {
            try
            {
                if (_networkStream == null)
                {
                    return PlcResult.Fail<byte[]>("Network stream is not available.", PlcErrorCode.NotConnected);
                }

                _networkStream.ReadTimeout = ReceiveTimeout;
                _networkStream.WriteTimeout = ReceiveTimeout;
                _networkStream.Write(request, 0, request.Length);

                byte[] header = ReadExactSync(_networkStream, 2);
                byte expectedSubheader = (byte)(requestSubheader + 0x80);
                if (header[0] != expectedSubheader)
                {
                    CloseTransport();
                    return PlcResult.Fail<byte[]>(
                        "Unexpected MC 1E response subheader: 0x" + header[0].ToString("X2") +
                        " (expected 0x" + expectedSubheader.ToString("X2") + ").",
                        -105);
                }

                byte endCode = header[1];
                if (endCode != 0x00)
                {
                    if (endCode == 0x5B)
                    {
                        byte[] errByte = ReadExactSync(_networkStream, 1);
                        return PlcResult.Fail<byte[]>(
                            "FX3U MC 1E abnormal completion (end code 0x5B, detail 0x" + errByte[0].ToString("X2") + ").",
                            errByte[0]);
                    }
                    return PlcResult.Fail<byte[]>(
                        "FX3U MC 1E error completion code: 0x" + endCode.ToString("X2") + ".",
                        endCode);
                }

                if (expectedPayloadBytes == 0)
                {
                    return PlcResult.Ok(Array.Empty<byte>());
                }

                byte[] payload = ReadExactSync(_networkStream, expectedPayloadBytes);
                return PlcResult.Ok(payload);
            }
            catch (Exception ex)
            {
                CloseTransport();
                return PlcResult.Fail<byte[]>("FX3U MC 1E communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private async Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] request, byte requestSubheader, int expectedPayloadBytes)
        {
            PlcResult<byte[]> firstResult = await TransmitOnceAsync(request, requestSubheader, expectedPayloadBytes).ConfigureAwait(false);
            if (firstResult.IsSuccess)
            {
                return firstResult;
            }
            if (!AutoReconnect || IsConnected)
            {
                return firstResult;
            }

            PlcResult reconnectResult = await ConnectInternalAsync().ConfigureAwait(false);
            if (!reconnectResult.IsSuccess)
            {
                return PlcResult.Fail<byte[]>(
                    "Connection lost and failed to reconnect: " + reconnectResult.ErrorMessage,
                    reconnectResult.ErrorCode);
            }

            return await TransmitOnceAsync(request, requestSubheader, expectedPayloadBytes).ConfigureAwait(false);
        }

        private async Task<PlcResult<byte[]>> TransmitOnceAsync(byte[] request, byte requestSubheader, int expectedPayloadBytes)
        {
            try
            {
                if (_networkStream == null)
                {
                    return PlcResult.Fail<byte[]>("Network stream is not available.", PlcErrorCode.NotConnected);
                }

                using (CancellationTokenSource cts = new CancellationTokenSource(ReceiveTimeout))
                {
                    await _networkStream.WriteAsync(request, 0, request.Length, cts.Token).ConfigureAwait(false);

                    byte[] header = await ReadExactAsync(_networkStream, 2, cts.Token).ConfigureAwait(false);
                    byte expectedSubheader = (byte)(requestSubheader + 0x80);
                    if (header[0] != expectedSubheader)
                    {
                        CloseTransport();
                        return PlcResult.Fail<byte[]>(
                            "Unexpected MC 1E response subheader: 0x" + header[0].ToString("X2") +
                            " (expected 0x" + expectedSubheader.ToString("X2") + ").",
                            -105);
                    }

                    byte endCode = header[1];
                    if (endCode != 0x00)
                    {
                        if (endCode == 0x5B)
                        {
                            byte[] errByte = await ReadExactAsync(_networkStream, 1, cts.Token).ConfigureAwait(false);
                            return PlcResult.Fail<byte[]>(
                                "FX3U MC 1E abnormal completion (end code 0x5B, detail 0x" + errByte[0].ToString("X2") + ").",
                                errByte[0]);
                        }
                        return PlcResult.Fail<byte[]>(
                            "FX3U MC 1E error completion code: 0x" + endCode.ToString("X2") + ".",
                            endCode);
                    }

                    if (expectedPayloadBytes == 0)
                    {
                        return PlcResult.Ok(Array.Empty<byte>());
                    }

                    byte[] payload = await ReadExactAsync(_networkStream, expectedPayloadBytes, cts.Token).ConfigureAwait(false);
                    return PlcResult.Ok(payload);
                }
            }
            catch (OperationCanceledException)
            {
                CloseTransport();
                return PlcResult.Fail<byte[]>("FX3U MC 1E receive timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
            }
            catch (Exception ex)
            {
                CloseTransport();
                return PlcResult.Fail<byte[]>("FX3U MC 1E communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private static byte[] ReadExactSync(NetworkStream stream, int count)
        {
            byte[] buffer = new byte[count];
            int totalRead = 0;
            while (totalRead < count)
            {
                int read = stream.Read(buffer, totalRead, count - totalRead);
                if (read <= 0)
                {
                    throw new System.IO.IOException("Remote PLC closed the TCP connection.");
                }
                totalRead += read;
            }
            return buffer;
        }

        private static async Task<byte[]> ReadExactAsync(NetworkStream stream, int count, CancellationToken token)
        {
            byte[] buffer = new byte[count];
            int totalRead = 0;
            while (totalRead < count)
            {
                int read = await stream.ReadAsync(buffer, totalRead, count - totalRead, token).ConfigureAwait(false);
                if (read <= 0)
                {
                    throw new System.IO.IOException("Remote PLC closed the TCP connection.");
                }
                totalRead += read;
            }
            return buffer;
        }

        #endregion
    }
}
