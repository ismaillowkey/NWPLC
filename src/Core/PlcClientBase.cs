using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NWPLC
{
    /// <summary>
    /// Abstract base class for all PLC clients in NWPLC.
    /// Implements full read and write operations for data types (Int16, UInt16, Int32, UInt32,
    /// Int64, UInt64, Float, Double, String, Bytes) both Single and Multiple (quantity),
    /// Synchronous and Asynchronous on top of ReadWords / WriteWords and ReadBool / WriteBool primitives.
    /// </summary>
    public abstract class PlcClientBase : IPlcClient
    {
        private const int ReconnectCooldownMs = 50;
        private long _lastTcpCloseUtcTicks;

        /// <summary>
        /// Indicates whether the connection to the PLC is currently active.
        /// </summary>
        public abstract bool IsConnected { get; }

        /// <summary>
        /// Alias for IsConnected for backward compatibility.
        /// </summary>
        public bool Connected
        {
            get
            {
                return IsConnected;
            }
        }

        /// <summary>
        /// Enables or disables automatic reconnection (Default: true).
        /// For multi-slave Modbus TCP/RTU-over-TCP gateways, timeouts on an individual offline slave
        /// do not tear down the shared gateway TCP socket while the TCP link itself remains connected.
        /// </summary>
        public bool AutoReconnect { get; set; } = true;

        /// <summary>
        /// Connection timeout in milliseconds (Default: 3000 ms).
        /// </summary>
        public int ConnectTimeout { get; set; } = 3000;

        /// <summary>
        /// Send and receive timeout in milliseconds (Default: 3000 ms).
        /// </summary>
        public int ReceiveTimeout { get; set; } = 3000;

        /// <summary>
        /// Byte and word ordering format for 32-bit and 64-bit data types.
        /// </summary>
        public virtual EndianFormat ByteOrder { get; set; } = EndianFormat.CDAB;

        /// <summary>
        /// Alias for ByteOrder for backward compatibility.
        /// </summary>
        public EndianFormat Endian
        {
            get
            {
                return ByteOrder;
            }
            set
            {
                ByteOrder = value;
            }
        }

        /// <summary>
        /// Default Slave ID / Unit ID / Station ID of the target device (Default: 1).
        /// </summary>
        public virtual byte SlaveId { get; set; } = 1;

        /// <summary>
        /// Alias for SlaveId (UnitId).
        /// </summary>
        public byte UnitId
        {
            get
            {
                return SlaveId;
            }
            set
            {
                SlaveId = value;
            }
        }

        /// <summary>
        /// Alias for SlaveId (StationId).
        /// </summary>
        public byte StationId
        {
            get
            {
                return SlaveId;
            }
            set
            {
                SlaveId = value;
            }
        }

        /// <summary>
        /// Gets the effective EndianFormat (uses optional method parameter if provided, otherwise ByteOrder property).
        /// </summary>
        protected EndianFormat GetEffectiveByteOrder(EndianFormat? byteOrder)
        {
            if (byteOrder.HasValue == true)
            {
                return byteOrder.Value;
            }
            else
            {
                return ByteOrder;
            }
        }

        /// <summary>
        /// Gets the effective Slave ID (uses method parameter if provided, or address string override, or default SlaveId).
        /// </summary>
        protected byte GetEffectiveSlaveId(byte? methodSlaveId, byte? addressSlaveId = null)
        {
            if (methodSlaveId.HasValue == true)
            {
                return methodSlaveId.Value;
            }
            else if (addressSlaveId.HasValue == true)
            {
                return addressSlaveId.Value;
            }
            else
            {
                return SlaveId;
            }
        }

        /// <summary>
        /// Alias for <see cref="GetEffectiveSlaveId"/>.
        /// </summary>
        protected byte ResolveSlaveId(byte? methodSlaveId, byte? addressSlaveId = null)
        {
            return GetEffectiveSlaveId(methodSlaveId, addressSlaveId);
        }

        /// <summary>
        /// Extracts Slave ID / Station ID prefix from address string (supports Weintek format "2#4x1" or "s=2;4x1").
        /// </summary>
        protected static string ExtractSlaveIdPrefix(string rawAddress, out byte? parsedSlaveId)
        {
            parsedSlaveId = null;
            if (string.IsNullOrWhiteSpace(rawAddress))
            {
                return string.Empty;
            }

            string clean = rawAddress.Trim();

            // Format "s=2;V100" or "station=2;V100"
            if (clean.StartsWith("s=", StringComparison.OrdinalIgnoreCase) ||
                clean.StartsWith("station=", StringComparison.OrdinalIgnoreCase))
            {
                int semiIdx = clean.IndexOf(';');
                if (semiIdx > 0)
                {
                    string prefixPart = clean.Substring(0, semiIdx);
                    int eqIdx = prefixPart.IndexOf('=');
                    if (eqIdx >= 0)
                    {
                        string numPart = prefixPart.Substring(eqIdx + 1).Trim();
                        byte stn;
                        if (byte.TryParse(numPart, out stn))
                        {
                            parsedSlaveId = stn;
                            return clean.Substring(semiIdx + 1).Trim();
                        }
                    }
                }
            }

            // Weintek format "2#4x1" or "2#D100"
            int hashIdx = clean.IndexOf('#');
            if (hashIdx > 0)
            {
                string stationPart = clean.Substring(0, hashIdx).Trim();
                byte stn;
                if (byte.TryParse(stationPart, out stn))
                {
                    parsedSlaveId = stn;
                    return clean.Substring(hashIdx + 1).Trim();
                }
            }

            return clean;
        }

        #region Abstract Primitives

        public abstract PlcResult Connect();
        public abstract Task<PlcResult> ConnectAsync();
        public abstract void Disconnect();

        public virtual Task DisconnectAsync()
        {
            Disconnect();
            return Task.CompletedTask;
        }

        public virtual PlcResult<bool> ReadBool(string address, byte? slaveId = null)
        {
            PlcResult<bool[]> res = ReadBool(address, 1, slaveId);
            if (!res.IsSuccess || res.Data == null || res.Data.Length == 0)
            {
                return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual async Task<PlcResult<bool>> ReadBoolAsync(string address, byte? slaveId = null)
        {
            PlcResult<bool[]> res = await ReadBoolAsync(address, 1, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess || res.Data == null || res.Data.Length == 0)
            {
                return PlcResult.Fail<bool>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public abstract PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null);
        public abstract Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null);

        public abstract PlcResult WriteBool(string address, bool value, byte? slaveId = null);
        public abstract Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null);

        public virtual PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be null or empty.");
            }
            if (values.Length == 1)
            {
                return WriteBool(address, values[0], slaveId);
            }
            return PlcResult.Fail("Batch WriteBool is not supported for address: " + address);
        }

        public virtual async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be null or empty.");
            }
            if (values.Length == 1)
            {
                return await WriteBoolAsync(address, values[0], slaveId).ConfigureAwait(false);
            }
            return PlcResult.Fail("Batch WriteBoolAsync is not supported for address: " + address);
        }

        public abstract PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null);
        public abstract Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null);

        public abstract PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null);
        public abstract Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null);

        #endregion

        #region 16-Bit Integer (Int16 & UInt16) Implementations

        public virtual PlcResult<short> ReadInt16(string address, byte? slaveId = null)
        {
            PlcResult<ushort[]> res = ReadWords(address, 1, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<short>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok((short)res.Data[0]);
        }

        public virtual async Task<PlcResult<short>> ReadInt16Async(string address, byte? slaveId = null)
        {
            PlcResult<ushort[]> res = await ReadWordsAsync(address, 1, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<short>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok((short)res.Data[0]);
        }

        public virtual PlcResult<short[]> ReadInt16(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new short[0]);
            }

            PlcResult<ushort[]> res = ReadWords(address, quantity, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<short[]>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(ByteTransformHelper.WordsToInt16Array(res.Data));
        }

        public virtual async Task<PlcResult<short[]>> ReadInt16Async(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new short[0]);
            }

            PlcResult<ushort[]> res = await ReadWordsAsync(address, quantity, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<short[]>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(ByteTransformHelper.WordsToInt16Array(res.Data));
        }

        public virtual PlcResult WriteInt16(string address, short value, byte? slaveId = null)
        {
            return WriteWords(address, new ushort[] { (ushort)value }, slaveId);
        }

        public virtual Task<PlcResult> WriteInt16Async(string address, short value, byte? slaveId = null)
        {
            return WriteWordsAsync(address, new ushort[] { (ushort)value }, slaveId);
        }

        public virtual PlcResult WriteInt16(string address, short[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }
            ushort[] words = ByteTransformHelper.Int16ArrayToWords(values);
            return WriteWords(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteInt16Async(string address, short[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return Task.FromResult(PlcResult.Fail("Values array cannot be null or empty."));
            }
            ushort[] words = ByteTransformHelper.Int16ArrayToWords(values);
            return WriteWordsAsync(address, words, slaveId);
        }

        public virtual PlcResult<ushort> ReadUInt16(string address, byte? slaveId = null)
        {
            PlcResult<ushort[]> res = ReadWords(address, 1, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ushort>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual async Task<PlcResult<ushort>> ReadUInt16Async(string address, byte? slaveId = null)
        {
            PlcResult<ushort[]> res = await ReadWordsAsync(address, 1, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ushort>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual PlcResult<ushort[]> ReadUInt16(string address, ushort quantity, byte? slaveId = null)
        {
            return ReadWords(address, quantity, slaveId);
        }

        public virtual Task<PlcResult<ushort[]>> ReadUInt16Async(string address, ushort quantity, byte? slaveId = null)
        {
            return ReadWordsAsync(address, quantity, slaveId);
        }

        public virtual PlcResult WriteUInt16(string address, ushort value, byte? slaveId = null)
        {
            return WriteWords(address, new ushort[] { value }, slaveId);
        }

        public virtual Task<PlcResult> WriteUInt16Async(string address, ushort value, byte? slaveId = null)
        {
            return WriteWordsAsync(address, new ushort[] { value }, slaveId);
        }

        public virtual PlcResult WriteUInt16(string address, ushort[] values, byte? slaveId = null)
        {
            return WriteWords(address, values, slaveId);
        }

        public virtual Task<PlcResult> WriteUInt16Async(string address, ushort[] values, byte? slaveId = null)
        {
            return WriteWordsAsync(address, values, slaveId);
        }

        #endregion

        #region 32-Bit Integer (Int32 & UInt32) Implementations

        public virtual PlcResult<int> ReadInt32(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<int[]> res = ReadInt32(address, 1, slaveId, byteOrder);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<int>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual async Task<PlcResult<int>> ReadInt32Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<int[]> res = await ReadInt32Async(address, 1, slaveId, byteOrder).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<int>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual PlcResult<int[]> ReadInt32(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new int[0]);
            }

            ushort wordCount = (ushort)(quantity * 2);
            PlcResult<ushort[]> res = ReadWords(address, wordCount, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<int[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            int[] values = ByteTransformHelper.WordsToInt32Array(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual async Task<PlcResult<int[]>> ReadInt32Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new int[0]);
            }

            ushort wordCount = (ushort)(quantity * 2);
            PlcResult<ushort[]> res = await ReadWordsAsync(address, wordCount, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<int[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            int[] values = ByteTransformHelper.WordsToInt32Array(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual PlcResult WriteInt32(string address, int value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteInt32(address, new int[] { value }, slaveId, byteOrder);
        }

        public virtual Task<PlcResult> WriteInt32Async(string address, int value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteInt32Async(address, new int[] { value }, slaveId, byteOrder);
        }

        public virtual PlcResult WriteInt32(string address, int[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.Int32ArrayToWords(values, fmt);
            return WriteWords(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteInt32Async(string address, int[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return Task.FromResult(PlcResult.Fail("Values array cannot be null or empty."));
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.Int32ArrayToWords(values, fmt);
            return WriteWordsAsync(address, words, slaveId);
        }

        public virtual PlcResult<uint> ReadUInt32(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<uint[]> res = ReadUInt32(address, 1, slaveId, byteOrder);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<uint>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual async Task<PlcResult<uint>> ReadUInt32Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<uint[]> res = await ReadUInt32Async(address, 1, slaveId, byteOrder).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<uint>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual PlcResult<uint[]> ReadUInt32(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new uint[0]);
            }

            ushort wordCount = (ushort)(quantity * 2);
            PlcResult<ushort[]> res = ReadWords(address, wordCount, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<uint[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            uint[] values = ByteTransformHelper.WordsToUInt32Array(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual async Task<PlcResult<uint[]>> ReadUInt32Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new uint[0]);
            }

            ushort wordCount = (ushort)(quantity * 2);
            PlcResult<ushort[]> res = await ReadWordsAsync(address, wordCount, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<uint[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            uint[] values = ByteTransformHelper.WordsToUInt32Array(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual PlcResult WriteUInt32(string address, uint value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteUInt32(address, new uint[] { value }, slaveId, byteOrder);
        }

        public virtual Task<PlcResult> WriteUInt32Async(string address, uint value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteUInt32Async(address, new uint[] { value }, slaveId, byteOrder);
        }

        public virtual PlcResult WriteUInt32(string address, uint[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.UInt32ArrayToWords(values, fmt);
            return WriteWords(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteUInt32Async(string address, uint[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return Task.FromResult(PlcResult.Fail("Values array cannot be null or empty."));
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.UInt32ArrayToWords(values, fmt);
            return WriteWordsAsync(address, words, slaveId);
        }

        #endregion

        #region 64-Bit Integer (Int64 & UInt64) Implementations

        public virtual PlcResult<long> ReadInt64(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<long[]> res = ReadInt64(address, 1, slaveId, byteOrder);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<long>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual async Task<PlcResult<long>> ReadInt64Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<long[]> res = await ReadInt64Async(address, 1, slaveId, byteOrder).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<long>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual PlcResult<long[]> ReadInt64(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new long[0]);
            }

            ushort wordCount = (ushort)(quantity * 4);
            PlcResult<ushort[]> res = ReadWords(address, wordCount, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<long[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            long[] values = ByteTransformHelper.WordsToInt64Array(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual async Task<PlcResult<long[]>> ReadInt64Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new long[0]);
            }

            ushort wordCount = (ushort)(quantity * 4);
            PlcResult<ushort[]> res = await ReadWordsAsync(address, wordCount, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<long[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            long[] values = ByteTransformHelper.WordsToInt64Array(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual PlcResult WriteInt64(string address, long value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteInt64(address, new long[] { value }, slaveId, byteOrder);
        }

        public virtual Task<PlcResult> WriteInt64Async(string address, long value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteInt64Async(address, new long[] { value }, slaveId, byteOrder);
        }

        public virtual PlcResult WriteInt64(string address, long[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.Int64ArrayToWords(values, fmt);
            return WriteWords(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteInt64Async(string address, long[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return Task.FromResult(PlcResult.Fail("Values array cannot be null or empty."));
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.Int64ArrayToWords(values, fmt);
            return WriteWordsAsync(address, words, slaveId);
        }

        public virtual PlcResult<ulong> ReadUInt64(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<ulong[]> res = ReadUInt64(address, 1, slaveId, byteOrder);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ulong>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual async Task<PlcResult<ulong>> ReadUInt64Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<ulong[]> res = await ReadUInt64Async(address, 1, slaveId, byteOrder).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ulong>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual PlcResult<ulong[]> ReadUInt64(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new ulong[0]);
            }

            ushort wordCount = (ushort)(quantity * 4);
            PlcResult<ushort[]> res = ReadWords(address, wordCount, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ulong[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ulong[] values = ByteTransformHelper.WordsToUInt64Array(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual async Task<PlcResult<ulong[]>> ReadUInt64Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new ulong[0]);
            }

            ushort wordCount = (ushort)(quantity * 4);
            PlcResult<ushort[]> res = await ReadWordsAsync(address, wordCount, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<ulong[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ulong[] values = ByteTransformHelper.WordsToUInt64Array(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual PlcResult WriteUInt64(string address, ulong value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteUInt64(address, new ulong[] { value }, slaveId, byteOrder);
        }

        public virtual Task<PlcResult> WriteUInt64Async(string address, ulong value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteUInt64Async(address, new ulong[] { value }, slaveId, byteOrder);
        }

        public virtual PlcResult WriteUInt64(string address, ulong[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.UInt64ArrayToWords(values, fmt);
            return WriteWords(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteUInt64Async(string address, ulong[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return Task.FromResult(PlcResult.Fail("Values array cannot be null or empty."));
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.UInt64ArrayToWords(values, fmt);
            return WriteWordsAsync(address, words, slaveId);
        }

        #endregion

        #region Floating-Point (Float & Double) Implementations

        public virtual PlcResult<float> ReadFloat(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<float[]> res = ReadFloat(address, 1, slaveId, byteOrder);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<float>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual async Task<PlcResult<float>> ReadFloatAsync(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<float[]> res = await ReadFloatAsync(address, 1, slaveId, byteOrder).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<float>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual PlcResult<float[]> ReadFloat(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new float[0]);
            }

            ushort wordCount = (ushort)(quantity * 2);
            PlcResult<ushort[]> res = ReadWords(address, wordCount, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<float[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            float[] values = ByteTransformHelper.WordsToFloatArray(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual async Task<PlcResult<float[]>> ReadFloatAsync(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new float[0]);
            }

            ushort wordCount = (ushort)(quantity * 2);
            PlcResult<ushort[]> res = await ReadWordsAsync(address, wordCount, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<float[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            float[] values = ByteTransformHelper.WordsToFloatArray(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual PlcResult WriteFloat(string address, float value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteFloat(address, new float[] { value }, slaveId, byteOrder);
        }

        public virtual Task<PlcResult> WriteFloatAsync(string address, float value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteFloatAsync(address, new float[] { value }, slaveId, byteOrder);
        }

        public virtual PlcResult WriteFloat(string address, float[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.FloatArrayToWords(values, fmt);
            return WriteWords(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteFloatAsync(string address, float[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return Task.FromResult(PlcResult.Fail("Values array cannot be null or empty."));
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.FloatArrayToWords(values, fmt);
            return WriteWordsAsync(address, words, slaveId);
        }

        public virtual PlcResult<double> ReadDouble(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<double[]> res = ReadDouble(address, 1, slaveId, byteOrder);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<double>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual async Task<PlcResult<double>> ReadDoubleAsync(string address, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            PlcResult<double[]> res = await ReadDoubleAsync(address, 1, slaveId, byteOrder).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<double>(res.ErrorMessage, res.ErrorCode);
            }
            return PlcResult.Ok(res.Data[0]);
        }

        public virtual PlcResult<double[]> ReadDouble(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new double[0]);
            }

            ushort wordCount = (ushort)(quantity * 4);
            PlcResult<ushort[]> res = ReadWords(address, wordCount, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<double[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            double[] values = ByteTransformHelper.WordsToDoubleArray(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual async Task<PlcResult<double[]>> ReadDoubleAsync(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Ok(new double[0]);
            }

            ushort wordCount = (ushort)(quantity * 4);
            PlcResult<ushort[]> res = await ReadWordsAsync(address, wordCount, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<double[]>(res.ErrorMessage, res.ErrorCode);
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            double[] values = ByteTransformHelper.WordsToDoubleArray(res.Data, fmt);
            return PlcResult.Ok(values);
        }

        public virtual PlcResult WriteDouble(string address, double value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteDouble(address, new double[] { value }, slaveId, byteOrder);
        }

        public virtual Task<PlcResult> WriteDoubleAsync(string address, double value, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            return WriteDoubleAsync(address, new double[] { value }, slaveId, byteOrder);
        }

        public virtual PlcResult WriteDouble(string address, double[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.DoubleArrayToWords(values, fmt);
            return WriteWords(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteDoubleAsync(string address, double[] values, byte? slaveId = null, EndianFormat? byteOrder = null)
        {
            if (values == null || values.Length == 0)
            {
                return Task.FromResult(PlcResult.Fail("Values array cannot be null or empty."));
            }

            EndianFormat fmt = GetEffectiveByteOrder(byteOrder);
            ushort[] words = ByteTransformHelper.DoubleArrayToWords(values, fmt);
            return WriteWordsAsync(address, words, slaveId);
        }

        #endregion

        #region String & Raw Bytes Implementations

        public virtual PlcResult<string> ReadString(string address, ushort length, byte? slaveId = null, Encoding? encoding = null)
        {
            return ReadString(address, length, StringDataFormat.OneRegisterIs1Character, slaveId, encoding);
        }

        public virtual PlcResult<string> ReadString(string address, ushort length, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null)
        {
            if (length == 0)
            {
                return PlcResult<string>.Ok(string.Empty);
            }

            PlcResult<ushort[]> res = ReadWords(address, length, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<string>(res.ErrorMessage, res.ErrorCode);
            }

            string text = ByteTransformHelper.WordsToString(res.Data, dataFormat, encoding);
            return PlcResult<string>.Ok(text);
        }

        public virtual Task<PlcResult<string>> ReadStringAsync(string address, ushort length, byte? slaveId = null, Encoding? encoding = null)
        {
            return ReadStringAsync(address, length, StringDataFormat.OneRegisterIs1Character, slaveId, encoding);
        }

        public virtual async Task<PlcResult<string>> ReadStringAsync(string address, ushort length, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null)
        {
            if (length == 0)
            {
                return PlcResult<string>.Ok(string.Empty);
            }

            PlcResult<ushort[]> res = await ReadWordsAsync(address, length, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<string>(res.ErrorMessage, res.ErrorCode);
            }

            string text = ByteTransformHelper.WordsToString(res.Data, dataFormat, encoding);
            return PlcResult<string>.Ok(text);
        }

        public virtual PlcResult WriteString(string address, string value, byte? slaveId = null, Encoding? encoding = null)
        {
            // No explicit length: the text itself defines the area (1 register = 2 characters non-swap).
            ushort[] words = ByteTransformHelper.StringToWords(value, encoding);
            return WriteWords(address, words, slaveId);
        }

        public virtual PlcResult WriteString(string address, string value, ushort characterLength, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null)
        {
            if (characterLength == 0)
            {
                return PlcResult.Fail("Character length must be greater than zero.");
            }

            ushort[] words = ByteTransformHelper.StringToWords(value, characterLength, dataFormat, encoding);
            return WriteWords(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteStringAsync(string address, string value, byte? slaveId = null, Encoding? encoding = null)
        {
            // No explicit length: the text itself defines the area (1 register = 2 characters non-swap).
            ushort[] words = ByteTransformHelper.StringToWords(value, encoding);
            return WriteWordsAsync(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteStringAsync(string address, string value, ushort characterLength, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null)
        {
            if (characterLength == 0)
            {
                return Task.FromResult(PlcResult.Fail("Character length must be greater than zero."));
            }

            ushort[] words = ByteTransformHelper.StringToWords(value, characterLength, dataFormat, encoding);
            return WriteWordsAsync(address, words, slaveId);
        }

        public virtual PlcResult<byte[]> ReadBytes(string address, ushort byteCount, byte? slaveId = null)
        {
            if (byteCount == 0)
            {
                return PlcResult.Ok(new byte[0]);
            }

            ushort wordCount = (ushort)((byteCount + 1) / 2);
            PlcResult<ushort[]> res = ReadWords(address, wordCount, slaveId);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<byte[]>(res.ErrorMessage, res.ErrorCode);
            }

            byte[] raw = ByteTransformHelper.WordsToRawBytes(res.Data);
            if (raw.Length == byteCount)
            {
                return PlcResult.Ok(raw);
            }

            byte[] trimmed = new byte[byteCount];
            Array.Copy(raw, 0, trimmed, 0, byteCount);
            return PlcResult.Ok(trimmed);
        }

        public virtual async Task<PlcResult<byte[]>> ReadBytesAsync(string address, ushort byteCount, byte? slaveId = null)
        {
            if (byteCount == 0)
            {
                return PlcResult.Ok(new byte[0]);
            }

            ushort wordCount = (ushort)((byteCount + 1) / 2);
            PlcResult<ushort[]> res = await ReadWordsAsync(address, wordCount, slaveId).ConfigureAwait(false);
            if (!res.IsSuccess)
            {
                return PlcResult.Fail<byte[]>(res.ErrorMessage, res.ErrorCode);
            }

            byte[] raw = ByteTransformHelper.WordsToRawBytes(res.Data);
            if (raw.Length == byteCount)
            {
                return PlcResult.Ok(raw);
            }

            byte[] trimmed = new byte[byteCount];
            Array.Copy(raw, 0, trimmed, 0, byteCount);
            return PlcResult.Ok(trimmed);
        }

        public virtual PlcResult WriteBytes(string address, byte[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Byte array cannot be null or empty.");
            }

            ushort[] words = ByteTransformHelper.RawBytesToWords(values);
            return WriteWords(address, words, slaveId);
        }

        public virtual Task<PlcResult> WriteBytesAsync(string address, byte[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return Task.FromResult(PlcResult.Fail("Byte array cannot be null or empty."));
            }

            ushort[] words = ByteTransformHelper.RawBytesToWords(values);
            return WriteWordsAsync(address, words, slaveId);
        }

        #endregion

        /// <summary>
        /// Cleanly shuts down and closes a TCP stream and client, recording the close timestamp
        /// so immediate reconnects wait briefly for the server to finish closing the old socket.
        /// </summary>
        protected bool CloseTcpTransport(ref TcpClient? tcpClient, ref NetworkStream? networkStream)
        {
            bool hadConnection = false;

            if (networkStream != null)
            {
                hadConnection = true;
                try
                {
                    networkStream.Close();
                    networkStream.Dispose();
                }
                catch
                {
                }
                networkStream = null;
            }

            if (tcpClient != null)
            {
                hadConnection = true;
                try
                {
                    if (tcpClient.Client != null)
                    {
                        tcpClient.Client.Shutdown(SocketShutdown.Both);
                    }
                }
                catch
                {
                }

                try
                {
                    tcpClient.Close();
                }
                catch
                {
                }
                tcpClient = null;
            }

            if (hadConnection)
            {
                Interlocked.Exchange(ref _lastTcpCloseUtcTicks, DateTime.UtcNow.Ticks);
            }

            return hadConnection;
        }

        /// <summary>
        /// Waits for any remaining reconnect cooldown after a TCP socket was just closed,
        /// preventing the server from seeing two concurrent client connections.
        /// </summary>
        protected void WaitReconnectCooldown()
        {
            int delayMs = GetRemainingReconnectCooldownMs();
            if (delayMs > 0)
            {
                Thread.Sleep(delayMs);
            }
        }

        /// <summary>
        /// Asynchronously waits for any remaining reconnect cooldown after a TCP socket was just closed.
        /// </summary>
        protected async Task WaitReconnectCooldownAsync()
        {
            int delayMs = GetRemainingReconnectCooldownMs();
            if (delayMs > 0)
            {
                await Task.Delay(delayMs).ConfigureAwait(false);
            }
        }

        private int GetRemainingReconnectCooldownMs()
        {
            long closedTicks = Interlocked.Read(ref _lastTcpCloseUtcTicks);
            if (closedTicks == 0)
            {
                return 0;
            }

            long elapsedTicks = DateTime.UtcNow.Ticks - closedTicks;
            if (elapsedTicks < 0)
            {
                return 0;
            }

            long elapsedMs = elapsedTicks / TimeSpan.TicksPerMillisecond;
            if (elapsedMs >= ReconnectCooldownMs)
            {
                return 0;
            }

            return (int)(ReconnectCooldownMs - elapsedMs);
        }

        public virtual void Dispose()
        {
            Disconnect();
        }
    }
}
