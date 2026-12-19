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
        /// <summary>
        /// Synchronization lock object for synchronous operations.
        /// </summary>
        protected readonly object SyncLock = new object();

        /// <summary>
        /// Synchronization semaphore for asynchronous operations.
        /// </summary>
        protected readonly SemaphoreSlim AsyncLock = new SemaphoreSlim(1, 1);

        private int _transactionIdCounter = 0;

        /// <summary>
        /// Communication transport media used by this client (TCP, UDP, or Serial RTU).
        /// </summary>
        public abstract HaiwellTransportType TransportType { get; }

        /// <summary>
        /// Initializes default Haiwell PLC settings matching Weintek driver (Endian = CDAB, AutoReconnect = false).
        /// </summary>
        protected NWHaiwellBase()
        {
            ByteOrder = EndianFormat.CDAB;
            AutoReconnect = false;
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
            lock (SyncLock)
            {
                if (IsConnected)
                {
                    return PlcResult.Ok();
                }
                return ConnectCore();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> ConnectAsync()
        {
            await AsyncLock.WaitAsync().ConfigureAwait(false);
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
                AsyncLock.Release();
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            lock (SyncLock)
            {
                DisconnectCore();
            }
        }

        /// <inheritdoc/>
        public override async Task DisconnectAsync()
        {
            await AsyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                AsyncLock.Release();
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

            lock (SyncLock)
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

            await AsyncLock.WaitAsync().ConfigureAwait(false);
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
                AsyncLock.Release();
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

            lock (SyncLock)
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

            await AsyncLock.WaitAsync().ConfigureAwait(false);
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
                AsyncLock.Release();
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

            lock (SyncLock)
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

            await AsyncLock.WaitAsync().ConfigureAwait(false);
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
                AsyncLock.Release();
            }
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            PlcResult<byte[]> rawRes = Read(address, quantity, slaveId);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            byte[] data = rawRes.Data;
            if (data == null || data.Length < quantity * 2)
            {
                return PlcResult.Fail<ushort[]>("Insufficient word bytes returned from Haiwell PLC.");
            }

            ushort[] words = new ushort[quantity];
            for (int i = 0; i < quantity; i++)
            {
                words[i] = (ushort)((data[i * 2] << 8) | data[(i * 2) + 1]);
            }

            return PlcResult.Ok(words);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            PlcResult<byte[]> rawRes = await ReadAsync(address, quantity, slaveId).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            byte[] data = rawRes.Data;
            if (data == null || data.Length < quantity * 2)
            {
                return PlcResult.Fail<ushort[]>("Insufficient word bytes returned from Haiwell PLC.");
            }

            ushort[] words = new ushort[quantity];
            for (int i = 0; i < quantity; i++)
            {
                words[i] = (ushort)((data[i * 2] << 8) | data[(i * 2) + 1]);
            }

            return PlcResult.Ok(words);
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

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            lock (SyncLock)
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = ConnectCore();
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                if (values.Length == 1)
                {
                    PlcResult<byte[]> singleRes = SendWriteWithAutoReconnect(
                        transactionId => HaiwellModbusProtocol.BuildWriteSingleRegisterRequest(
                            TransportType,
                            transactionId,
                            station,
                            parsedAddr.ModbusAddress,
                            values[0]),
                        station,
                        0x06);
                    if (!singleRes.IsSuccess)
                    {
                        return PlcResult.Fail(singleRes.ErrorMessage, singleRes.ErrorCode);
                    }

                    return PlcResult.Ok();
                }
                else
                {
                    byte[] rawBytes = new byte[values.Length * 2];
                    for (int i = 0; i < values.Length; i++)
                    {
                        rawBytes[i * 2] = (byte)(values[i] >> 8);
                        rawBytes[(i * 2) + 1] = (byte)(values[i] & 0xFF);
                    }

                    PlcResult<byte[]> multiRes = SendWriteWithAutoReconnect(
                        transactionId => HaiwellModbusProtocol.BuildWriteMultipleRegistersRequest(
                            TransportType,
                            transactionId,
                            station,
                            parsedAddr.ModbusAddress,
                            rawBytes),
                        station,
                        0x10);
                    if (!multiRes.IsSuccess)
                    {
                        return PlcResult.Fail(multiRes.ErrorMessage, multiRes.ErrorCode);
                    }

                    return PlcResult.Ok();
                }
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

            byte station = ResolveEffectiveStation(parsedAddr, slaveId);

            await AsyncLock.WaitAsync().ConfigureAwait(false);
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

                if (values.Length == 1)
                {
                    PlcResult<byte[]> singleRes = await SendWriteWithAutoReconnectAsync(
                        transactionId => HaiwellModbusProtocol.BuildWriteSingleRegisterRequest(
                            TransportType,
                            transactionId,
                            station,
                            parsedAddr.ModbusAddress,
                            values[0]),
                        station,
                        0x06).ConfigureAwait(false);
                    if (!singleRes.IsSuccess)
                    {
                        return PlcResult.Fail(singleRes.ErrorMessage, singleRes.ErrorCode);
                    }

                    return PlcResult.Ok();
                }
                else
                {
                    byte[] rawBytes = new byte[values.Length * 2];
                    for (int i = 0; i < values.Length; i++)
                    {
                        rawBytes[i * 2] = (byte)(values[i] >> 8);
                        rawBytes[(i * 2) + 1] = (byte)(values[i] & 0xFF);
                    }

                    PlcResult<byte[]> multiRes = await SendWriteWithAutoReconnectAsync(
                        transactionId => HaiwellModbusProtocol.BuildWriteMultipleRegistersRequest(
                            TransportType,
                            transactionId,
                            station,
                            parsedAddr.ModbusAddress,
                            rawBytes),
                        station,
                        0x10).ConfigureAwait(false);
                    if (!multiRes.IsSuccess)
                    {
                        return PlcResult.Fail(multiRes.ErrorMessage, multiRes.ErrorCode);
                    }

                    return PlcResult.Ok();
                }
            }
            finally
            {
                AsyncLock.Release();
            }
        }

        #endregion

        /// <inheritdoc/>
        public override void Dispose()
        {
            Disconnect();
            AsyncLock.Dispose();
        }
    }

    /// <summary>
    /// Ethernet communication client (TCP and UDP) for Haiwell PLC (Cloud, AT, BT, HT, FT Series).
    /// </summary>
    public class NWHaiwellEthernet : NWHaiwellBase
    {
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private UdpClient? _udpClient;
        private IPEndPoint? _remoteEndPoint;

        /// <summary>
        /// Haiwell PLC IP address (Default: "192.168.1.111").
        /// </summary>
        public string IpAddress { get; set; }

        /// <summary>
        /// Ethernet communication port (Default: 502).
        /// </summary>
        public int Port { get; set; }

        /// <summary>
        /// Indicates whether UDP mode is used (Default: false / TCP).
        /// </summary>
        public bool IsUdp { get; set; }

        /// <inheritdoc/>
        public override HaiwellTransportType TransportType
        {
            get
            {
                if (IsUdp)
                {
                    return HaiwellTransportType.Udp;
                }
                else
                {
                    return HaiwellTransportType.Tcp;
                }
            }
        }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                if (IsUdp)
                {
                    if (_udpClient != null)
                    {
                        return true;
                    }
                    return false;
                }
                else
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
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWHaiwellEthernet"/>.
        /// </summary>
        public NWHaiwellEthernet(
            string ipAddress = "192.168.1.111",
            int port = 502,
            byte stationId = 1,
            bool isUdp = false,
            bool autoReconnect = false)
        {
            IpAddress = ipAddress;
            Port = port;
            SlaveId = stationId;
            IsUdp = isUdp;
            AutoReconnect = autoReconnect;
        }

        /// <inheritdoc/>
        protected override PlcResult ConnectCore()
        {
            try
            {
                DisconnectCore();

                if (IsUdp)
                {
                    IPAddress? ip;
                    if (!IPAddress.TryParse(IpAddress, out ip))
                    {
                        return PlcResult.Fail("Invalid IP address: " + IpAddress, PlcErrorCode.ConnectionFailed);
                    }

                    _remoteEndPoint = new IPEndPoint(ip, Port);
                    UdpClient client = new UdpClient();
                    client.Client.ReceiveTimeout = ReceiveTimeout;
                    client.Client.SendTimeout = ReceiveTimeout;
                    client.Connect(_remoteEndPoint);

                    _udpClient = client;
                    return PlcResult.Ok();
                }
                else
                {
                    TcpClient client = new TcpClient();
                    IAsyncResult ar = client.BeginConnect(IpAddress, Port, null, null);
                    bool success = ar.AsyncWaitHandle.WaitOne(ConnectTimeout);

                    if (!success)
                    {
                        client.Close();
                        return PlcResult.Fail("Connection to Haiwell PLC at " + IpAddress + ":" + Port + " timed out after " + ConnectTimeout + " ms.", PlcErrorCode.ConnectionTimeout);
                    }

                    client.EndConnect(ar);
                    client.ReceiveTimeout = ReceiveTimeout;
                    client.SendTimeout = ReceiveTimeout;

                    _tcpClient = client;
                    _networkStream = client.GetStream();

                    return PlcResult.Ok();
                }
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail("Failed to connect to Haiwell PLC at " + IpAddress + ":" + Port + ": " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        protected override async Task<PlcResult> ConnectCoreAsync()
        {
            try
            {
                await DisconnectCoreAsync().ConfigureAwait(false);

                if (IsUdp)
                {
                    return ConnectCore();
                }
                else
                {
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
                        return PlcResult.Fail("Connection to Haiwell PLC at " + IpAddress + ":" + Port + " timed out after " + ConnectTimeout + " ms.", PlcErrorCode.ConnectionTimeout);
                    }
                    await connectTask.ConfigureAwait(false);
#endif
                    _tcpClient = client;
                    _networkStream = client.GetStream();

                    return PlcResult.Ok();
                }
            }
            catch (Exception ex)
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                return PlcResult.Fail("Failed to connect to Haiwell PLC at " + IpAddress + ":" + Port + ": " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        protected override PlcResult DisconnectCore()
        {
            if (_networkStream != null)
            {
                try
                {
                    _networkStream.Dispose();
                }
                catch
                {
                }
                _networkStream = null;
            }

            if (_tcpClient != null)
            {
                try
                {
                    _tcpClient.Close();
                }
                catch
                {
                }
                _tcpClient = null;
            }

            if (_udpClient != null)
            {
                try
                {
                    _udpClient.Close();
                }
                catch
                {
                }
                _udpClient = null;
            }

            _remoteEndPoint = null;
            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        protected override Task<PlcResult> DisconnectCoreAsync()
        {
            return Task.FromResult(DisconnectCore());
        }

        /// <inheritdoc/>
        protected override PlcResult<byte[]> SendAndReceive(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode)
        {
            if (IsUdp)
            {
                if (_udpClient == null || _remoteEndPoint == null)
                {
                    return PlcResult.Fail<byte[]>("UDP client is not initialized.", PlcErrorCode.NotConnected);
                }

                try
                {
                    _udpClient.Send(requestFrame, requestFrame.Length);

                    IPEndPoint fromEp = new IPEndPoint(IPAddress.Any, 0);
                    byte[] responseBytes = _udpClient.Receive(ref fromEp);

                    if (responseBytes == null || responseBytes.Length == 0)
                    {
                        return PlcResult.Fail<byte[]>("Received empty UDP response.", PlcErrorCode.ReceiveTimeout);
                    }

                    return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.Udp, responseBytes, responseBytes.Length, transactionId, stationId, expectedFunctionCode);
                }
                catch (SocketException sex)
                {
                    if (sex.SocketErrorCode == SocketError.TimedOut)
                    {
                        return PlcResult.Fail<byte[]>("UDP communication timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
                    }
                    DisconnectCore();
                    return PlcResult.Fail<byte[]>("Socket error: " + sex.Message, (int)sex.SocketErrorCode);
                }
                catch (Exception ex)
                {
                    DisconnectCore();
                    return PlcResult.Fail<byte[]>("UDP communication error: " + ex.Message, PlcErrorCode.CommunicationError);
                }
            }
            else
            {
                if (_networkStream == null || !IsConnected)
                {
                    return PlcResult.Fail<byte[]>("Client is not connected to Haiwell PLC.", PlcErrorCode.NotConnected);
                }

                try
                {
                    while (_networkStream.DataAvailable)
                    {
                        _networkStream.ReadByte();
                    }

                    _networkStream.Write(requestFrame, 0, requestFrame.Length);
                    _networkStream.Flush();

                    byte[] headerBuffer = new byte[7];
                    int headerRead = ReadExactBytes(_networkStream, headerBuffer, 0, 7);
                    if (headerRead < 7)
                    {
                        DisconnectCore();
                        return PlcResult.Fail<byte[]>("Failed to read MBAP header from Haiwell PLC. Connection dropped.", PlcErrorCode.ConnectionLost);
                    }

                    ushort mbapLength = (ushort)((headerBuffer[4] << 8) | headerBuffer[5]);
                    if (mbapLength <= 1)
                    {
                        return PlcResult.Fail<byte[]>("Invalid MBAP length reported: " + mbapLength, PlcErrorCode.InvalidResponse);
                    }

                    int remainingPduLength = mbapLength - 1;
                    byte[] fullBuffer = new byte[7 + remainingPduLength];
                    Array.Copy(headerBuffer, 0, fullBuffer, 0, 7);

                    int pduRead = ReadExactBytes(_networkStream, fullBuffer, 7, remainingPduLength);
                    if (pduRead < remainingPduLength)
                    {
                        DisconnectCore();
                        return PlcResult.Fail<byte[]>("Truncated PDU received from Haiwell PLC.", PlcErrorCode.ConnectionLost);
                    }

                    return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.Tcp, fullBuffer, fullBuffer.Length, transactionId, stationId, expectedFunctionCode);
                }
                catch (Exception ex)
                {
                    DisconnectCore();
                    return PlcResult.Fail<byte[]>("Communication error: " + ex.Message, PlcErrorCode.CommunicationError);
                }
            }
        }

        /// <inheritdoc/>
        protected override async Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode)
        {
            if (IsUdp)
            {
                if (_udpClient == null || _remoteEndPoint == null)
                {
                    return PlcResult.Fail<byte[]>("UDP client is not initialized.", PlcErrorCode.NotConnected);
                }

                try
                {
#if NET6_0_OR_GREATER
                    await _udpClient.SendAsync(requestFrame).ConfigureAwait(false);
#else
                    await _udpClient.SendAsync(requestFrame, requestFrame.Length).ConfigureAwait(false);
#endif
                    Task<UdpReceiveResult> receiveTask = _udpClient.ReceiveAsync();
                    Task completed = await Task.WhenAny(receiveTask, Task.Delay(ReceiveTimeout)).ConfigureAwait(false);

                    if (completed != receiveTask)
                    {
                        return PlcResult.Fail<byte[]>("UDP communication timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
                    }

                    UdpReceiveResult result = await receiveTask.ConfigureAwait(false);
                    byte[] responseBytes = result.Buffer;

                    if (responseBytes == null || responseBytes.Length == 0)
                    {
                        return PlcResult.Fail<byte[]>("Received empty UDP response.", PlcErrorCode.ReceiveTimeout);
                    }

                    return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.Udp, responseBytes, responseBytes.Length, transactionId, stationId, expectedFunctionCode);
                }
                catch (Exception ex)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                    return PlcResult.Fail<byte[]>("UDP communication error: " + ex.Message, PlcErrorCode.CommunicationError);
                }
            }
            else
            {
                if (_networkStream == null || !IsConnected)
                {
                    return PlcResult.Fail<byte[]>("Client is not connected to Haiwell PLC.", PlcErrorCode.NotConnected);
                }

                try
                {
                    while (_networkStream.DataAvailable)
                    {
                        _networkStream.ReadByte();
                    }

                    await _networkStream.WriteAsync(requestFrame, 0, requestFrame.Length).ConfigureAwait(false);
                    await _networkStream.FlushAsync().ConfigureAwait(false);

                    byte[] headerBuffer = new byte[7];
                    int headerRead = await ReadExactBytesAsync(_networkStream, headerBuffer, 0, 7).ConfigureAwait(false);
                    if (headerRead < 7)
                    {
                        await DisconnectCoreAsync().ConfigureAwait(false);
                        return PlcResult.Fail<byte[]>("Failed to read MBAP header from Haiwell PLC. Connection dropped.", PlcErrorCode.ConnectionLost);
                    }

                    ushort mbapLength = (ushort)((headerBuffer[4] << 8) | headerBuffer[5]);
                    if (mbapLength <= 1)
                    {
                        return PlcResult.Fail<byte[]>("Invalid MBAP length reported: " + mbapLength, PlcErrorCode.InvalidResponse);
                    }

                    int remainingPduLength = mbapLength - 1;
                    byte[] fullBuffer = new byte[7 + remainingPduLength];
                    Array.Copy(headerBuffer, 0, fullBuffer, 0, 7);

                    int pduRead = await ReadExactBytesAsync(_networkStream, fullBuffer, 7, remainingPduLength).ConfigureAwait(false);
                    if (pduRead < remainingPduLength)
                    {
                        await DisconnectCoreAsync().ConfigureAwait(false);
                        return PlcResult.Fail<byte[]>("Truncated PDU received from Haiwell PLC.", PlcErrorCode.ConnectionLost);
                    }

                    return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.Tcp, fullBuffer, fullBuffer.Length, transactionId, stationId, expectedFunctionCode);
                }
                catch (Exception ex)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                    return PlcResult.Fail<byte[]>("Communication error: " + ex.Message, PlcErrorCode.CommunicationError);
                }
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
                total += read;
            }
            return total;
        }

        private static async Task<int> ReadExactBytesAsync(NetworkStream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = await stream.ReadAsync(buffer, offset + total, count - total).ConfigureAwait(false);
                if (read <= 0)
                {
                    break;
                }
                total += read;
            }
            return total;
        }
    }

    /// <summary>
    /// Haiwell PLC communication client using Modbus TCP over Ethernet (Default Port: 502).
    /// </summary>
    public class NWHaiwellTcp : NWHaiwellEthernet
    {
        /// <summary>
        /// Initializes a new instance of <see cref="NWHaiwellTcp"/>.
        /// </summary>
        public NWHaiwellTcp(string ipAddress = "192.168.1.111", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, isUdp: false, autoReconnect: autoReconnect)
        {
        }
    }

    /// <summary>
    /// Haiwell PLC communication client using Modbus UDP over Ethernet (Default Port: 502).
    /// </summary>
    public class NWHaiwellUdp : NWHaiwellEthernet
    {
        /// <summary>
        /// Initializes a new instance of <see cref="NWHaiwellUdp"/>.
        /// </summary>
        public NWHaiwellUdp(string ipAddress = "192.168.1.111", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, isUdp: true, autoReconnect: autoReconnect)
        {
        }
    }

    /// <summary>
    /// Serial RS-232 / RS-485 communication client for Haiwell PLC using Modbus RTU (Default: 19200, 8, None, 2).
    /// </summary>
    public class NWHaiwellSerial : NWHaiwellBase
    {
        private SerialPort? _serialPort;

        /// <summary>
        /// Serial COM port name (e.g., "COM1", "COM3").
        /// </summary>
        public string PortName { get; set; }

        /// <summary>
        /// Serial baud rate (Default: 19200).
        /// </summary>
        public int BaudRate { get; set; }

        /// <summary>
        /// Parity scheme (Default: Parity.None).
        /// </summary>
        public Parity Parity { get; set; }

        /// <summary>
        /// Number of data bits (Default: 8).
        /// </summary>
        public int DataBits { get; set; }

        /// <summary>
        /// Number of stop bits (Default: StopBits.Two).
        /// </summary>
        public StopBits StopBits { get; set; }

        /// <inheritdoc/>
        public override HaiwellTransportType TransportType
        {
            get
            {
                return HaiwellTransportType.SerialRtu;
            }
        }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                if (_serialPort == null)
                {
                    return false;
                }
                return _serialPort.IsOpen;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWHaiwellSerial"/>.
        /// </summary>
        public NWHaiwellSerial(
            string portName = "COM1",
            int baudRate = 19200,
            byte stationId = 1,
            Parity parity = Parity.None,
            int dataBits = 8,
            StopBits stopBits = StopBits.Two,
            bool autoReconnect = false)
        {
            PortName = portName;
            BaudRate = baudRate;
            SlaveId = stationId;
            Parity = parity;
            DataBits = dataBits;
            StopBits = stopBits;
            AutoReconnect = autoReconnect;
        }

        /// <inheritdoc/>
        protected override PlcResult ConnectCore()
        {
            try
            {
                DisconnectCore();

                SerialPort port = new SerialPort(PortName, BaudRate, Parity, DataBits, StopBits);
                port.ReadTimeout = ReceiveTimeout;
                port.WriteTimeout = ReceiveTimeout;
                port.Open();

                _serialPort = port;
                return PlcResult.Ok();
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail("Failed to open serial port " + PortName + ": " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        protected override Task<PlcResult> ConnectCoreAsync()
        {
            return Task.Run(() => ConnectCore());
        }

        /// <inheritdoc/>
        protected override PlcResult DisconnectCore()
        {
            if (_serialPort != null)
            {
                try
                {
                    if (_serialPort.IsOpen)
                    {
                        _serialPort.Close();
                    }
                    _serialPort.Dispose();
                }
                catch
                {
                }
                _serialPort = null;
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        protected override Task<PlcResult> DisconnectCoreAsync()
        {
            return Task.FromResult(DisconnectCore());
        }

        /// <inheritdoc/>
        protected override PlcResult<byte[]> SendAndReceive(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode)
        {
            if (_serialPort == null || !_serialPort.IsOpen)
            {
                return PlcResult.Fail<byte[]>("Serial port " + PortName + " is not open.", PlcErrorCode.NotConnected);
            }

            try
            {
                _serialPort.DiscardInBuffer();
                _serialPort.DiscardOutBuffer();

                _serialPort.Write(requestFrame, 0, requestFrame.Length);

                byte[] header = new byte[2];
                int hRead = ReadExactSerialBytes(_serialPort, header, 0, 2);
                if (hRead < 2)
                {
                    return PlcResult.Fail<byte[]>("Timeout or insufficient response header from serial port.", PlcErrorCode.ReceiveTimeout);
                }

                byte respStation = header[0];
                byte respFunction = header[1];

                byte[] fullResponse;

                if (respFunction == (byte)(expectedFunctionCode + 0x80))
                {
                    byte[] rest = new byte[3];
                    int rRead = ReadExactSerialBytes(_serialPort, rest, 0, 3);
                    if (rRead < 3)
                    {
                        return PlcResult.Fail<byte[]>("Truncated exception frame from serial port.", PlcErrorCode.ConnectionLost);
                    }

                    fullResponse = new byte[5];
                    fullResponse[0] = respStation;
                    fullResponse[1] = respFunction;
                    Array.Copy(rest, 0, fullResponse, 2, 3);
                }
                else if (expectedFunctionCode <= 0x04)
                {
                    int byteCountByte = _serialPort.ReadByte();
                    if (byteCountByte < 0)
                    {
                        return PlcResult.Fail<byte[]>("Timeout reading byte count from serial port.", PlcErrorCode.ReceiveTimeout);
                    }
                    byte byteCount = (byte)byteCountByte;

                    int remainingBytes = byteCount + 2;
                    byte[] dataAndCrc = new byte[remainingBytes];
                    int dRead = ReadExactSerialBytes(_serialPort, dataAndCrc, 0, remainingBytes);
                    if (dRead < remainingBytes)
                    {
                        return PlcResult.Fail<byte[]>("Truncated payload from serial port.", PlcErrorCode.ConnectionLost);
                    }

                    fullResponse = new byte[3 + remainingBytes];
                    fullResponse[0] = respStation;
                    fullResponse[1] = respFunction;
                    fullResponse[2] = byteCount;
                    Array.Copy(dataAndCrc, 0, fullResponse, 3, remainingBytes);
                }
                else
                {
                    byte[] rest = new byte[6];
                    int rRead = ReadExactSerialBytes(_serialPort, rest, 0, 6);
                    if (rRead < 6)
                    {
                        return PlcResult.Fail<byte[]>("Truncated write confirmation frame from serial port.", PlcErrorCode.ConnectionLost);
                    }

                    fullResponse = new byte[8];
                    fullResponse[0] = respStation;
                    fullResponse[1] = respFunction;
                    Array.Copy(rest, 0, fullResponse, 2, 6);
                }

                return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.SerialRtu, fullResponse, fullResponse.Length, transactionId, stationId, expectedFunctionCode);
            }
            catch (TimeoutException)
            {
                return PlcResult.Fail<byte[]>("Serial communication timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail<byte[]>("Serial communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        /// <inheritdoc/>
        protected override Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode)
        {
            return Task.Run(() => SendAndReceive(requestFrame, transactionId, stationId, expectedFunctionCode));
        }

        private static int ReadExactSerialBytes(SerialPort port, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = port.Read(buffer, offset + total, count - total);
                if (read <= 0)
                {
                    break;
                }
                total += read;
            }
            return total;
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWHaiwellTcp"/>.
    /// </summary>
    public class HaiwellTcp : NWHaiwellTcp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="HaiwellTcp"/>.
        /// </summary>
        public HaiwellTcp(string ipAddress = "192.168.1.111", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWHaiwellUdp"/>.
    /// </summary>
    public class HaiwellUdp : NWHaiwellUdp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="HaiwellUdp"/>.
        /// </summary>
        public HaiwellUdp(string ipAddress = "192.168.1.111", int port = 502, byte stationId = 1, bool autoReconnect = false)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWHaiwellSerial"/>.
    /// </summary>
    public class HaiwellSerial : NWHaiwellSerial
    {
        /// <summary>
        /// Initializes a new instance of <see cref="HaiwellSerial"/>.
        /// </summary>
        public HaiwellSerial(
            string portName = "COM1",
            int baudRate = 19200,
            byte stationId = 1,
            Parity parity = Parity.None,
            int dataBits = 8,
            StopBits stopBits = StopBits.Two,
            bool autoReconnect = false)
            : base(portName, baudRate, stationId, parity, dataBits, stopBits, autoReconnect)
        {
        }
    }
}
