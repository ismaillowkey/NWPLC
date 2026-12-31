using System;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Haiwell;

namespace NWPLC
{
    /// <summary>
    /// Abstract base class for Haiwell PLC communication (Modbus TCP, Modbus UDP, and Modbus RTU Serial).
    /// </summary>
    public abstract class NWHaiwellBase : PlcClientBase
    {
        // Keep multi-word Modbus requests within 64 registers so byte counts never overflow
        // and oversized frames do not trigger Modbus exception 0x03 or dropped connections.
        private const int MaxWordChunkSize = 64;

        /// <summary>
        /// Unified synchronization semaphore for both synchronous and asynchronous operations.
        /// </summary>
        protected readonly SemaphoreSlim IoLock = new SemaphoreSlim(1, 1);

        private int _transactionIdCounter = 0;
        private bool _disposed;

        /// <summary>
        /// Communication transport media used by this client (TCP, UDP, or Serial RTU).
        /// </summary>
        public abstract HaiwellTransportType TransportType { get; }

        /// <summary>
        /// Initializes default Haiwell PLC settings matching Weintek driver (Endian = CDAB, AutoReconnect = true).
        /// </summary>
        protected NWHaiwellBase()
        {
            ByteOrder = EndianFormat.CDAB;
            AutoReconnect = true;
            SlaveId = 1;
        }

        /// <summary>
        /// Generates a sequential, thread-safe 16-bit Transaction ID.
        /// </summary>
        protected ushort NextTransactionId()
        {
            int next = Interlocked.Increment(ref _transactionIdCounter);
            return (ushort)(next & 0x7FFF);
        }

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            IoLock.Wait();
            try
            {
                if (IsConnected)
                {
                    return PlcResult.Ok();
                }
                return ConnectCore();
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> ConnectAsync()
        {
            await IoLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (IsConnected)
                {
                    return PlcResult.Ok();
                }
                return await ConnectCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            IoLock.Wait();
            try
            {
                DisconnectCore();
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override async Task DisconnectAsync()
        {
            await IoLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <summary>
        /// Opens a connection on the specific transport synchronously.
        /// </summary>
        protected abstract PlcResult ConnectCore();

        /// <summary>
        /// Opens a connection on the specific transport asynchronously.
        /// </summary>
        protected abstract Task<PlcResult> ConnectCoreAsync();

        /// <summary>
        /// Closes the connection on the specific transport synchronously.
        /// </summary>
        protected abstract PlcResult DisconnectCore();

        /// <summary>
        /// Closes the connection on the specific transport asynchronously.
        /// </summary>
        protected abstract Task<PlcResult> DisconnectCoreAsync();

        /// <summary>
        /// Sends a request frame and receives response PDU synchronously.
        /// </summary>
        protected abstract PlcResult<byte[]> SendAndReceive(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode);

        /// <summary>
        /// Sends a request frame and receives response PDU asynchronously.
        /// </summary>
        protected abstract Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode);

        /// <summary>
        /// Sends a write request and retries the same request once after reconnecting when AutoReconnect is enabled.
        /// </summary>
        protected PlcResult<byte[]> SendWriteWithAutoReconnect(Func<ushort, byte[]> buildFrame, byte stationId, byte expectedFunctionCode)
        {
            ushort transactionId = NextTransactionId();
            PlcResult<byte[]> firstResult = SendAndReceive(buildFrame(transactionId), transactionId, stationId, expectedFunctionCode);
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

            ushort retryTransactionId = NextTransactionId();
            return SendAndReceive(buildFrame(retryTransactionId), retryTransactionId, stationId, expectedFunctionCode);
        }

        /// <summary>
        /// Sends a write request asynchronously and retries the same request once after reconnecting when AutoReconnect is enabled.
        /// </summary>
        protected async Task<PlcResult<byte[]>> SendWriteWithAutoReconnectAsync(Func<ushort, byte[]> buildFrame, byte stationId, byte expectedFunctionCode)
        {
            ushort transactionId = NextTransactionId();
            PlcResult<byte[]> firstResult = await SendAndReceiveAsync(buildFrame(transactionId), transactionId, stationId, expectedFunctionCode).ConfigureAwait(false);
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

            ushort retryTransactionId = NextTransactionId();
            return await SendAndReceiveAsync(buildFrame(retryTransactionId), retryTransactionId, stationId, expectedFunctionCode).ConfigureAwait(false);
        }

        private byte ResolveEffectiveStation(HaiwellAddress parsedAddr, byte? explicitSlaveId)
        {
            if (explicitSlaveId.HasValue)
            {
                return explicitSlaveId.Value;
            }

            if (parsedAddr.StationIdOverride.HasValue)
            {
                return parsedAddr.StationIdOverride.Value;
            }

            return SlaveId;
        }

        #region Raw Read / Write Payload

        /// <summary>
        /// Reads raw byte payload from Haiwell PLC register/coil.
        /// </summary>
        public PlcResult<byte[]> Read(string address, ushort length, byte? slaveId = null)
        {
            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<byte[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            IoLock.Wait();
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

                ushort txId = NextTransactionId();
                byte[] requestFrame = HaiwellModbusProtocol.BuildReadRequest(
                    TransportType,
                    txId,
                    station,
                    parsedAddr.ReadFunctionCode,
                    parsedAddr.ModbusAddress,
                    length);

                PlcResult<byte[]> pduResult = SendAndReceive(requestFrame, txId, station, parsedAddr.ReadFunctionCode);
                if (!pduResult.IsSuccess && AutoReconnect && !IsConnected)
                {
                    PlcResult reconn = ConnectCore();
                    if (reconn.IsSuccess)
                    {
                        txId = NextTransactionId();
                        requestFrame = HaiwellModbusProtocol.BuildReadRequest(
                            TransportType,
                            txId,
                            station,
                            parsedAddr.ReadFunctionCode,
                            parsedAddr.ModbusAddress,
                            length);
                        pduResult = SendAndReceive(requestFrame, txId, station, parsedAddr.ReadFunctionCode);
                    }
                }

                if (!pduResult.IsSuccess)
                {
                    return pduResult;
                }

                byte[] pdu = pduResult.Data;
                if (pdu.Length < 2)
                {
                    return PlcResult.Fail<byte[]>("Modbus response PDU is too short.", PlcErrorCode.InvalidResponse);
                }

                byte byteCount = pdu[1];
                if (pdu.Length < 2 + byteCount)
                {
                    return PlcResult.Fail<byte[]>("Modbus response data is truncated.", PlcErrorCode.InvalidResponse);
                }

                byte[] payload = new byte[byteCount];
                Array.Copy(pdu, 2, payload, 0, byteCount);

                return PlcResult.Ok(payload);
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <summary>
        /// Reads raw byte payload asynchronously from Haiwell PLC register/coil.
        /// </summary>
        public async Task<PlcResult<byte[]>> ReadAsync(string address, ushort length, byte? slaveId = null)
        {
            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<byte[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            await IoLock.WaitAsync().ConfigureAwait(false);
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

                ushort txId = NextTransactionId();
                byte[] requestFrame = HaiwellModbusProtocol.BuildReadRequest(
                    TransportType,
                    txId,
                    station,
                    parsedAddr.ReadFunctionCode,
                    parsedAddr.ModbusAddress,
                    length);

                PlcResult<byte[]> pduResult = await SendAndReceiveAsync(requestFrame, txId, station, parsedAddr.ReadFunctionCode).ConfigureAwait(false);
                if (!pduResult.IsSuccess && AutoReconnect && !IsConnected)
                {
                    PlcResult reconn = await ConnectCoreAsync().ConfigureAwait(false);
                    if (reconn.IsSuccess)
                    {
                        txId = NextTransactionId();
                        requestFrame = HaiwellModbusProtocol.BuildReadRequest(
                            TransportType,
                            txId,
                            station,
                            parsedAddr.ReadFunctionCode,
                            parsedAddr.ModbusAddress,
                            length);
                        pduResult = await SendAndReceiveAsync(requestFrame, txId, station, parsedAddr.ReadFunctionCode).ConfigureAwait(false);
                    }
                }

                if (!pduResult.IsSuccess)
                {
                    return pduResult;
                }

                byte[] pdu = pduResult.Data;
                if (pdu.Length < 2)
                {
                    return PlcResult.Fail<byte[]>("Modbus response PDU is too short.", PlcErrorCode.InvalidResponse);
                }

                byte byteCount = pdu[1];
                if (pdu.Length < 2 + byteCount)
                {
                    return PlcResult.Fail<byte[]>("Modbus response data is truncated.", PlcErrorCode.InvalidResponse);
                }

                byte[] payload = new byte[byteCount];
                Array.Copy(pdu, 2, payload, 0, byteCount);

                return PlcResult.Ok(payload);
            }
            finally
            {
                IoLock.Release();
            }
        }

        #endregion

        #region IPlcClient Primitive Overrides (ReadBool, WriteBool, ReadWords, WriteWords)

        /// <inheritdoc/>
        public override PlcResult<bool> ReadBool(string address, byte? slaveId = null)
        {
            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            if (parsedAddr.BitIndex >= 0)
            {
                string wordAddr = parsedAddr.DeviceType.ToString() + parsedAddr.DeviceIndex.ToString();
                PlcResult<ushort[]> wordRes = ReadWords(wordAddr, 1, station);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool isSet = ((wordRes.Data[0] >> parsedAddr.BitIndex) & 1) != 0;
                return PlcResult.Ok(isSet);
            }

            PlcResult<byte[]> rawRes = Read(address, 1, station);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<bool>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            byte[] bytes = rawRes.Data;
            if (bytes == null || bytes.Length == 0)
            {
                return PlcResult.Fail<bool>("Empty payload received.", PlcErrorCode.InvalidResponse);
            }

            bool val = (bytes[0] & 1) != 0;
            return PlcResult.Ok(val);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool>> ReadBoolAsync(string address, byte? slaveId = null)
        {
            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            if (parsedAddr.BitIndex >= 0)
            {
                string wordAddr = parsedAddr.DeviceType.ToString() + parsedAddr.DeviceIndex.ToString();
                PlcResult<ushort[]> wordRes = await ReadWordsAsync(wordAddr, 1, station).ConfigureAwait(false);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool isSet = ((wordRes.Data[0] >> parsedAddr.BitIndex) & 1) != 0;
                return PlcResult.Ok(isSet);
            }

            PlcResult<byte[]> rawRes = await ReadAsync(address, 1, station).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<bool>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            byte[] bytes = rawRes.Data;
            if (bytes == null || bytes.Length == 0)
            {
                return PlcResult.Fail<bool>("Empty payload received.", PlcErrorCode.InvalidResponse);
            }

            bool val = (bytes[0] & 1) != 0;
            return PlcResult.Ok(val);
        }

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            if (parsedAddr.BitIndex >= 0)
            {
                int totalBits = parsedAddr.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                string wordAddr = parsedAddr.DeviceType.ToString() + parsedAddr.DeviceIndex.ToString();

                PlcResult<ushort[]> wordRes = ReadWords(wordAddr, wordCount, station);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] bitResults = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsedAddr.BitIndex + i;
                    int wIdx = linearBit / 16;
                    int bIdx = linearBit % 16;
                    bitResults[i] = ((wordRes.Data[wIdx] >> bIdx) & 1) != 0;
                }
                return PlcResult.Ok(bitResults);
            }

            PlcResult<byte[]> rawRes = Read(address, quantity, station);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            byte[] bytes = rawRes.Data;
            bool[] results = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int byteIdx = i / 8;
                int bitIdx = i % 8;
                if (byteIdx < bytes.Length)
                {
                    results[i] = ((bytes[byteIdx] >> bitIdx) & 1) != 0;
                }
                else
                {
                    results[i] = false;
                }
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

            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            if (parsedAddr.BitIndex >= 0)
            {
                int totalBits = parsedAddr.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                string wordAddr = parsedAddr.DeviceType.ToString() + parsedAddr.DeviceIndex.ToString();

                PlcResult<ushort[]> wordRes = await ReadWordsAsync(wordAddr, wordCount, station).ConfigureAwait(false);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] bitResults = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsedAddr.BitIndex + i;
                    int wIdx = linearBit / 16;
                    int bIdx = linearBit % 16;
                    bitResults[i] = ((wordRes.Data[wIdx] >> bIdx) & 1) != 0;
                }
                return PlcResult.Ok(bitResults);
            }

            PlcResult<byte[]> rawRes = await ReadAsync(address, quantity, station).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            byte[] bytes = rawRes.Data;
            bool[] results = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int byteIdx = i / 8;
                int bitIdx = i % 8;
                if (byteIdx < bytes.Length)
                {
                    results[i] = ((bytes[byteIdx] >> bitIdx) & 1) != 0;
                }
                else
                {
                    results[i] = false;
                }
            }

            return PlcResult.Ok(results);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsedAddr.DeviceType == HaiwellDeviceType.X || parsedAddr.DeviceType == HaiwellDeviceType.DirectModbusDiscreteInput)
            {
                return PlcResult.Fail("Cannot write to read-only digital input area (" + parsedAddr.DeviceType + ").", PlcErrorCode.NotSupported);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            if (parsedAddr.BitIndex >= 0)
            {
                string wordAddr = parsedAddr.DeviceType.ToString() + parsedAddr.DeviceIndex.ToString();
                PlcResult<ushort[]> readWord = ReadWords(wordAddr, 1, station);
                if (!readWord.IsSuccess)
                {
                    return PlcResult.Fail("Failed to read base word before writing bit: " + readWord.ErrorMessage, readWord.ErrorCode);
                }

                ushort current = readWord.Data[0];
                if (value)
                {
                    current = (ushort)(current | (1 << parsedAddr.BitIndex));
                }
                else
                {
                    current = (ushort)(current & ~(1 << parsedAddr.BitIndex));
                }

                return WriteWords(wordAddr, new ushort[] { current }, station);
            }

            IoLock.Wait();
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = ConnectCore();
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                PlcResult<byte[]> pduResult = SendWriteWithAutoReconnect(
                    transactionId => HaiwellModbusProtocol.BuildWriteSingleCoilRequest(
                        TransportType,
                        transactionId,
                        station,
                        parsedAddr.ModbusAddress,
                        value),
                    station,
                    0x05);
                if (!pduResult.IsSuccess)
                {
                    return PlcResult.Fail(pduResult.ErrorMessage, pduResult.ErrorCode);
                }

                return PlcResult.Ok();
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsedAddr.DeviceType == HaiwellDeviceType.X || parsedAddr.DeviceType == HaiwellDeviceType.DirectModbusDiscreteInput)
            {
                return PlcResult.Fail("Cannot write to read-only digital input area (" + parsedAddr.DeviceType + ").", PlcErrorCode.NotSupported);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            if (parsedAddr.BitIndex >= 0)
            {
                string wordAddr = parsedAddr.DeviceType.ToString() + parsedAddr.DeviceIndex.ToString();
                PlcResult<ushort[]> readWord = await ReadWordsAsync(wordAddr, 1, station).ConfigureAwait(false);
                if (!readWord.IsSuccess)
                {
                    return PlcResult.Fail("Failed to read base word before writing bit: " + readWord.ErrorMessage, readWord.ErrorCode);
                }

                ushort current = readWord.Data[0];
                if (value)
                {
                    current = (ushort)(current | (1 << parsedAddr.BitIndex));
                }
                else
                {
                    current = (ushort)(current & ~(1 << parsedAddr.BitIndex));
                }

                return await WriteWordsAsync(wordAddr, new ushort[] { current }, station).ConfigureAwait(false);
            }

            await IoLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                PlcResult<byte[]> pduResult = await SendWriteWithAutoReconnectAsync(
                    transactionId => HaiwellModbusProtocol.BuildWriteSingleCoilRequest(
                        TransportType,
                        transactionId,
                        station,
                        parsedAddr.ModbusAddress,
                        value),
                    station,
                    0x05).ConfigureAwait(false);
                if (!pduResult.IsSuccess)
                {
                    return PlcResult.Fail(pduResult.ErrorMessage, pduResult.ErrorCode);
                }

                return PlcResult.Ok();
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsedAddr.DeviceType == HaiwellDeviceType.X || parsedAddr.DeviceType == HaiwellDeviceType.DirectModbusDiscreteInput)
            {
                return PlcResult.Fail("Cannot write to read-only digital input area (" + parsedAddr.DeviceType + ").", PlcErrorCode.NotSupported);
            }

            if (parsedAddr.BitIndex >= 0)
            {
                return base.WriteBool(address, values, slaveId);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            IoLock.Wait();
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = ConnectCore();
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                PlcResult<byte[]> pduResult = SendWriteWithAutoReconnect(
                    transactionId => HaiwellModbusProtocol.BuildWriteMultipleCoilsRequest(
                        TransportType,
                        transactionId,
                        station,
                        parsedAddr.ModbusAddress,
                        values),
                    station,
                    0x0F);
                if (!pduResult.IsSuccess)
                {
                    return PlcResult.Fail(pduResult.ErrorMessage, pduResult.ErrorCode);
                }

                return PlcResult.Ok();
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsedAddr.DeviceType == HaiwellDeviceType.X || parsedAddr.DeviceType == HaiwellDeviceType.DirectModbusDiscreteInput)
            {
                return PlcResult.Fail("Cannot write to read-only digital input area (" + parsedAddr.DeviceType + ").", PlcErrorCode.NotSupported);
            }

            if (parsedAddr.BitIndex >= 0)
            {
                return await base.WriteBoolAsync(address, values, slaveId).ConfigureAwait(false);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            await IoLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                PlcResult<byte[]> pduResult = await SendWriteWithAutoReconnectAsync(
                    transactionId => HaiwellModbusProtocol.BuildWriteMultipleCoilsRequest(
                        TransportType,
                        transactionId,
                        station,
                        parsedAddr.ModbusAddress,
                        values),
                    station,
                    0x0F).ConfigureAwait(false);
                if (!pduResult.IsSuccess)
                {
                    return PlcResult.Fail(pduResult.ErrorMessage, pduResult.ErrorCode);
                }

                return PlcResult.Ok();
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsedAddr.ModbusAddress + quantity - 1 > ushort.MaxValue)
            {
                return PlcResult.Fail<ushort[]>("Read range exceeds maximum Modbus register address (65535).", PlcErrorCode.InvalidQuantity);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);
            ushort[] words = new ushort[quantity];

            IoLock.Wait();
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = ConnectCore();
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail<ushort[]>("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                int offset = 0;
                while (offset < quantity)
                {
                    int chunkWords = quantity - offset;
                    if (chunkWords > MaxWordChunkSize)
                    {
                        chunkWords = MaxWordChunkSize;
                    }

                    ushort chunkAddress = (ushort)(parsedAddr.ModbusAddress + offset);
                    PlcResult<byte[]> pduRes = SendWriteWithAutoReconnect(
                        transactionId => HaiwellModbusProtocol.BuildReadRequest(
                            TransportType,
                            transactionId,
                            station,
                            parsedAddr.ReadFunctionCode,
                            chunkAddress,
                            (ushort)chunkWords),
                        station,
                        parsedAddr.ReadFunctionCode);
                    if (!pduRes.IsSuccess || pduRes.Data == null)
                    {
                        return PlcResult.Fail<ushort[]>(pduRes.ErrorMessage, pduRes.ErrorCode);
                    }

                    byte[] pdu = pduRes.Data;
                    if (pdu.Length < 2)
                    {
                        return PlcResult.Fail<ushort[]>("Modbus response PDU is too short.", PlcErrorCode.InvalidResponse);
                    }

                    byte byteCount = pdu[1];
                    int expectedBytes = chunkWords * 2;
                    if (byteCount < expectedBytes || pdu.Length < 2 + expectedBytes)
                    {
                        return PlcResult.Fail<ushort[]>("Insufficient word bytes returned from Haiwell PLC.", PlcErrorCode.InvalidResponse);
                    }

                    for (int i = 0; i < chunkWords; i++)
                    {
                        int byteIdx = 2 + (i * 2);
                        words[offset + i] = (ushort)((pdu[byteIdx] << 8) | pdu[byteIdx + 1]);
                    }

                    offset = offset + chunkWords;
                }

                return PlcResult.Ok(words);
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsedAddr.ModbusAddress + quantity - 1 > ushort.MaxValue)
            {
                return PlcResult.Fail<ushort[]>("Read range exceeds maximum Modbus register address (65535).", PlcErrorCode.InvalidQuantity);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);
            ushort[] words = new ushort[quantity];

            await IoLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail<ushort[]>("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                int offset = 0;
                while (offset < quantity)
                {
                    int chunkWords = quantity - offset;
                    if (chunkWords > MaxWordChunkSize)
                    {
                        chunkWords = MaxWordChunkSize;
                    }

                    ushort chunkAddress = (ushort)(parsedAddr.ModbusAddress + offset);
                    PlcResult<byte[]> pduRes = await SendWriteWithAutoReconnectAsync(
                        transactionId => HaiwellModbusProtocol.BuildReadRequest(
                            TransportType,
                            transactionId,
                            station,
                            parsedAddr.ReadFunctionCode,
                            chunkAddress,
                            (ushort)chunkWords),
                        station,
                        parsedAddr.ReadFunctionCode).ConfigureAwait(false);
                    if (!pduRes.IsSuccess || pduRes.Data == null)
                    {
                        return PlcResult.Fail<ushort[]>(pduRes.ErrorMessage, pduRes.ErrorCode);
                    }

                    byte[] pdu = pduRes.Data;
                    if (pdu.Length < 2)
                    {
                        return PlcResult.Fail<ushort[]>("Modbus response PDU is too short.", PlcErrorCode.InvalidResponse);
                    }

                    byte byteCount = pdu[1];
                    int expectedBytes = chunkWords * 2;
                    if (byteCount < expectedBytes || pdu.Length < 2 + expectedBytes)
                    {
                        return PlcResult.Fail<ushort[]>("Insufficient word bytes returned from Haiwell PLC.", PlcErrorCode.InvalidResponse);
                    }

                    for (int i = 0; i < chunkWords; i++)
                    {
                        int byteIdx = 2 + (i * 2);
                        words[offset + i] = (ushort)((pdu[byteIdx] << 8) | pdu[byteIdx + 1]);
                    }

                    offset = offset + chunkWords;
                }

                return PlcResult.Ok(words);
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsedAddr.ModbusAddress + values.Length - 1 > ushort.MaxValue)
            {
                return PlcResult.Fail("Write range exceeds maximum Modbus register address (65535).", PlcErrorCode.InvalidQuantity);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            IoLock.Wait();
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = ConnectCore();
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                int offset = 0;
                while (offset < values.Length)
                {
                    int chunkWords = values.Length - offset;
                    if (chunkWords > MaxWordChunkSize)
                    {
                        chunkWords = MaxWordChunkSize;
                    }

                    ushort chunkAddress = (ushort)(parsedAddr.ModbusAddress + offset);
                    if (chunkWords == 1)
                    {
                        ushort singleValue = values[offset];
                        PlcResult<byte[]> singleRes = SendWriteWithAutoReconnect(
                            transactionId => HaiwellModbusProtocol.BuildWriteSingleRegisterRequest(
                                TransportType,
                                transactionId,
                                station,
                                chunkAddress,
                                singleValue),
                            station,
                            0x06);
                        if (!singleRes.IsSuccess)
                        {
                            return PlcResult.Fail(singleRes.ErrorMessage, singleRes.ErrorCode);
                        }
                    }
                    else
                    {
                        byte[] rawBytes = new byte[chunkWords * 2];
                        for (int i = 0; i < chunkWords; i++)
                        {
                            ushort wordValue = values[offset + i];
                            rawBytes[i * 2] = (byte)(wordValue >> 8);
                            rawBytes[(i * 2) + 1] = (byte)(wordValue & 0xFF);
                        }

                        PlcResult<byte[]> multiRes = SendWriteWithAutoReconnect(
                            transactionId => HaiwellModbusProtocol.BuildWriteMultipleRegistersRequest(
                                TransportType,
                                transactionId,
                                station,
                                chunkAddress,
                                rawBytes),
                            station,
                            0x10);
                        if (!multiRes.IsSuccess)
                        {
                            return PlcResult.Fail(multiRes.ErrorMessage, multiRes.ErrorCode);
                        }
                    }

                    offset = offset + chunkWords;
                }

                return PlcResult.Ok();
            }
            finally
            {
                IoLock.Release();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            HaiwellAddress parsedAddr;
            try
            {
                parsedAddr = HaiwellAddress.Parse(address, SlaveId);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsedAddr.ModbusAddress + values.Length - 1 > ushort.MaxValue)
            {
                return PlcResult.Fail("Write range exceeds maximum Modbus register address (65535).", PlcErrorCode.InvalidQuantity);
            }

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            await IoLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                int offset = 0;
                while (offset < values.Length)
                {
                    int chunkWords = values.Length - offset;
                    if (chunkWords > MaxWordChunkSize)
                    {
                        chunkWords = MaxWordChunkSize;
                    }

                    ushort chunkAddress = (ushort)(parsedAddr.ModbusAddress + offset);
                    if (chunkWords == 1)
                    {
                        ushort singleValue = values[offset];
                        PlcResult<byte[]> singleRes = await SendWriteWithAutoReconnectAsync(
                            transactionId => HaiwellModbusProtocol.BuildWriteSingleRegisterRequest(
                                TransportType,
                                transactionId,
                                station,
                                chunkAddress,
                                singleValue),
                            station,
                            0x06).ConfigureAwait(false);
                        if (!singleRes.IsSuccess)
                        {
                            return PlcResult.Fail(singleRes.ErrorMessage, singleRes.ErrorCode);
                        }
                    }
                    else
                    {
                        byte[] rawBytes = new byte[chunkWords * 2];
                        for (int i = 0; i < chunkWords; i++)
                        {
                            ushort wordValue = values[offset + i];
                            rawBytes[i * 2] = (byte)(wordValue >> 8);
                            rawBytes[(i * 2) + 1] = (byte)(wordValue & 0xFF);
                        }

                        PlcResult<byte[]> multiRes = await SendWriteWithAutoReconnectAsync(
                            transactionId => HaiwellModbusProtocol.BuildWriteMultipleRegistersRequest(
                                TransportType,
                                transactionId,
                                station,
                                chunkAddress,
                                rawBytes),
                            station,
                            0x10).ConfigureAwait(false);
                        if (!multiRes.IsSuccess)
                        {
                            return PlcResult.Fail(multiRes.ErrorMessage, multiRes.ErrorCode);
                        }
                    }

                    offset = offset + chunkWords;
                }

                return PlcResult.Ok();
            }
            finally
            {
                IoLock.Release();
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
            IoLock.Dispose();
            _disposed = true;
        }
    }
}
