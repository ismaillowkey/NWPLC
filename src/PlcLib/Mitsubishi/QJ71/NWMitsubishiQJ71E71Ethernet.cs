using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Mitsubishi;

namespace NWPLC
{
    /// <summary>
    /// Ethernet client for Mitsubishi MELSEC-Q QJ71E71-100 module using MC Protocol 3E frame (binary) over TCP or UDP.
    /// Default transport is TCP (set <see cref="UseUDP"/> = true for UDP). Default port is 5000.
    /// Supports hexadecimal X/Y/DX/DY/B/W/SB/SW and decimal M/L/F/V/S/SM/SD/D/R/ZR/T/C/Z devices.
    /// </summary>
    public class NWMitsubishiQJ71E71Ethernet : PlcClientBase
    {
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private UdpClient? _udpClient;
        private bool _udpConnected;
        private bool _disposed;

        /// <summary>QJ71E71-100 module IP address (Default: "192.168.0.10").</summary>
        public string IpAddress { get; set; }

        /// <summary>MC Protocol 3E binary TCP/UDP port (Default: 5000).</summary>
        public int Port { get; set; }

        /// <summary>
        /// When true, uses UDP transport instead of TCP (Default: false = TCP).
        /// </summary>
        public bool UseUDP { get; set; }

        /// <summary>Network number in MC 3E header (Default: 0).</summary>
        public byte NetworkNumber { get; set; }

        /// <summary>PC number in MC 3E header (Default: 0xFF = own station).</summary>
        public byte PcNumber { get; set; }

        /// <summary>Destination module I/O number in MC 3E header (Default: 0x03FF).</summary>
        public ushort DestinationModuleIo { get; set; }

        /// <summary>Destination module station number in MC 3E header (Default: 0).</summary>
        public byte DestinationModuleStation { get; set; }

        /// <summary>Monitoring timer in units of 250 ms (Default: 0x0010 = 4 seconds).</summary>
        public ushort MonitoringTimer { get; set; }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                if (UseUDP)
                {
                    return _udpClient != null && _udpConnected;
                }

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
        /// Initializes a new instance of <see cref="NWMitsubishiQJ71E71Ethernet"/>
        /// (Default UseUDP: false, Default AutoReconnect: true, Default ByteOrder: ABCD).
        /// </summary>
        public NWMitsubishiQJ71E71Ethernet(
            string ipAddress = "192.168.0.10",
            int port = 5000,
            bool autoReconnect = true,
            bool useUdp = false)
        {
            IpAddress = ipAddress;
            Port = port;
            AutoReconnect = autoReconnect;
            UseUDP = useUdp;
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
            if (!UseUDP)
            {
                WaitReconnectCooldown();
            }

            if (UseUDP)
            {
                try
                {
                    UdpClient udp = new UdpClient();
                    udp.Client.ReceiveTimeout = ReceiveTimeout;
                    udp.Client.SendTimeout = ReceiveTimeout;
                    udp.Connect(IpAddress, Port);

                    _udpClient = udp;
                    _udpConnected = true;
                    return PlcResult.Ok("Connected to Mitsubishi QJ71E71 Ethernet (UDP " + IpAddress + ":" + Port + ").");
                }
                catch (Exception ex)
                {
                    CloseTransport();
                    return PlcResult.Fail("Failed to open UDP socket to Mitsubishi MC 3E (" + IpAddress + ":" + Port + "): " + ex.Message, PlcErrorCode.ConnectionFailed);
                }
            }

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
                return PlcResult.Ok("Connected to Mitsubishi QJ71E71 Ethernet (TCP " + IpAddress + ":" + Port + ").");
            }
            catch (Exception ex)
            {
                CloseTransport();
                return PlcResult.Fail("Failed to connect to Mitsubishi MC 3E Ethernet (" + IpAddress + ":" + Port + "): " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        private async Task<PlcResult> ConnectInternalAsync()
        {
            CloseTransport();

            if (UseUDP)
            {
                return await Task.Run(() => ConnectInternal()).ConfigureAwait(false);
            }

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
                return PlcResult.Ok("Connected to Mitsubishi QJ71E71 Ethernet (TCP " + IpAddress + ":" + Port + ").");
            }
            catch (Exception ex)
            {
                CloseTransport();
                return PlcResult.Fail("Failed to connect to Mitsubishi MC 3E Ethernet (" + IpAddress + ":" + Port + "): " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        private void CloseTransport()
        {
            _udpConnected = false;

            if (_udpClient != null)
            {
                try { _udpClient.Close(); } catch { }
                try { _udpClient.Dispose(); } catch { }
                _udpClient = null;
            }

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

            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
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
                    ushort chunk = (ushort)Math.Min(MitsubishiQj71Protocol.MaxBitPoints, quantity - offset);
                    byte[] req = MitsubishiQj71Protocol.BuildReadRequest(
                        NetworkNumber,
                        pcNo,
                        DestinationModuleIo,
                        DestinationModuleStation,
                        MonitoringTimer,
                        true,
                        parsed.DeviceCode,
                        parsed.DeviceIndex + offset,
                        chunk);

                    PlcResult<byte[]> resp = SendAndReceiveSync(req);
                    if (!resp.IsSuccess || resp.Data == null)
                    {
                        return PlcResult.Fail<bool[]>(resp.ErrorMessage ?? "Read bits failed.", resp.ErrorCode);
                    }

                    int neededBytes = (chunk + 1) / 2;
                    if (resp.Data.Length < neededBytes)
                    {
                        return PlcResult.Fail<bool[]>("Incomplete bit payload received from PLC.", PlcErrorCode.InvalidResponse);
                    }

                    bool[] chunkBits = MitsubishiQj71Protocol.ParseBitsPayload(resp.Data, chunk);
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

            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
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
                    int chunk = Math.Min(MitsubishiQj71Protocol.MaxBitPoints, values.Length - offset);
                    byte[] req = MitsubishiQj71Protocol.BuildWriteBitsRequest(
                        NetworkNumber,
                        pcNo,
                        DestinationModuleIo,
                        DestinationModuleStation,
                        MonitoringTimer,
                        parsed.DeviceCode,
                        parsed.DeviceIndex + offset,
                        values,
                        offset,
                        chunk);

                    PlcResult<byte[]> resp = SendAndReceiveSync(req);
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

            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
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

            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }

            return WriteWordsInternal(parsed, values, slaveId);
        }

        private PlcResult<ushort[]> ReadWordsInternal(MitsubishiQj71Address parsed, ushort quantity, byte? slaveId)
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
                    ushort chunk = (ushort)Math.Min(MitsubishiQj71Protocol.MaxWordPoints, quantity - offset);
                    int headNum;
                    if (parsed.IsBitDevice)
                    {
                        headNum = parsed.DeviceIndex + (offset * 16);
                    }
                    else
                    {
                        headNum = parsed.DeviceIndex + offset;
                    }

                    byte[] req = MitsubishiQj71Protocol.BuildReadRequest(
                        NetworkNumber,
                        pcNo,
                        DestinationModuleIo,
                        DestinationModuleStation,
                        MonitoringTimer,
                        false,
                        parsed.DeviceCode,
                        headNum,
                        chunk);

                    PlcResult<byte[]> resp = SendAndReceiveSync(req);
                    if (!resp.IsSuccess || resp.Data == null)
                    {
                        return PlcResult.Fail<ushort[]>(resp.ErrorMessage ?? "Read words failed.", resp.ErrorCode);
                    }

                    if (resp.Data.Length < chunk * 2)
                    {
                        return PlcResult.Fail<ushort[]>("Incomplete word payload received from PLC.", PlcErrorCode.InvalidResponse);
                    }

                    ushort[] chunkWords = MitsubishiQj71Protocol.ParseWordsPayload(resp.Data, chunk);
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

        private PlcResult WriteWordsInternal(MitsubishiQj71Address parsed, ushort[] values, byte? slaveId)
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
                    int chunk = Math.Min(MitsubishiQj71Protocol.MaxWordPoints, values.Length - offset);
                    int headNum;
                    if (parsed.IsBitDevice)
                    {
                        headNum = parsed.DeviceIndex + (offset * 16);
                    }
                    else
                    {
                        headNum = parsed.DeviceIndex + offset;
                    }

                    byte[] req = MitsubishiQj71Protocol.BuildWriteWordsRequest(
                        NetworkNumber,
                        pcNo,
                        DestinationModuleIo,
                        DestinationModuleStation,
                        MonitoringTimer,
                        parsed.DeviceCode,
                        headNum,
                        values,
                        offset,
                        chunk);

                    PlcResult<byte[]> resp = SendAndReceiveSync(req);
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

            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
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
                    ushort chunk = (ushort)Math.Min(MitsubishiQj71Protocol.MaxBitPoints, quantity - offset);
                    byte[] req = MitsubishiQj71Protocol.BuildReadRequest(
                        NetworkNumber,
                        pcNo,
                        DestinationModuleIo,
                        DestinationModuleStation,
                        MonitoringTimer,
                        true,
                        parsed.DeviceCode,
                        parsed.DeviceIndex + offset,
                        chunk);

                    PlcResult<byte[]> resp = await SendAndReceiveAsync(req).ConfigureAwait(false);
                    if (!resp.IsSuccess || resp.Data == null)
                    {
                        return PlcResult.Fail<bool[]>(resp.ErrorMessage ?? "Read bits failed.", resp.ErrorCode);
                    }

                    int neededBytes = (chunk + 1) / 2;
                    if (resp.Data.Length < neededBytes)
                    {
                        return PlcResult.Fail<bool[]>("Incomplete bit payload received from PLC.", PlcErrorCode.InvalidResponse);
                    }

                    bool[] chunkBits = MitsubishiQj71Protocol.ParseBitsPayload(resp.Data, chunk);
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

            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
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
                    int chunk = Math.Min(MitsubishiQj71Protocol.MaxBitPoints, values.Length - offset);
                    byte[] req = MitsubishiQj71Protocol.BuildWriteBitsRequest(
                        NetworkNumber,
                        pcNo,
                        DestinationModuleIo,
                        DestinationModuleStation,
                        MonitoringTimer,
                        parsed.DeviceCode,
                        parsed.DeviceIndex + offset,
                        values,
                        offset,
                        chunk);

                    PlcResult<byte[]> resp = await SendAndReceiveAsync(req).ConfigureAwait(false);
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

            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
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

            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }

            return await WriteWordsInternalAsync(parsed, values, slaveId).ConfigureAwait(false);
        }

        private async Task<PlcResult<ushort[]>> ReadWordsInternalAsync(MitsubishiQj71Address parsed, ushort quantity, byte? slaveId)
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
                    ushort chunk = (ushort)Math.Min(MitsubishiQj71Protocol.MaxWordPoints, quantity - offset);
                    int headNum;
                    if (parsed.IsBitDevice)
                    {
                        headNum = parsed.DeviceIndex + (offset * 16);
                    }
                    else
                    {
                        headNum = parsed.DeviceIndex + offset;
                    }

                    byte[] req = MitsubishiQj71Protocol.BuildReadRequest(
                        NetworkNumber,
                        pcNo,
                        DestinationModuleIo,
                        DestinationModuleStation,
                        MonitoringTimer,
                        false,
                        parsed.DeviceCode,
                        headNum,
                        chunk);

                    PlcResult<byte[]> resp = await SendAndReceiveAsync(req).ConfigureAwait(false);
                    if (!resp.IsSuccess || resp.Data == null)
                    {
                        return PlcResult.Fail<ushort[]>(resp.ErrorMessage ?? "Read words failed.", resp.ErrorCode);
                    }

                    if (resp.Data.Length < chunk * 2)
                    {
                        return PlcResult.Fail<ushort[]>("Incomplete word payload received from PLC.", PlcErrorCode.InvalidResponse);
                    }

                    ushort[] chunkWords = MitsubishiQj71Protocol.ParseWordsPayload(resp.Data, chunk);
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

        private async Task<PlcResult> WriteWordsInternalAsync(MitsubishiQj71Address parsed, ushort[] values, byte? slaveId)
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
                    int chunk = Math.Min(MitsubishiQj71Protocol.MaxWordPoints, values.Length - offset);
                    int headNum;
                    if (parsed.IsBitDevice)
                    {
                        headNum = parsed.DeviceIndex + (offset * 16);
                    }
                    else
                    {
                        headNum = parsed.DeviceIndex + offset;
                    }

                    byte[] req = MitsubishiQj71Protocol.BuildWriteWordsRequest(
                        NetworkNumber,
                        pcNo,
                        DestinationModuleIo,
                        DestinationModuleStation,
                        MonitoringTimer,
                        parsed.DeviceCode,
                        headNum,
                        values,
                        offset,
                        chunk);

                    PlcResult<byte[]> resp = await SendAndReceiveAsync(req).ConfigureAwait(false);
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

        private byte ResolvePcNumber(MitsubishiQj71Address parsed, byte? slaveId)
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
            if (UseUDP)
            {
                if (_udpClient != null && _udpConnected)
                {
                    return PlcResult.Ok();
                }
            }
            else if (IsConnected && _networkStream != null)
            {
                return PlcResult.Ok();
            }

            if (AutoReconnect)
            {
                return ConnectInternal();
            }

            return PlcResult.Fail("Not connected to Mitsubishi MC 3E Ethernet. Call Connect() first.", PlcErrorCode.NotConnected);
        }

        private async Task<PlcResult> EnsureConnectedAsync()
        {
            if (UseUDP)
            {
                if (_udpClient != null && _udpConnected)
                {
                    return PlcResult.Ok();
                }
            }
            else if (IsConnected && _networkStream != null)
            {
                return PlcResult.Ok();
            }

            if (AutoReconnect)
            {
                return await ConnectInternalAsync().ConfigureAwait(false);
            }

            return PlcResult.Fail("Not connected to Mitsubishi MC 3E Ethernet. Call ConnectAsync() first.", PlcErrorCode.NotConnected);
        }

        private PlcResult<byte[]> SendAndReceiveSync(byte[] request)
        {
            if (UseUDP)
            {
                PlcResult<byte[]> udpFirst = SendAndReceiveUdpSync(request);
                if (udpFirst.IsSuccess || !AutoReconnect || udpFirst.ErrorCode >= 0)
                {
                    return udpFirst;
                }

                PlcResult udpReconnect = ConnectInternal();
                if (!udpReconnect.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(
                        "Connection lost and failed to reconnect: " + udpReconnect.ErrorMessage,
                        udpReconnect.ErrorCode);
                }

                return SendAndReceiveUdpSync(request);
            }

            PlcResult<byte[]> firstResult = TransmitOnceSync(request);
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

            return TransmitOnceSync(request);
        }

        private PlcResult<byte[]> TransmitOnceSync(byte[] request)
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

                // 3E binary response header is 9 bytes: D0 00 | Net | PC | IO(2) | Station | DataLen(2)
                byte[] header = ReadExactSync(_networkStream, 9);
                if (header[0] != 0xD0 || header[1] != 0x00)
                {
                    CloseTransport();
                    return PlcResult.Fail<byte[]>(
                        "Invalid MC 3E response subheader: 0x" + header[0].ToString("X2") + header[1].ToString("X2") + ".",
                        -105);
                }

                int dataLen = header[7] | (header[8] << 8);
                if (dataLen < 2)
                {
                    CloseTransport();
                    return PlcResult.Fail<byte[]>("Invalid MC 3E response length: " + dataLen + ".", PlcErrorCode.InvalidResponse);
                }

                byte[] body = ReadExactSync(_networkStream, dataLen);
                return Parse3EResponseBody(body, dataLen);
            }
            catch (Exception ex)
            {
                CloseTransport();
                return PlcResult.Fail<byte[]>("MC 3E communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private PlcResult<byte[]> SendAndReceiveUdpSync(byte[] request)
        {
            try
            {
                if (_udpClient == null)
                {
                    return PlcResult.Fail<byte[]>("UDP client is not available.", PlcErrorCode.NotConnected);
                }

                _udpClient.Client.ReceiveTimeout = ReceiveTimeout;
                _udpClient.Client.SendTimeout = ReceiveTimeout;
                _udpClient.Send(request, request.Length);

                IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
                byte[] packet = _udpClient.Receive(ref remoteEp);
                return Parse3EUdpPacket(packet);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<byte[]>("MC 3E UDP communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private async Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] request)
        {
            if (UseUDP)
            {
                PlcResult<byte[]> udpFirst = await SendAndReceiveUdpAsync(request).ConfigureAwait(false);
                if (udpFirst.IsSuccess || !AutoReconnect || udpFirst.ErrorCode >= 0)
                {
                    return udpFirst;
                }

                PlcResult udpReconnect = await ConnectInternalAsync().ConfigureAwait(false);
                if (!udpReconnect.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(
                        "Connection lost and failed to reconnect: " + udpReconnect.ErrorMessage,
                        udpReconnect.ErrorCode);
                }

                return await SendAndReceiveUdpAsync(request).ConfigureAwait(false);
            }

            PlcResult<byte[]> firstResult = await TransmitOnceAsync(request).ConfigureAwait(false);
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

            return await TransmitOnceAsync(request).ConfigureAwait(false);
        }

        private async Task<PlcResult<byte[]>> TransmitOnceAsync(byte[] request)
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

                    byte[] header = await ReadExactAsync(_networkStream, 9, cts.Token).ConfigureAwait(false);
                    if (header[0] != 0xD0 || header[1] != 0x00)
                    {
                        CloseTransport();
                        return PlcResult.Fail<byte[]>(
                            "Invalid MC 3E response subheader: 0x" + header[0].ToString("X2") + header[1].ToString("X2") + ".",
                            -105);
                    }

                    int dataLen = header[7] | (header[8] << 8);
                    if (dataLen < 2)
                    {
                        CloseTransport();
                        return PlcResult.Fail<byte[]>("Invalid MC 3E response length: " + dataLen + ".", PlcErrorCode.InvalidResponse);
                    }

                    byte[] body = await ReadExactAsync(_networkStream, dataLen, cts.Token).ConfigureAwait(false);
                    return Parse3EResponseBody(body, dataLen);
                }
            }
            catch (OperationCanceledException)
            {
                CloseTransport();
                return PlcResult.Fail<byte[]>("MC 3E receive timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
            }
            catch (Exception ex)
            {
                CloseTransport();
                return PlcResult.Fail<byte[]>("MC 3E communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private async Task<PlcResult<byte[]>> SendAndReceiveUdpAsync(byte[] request)
        {
            try
            {
                if (_udpClient == null)
                {
                    return PlcResult.Fail<byte[]>("UDP client is not available.", PlcErrorCode.NotConnected);
                }

                await _udpClient.SendAsync(request, request.Length).ConfigureAwait(false);

                Task<UdpReceiveResult> recvTask = _udpClient.ReceiveAsync();
                Task delayTask = Task.Delay(ReceiveTimeout);
                Task completed = await Task.WhenAny(recvTask, delayTask).ConfigureAwait(false);

                if (completed != recvTask)
                {
                    return PlcResult.Fail<byte[]>("MC 3E UDP receive timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
                }

                UdpReceiveResult udpResult = await recvTask.ConfigureAwait(false);
                return Parse3EUdpPacket(udpResult.Buffer);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<byte[]>("MC 3E UDP communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private static PlcResult<byte[]> Parse3EUdpPacket(byte[] packet)
        {
            if (packet == null || packet.Length < 11)
            {
                return PlcResult.Fail<byte[]>("Incomplete MC 3E UDP response packet.", PlcErrorCode.InvalidResponse);
            }

            if (packet[0] != 0xD0 || packet[1] != 0x00)
            {
                return PlcResult.Fail<byte[]>(
                    "Invalid MC 3E UDP response subheader: 0x" + packet[0].ToString("X2") + packet[1].ToString("X2") + ".",
                    -105);
            }

            int dataLen = packet[7] | (packet[8] << 8);
            if (dataLen < 2 || packet.Length < 9 + dataLen)
            {
                return PlcResult.Fail<byte[]>("Invalid MC 3E UDP response length: " + dataLen + ".", PlcErrorCode.InvalidResponse);
            }

            byte[] body = new byte[dataLen];
            Buffer.BlockCopy(packet, 9, body, 0, dataLen);
            return Parse3EResponseBody(body, dataLen);
        }

        private static PlcResult<byte[]> Parse3EResponseBody(byte[] body, int dataLen)
        {
            ushort endCode = (ushort)(body[0] | (body[1] << 8));
            if (endCode != 0x0000)
            {
                return PlcResult.Fail<byte[]>(
                    "MC 3E error end code: 0x" + endCode.ToString("X4") + ".",
                    endCode);
            }

            int payloadLen = dataLen - 2;
            byte[] payload = new byte[payloadLen];
            if (payloadLen > 0)
            {
                Buffer.BlockCopy(body, 2, payload, 0, payloadLen);
            }
            return PlcResult.Ok(payload);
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
