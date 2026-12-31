using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Delta;

namespace NWPLC
{
    /// <summary>
    /// Ethernet Modbus TCP communication client for Delta DVP-Series PLCs (DVPEN01-SL / DVP-SE / DVP-ES2 / DVP-SV2).
    /// Supports X, Y (octal 0..377), M (0..4095), S (0..1023), T (0..255), C (0..199 16-bit and 200..255 32-bit),
    /// and D (0..11999 with bit-in-word access such as D100.5) on default Port 502.
    /// </summary>
    public class NWDeltaDVPEthernet : PlcClientBase
    {
        // Delta DVP Ethernet PLCs reject oversized FC 0x10 frames (e.g. 120 words) with Modbus exception 0x03.
        private const int MaxWordChunkSize = 64;
        private const int MaxCounter32ChunkSize = 32;
        private const int MaxBitChunkSize = 1000;

        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private bool _disposed;

        /// <summary>
        /// IP address of the Delta DVP Ethernet PLC or DVPEN01-SL module (Default: "192.168.1.5").
        /// </summary>
        public string IpAddress { get; set; } = "192.168.1.5";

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
        /// Initializes a new instance of <see cref="NWDeltaDVPEthernet"/>.
        /// </summary>
        /// <param name="ipAddress">IP address of the Delta DVP PLC (Default: "192.168.1.5").</param>
        /// <param name="port">Modbus TCP port (Default: 502).</param>
        /// <param name="stationId">Default Station / Unit ID (Default: 1).</param>
        /// <param name="autoReconnect">Whether to automatically reconnect on connection loss (Default: false).</param>
        public NWDeltaDVPEthernet(
            string ipAddress = "192.168.1.5",
            int port = 502,
            byte stationId = 1,
            bool autoReconnect = false)
        {
            IpAddress = ipAddress;
            Port = port;
            SlaveId = stationId;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.CDAB;
        }

        #region Connection Lifecycle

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

        /// <inheritdoc/>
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

        /// <inheritdoc/>
        public override void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            base.Dispose();
        }

        private PlcResult ConnectCore()
        {
            DisconnectCore();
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
                        "Connection to Delta DVP PLC at " + IpAddress + ":" + Port + " timed out after " + ConnectTimeout + " ms.",
                        PlcErrorCode.ConnectionTimeout);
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
                DisconnectCore();
                return PlcResult.Fail(
                    "Failed to connect to Delta DVP PLC at " + IpAddress + ":" + Port + ": " + ex.Message,
                    PlcErrorCode.ConnectionFailed);
            }
        }

        private async Task<PlcResult> ConnectCoreAsync()
        {
            DisconnectCore();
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
                        return PlcResult.Fail(
                            "Connection to Delta DVP PLC at " + IpAddress + ":" + Port + " timed out after " + ConnectTimeout + " ms.",
                            PlcErrorCode.ConnectionTimeout);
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
                    return PlcResult.Fail(
                        "Connection to Delta DVP PLC at " + IpAddress + ":" + Port + " timed out after " + ConnectTimeout + " ms.",
                        PlcErrorCode.ConnectionTimeout);
                }
                catch (Exception ex)
                {
                    client.Close();
                    return PlcResult.Fail(
                        "Failed to connect to Delta DVP PLC at " + IpAddress + ":" + Port + ": " + ex.Message,
                        PlcErrorCode.ConnectionFailed);
                }
            }
        }

        private void DisconnectCore()
        {
            CloseTcpTransport(ref _tcpClient, ref _networkStream);
        }

        #endregion

        #region Socket Transport & AutoReconnect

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
                    byte[] discard = new byte[256];
                    while (stream.DataAvailable)
                    {
                        int read = stream.Read(discard, 0, discard.Length);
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

        private PlcResult<byte[]> ExecuteWithAutoReconnect(Func<ushort, byte[]> buildRequest, byte expectedStation, byte expectedFc)
        {
            _ioLock.Wait();
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult initialConn = ConnectCore();
                    if (!initialConn.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(initialConn.ErrorMessage, initialConn.ErrorCode);
                    }
                }

                ushort txId = DeltaModbusProtocol.NextTransactionId();
                byte[] request = buildRequest(txId);
                PlcResult<byte[]> result = SendAndReceiveOnce(request, txId, expectedStation, expectedFc);

                if (!result.IsSuccess && AutoReconnect && !IsConnected)
                {
                    PlcResult reconnected = ConnectCore();
                    if (!reconnected.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(
                            "Connection lost and failed to reconnect: " + reconnected.ErrorMessage,
                            reconnected.ErrorCode);
                    }

                    result = SendAndReceiveOnce(request, txId, expectedStation, expectedFc);
                }

                return result;
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<PlcResult<byte[]>> ExecuteWithAutoReconnectAsync(Func<ushort, byte[]> buildRequest, byte expectedStation, byte expectedFc)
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

                ushort txId = DeltaModbusProtocol.NextTransactionId();
                byte[] request = buildRequest(txId);
                PlcResult<byte[]> result = await SendAndReceiveOnceAsync(request, txId, expectedStation, expectedFc).ConfigureAwait(false);

                if (!result.IsSuccess && AutoReconnect && !IsConnected)
                {
                    PlcResult reconnected = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!reconnected.IsSuccess)
                    {
                        return PlcResult.Fail<byte[]>(
                            "Connection lost and failed to reconnect: " + reconnected.ErrorMessage,
                            reconnected.ErrorCode);
                    }

                    result = await SendAndReceiveOnceAsync(request, txId, expectedStation, expectedFc).ConfigureAwait(false);
                }

                return result;
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult<byte[]> SendAndReceiveOnce(byte[] request, ushort expectedTxId, byte expectedStation, byte expectedFc)
        {
            if (!IsConnected || _networkStream == null)
            {
                return PlcResult.Fail<byte[]>("Not connected to Delta DVP PLC.", PlcErrorCode.NotConnected);
            }

            try
            {
                _networkStream.ReadTimeout = ReceiveTimeout;
                _networkStream.WriteTimeout = ReceiveTimeout;

                DrainAvailableBytes(_networkStream);

                _networkStream.Write(request, 0, request.Length);
                _networkStream.Flush();

                int maxStaleFrames = 3;
                for (int attempt = 0; attempt <= maxStaleFrames; attempt++)
                {
                    byte[] mbap = new byte[7];
                    int mbapRead = ReadExactBytes(_networkStream, mbap, 0, 7);
                    if (mbapRead < 7)
                    {
                        DisconnectCore();
                        return PlcResult.Fail<byte[]>("Failed to read MBAP header from Delta DVP PLC. Connection lost.", PlcErrorCode.ConnectionLost);
                    }

                    ushort pduLength = (ushort)((mbap[4] << 8) | mbap[5]);
                    if (pduLength < 2)
                    {
                        return PlcResult.Fail<byte[]>("Invalid Modbus MBAP length received: " + pduLength, PlcErrorCode.InvalidResponse);
                    }

                    int remaining = pduLength - 1;
                    byte[] fullResponse = new byte[7 + remaining];
                    Array.Copy(mbap, 0, fullResponse, 0, 7);

                    int bodyRead = ReadExactBytes(_networkStream, fullResponse, 7, remaining);
                    if (bodyRead < remaining)
                    {
                        DisconnectCore();
                        return PlcResult.Fail<byte[]>("Truncated Modbus PDU received from Delta DVP PLC.", PlcErrorCode.ConnectionLost);
                    }

                    ushort respTxId = (ushort)((mbap[0] << 8) | mbap[1]);
                    if (respTxId != expectedTxId && attempt < maxStaleFrames && _networkStream.DataAvailable)
                    {
                        continue;
                    }

                    return DeltaModbusProtocol.ValidateAndExtractPdu(fullResponse, expectedTxId, expectedStation, expectedFc);
                }

                return PlcResult.Fail<byte[]>("Modbus Transaction ID mismatch after skipping stale frames.", PlcErrorCode.InvalidResponse);
            }
            catch (Exception ex)
            {
                DisconnectCore();
                if (IsTimeoutException(ex))
                {
                    return PlcResult.Fail<byte[]>(
                        "Receive timeout after " + ReceiveTimeout + " ms communicating with Delta DVP PLC.",
                        PlcErrorCode.ReceiveTimeout);
                }
                return PlcResult.Fail<byte[]>("Communication error with Delta DVP PLC: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private async Task<PlcResult<byte[]>> SendAndReceiveOnceAsync(byte[] request, ushort expectedTxId, byte expectedStation, byte expectedFc)
        {
            if (!IsConnected || _networkStream == null)
            {
                return PlcResult.Fail<byte[]>("Not connected to Delta DVP PLC.", PlcErrorCode.NotConnected);
            }

            try
            {
                using (CancellationTokenSource cts = new CancellationTokenSource(ReceiveTimeout))
                {
                    DrainAvailableBytes(_networkStream);

#if NET6_0_OR_GREATER
                    await _networkStream.WriteAsync(request.AsMemory(0, request.Length), cts.Token).ConfigureAwait(false);
#else
                    await _networkStream.WriteAsync(request, 0, request.Length, cts.Token).ConfigureAwait(false);
#endif
                    await _networkStream.FlushAsync(cts.Token).ConfigureAwait(false);

                    int maxStaleFrames = 3;
                    for (int attempt = 0; attempt <= maxStaleFrames; attempt++)
                    {
                        byte[] mbap = new byte[7];
                        int mbapRead = await ReadExactBytesAsync(_networkStream, mbap, 0, 7, cts.Token).ConfigureAwait(false);
                        if (mbapRead < 7)
                        {
                            DisconnectCore();
                            return PlcResult.Fail<byte[]>("Failed to read MBAP header from Delta DVP PLC. Connection lost.", PlcErrorCode.ConnectionLost);
                        }

                        ushort pduLength = (ushort)((mbap[4] << 8) | mbap[5]);
                        if (pduLength < 2)
                        {
                            return PlcResult.Fail<byte[]>("Invalid Modbus MBAP length received: " + pduLength, PlcErrorCode.InvalidResponse);
                        }

                        int remaining = pduLength - 1;
                        byte[] fullResponse = new byte[7 + remaining];
                        Array.Copy(mbap, 0, fullResponse, 0, 7);

                        int bodyRead = await ReadExactBytesAsync(_networkStream, fullResponse, 7, remaining, cts.Token).ConfigureAwait(false);
                        if (bodyRead < remaining)
                        {
                            DisconnectCore();
                            return PlcResult.Fail<byte[]>("Truncated Modbus PDU received from Delta DVP PLC.", PlcErrorCode.ConnectionLost);
                        }

                        ushort respTxId = (ushort)((mbap[0] << 8) | mbap[1]);
                        if (respTxId != expectedTxId && attempt < maxStaleFrames && _networkStream.DataAvailable)
                        {
                            continue;
                        }

                        return DeltaModbusProtocol.ValidateAndExtractPdu(fullResponse, expectedTxId, expectedStation, expectedFc);
                    }

                    return PlcResult.Fail<byte[]>("Modbus Transaction ID mismatch after skipping stale frames.", PlcErrorCode.InvalidResponse);
                }
            }
            catch (Exception ex)
            {
                DisconnectCore();
                if (IsTimeoutException(ex))
                {
                    return PlcResult.Fail<byte[]>(
                        "Receive timeout after " + ReceiveTimeout + " ms communicating with Delta DVP PLC.",
                        PlcErrorCode.ReceiveTimeout);
                }
                return PlcResult.Fail<byte[]>("Communication error with Delta DVP PLC: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private static int ReadExactBytes(NetworkStream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0)
                {
                    break;
                }
                total = total + read;
            }
            return total;
        }

        private static async Task<int> ReadExactBytesAsync(NetworkStream stream, byte[] buffer, int offset, int count, CancellationToken token)
        {
            int total = 0;
            while (total < count)
            {
#if NET6_0_OR_GREATER
                int read = await stream.ReadAsync(buffer.AsMemory(offset + total, count - total), token).ConfigureAwait(false);
#else
                Task<int> readTask = stream.ReadAsync(buffer, offset + total, count - total, token);
                Task delayTask = Task.Delay(Timeout.Infinite, token);
                Task completed = await Task.WhenAny(readTask, delayTask).ConfigureAwait(false);
                if (completed != readTask)
                {
                    throw new OperationCanceledException(token);
                }
                int read = await readTask.ConfigureAwait(false);
#endif
                if (read <= 0)
                {
                    break;
                }
                total = total + read;
            }
            return total;
        }

        #endregion

        #region Chunk Calculation Helpers

        private static int ComputeNextBitChunkLength(DeltaDeviceType deviceType, int currentIndex, int remaining)
        {
            int chunkLength = remaining;
            if (chunkLength > MaxBitChunkSize)
            {
                chunkLength = MaxBitChunkSize;
            }

            // M0..M1535 (0x0800..0x0DFF) and M1536..M4095 (0xB000..0xB9FF) are disjoint in Modbus space
            if (deviceType == DeltaDeviceType.M && currentIndex <= 1535)
            {
                int untilBoundary = 1536 - currentIndex;
                if (chunkLength > untilBoundary)
                {
                    chunkLength = untilBoundary;
                }
            }

            return chunkLength;
        }

        private static int ComputeNextWordChunkLength(DeltaDeviceType deviceType, int currentIndex, int remainingWords)
        {
            int chunkWords = remainingWords;
            if (chunkWords > MaxWordChunkSize)
            {
                chunkWords = MaxWordChunkSize;
            }

            // D0..D4095 (0x1000..0x1FFF) and D4096..D11999 (0x9000..0xAEDF) are disjoint in Modbus space
            if (deviceType == DeltaDeviceType.D && currentIndex <= 4095)
            {
                int untilBoundary = 4096 - currentIndex;
                if (chunkWords > untilBoundary)
                {
                    chunkWords = untilBoundary;
                }
            }

            return chunkWords;
        }

        private static bool Is32BitCounterAddress(DeltaAddress parsed)
        {
            if (parsed.DeviceType == DeltaDeviceType.C_32Bit)
            {
                return true;
            }
            if (parsed.DeviceType == DeltaDeviceType.C && parsed.DeviceIndex >= 200)
            {
                return true;
            }
            return false;
        }

        #endregion

        #region Abstract Primitives: ReadBool / WriteBool

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);

            // Bit-within-word access (e.g. D100.5)
            if (parsed.BitIndex >= 0)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                string baseWordAddress = DeltaAddress.FormatDeviceAddress(parsed.DeviceType, parsed.DeviceIndex);

                PlcResult<ushort[]> wordRes = ReadWords(baseWordAddress, wordCount, station);
                if (!wordRes.IsSuccess || wordRes.Data == null)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] bitResults = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    int wordIdx = linearBit / 16;
                    int bitIdx = linearBit % 16;
                    bitResults[i] = ((wordRes.Data[wordIdx] >> bitIdx) & 1) != 0;
                }
                return PlcResult.Ok(bitResults);
            }

            int maxIndex = DeltaAddress.GetMaxIndex(parsed.DeviceType);
            if (parsed.DeviceIndex + quantity - 1 > maxIndex)
            {
                return PlcResult.Fail<bool[]>(
                    "Read range exceeds maximum limit for " + parsed.DeviceType + " (max index " + maxIndex + ").",
                    PlcErrorCode.InvalidQuantity);
            }

            byte fc = parsed.GetBitReadFunctionCode();
            bool[] allBits = new bool[quantity];
            int offset = 0;

            while (offset < quantity)
            {
                int currentIdx = parsed.DeviceIndex + offset;
                int chunkLength = ComputeNextBitChunkLength(parsed.DeviceType, currentIdx, quantity - offset);
                ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, currentIdx);

                PlcResult<byte[]> pduRes = ExecuteWithAutoReconnect(
                    txId => DeltaModbusProtocol.BuildReadRequest(txId, station, fc, modbusAddr, (ushort)chunkLength),
                    station,
                    fc);
                if (!pduRes.IsSuccess || pduRes.Data == null)
                {
                    return PlcResult.Fail<bool[]>(pduRes.ErrorMessage, pduRes.ErrorCode);
                }

                byte[] pdu = pduRes.Data;
                int expectedByteCount = (chunkLength + 7) / 8;
                if (pdu.Length < 2 + expectedByteCount || pdu[1] < expectedByteCount)
                {
                    return PlcResult.Fail<bool[]>("Modbus bit response payload is truncated.", PlcErrorCode.InvalidResponse);
                }

                for (int i = 0; i < chunkLength; i++)
                {
                    int byteIdx = 2 + (i / 8);
                    int bitIdx = i % 8;
                    allBits[offset + i] = ((pdu[byteIdx] >> bitIdx) & 1) != 0;
                }

                offset = offset + chunkLength;
            }

            return PlcResult.Ok(allBits);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);

            if (parsed.BitIndex >= 0)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                string baseWordAddress = DeltaAddress.FormatDeviceAddress(parsed.DeviceType, parsed.DeviceIndex);

                PlcResult<ushort[]> wordRes = await ReadWordsAsync(baseWordAddress, wordCount, station).ConfigureAwait(false);
                if (!wordRes.IsSuccess || wordRes.Data == null)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] bitResults = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    int wordIdx = linearBit / 16;
                    int bitIdx = linearBit % 16;
                    bitResults[i] = ((wordRes.Data[wordIdx] >> bitIdx) & 1) != 0;
                }
                return PlcResult.Ok(bitResults);
            }

            int maxIndex = DeltaAddress.GetMaxIndex(parsed.DeviceType);
            if (parsed.DeviceIndex + quantity - 1 > maxIndex)
            {
                return PlcResult.Fail<bool[]>(
                    "Read range exceeds maximum limit for " + parsed.DeviceType + " (max index " + maxIndex + ").",
                    PlcErrorCode.InvalidQuantity);
            }

            byte fc = parsed.GetBitReadFunctionCode();
            bool[] allBits = new bool[quantity];
            int offset = 0;

            while (offset < quantity)
            {
                int currentIdx = parsed.DeviceIndex + offset;
                int chunkLength = ComputeNextBitChunkLength(parsed.DeviceType, currentIdx, quantity - offset);
                ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, currentIdx);

                PlcResult<byte[]> pduRes = await ExecuteWithAutoReconnectAsync(
                    txId => DeltaModbusProtocol.BuildReadRequest(txId, station, fc, modbusAddr, (ushort)chunkLength),
                    station,
                    fc).ConfigureAwait(false);
                if (!pduRes.IsSuccess || pduRes.Data == null)
                {
                    return PlcResult.Fail<bool[]>(pduRes.ErrorMessage, pduRes.ErrorCode);
                }

                byte[] pdu = pduRes.Data;
                int expectedByteCount = (chunkLength + 7) / 8;
                if (pdu.Length < 2 + expectedByteCount || pdu[1] < expectedByteCount)
                {
                    return PlcResult.Fail<bool[]>("Modbus bit response payload is truncated.", PlcErrorCode.InvalidResponse);
                }

                for (int i = 0; i < chunkLength; i++)
                {
                    int byteIdx = 2 + (i / 8);
                    int bitIdx = i % 8;
                    allBits[offset + i] = ((pdu[byteIdx] >> bitIdx) & 1) != 0;
                }

                offset = offset + chunkLength;
            }

            return PlcResult.Ok(allBits);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsReadOnly)
            {
                return PlcResult.Fail("Cannot write to read-only input area X.", PlcErrorCode.NotSupported);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);

            if (parsed.BitIndex >= 0)
            {
                string baseWordAddress = DeltaAddress.FormatDeviceAddress(parsed.DeviceType, parsed.DeviceIndex);
                PlcResult<ushort[]> readWord = ReadWords(baseWordAddress, 1, station);
                if (!readWord.IsSuccess || readWord.Data == null || readWord.Data.Length == 0)
                {
                    return PlcResult.Fail("Failed to read base word before writing bit: " + readWord.ErrorMessage, readWord.ErrorCode);
                }

                ushort current = readWord.Data[0];
                if (value)
                {
                    current = (ushort)(current | (1 << parsed.BitIndex));
                }
                else
                {
                    current = (ushort)(current & ~(1 << parsed.BitIndex));
                }

                return WriteWords(baseWordAddress, new ushort[] { current }, station);
            }

            ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, parsed.DeviceIndex);
            PlcResult<byte[]> pduRes = ExecuteWithAutoReconnect(
                txId => DeltaModbusProtocol.BuildWriteSingleCoilRequest(txId, station, modbusAddr, value),
                station,
                0x05);
            if (!pduRes.IsSuccess)
            {
                return PlcResult.Fail(pduRes.ErrorMessage, pduRes.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsReadOnly)
            {
                return PlcResult.Fail("Cannot write to read-only input area X.", PlcErrorCode.NotSupported);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);

            if (parsed.BitIndex >= 0)
            {
                string baseWordAddress = DeltaAddress.FormatDeviceAddress(parsed.DeviceType, parsed.DeviceIndex);
                PlcResult<ushort[]> readWord = await ReadWordsAsync(baseWordAddress, 1, station).ConfigureAwait(false);
                if (!readWord.IsSuccess || readWord.Data == null || readWord.Data.Length == 0)
                {
                    return PlcResult.Fail("Failed to read base word before writing bit: " + readWord.ErrorMessage, readWord.ErrorCode);
                }

                ushort current = readWord.Data[0];
                if (value)
                {
                    current = (ushort)(current | (1 << parsed.BitIndex));
                }
                else
                {
                    current = (ushort)(current & ~(1 << parsed.BitIndex));
                }

                return await WriteWordsAsync(baseWordAddress, new ushort[] { current }, station).ConfigureAwait(false);
            }

            ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, parsed.DeviceIndex);
            PlcResult<byte[]> pduRes = await ExecuteWithAutoReconnectAsync(
                txId => DeltaModbusProtocol.BuildWriteSingleCoilRequest(txId, station, modbusAddr, value),
                station,
                0x05).ConfigureAwait(false);
            if (!pduRes.IsSuccess)
            {
                return PlcResult.Fail(pduRes.ErrorMessage, pduRes.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsReadOnly)
            {
                return PlcResult.Fail("Cannot write to read-only input area X.", PlcErrorCode.NotSupported);
            }

            if (parsed.BitIndex >= 0)
            {
                return base.WriteBool(address, values, slaveId);
            }

            if (values.Length == 1)
            {
                return WriteBool(address, values[0], slaveId);
            }

            int maxIndex = DeltaAddress.GetMaxIndex(parsed.DeviceType);
            if (parsed.DeviceIndex + values.Length - 1 > maxIndex)
            {
                return PlcResult.Fail(
                    "Write range exceeds maximum limit for " + parsed.DeviceType + " (max index " + maxIndex + ").",
                    PlcErrorCode.InvalidQuantity);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);
            int offset = 0;

            while (offset < values.Length)
            {
                int currentIdx = parsed.DeviceIndex + offset;
                int chunkLength = ComputeNextBitChunkLength(parsed.DeviceType, currentIdx, values.Length - offset);
                ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, currentIdx);

                bool[] chunk = new bool[chunkLength];
                Array.Copy(values, offset, chunk, 0, chunkLength);

                PlcResult<byte[]> pduRes;
                if (chunkLength == 1)
                {
                    pduRes = ExecuteWithAutoReconnect(
                        txId => DeltaModbusProtocol.BuildWriteSingleCoilRequest(txId, station, modbusAddr, chunk[0]),
                        station,
                        0x05);
                }
                else
                {
                    pduRes = ExecuteWithAutoReconnect(
                        txId => DeltaModbusProtocol.BuildWriteMultipleCoilsRequest(txId, station, modbusAddr, chunk),
                        station,
                        0x0F);
                }

                if (!pduRes.IsSuccess)
                {
                    return PlcResult.Fail(pduRes.ErrorMessage, pduRes.ErrorCode);
                }

                offset = offset + chunkLength;
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.IsReadOnly)
            {
                return PlcResult.Fail("Cannot write to read-only input area X.", PlcErrorCode.NotSupported);
            }

            if (parsed.BitIndex >= 0)
            {
                return await base.WriteBoolAsync(address, values, slaveId).ConfigureAwait(false);
            }

            if (values.Length == 1)
            {
                return await WriteBoolAsync(address, values[0], slaveId).ConfigureAwait(false);
            }

            int maxIndex = DeltaAddress.GetMaxIndex(parsed.DeviceType);
            if (parsed.DeviceIndex + values.Length - 1 > maxIndex)
            {
                return PlcResult.Fail(
                    "Write range exceeds maximum limit for " + parsed.DeviceType + " (max index " + maxIndex + ").",
                    PlcErrorCode.InvalidQuantity);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);
            int offset = 0;

            while (offset < values.Length)
            {
                int currentIdx = parsed.DeviceIndex + offset;
                int chunkLength = ComputeNextBitChunkLength(parsed.DeviceType, currentIdx, values.Length - offset);
                ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, currentIdx);

                bool[] chunk = new bool[chunkLength];
                Array.Copy(values, offset, chunk, 0, chunkLength);

                PlcResult<byte[]> pduRes;
                if (chunkLength == 1)
                {
                    pduRes = await ExecuteWithAutoReconnectAsync(
                        txId => DeltaModbusProtocol.BuildWriteSingleCoilRequest(txId, station, modbusAddr, chunk[0]),
                        station,
                        0x05).ConfigureAwait(false);
                }
                else
                {
                    pduRes = await ExecuteWithAutoReconnectAsync(
                        txId => DeltaModbusProtocol.BuildWriteMultipleCoilsRequest(txId, station, modbusAddr, chunk),
                        station,
                        0x0F).ConfigureAwait(false);
                }

                if (!pduRes.IsSuccess)
                {
                    return PlcResult.Fail(pduRes.ErrorMessage, pduRes.ErrorCode);
                }

                offset = offset + chunkLength;
            }

            return PlcResult.Ok();
        }

        #endregion

        #region Abstract Primitives: ReadWords / WriteWords

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (!parsed.IsWordArea)
            {
                return PlcResult.Fail<ushort[]>(
                    "Address '" + address + "' is not a word-accessible device.",
                    PlcErrorCode.NotSupported);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);

            if (Is32BitCounterAddress(parsed))
            {
                if ((quantity % 2) != 0)
                {
                    return PlcResult.Fail<ushort[]>(
                        "Reading 32-bit counters C200..C255 requires an even number of 16-bit words (2 words per counter).",
                        PlcErrorCode.InvalidQuantity);
                }

                int totalCounters = quantity / 2;
                if (parsed.DeviceIndex + totalCounters - 1 > 255)
                {
                    return PlcResult.Fail<ushort[]>(
                        "Read range exceeds maximum limit for 32-bit counters (C200..C255).",
                        PlcErrorCode.InvalidQuantity);
                }

                ushort[] counterWords = new ushort[quantity];
                int counterOffset = 0;

                while (counterOffset < totalCounters)
                {
                    int chunkCounters = totalCounters - counterOffset;
                    if (chunkCounters > MaxCounter32ChunkSize)
                    {
                        chunkCounters = MaxCounter32ChunkSize;
                    }

                    ushort modbusAddr = DeltaAddress.GetModbusAddress(DeltaDeviceType.C_32Bit, parsed.DeviceIndex + counterOffset);
                    PlcResult<byte[]> pduRes = ExecuteWithAutoReconnect(
                        txId => DeltaModbusProtocol.BuildReadRequest(txId, station, 0x03, modbusAddr, (ushort)chunkCounters),
                        station,
                        0x03);
                    if (!pduRes.IsSuccess || pduRes.Data == null)
                    {
                        return PlcResult.Fail<ushort[]>(pduRes.ErrorMessage, pduRes.ErrorCode);
                    }

                    byte[] pdu = pduRes.Data;
                    int expectedBytes = chunkCounters * 4;
                    if (pdu.Length < 2 + expectedBytes || pdu[1] < expectedBytes)
                    {
                        return PlcResult.Fail<ushort[]>("Insufficient bytes returned for Delta 32-bit counter.", PlcErrorCode.InvalidResponse);
                    }

                    byte[] payload = new byte[expectedBytes];
                    Array.Copy(pdu, 2, payload, 0, expectedBytes);
                    ushort[] decoded = DeltaModbusProtocol.Decode32BitCounterWords(payload, chunkCounters);
                    Array.Copy(decoded, 0, counterWords, counterOffset * 2, decoded.Length);

                    counterOffset = counterOffset + chunkCounters;
                }

                return PlcResult.Ok(counterWords);
            }

            int maxWordIdx = DeltaAddress.GetMaxIndex(parsed.DeviceType);
            if (parsed.DeviceType == DeltaDeviceType.C)
            {
                maxWordIdx = 199;
            }

            if (parsed.DeviceIndex + quantity - 1 > maxWordIdx)
            {
                return PlcResult.Fail<ushort[]>(
                    "Read range exceeds maximum limit for " + parsed.DeviceType + " word access (max index " + maxWordIdx + ").",
                    PlcErrorCode.InvalidQuantity);
            }

            ushort[] resultWords = new ushort[quantity];
            int offset = 0;

            while (offset < quantity)
            {
                int currentIdx = parsed.DeviceIndex + offset;
                int chunkWords = ComputeNextWordChunkLength(parsed.DeviceType, currentIdx, quantity - offset);
                ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, currentIdx);

                PlcResult<byte[]> pduRes = ExecuteWithAutoReconnect(
                    txId => DeltaModbusProtocol.BuildReadRequest(txId, station, 0x03, modbusAddr, (ushort)chunkWords),
                    station,
                    0x03);
                if (!pduRes.IsSuccess || pduRes.Data == null)
                {
                    return PlcResult.Fail<ushort[]>(pduRes.ErrorMessage, pduRes.ErrorCode);
                }

                byte[] pdu = pduRes.Data;
                int expectedBytes = chunkWords * 2;
                if (pdu.Length < 2 + expectedBytes || pdu[1] < expectedBytes)
                {
                    return PlcResult.Fail<ushort[]>("Insufficient word bytes returned from Delta DVP PLC.", PlcErrorCode.InvalidResponse);
                }

                for (int i = 0; i < chunkWords; i++)
                {
                    resultWords[offset + i] = (ushort)((pdu[2 + (i * 2)] << 8) | pdu[2 + (i * 2) + 1]);
                }

                offset = offset + chunkWords;
            }

            return PlcResult.Ok(resultWords);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (!parsed.IsWordArea)
            {
                return PlcResult.Fail<ushort[]>(
                    "Address '" + address + "' is not a word-accessible device.",
                    PlcErrorCode.NotSupported);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);

            if (Is32BitCounterAddress(parsed))
            {
                if ((quantity % 2) != 0)
                {
                    return PlcResult.Fail<ushort[]>(
                        "Reading 32-bit counters C200..C255 requires an even number of 16-bit words (2 words per counter).",
                        PlcErrorCode.InvalidQuantity);
                }

                int totalCounters = quantity / 2;
                if (parsed.DeviceIndex + totalCounters - 1 > 255)
                {
                    return PlcResult.Fail<ushort[]>(
                        "Read range exceeds maximum limit for 32-bit counters (C200..C255).",
                        PlcErrorCode.InvalidQuantity);
                }

                ushort[] counterWords = new ushort[quantity];
                int counterOffset = 0;

                while (counterOffset < totalCounters)
                {
                    int chunkCounters = totalCounters - counterOffset;
                    if (chunkCounters > MaxCounter32ChunkSize)
                    {
                        chunkCounters = MaxCounter32ChunkSize;
                    }

                    ushort modbusAddr = DeltaAddress.GetModbusAddress(DeltaDeviceType.C_32Bit, parsed.DeviceIndex + counterOffset);
                    PlcResult<byte[]> pduRes = await ExecuteWithAutoReconnectAsync(
                        txId => DeltaModbusProtocol.BuildReadRequest(txId, station, 0x03, modbusAddr, (ushort)chunkCounters),
                        station,
                        0x03).ConfigureAwait(false);
                    if (!pduRes.IsSuccess || pduRes.Data == null)
                    {
                        return PlcResult.Fail<ushort[]>(pduRes.ErrorMessage, pduRes.ErrorCode);
                    }

                    byte[] pdu = pduRes.Data;
                    int expectedBytes = chunkCounters * 4;
                    if (pdu.Length < 2 + expectedBytes || pdu[1] < expectedBytes)
                    {
                        return PlcResult.Fail<ushort[]>("Insufficient bytes returned for Delta 32-bit counter.", PlcErrorCode.InvalidResponse);
                    }

                    byte[] payload = new byte[expectedBytes];
                    Array.Copy(pdu, 2, payload, 0, expectedBytes);
                    ushort[] decoded = DeltaModbusProtocol.Decode32BitCounterWords(payload, chunkCounters);
                    Array.Copy(decoded, 0, counterWords, counterOffset * 2, decoded.Length);

                    counterOffset = counterOffset + chunkCounters;
                }

                return PlcResult.Ok(counterWords);
            }

            int maxWordIdx = DeltaAddress.GetMaxIndex(parsed.DeviceType);
            if (parsed.DeviceType == DeltaDeviceType.C)
            {
                maxWordIdx = 199;
            }

            if (parsed.DeviceIndex + quantity - 1 > maxWordIdx)
            {
                return PlcResult.Fail<ushort[]>(
                    "Read range exceeds maximum limit for " + parsed.DeviceType + " word access (max index " + maxWordIdx + ").",
                    PlcErrorCode.InvalidQuantity);
            }

            ushort[] resultWords = new ushort[quantity];
            int offset = 0;

            while (offset < quantity)
            {
                int currentIdx = parsed.DeviceIndex + offset;
                int chunkWords = ComputeNextWordChunkLength(parsed.DeviceType, currentIdx, quantity - offset);
                ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, currentIdx);

                PlcResult<byte[]> pduRes = await ExecuteWithAutoReconnectAsync(
                    txId => DeltaModbusProtocol.BuildReadRequest(txId, station, 0x03, modbusAddr, (ushort)chunkWords),
                    station,
                    0x03).ConfigureAwait(false);
                if (!pduRes.IsSuccess || pduRes.Data == null)
                {
                    return PlcResult.Fail<ushort[]>(pduRes.ErrorMessage, pduRes.ErrorCode);
                }

                byte[] pdu = pduRes.Data;
                int expectedBytes = chunkWords * 2;
                if (pdu.Length < 2 + expectedBytes || pdu[1] < expectedBytes)
                {
                    return PlcResult.Fail<ushort[]>("Insufficient word bytes returned from Delta DVP PLC.", PlcErrorCode.InvalidResponse);
                }

                for (int i = 0; i < chunkWords; i++)
                {
                    resultWords[offset + i] = (ushort)((pdu[2 + (i * 2)] << 8) | pdu[2 + (i * 2) + 1]);
                }

                offset = offset + chunkWords;
            }

            return PlcResult.Ok(resultWords);
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (!parsed.IsWordArea)
            {
                return PlcResult.Fail(
                    "Address '" + address + "' is not a word-accessible device.",
                    PlcErrorCode.NotSupported);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);

            if (Is32BitCounterAddress(parsed))
            {
                if ((values.Length % 2) != 0)
                {
                    return PlcResult.Fail(
                        "Writing 32-bit counters C200..C255 requires an even number of 16-bit words (2 words per counter).",
                        PlcErrorCode.InvalidQuantity);
                }

                int totalCounters = values.Length / 2;
                if (parsed.DeviceIndex + totalCounters - 1 > 255)
                {
                    return PlcResult.Fail(
                        "Write range exceeds maximum limit for 32-bit counters (C200..C255).",
                        PlcErrorCode.InvalidQuantity);
                }

                int counterOffset = 0;
                while (counterOffset < totalCounters)
                {
                    int chunkCounters = totalCounters - counterOffset;
                    if (chunkCounters > MaxCounter32ChunkSize)
                    {
                        chunkCounters = MaxCounter32ChunkSize;
                    }

                    ushort[] chunkWords = new ushort[chunkCounters * 2];
                    Array.Copy(values, counterOffset * 2, chunkWords, 0, chunkWords.Length);
                    ushort modbusAddr = DeltaAddress.GetModbusAddress(DeltaDeviceType.C_32Bit, parsed.DeviceIndex + counterOffset);

                    PlcResult<byte[]> pduRes = ExecuteWithAutoReconnect(
                        txId => DeltaModbusProtocol.BuildWrite32BitCounterRequest(txId, station, modbusAddr, chunkWords),
                        station,
                        0x10);
                    if (!pduRes.IsSuccess)
                    {
                        return PlcResult.Fail(pduRes.ErrorMessage, pduRes.ErrorCode);
                    }

                    counterOffset = counterOffset + chunkCounters;
                }

                return PlcResult.Ok();
            }

            int maxWordIdx = DeltaAddress.GetMaxIndex(parsed.DeviceType);
            if (parsed.DeviceType == DeltaDeviceType.C)
            {
                maxWordIdx = 199;
            }

            if (parsed.DeviceIndex + values.Length - 1 > maxWordIdx)
            {
                return PlcResult.Fail(
                    "Write range exceeds maximum limit for " + parsed.DeviceType + " word access (max index " + maxWordIdx + ").",
                    PlcErrorCode.InvalidQuantity);
            }

            int offset = 0;
            while (offset < values.Length)
            {
                int currentIdx = parsed.DeviceIndex + offset;
                int chunkWords = ComputeNextWordChunkLength(parsed.DeviceType, currentIdx, values.Length - offset);
                ushort[] chunk = new ushort[chunkWords];
                Array.Copy(values, offset, chunk, 0, chunkWords);

                ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, currentIdx);
                PlcResult<byte[]> pduRes = ExecuteWithAutoReconnect(
                    txId => DeltaModbusProtocol.BuildWriteMultipleRegistersRequest(txId, station, modbusAddr, chunk),
                    station,
                    0x10);
                if (!pduRes.IsSuccess)
                {
                    return PlcResult.Fail(pduRes.ErrorMessage, pduRes.ErrorCode);
                }

                offset = offset + chunkWords;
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

            DeltaAddress parsed;
            try
            {
                parsed = DeltaAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Delta DVP address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (!parsed.IsWordArea)
            {
                return PlcResult.Fail(
                    "Address '" + address + "' is not a word-accessible device.",
                    PlcErrorCode.NotSupported);
            }

            byte station = GetEffectiveSlaveId(slaveId, parsed.StationIdOverride);

            if (Is32BitCounterAddress(parsed))
            {
                if ((values.Length % 2) != 0)
                {
                    return PlcResult.Fail(
                        "Writing 32-bit counters C200..C255 requires an even number of 16-bit words (2 words per counter).",
                        PlcErrorCode.InvalidQuantity);
                }

                int totalCounters = values.Length / 2;
                if (parsed.DeviceIndex + totalCounters - 1 > 255)
                {
                    return PlcResult.Fail(
                        "Write range exceeds maximum limit for 32-bit counters (C200..C255).",
                        PlcErrorCode.InvalidQuantity);
                }

                int counterOffset = 0;
                while (counterOffset < totalCounters)
                {
                    int chunkCounters = totalCounters - counterOffset;
                    if (chunkCounters > MaxCounter32ChunkSize)
                    {
                        chunkCounters = MaxCounter32ChunkSize;
                    }

                    ushort[] chunkWords = new ushort[chunkCounters * 2];
                    Array.Copy(values, counterOffset * 2, chunkWords, 0, chunkWords.Length);
                    ushort modbusAddr = DeltaAddress.GetModbusAddress(DeltaDeviceType.C_32Bit, parsed.DeviceIndex + counterOffset);

                    PlcResult<byte[]> pduRes = await ExecuteWithAutoReconnectAsync(
                        txId => DeltaModbusProtocol.BuildWrite32BitCounterRequest(txId, station, modbusAddr, chunkWords),
                        station,
                        0x10).ConfigureAwait(false);
                    if (!pduRes.IsSuccess)
                    {
                        return PlcResult.Fail(pduRes.ErrorMessage, pduRes.ErrorCode);
                    }

                    counterOffset = counterOffset + chunkCounters;
                }

                return PlcResult.Ok();
            }

            int maxWordIdx = DeltaAddress.GetMaxIndex(parsed.DeviceType);
            if (parsed.DeviceType == DeltaDeviceType.C)
            {
                maxWordIdx = 199;
            }

            if (parsed.DeviceIndex + values.Length - 1 > maxWordIdx)
            {
                return PlcResult.Fail(
                    "Write range exceeds maximum limit for " + parsed.DeviceType + " word access (max index " + maxWordIdx + ").",
                    PlcErrorCode.InvalidQuantity);
            }

            int offset = 0;
            while (offset < values.Length)
            {
                int currentIdx = parsed.DeviceIndex + offset;
                int chunkWords = ComputeNextWordChunkLength(parsed.DeviceType, currentIdx, values.Length - offset);
                ushort[] chunk = new ushort[chunkWords];
                Array.Copy(values, offset, chunk, 0, chunkWords);

                ushort modbusAddr = DeltaAddress.GetModbusAddress(parsed.DeviceType, currentIdx);
                PlcResult<byte[]> pduRes = await ExecuteWithAutoReconnectAsync(
                    txId => DeltaModbusProtocol.BuildWriteMultipleRegistersRequest(txId, station, modbusAddr, chunk),
                    station,
                    0x10).ConfigureAwait(false);
                if (!pduRes.IsSuccess)
                {
                    return PlcResult.Fail(pduRes.ErrorMessage, pduRes.ErrorCode);
                }

                offset = offset + chunkWords;
            }

            return PlcResult.Ok();
        }

        #endregion
    }
}
