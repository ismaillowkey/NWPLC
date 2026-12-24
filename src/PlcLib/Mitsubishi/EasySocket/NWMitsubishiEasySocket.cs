using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Mitsubishi;

namespace NWPLC
{
    /// <summary>
    /// Client for Mitsubishi MELSEC-Q and Motion CPUs over the MELSOFT EasySocket
    /// Ethernet protocol (default TCP port 5007 / UDP port 5006).
    /// Supports standard Q-series devices (X, Y, M, L, F, V, B, SB, D, W, R, ZR, SM, SD, SW, T, ST, C, S, Z)
    /// as well as Motion CPU Register (<c>#</c>) across single-CPU, Multi-CPU, and Other Station routes.
    /// </summary>
    public class NWMitsubishiEasySocket : PlcClientBase
    {
        private const int MaxWordsPerRequest = 960;

        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);

        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private UdpClient? _udpClient;
        private IPEndPoint? _udpEndPoint;
        private bool _isUdpOpen;
        private bool _disposed;
        private ushort _sequenceNumber;

        /// <summary>
        /// Gets or sets the target IP address or hostname of the PLC.
        /// </summary>
        public string IpAddress { get; set; }

        /// <summary>
        /// Gets or sets the Ethernet communication port (default 5007 for TCP; 5006 is typical for UDP).
        /// </summary>
        public int Port { get; set; }

        /// <summary>
        /// Gets or sets whether communication uses UDP instead of TCP.
        /// </summary>
        public bool UseUDP { get; set; }

        /// <summary>
        /// Gets or sets the destination network number (0 for direct local network).
        /// </summary>
        public byte NetworkNumber { get; set; }

        /// <summary>
        /// Gets or sets the destination PC/station number (0xFF for local control CPU).
        /// </summary>
        public byte PcNumber { get; set; }

        /// <summary>
        /// Gets or sets the destination module I/O number (0x03FF for host CPU; 0x03E0..0x03E3 for Multi-CPU No. 1..4).
        /// </summary>
        public ushort DestinationModuleIo { get; set; }

        /// <summary>
        /// Gets or sets the destination module station number (default 0).
        /// </summary>
        public byte DestinationModuleStation { get; set; }

        /// <summary>
        /// Gets whether a connection or UDP socket is currently active.
        /// </summary>
        public override bool IsConnected
        {
            get
            {
                if (_disposed)
                {
                    return false;
                }

                if (UseUDP)
                {
                    return _udpClient != null && _isUdpOpen;
                }

                return _tcpClient != null && _tcpClient.Connected && _networkStream != null;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWMitsubishiEasySocket"/>.
        /// </summary>
        public NWMitsubishiEasySocket(
            string ipAddress = "192.168.1.10",
            int port = 5007,
            bool useUdp = false,
            byte networkNumber = 0,
            byte pcNumber = 0xFF,
            ushort destinationModuleIo = 0x03FF,
            byte destinationModuleStation = 0,
            bool autoReconnect = true)
        {
            IpAddress = ipAddress;
            Port = port;
            UseUDP = useUdp;
            NetworkNumber = networkNumber;
            PcNumber = pcNumber;
            DestinationModuleIo = destinationModuleIo;
            DestinationModuleStation = destinationModuleStation;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.ABCD;
            SlaveId = pcNumber;
        }

        /// <inheritdoc />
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

        /// <inheritdoc />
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

        /// <inheritdoc />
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

        /// <inheritdoc />
        public override async Task DisconnectAsync()
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                DisconnectCore();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <inheritdoc />
        public override void Dispose()
        {
            if (!_disposed)
            {
                Disconnect();
                _ioLock.Dispose();
                _disposed = true;
            }
        }

        /// <inheritdoc />
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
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

            byte targetPc = ResolveTargetPcNumber(parsed, slaveId);

            if (parsed.IsBitInWord)
            {
                int startBit = parsed.BitIndex;
                ushort wordCount = (ushort)((startBit + quantity + 15) / 16);
                PlcResult<ushort[]> wordsResult = ReadWordsInternal(parsed.DeviceCode, parsed.DeviceIndex, false, wordCount, targetPc);
                if (!wordsResult.IsSuccess || wordsResult.Data == null)
                {
                    return PlcResult.Fail<bool[]>(wordsResult.ErrorMessage, wordsResult.ErrorCode);
                }

                return PlcResult.Ok(ExtractBitsFromWords(wordsResult.Data, startBit, quantity));
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail<bool[]>($"Address '{address}' is not a bit device or bit-in-word address.", PlcErrorCode.InvalidAddress);
            }

            ushort bitWords = (ushort)((quantity + 15) / 16);
            PlcResult<ushort[]> bitWordsResult = ReadWordsInternal(parsed.DeviceCode, parsed.DeviceIndex, true, bitWords, targetPc);
            if (!bitWordsResult.IsSuccess || bitWordsResult.Data == null)
            {
                return PlcResult.Fail<bool[]>(bitWordsResult.ErrorMessage, bitWordsResult.ErrorCode);
            }

            return PlcResult.Ok(ExtractBitsFromWords(bitWordsResult.Data, 0, quantity));
        }

        /// <inheritdoc />
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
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

            byte targetPc = ResolveTargetPcNumber(parsed, slaveId);

            if (parsed.IsBitInWord)
            {
                int startBit = parsed.BitIndex;
                ushort wordCount = (ushort)((startBit + quantity + 15) / 16);
                PlcResult<ushort[]> wordsResult = await ReadWordsInternalAsync(parsed.DeviceCode, parsed.DeviceIndex, false, wordCount, targetPc).ConfigureAwait(false);
                if (!wordsResult.IsSuccess || wordsResult.Data == null)
                {
                    return PlcResult.Fail<bool[]>(wordsResult.ErrorMessage, wordsResult.ErrorCode);
                }

                return PlcResult.Ok(ExtractBitsFromWords(wordsResult.Data, startBit, quantity));
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail<bool[]>($"Address '{address}' is not a bit device or bit-in-word address.", PlcErrorCode.InvalidAddress);
            }

            ushort bitWords = (ushort)((quantity + 15) / 16);
            PlcResult<ushort[]> bitWordsResult = await ReadWordsInternalAsync(parsed.DeviceCode, parsed.DeviceIndex, true, bitWords, targetPc).ConfigureAwait(false);
            if (!bitWordsResult.IsSuccess || bitWordsResult.Data == null)
            {
                return PlcResult.Fail<bool[]>(bitWordsResult.ErrorMessage, bitWordsResult.ErrorCode);
            }

            return PlcResult.Ok(ExtractBitsFromWords(bitWordsResult.Data, 0, quantity));
        }

        /// <inheritdoc />
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetPc = ResolveTargetPcNumber(parsed, slaveId);

            if (parsed.IsBitInWord)
            {
                PlcResult<ushort[]> readResult = ReadWordsInternal(parsed.DeviceCode, parsed.DeviceIndex, false, 1, targetPc);
                if (!readResult.IsSuccess || readResult.Data == null)
                {
                    return PlcResult.Fail(readResult.ErrorMessage, readResult.ErrorCode);
                }

                ushort updatedWord = ApplyBitToWord(readResult.Data[0], parsed.BitIndex, value);
                return WriteWordsInternal(parsed.DeviceCode, parsed.DeviceIndex, false, new ushort[] { updatedWord }, targetPc);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail($"Address '{address}' is not a bit device or bit-in-word address.", PlcErrorCode.InvalidAddress);
            }

            byte[] cmd = MitsubishiEasySocketProtocol.BuildBitWriteCommand(parsed.DeviceCode, parsed.DeviceIndex, new bool[] { value });
            PlcResult<byte[]> response = ExecuteCommand(cmd, targetPc, 0);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail(response.ErrorMessage, response.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc />
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            MitsubishiQj71Address parsed;
            try
            {
                parsed = MitsubishiQj71Address.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetPc = ResolveTargetPcNumber(parsed, slaveId);

            if (parsed.IsBitInWord)
            {
                PlcResult<ushort[]> readResult = await ReadWordsInternalAsync(parsed.DeviceCode, parsed.DeviceIndex, false, 1, targetPc).ConfigureAwait(false);
                if (!readResult.IsSuccess || readResult.Data == null)
                {
                    return PlcResult.Fail(readResult.ErrorMessage, readResult.ErrorCode);
                }

                ushort updatedWord = ApplyBitToWord(readResult.Data[0], parsed.BitIndex, value);
                return await WriteWordsInternalAsync(parsed.DeviceCode, parsed.DeviceIndex, false, new ushort[] { updatedWord }, targetPc).ConfigureAwait(false);
            }

            if (!parsed.IsBitDevice)
            {
                return PlcResult.Fail($"Address '{address}' is not a bit device or bit-in-word address.", PlcErrorCode.InvalidAddress);
            }

            byte[] cmd = MitsubishiEasySocketProtocol.BuildBitWriteCommand(parsed.DeviceCode, parsed.DeviceIndex, new bool[] { value });
            PlcResult<byte[]> response = await ExecuteCommandAsync(cmd, targetPc, 0).ConfigureAwait(false);
            if (!response.IsSuccess)
            {
                return PlcResult.Fail(response.ErrorMessage, response.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc />
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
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

            if (parsed.IsBitInWord)
            {
                return PlcResult.Fail<ushort[]>("Cannot read words from a bit-in-word address.", PlcErrorCode.InvalidAddress);
            }

            byte targetPc = ResolveTargetPcNumber(parsed, slaveId);
            return ReadWordsInternal(parsed.DeviceCode, parsed.DeviceIndex, parsed.IsBitDevice, quantity, targetPc);
        }

        /// <inheritdoc />
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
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

            if (parsed.IsBitInWord)
            {
                return PlcResult.Fail<ushort[]>("Cannot read words from a bit-in-word address.", PlcErrorCode.InvalidAddress);
            }

            byte targetPc = ResolveTargetPcNumber(parsed, slaveId);
            return await ReadWordsInternalAsync(parsed.DeviceCode, parsed.DeviceIndex, parsed.IsBitDevice, quantity, targetPc).ConfigureAwait(false);
        }

        /// <inheritdoc />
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

            if (parsed.IsBitInWord)
            {
                return PlcResult.Fail("Cannot write words to a bit-in-word address.", PlcErrorCode.InvalidAddress);
            }

            byte targetPc = ResolveTargetPcNumber(parsed, slaveId);
            return WriteWordsInternal(parsed.DeviceCode, parsed.DeviceIndex, parsed.IsBitDevice, values, targetPc);
        }

        /// <inheritdoc />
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

            if (parsed.IsBitInWord)
            {
                return PlcResult.Fail("Cannot write words to a bit-in-word address.", PlcErrorCode.InvalidAddress);
            }

            byte targetPc = ResolveTargetPcNumber(parsed, slaveId);
            return await WriteWordsInternalAsync(parsed.DeviceCode, parsed.DeviceIndex, parsed.IsBitDevice, values, targetPc).ConfigureAwait(false);
        }

        private byte ResolveTargetPcNumber(MitsubishiQj71Address parsed, byte? slaveId)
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

        private ushort NextSequenceNumber()
        {
            if (_sequenceNumber >= 255)
            {
                _sequenceNumber = 1;
            }
            else
            {
                _sequenceNumber++;
            }

            return _sequenceNumber;
        }

        private static bool[] ExtractBitsFromWords(ushort[] words, int startBit, ushort quantity)
        {
            bool[] bits = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int totalBit = startBit + i;
                int wordIndex = totalBit / 16;
                int bitIndex = totalBit % 16;
                bits[i] = (words[wordIndex] & (1 << bitIndex)) != 0;
            }

            return bits;
        }

        private static ushort ApplyBitToWord(ushort currentWord, int bitOffset, bool value)
        {
            ushort mask = (ushort)(1 << bitOffset);
            if (value)
            {
                return (ushort)(currentWord | mask);
            }

            return (ushort)(currentWord & ~mask);
        }

        private PlcResult<ushort[]> ReadWordsInternal(byte deviceCode, int startIndex, bool isBitDevice, ushort quantity, byte targetPc)
        {
            ushort[] result = new ushort[quantity];
            int remaining = quantity;
            int offset = 0;

            while (remaining > 0)
            {
                ushort chunkCount;
                if (remaining > MaxWordsPerRequest)
                {
                    chunkCount = MaxWordsPerRequest;
                }
                else
                {
                    chunkCount = (ushort)remaining;
                }

                int pointOffset;
                if (isBitDevice)
                {
                    pointOffset = offset * 16;
                }
                else
                {
                    pointOffset = offset;
                }

                byte[] cmd = MitsubishiEasySocketProtocol.BuildDeviceReadCommand(deviceCode, startIndex + pointOffset, chunkCount);
                PlcResult<byte[]> response = ExecuteCommand(cmd, targetPc, chunkCount * 2);
                if (!response.IsSuccess || response.Data == null)
                {
                    return PlcResult.Fail<ushort[]>(response.ErrorMessage, response.ErrorCode);
                }

                for (int i = 0; i < chunkCount; i++)
                {
                    int b = i * 2;
                    result[offset + i] = (ushort)(response.Data[b] | (response.Data[b + 1] << 8));
                }

                offset += chunkCount;
                remaining -= chunkCount;
            }

            return PlcResult.Ok(result);
        }

        private async Task<PlcResult<ushort[]>> ReadWordsInternalAsync(byte deviceCode, int startIndex, bool isBitDevice, ushort quantity, byte targetPc)
        {
            ushort[] result = new ushort[quantity];
            int remaining = quantity;
            int offset = 0;

            while (remaining > 0)
            {
                ushort chunkCount;
                if (remaining > MaxWordsPerRequest)
                {
                    chunkCount = MaxWordsPerRequest;
                }
                else
                {
                    chunkCount = (ushort)remaining;
                }

                int pointOffset;
                if (isBitDevice)
                {
                    pointOffset = offset * 16;
                }
                else
                {
                    pointOffset = offset;
                }

                byte[] cmd = MitsubishiEasySocketProtocol.BuildDeviceReadCommand(deviceCode, startIndex + pointOffset, chunkCount);
                PlcResult<byte[]> response = await ExecuteCommandAsync(cmd, targetPc, chunkCount * 2).ConfigureAwait(false);
                if (!response.IsSuccess || response.Data == null)
                {
                    return PlcResult.Fail<ushort[]>(response.ErrorMessage, response.ErrorCode);
                }

                for (int i = 0; i < chunkCount; i++)
                {
                    int b = i * 2;
                    result[offset + i] = (ushort)(response.Data[b] | (response.Data[b + 1] << 8));
                }

                offset += chunkCount;
                remaining -= chunkCount;
            }

            return PlcResult.Ok(result);
        }

        private PlcResult WriteWordsInternal(byte deviceCode, int startIndex, bool isBitDevice, ushort[] values, byte targetPc)
        {
            int remaining = values.Length;
            int offset = 0;

            while (remaining > 0)
            {
                int chunkCount;
                if (remaining > MaxWordsPerRequest)
                {
                    chunkCount = MaxWordsPerRequest;
                }
                else
                {
                    chunkCount = remaining;
                }

                int pointOffset;
                if (isBitDevice)
                {
                    pointOffset = offset * 16;
                }
                else
                {
                    pointOffset = offset;
                }

                ushort[] chunk = new ushort[chunkCount];
                Array.Copy(values, offset, chunk, 0, chunkCount);

                byte[] cmd = MitsubishiEasySocketProtocol.BuildDeviceWriteCommand(deviceCode, startIndex + pointOffset, chunk);
                PlcResult<byte[]> response = ExecuteCommand(cmd, targetPc, 0);
                if (!response.IsSuccess)
                {
                    return PlcResult.Fail(response.ErrorMessage, response.ErrorCode);
                }

                offset += chunkCount;
                remaining -= chunkCount;
            }

            return PlcResult.Ok();
        }

        private async Task<PlcResult> WriteWordsInternalAsync(byte deviceCode, int startIndex, bool isBitDevice, ushort[] values, byte targetPc)
        {
            int remaining = values.Length;
            int offset = 0;

            while (remaining > 0)
            {
                int chunkCount;
                if (remaining > MaxWordsPerRequest)
                {
                    chunkCount = MaxWordsPerRequest;
                }
                else
                {
                    chunkCount = remaining;
                }

                int pointOffset;
                if (isBitDevice)
                {
                    pointOffset = offset * 16;
                }
                else
                {
                    pointOffset = offset;
                }

                ushort[] chunk = new ushort[chunkCount];
                Array.Copy(values, offset, chunk, 0, chunkCount);

                byte[] cmd = MitsubishiEasySocketProtocol.BuildDeviceWriteCommand(deviceCode, startIndex + pointOffset, chunk);
                PlcResult<byte[]> response = await ExecuteCommandAsync(cmd, targetPc, 0).ConfigureAwait(false);
                if (!response.IsSuccess)
                {
                    return PlcResult.Fail(response.ErrorMessage, response.ErrorCode);
                }

                offset += chunkCount;
                remaining -= chunkCount;
            }

            return PlcResult.Ok();
        }

        private PlcResult<byte[]> ExecuteCommand(byte[] innerCommand, byte targetPc, int expectedDataBytes)
        {
            _ioLock.Wait();
            try
            {
                if (!IsConnected)
                {
                    if (!AutoReconnect)
                    {
                        return PlcResult.Fail<byte[]>("Not connected to PLC.", PlcErrorCode.NotConnected);
                    }

                    PlcResult initialConn = ConnectCore();
                    if (!initialConn.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(initialConn.ErrorMessage, initialConn.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstAttempt = SendAndReceiveCore(innerCommand, targetPc, expectedDataBytes, out bool transportFailed);
                if (firstAttempt.IsSuccess || !transportFailed || !AutoReconnect)
                {
                    return firstAttempt;
                }

                // Connection dropped during request: reconnect once and retry the same request once.
                DisconnectCore();
                PlcResult reconnectResult = ConnectCore();
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(reconnectResult.ErrorMessage, reconnectResult.ErrorCode);
                }

                return SendAndReceiveCore(innerCommand, targetPc, expectedDataBytes, out _);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<PlcResult<byte[]>> ExecuteCommandAsync(byte[] innerCommand, byte targetPc, int expectedDataBytes)
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected)
                {
                    if (!AutoReconnect)
                    {
                        return PlcResult.Fail<byte[]>("Not connected to PLC.", PlcErrorCode.NotConnected);
                    }

                    PlcResult initialConn = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!initialConn.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(initialConn.ErrorMessage, initialConn.ErrorCode);
                    }
                }

                (PlcResult<byte[]> firstAttempt, bool transportFailed) =
                    await SendAndReceiveCoreAsync(innerCommand, targetPc, expectedDataBytes).ConfigureAwait(false);

                if (firstAttempt.IsSuccess || !transportFailed || !AutoReconnect)
                {
                    return firstAttempt;
                }

                // Connection dropped during request: reconnect once and retry the same request once.
                DisconnectCore();
                PlcResult reconnectResult = await ConnectCoreAsync().ConfigureAwait(false);
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult.Fail<byte[]>(reconnectResult.ErrorMessage, reconnectResult.ErrorCode);
                }

                (PlcResult<byte[]> retryResult, _) =
                    await SendAndReceiveCoreAsync(innerCommand, targetPc, expectedDataBytes).ConfigureAwait(false);
                return retryResult;
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult ConnectCore()
        {
            DisconnectCore();

            if (string.IsNullOrWhiteSpace(IpAddress))
            {
                return PlcResult.Fail("IP address cannot be empty.", PlcErrorCode.InvalidValue);
            }

            if (UseUDP)
            {
                try
                {
                    IPAddress resolvedIp = ResolveHostAddress(IpAddress);
                    _udpEndPoint = new IPEndPoint(resolvedIp, Port);
                    _udpClient = new UdpClient();
                    _udpClient.Client.ReceiveTimeout = ReceiveTimeout;
                    _udpClient.Client.SendTimeout = ReceiveTimeout;
                    _isUdpOpen = true;
                    return PlcResult.Ok();
                }
                catch (Exception ex)
                {
                    DisconnectCore();
                    return PlcResult.Fail($"EasySocket UDP initialization failed: {ex.Message}", PlcErrorCode.ConnectionFailed);
                }
            }

            try
            {
                WaitReconnectCooldown();
                TcpClient client = new TcpClient();
                client.NoDelay = true;
                IAsyncResult ar = client.BeginConnect(IpAddress, Port, null, null);
                bool signaled = ar.AsyncWaitHandle.WaitOne(ConnectTimeout);
                if (!signaled)
                {
                    try { client.Close(); } catch { }
                    return PlcResult.Fail($"EasySocket TCP connection to {IpAddress}:{Port} timed out after {ConnectTimeout} ms.", PlcErrorCode.ConnectionTimeout);
                }

                client.EndConnect(ar);
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = ReceiveTimeout;
                stream.WriteTimeout = ReceiveTimeout;

                _tcpClient = client;
                _networkStream = stream;
                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail($"EasySocket TCP connection to {IpAddress}:{Port} failed: {ex.Message}", PlcErrorCode.ConnectionFailed);
            }
        }

        private async Task<PlcResult> ConnectCoreAsync()
        {
            DisconnectCore();

            if (string.IsNullOrWhiteSpace(IpAddress))
            {
                return PlcResult.Fail("IP address cannot be empty.", PlcErrorCode.InvalidValue);
            }

            if (UseUDP)
            {
                try
                {
                    IPAddress[] addresses = await Dns.GetHostAddressesAsync(IpAddress).ConfigureAwait(false);
                    IPAddress selected = SelectIpv4OrFirst(addresses);
                    _udpEndPoint = new IPEndPoint(selected, Port);
                    _udpClient = new UdpClient();
                    _udpClient.Client.ReceiveTimeout = ReceiveTimeout;
                    _udpClient.Client.SendTimeout = ReceiveTimeout;
                    _isUdpOpen = true;
                    return PlcResult.Ok();
                }
                catch (Exception ex)
                {
                    DisconnectCore();
                    return PlcResult.Fail($"EasySocket UDP initialization failed: {ex.Message}", PlcErrorCode.ConnectionFailed);
                }
            }

            await WaitReconnectCooldownAsync().ConfigureAwait(false);
            TcpClient client = new TcpClient();
            client.NoDelay = true;
            try
            {
                Task connectTask = client.ConnectAsync(IpAddress, Port);
                Task delayTask = Task.Delay(ConnectTimeout);
                Task completed = await Task.WhenAny(connectTask, delayTask).ConfigureAwait(false);

                if (completed != connectTask)
                {
                    try { client.Close(); } catch { }
                    _ = connectTask.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    return PlcResult.Fail($"EasySocket TCP connection to {IpAddress}:{Port} timed out after {ConnectTimeout} ms.", PlcErrorCode.ConnectionTimeout);
                }

                await connectTask.ConfigureAwait(false);
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = ReceiveTimeout;
                stream.WriteTimeout = ReceiveTimeout;

                _tcpClient = client;
                _networkStream = stream;
                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                try { client.Close(); } catch { }
                DisconnectCore();
                return PlcResult.Fail($"EasySocket TCP connection to {IpAddress}:{Port} failed: {ex.Message}", PlcErrorCode.ConnectionFailed);
            }
        }

        private void DisconnectCore()
        {
            _isUdpOpen = false;

            CloseTcpTransport(ref _tcpClient, ref _networkStream);

            if (_udpClient != null)
            {
                try { _udpClient.Close(); } catch { }
                _udpClient = null;
            }

            _udpEndPoint = null;
        }

        private static IPAddress ResolveHostAddress(string hostOrIp)
        {
            if (IPAddress.TryParse(hostOrIp, out IPAddress? parsed) && parsed != null)
            {
                return parsed;
            }

            IPAddress[] addresses = Dns.GetHostAddresses(hostOrIp);
            return SelectIpv4OrFirst(addresses);
        }

        private static IPAddress SelectIpv4OrFirst(IPAddress[] addresses)
        {
            if (addresses == null || addresses.Length == 0)
            {
                throw new SocketException((int)SocketError.HostNotFound);
            }

            for (int i = 0; i < addresses.Length; i++)
            {
                if (addresses[i].AddressFamily == AddressFamily.InterNetwork)
                {
                    return addresses[i];
                }
            }

            return addresses[0];
        }

        private PlcResult<byte[]> SendAndReceiveCore(
            byte[] innerCommand,
            byte targetPc,
            int expectedDataBytes,
            out bool transportFailed)
        {
            transportFailed = false;
            ushort seq = NextSequenceNumber();
            byte[] request = MitsubishiEasySocketProtocol.BuildPacket(
                seq,
                NetworkNumber,
                targetPc,
                DestinationModuleIo,
                DestinationModuleStation,
                innerCommand);

            if (UseUDP)
            {
                if (_udpClient == null || _udpEndPoint == null)
                {
                    transportFailed = true;
                    return PlcResult.Fail<byte[]>("UDP socket is not open.", PlcErrorCode.NotConnected);
                }

                try
                {
                    _udpClient.Client.SendTimeout = ReceiveTimeout;
                    _udpClient.Client.ReceiveTimeout = ReceiveTimeout;
                    _udpClient.Send(request, request.Length, _udpEndPoint);

                    IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
                    byte[] response = _udpClient.Receive(ref remoteEp);

                    if (MitsubishiEasySocketProtocol.NeedsUdpAck(response, response.Length))
                    {
                        byte[] ack = MitsubishiEasySocketProtocol.BuildUdpAck(response);
                        _udpClient.Send(ack, ack.Length, remoteEp);
                    }

                    return MitsubishiEasySocketProtocol.ValidateAndExtractPayload(response, response.Length, seq, expectedDataBytes);
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
                {
                    transportFailed = true;
                    return PlcResult.Fail<byte[]>($"EasySocket UDP receive timed out after {ReceiveTimeout} ms.", PlcErrorCode.ReceiveTimeout);
                }
                catch (Exception ex)
                {
                    transportFailed = true;
                    return PlcResult.Fail<byte[]>($"EasySocket UDP error: {ex.Message}", PlcErrorCode.CommunicationError);
                }
            }

            if (_networkStream == null || _tcpClient == null || !_tcpClient.Connected)
            {
                transportFailed = true;
                return PlcResult.Fail<byte[]>("TCP connection is not open.", PlcErrorCode.NotConnected);
            }

            try
            {
                _networkStream.WriteTimeout = ReceiveTimeout;
                _networkStream.ReadTimeout = ReceiveTimeout;
                _networkStream.Write(request, 0, request.Length);
                _networkStream.Flush();

                byte[] outerHeader = new byte[MitsubishiEasySocketProtocol.OuterHeaderSize];
                if (!ReadExactTcp(_networkStream, outerHeader, 0, outerHeader.Length))
                {
                    transportFailed = true;
                    return PlcResult.Fail<byte[]>("EasySocket TCP connection closed by remote host.", PlcErrorCode.ConnectionLost);
                }

                int remaining = MitsubishiEasySocketProtocol.GetPayloadLengthAfterOuterHeader(outerHeader);
                if (remaining < 0 || remaining > 65535)
                {
                    transportFailed = true;
                    return PlcResult.Fail<byte[]>($"Invalid EasySocket TCP payload length: {remaining}.", PlcErrorCode.InvalidResponse);
                }

                byte[] fullResponse = new byte[MitsubishiEasySocketProtocol.OuterHeaderSize + remaining];
                Buffer.BlockCopy(outerHeader, 0, fullResponse, 0, outerHeader.Length);

                if (remaining > 0 && !ReadExactTcp(_networkStream, fullResponse, outerHeader.Length, remaining))
                {
                    transportFailed = true;
                    return PlcResult.Fail<byte[]>("EasySocket TCP connection closed while reading response payload.", PlcErrorCode.ConnectionLost);
                }

                return MitsubishiEasySocketProtocol.ValidateAndExtractPayload(fullResponse, fullResponse.Length, seq, expectedDataBytes);
            }
            catch (IOException ex) when (ex.InnerException is SocketException se && se.SocketErrorCode == SocketError.TimedOut)
            {
                transportFailed = true;
                return PlcResult.Fail<byte[]>($"EasySocket TCP receive timed out after {ReceiveTimeout} ms.", PlcErrorCode.ReceiveTimeout);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
            {
                transportFailed = true;
                return PlcResult.Fail<byte[]>($"EasySocket TCP receive timed out after {ReceiveTimeout} ms.", PlcErrorCode.ReceiveTimeout);
            }
            catch (Exception ex)
            {
                transportFailed = true;
                return PlcResult.Fail<byte[]>($"EasySocket TCP error: {ex.Message}", PlcErrorCode.CommunicationError);
            }
        }

        private async Task<(PlcResult<byte[]> Result, bool TransportFailed)> SendAndReceiveCoreAsync(
            byte[] innerCommand,
            byte targetPc,
            int expectedDataBytes)
        {
            ushort seq = NextSequenceNumber();
            byte[] request = MitsubishiEasySocketProtocol.BuildPacket(
                seq,
                NetworkNumber,
                targetPc,
                DestinationModuleIo,
                DestinationModuleStation,
                innerCommand);

            if (UseUDP)
            {
                if (_udpClient == null || _udpEndPoint == null)
                {
                    return (PlcResult.Fail<byte[]>("UDP socket is not open.", PlcErrorCode.NotConnected), true);
                }

                try
                {
                    await _udpClient.SendAsync(request, request.Length, _udpEndPoint).ConfigureAwait(false);

                    Task<UdpReceiveResult> receiveTask = _udpClient.ReceiveAsync();
                    Task delayTask = Task.Delay(ReceiveTimeout);
                    Task completed = await Task.WhenAny(receiveTask, delayTask).ConfigureAwait(false);

                    if (completed != receiveTask)
                    {
                        _ = receiveTask.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                        return (PlcResult.Fail<byte[]>($"EasySocket UDP receive timed out after {ReceiveTimeout} ms.", PlcErrorCode.ReceiveTimeout), true);
                    }

                    UdpReceiveResult recv = await receiveTask.ConfigureAwait(false);
                    byte[] response = recv.Buffer;

                    if (MitsubishiEasySocketProtocol.NeedsUdpAck(response, response.Length))
                    {
                        byte[] ack = MitsubishiEasySocketProtocol.BuildUdpAck(response);
                        await _udpClient.SendAsync(ack, ack.Length, recv.RemoteEndPoint).ConfigureAwait(false);
                    }

                    PlcResult<byte[]> validated = MitsubishiEasySocketProtocol.ValidateAndExtractPayload(response, response.Length, seq, expectedDataBytes);
                    return (validated, false);
                }
                catch (Exception ex)
                {
                    return (PlcResult.Fail<byte[]>($"EasySocket UDP error: {ex.Message}", PlcErrorCode.CommunicationError), true);
                }
            }

            if (_networkStream == null || _tcpClient == null || !_tcpClient.Connected)
            {
                return (PlcResult.Fail<byte[]>("TCP connection is not open.", PlcErrorCode.NotConnected), true);
            }

            try
            {
                Task writeTask = _networkStream.WriteAsync(request, 0, request.Length);
                if (await Task.WhenAny(writeTask, Task.Delay(ReceiveTimeout)).ConfigureAwait(false) != writeTask)
                {
                    _ = writeTask.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    return (PlcResult.Fail<byte[]>($"EasySocket TCP send timed out after {ReceiveTimeout} ms.", PlcErrorCode.ReceiveTimeout), true);
                }

                await writeTask.ConfigureAwait(false);
                await _networkStream.FlushAsync().ConfigureAwait(false);

                DateTime deadline = DateTime.UtcNow.AddMilliseconds(ReceiveTimeout);

                byte[] outerHeader = new byte[MitsubishiEasySocketProtocol.OuterHeaderSize];
                byte[] headerReadResult = await ReadExactTcpWithDeadlineAsync(_networkStream, outerHeader, 0, outerHeader.Length, deadline).ConfigureAwait(false);
                if (headerReadResult.Length == 1 && headerReadResult[0] == 0)
                {
                    return (PlcResult.Fail<byte[]>("EasySocket TCP connection closed by remote host.", PlcErrorCode.ConnectionLost), true);
                }
                if (headerReadResult.Length == 1 && headerReadResult[0] == 2)
                {
                    return (PlcResult.Fail<byte[]>($"EasySocket TCP receive timed out after {ReceiveTimeout} ms.", PlcErrorCode.ReceiveTimeout), true);
                }

                int remaining = MitsubishiEasySocketProtocol.GetPayloadLengthAfterOuterHeader(outerHeader);
                if (remaining < 0 || remaining > 65535)
                {
                    return (PlcResult.Fail<byte[]>($"Invalid EasySocket TCP payload length: {remaining}.", PlcErrorCode.InvalidResponse), true);
                }

                byte[] fullResponse = new byte[MitsubishiEasySocketProtocol.OuterHeaderSize + remaining];
                Buffer.BlockCopy(outerHeader, 0, fullResponse, 0, outerHeader.Length);

                if (remaining > 0)
                {
                    byte[] payloadReadResult = await ReadExactTcpWithDeadlineAsync(_networkStream, fullResponse, outerHeader.Length, remaining, deadline).ConfigureAwait(false);
                    if (payloadReadResult.Length == 1 && payloadReadResult[0] == 0)
                    {
                        return (PlcResult.Fail<byte[]>("EasySocket TCP connection closed while reading response payload.", PlcErrorCode.ConnectionLost), true);
                    }
                    if (payloadReadResult.Length == 1 && payloadReadResult[0] == 2)
                    {
                        return (PlcResult.Fail<byte[]>($"EasySocket TCP receive timed out after {ReceiveTimeout} ms.", PlcErrorCode.ReceiveTimeout), true);
                    }
                }

                PlcResult<byte[]> validated = MitsubishiEasySocketProtocol.ValidateAndExtractPayload(fullResponse, fullResponse.Length, seq, expectedDataBytes);
                return (validated, false);
            }
            catch (Exception ex)
            {
                return (PlcResult.Fail<byte[]>($"EasySocket TCP error: {ex.Message}", PlcErrorCode.CommunicationError), true);
            }
        }

        private static bool ReadExactTcp(NetworkStream stream, byte[] buffer, int offset, int count)
        {
            int totalRead = 0;
            while (totalRead < count)
            {
                int bytesRead = stream.Read(buffer, offset + totalRead, count - totalRead);
                if (bytesRead == 0)
                {
                    return false;
                }

                totalRead += bytesRead;
            }

            return true;
        }

        // Returns empty array on success, [0] on remote close, or [2] on timeout.
        private static async Task<byte[]> ReadExactTcpWithDeadlineAsync(
            NetworkStream stream,
            byte[] buffer,
            int offset,
            int count,
            DateTime deadline)
        {
            int totalRead = 0;
            while (totalRead < count)
            {
                int remainingMs = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (remainingMs <= 0)
                {
                    return new byte[] { 2 };
                }

                Task<int> readTask = stream.ReadAsync(buffer, offset + totalRead, count - totalRead);
                Task delayTask = Task.Delay(remainingMs);
                Task completed = await Task.WhenAny(readTask, delayTask).ConfigureAwait(false);
                if (completed != readTask)
                {
                    _ = readTask.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    return new byte[] { 2 };
                }

                int bytesRead = await readTask.ConfigureAwait(false);
                if (bytesRead == 0)
                {
                    return new byte[] { 0 };
                }

                totalRead += bytesRead;
            }

            return Array.Empty<byte>();
        }
    }
}
