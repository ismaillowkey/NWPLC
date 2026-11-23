using System;
using System.Text;
using System.Threading.Tasks;

namespace NWPLC
{
    /// <summary>
    /// Standard interface contract for all PLC and Modbus communication in NWPLC.
    /// Supports Single and Multiple (quantity) read and write operations, Synchronous and Asynchronous,
    /// as well as optional Slave ID / Station ID selection on each method call.
    /// </summary>
    public interface IPlcClient : IDisposable
    {
        /// <summary>
        /// Indicates whether the connection to the PLC is currently active.
        /// </summary>
        bool IsConnected { get; }

        /// <summary>
        /// Alias for IsConnected for backward compatibility.
        /// </summary>
        bool Connected { get; }

        /// <summary>
        /// Enables or disables automatic reconnection when connection is lost (Default: false).
        /// </summary>
        bool AutoReconnect { get; set; }

        /// <summary>
        /// Connection timeout in milliseconds (Default: 3000 ms).
        /// </summary>
        int ConnectTimeout { get; set; }

        /// <summary>
        /// Send and receive timeout in milliseconds (Default: 3000 ms).
        /// </summary>
        int ReceiveTimeout { get; set; }

        /// <summary>
        /// Byte and word ordering format for 32-bit and 64-bit data types.
        /// </summary>
        EndianFormat ByteOrder { get; set; }

        /// <summary>
        /// Alias for ByteOrder for backward compatibility.
        /// </summary>
        EndianFormat Endian { get; set; }

        /// <summary>
        /// Default Slave ID / Unit ID / Station ID of the target device (Default: 1).
        /// </summary>
        byte SlaveId { get; set; }

        /// <summary>
        /// Opens connection to the PLC synchronously.
        /// </summary>
        PlcResult Connect();

        /// <summary>
        /// Opens connection to the PLC asynchronously.
        /// </summary>
        Task<PlcResult> ConnectAsync();

        /// <summary>
        /// Closes connection to the PLC synchronously.
        /// </summary>
        void Disconnect();

        /// <summary>
        /// Closes connection to the PLC asynchronously.
        /// </summary>
        Task DisconnectAsync();

        #region Boolean (Bit) Read & Write

        PlcResult<bool> ReadBool(string address, byte? slaveId = null);
        Task<PlcResult<bool>> ReadBoolAsync(string address, byte? slaveId = null);

        PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null);
        Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null);

        PlcResult WriteBool(string address, bool value, byte? slaveId = null);
        Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null);

        PlcResult WriteBool(string address, bool[] values, byte? slaveId = null);
        Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null);

        #endregion

        #region 16-Bit Integer (Int16 & UInt16) Read & Write

        PlcResult<short> ReadInt16(string address, byte? slaveId = null);
        Task<PlcResult<short>> ReadInt16Async(string address, byte? slaveId = null);

        PlcResult<short[]> ReadInt16(string address, ushort quantity, byte? slaveId = null);
        Task<PlcResult<short[]>> ReadInt16Async(string address, ushort quantity, byte? slaveId = null);

        PlcResult WriteInt16(string address, short value, byte? slaveId = null);
        Task<PlcResult> WriteInt16Async(string address, short value, byte? slaveId = null);

        PlcResult WriteInt16(string address, short[] values, byte? slaveId = null);
        Task<PlcResult> WriteInt16Async(string address, short[] values, byte? slaveId = null);

        PlcResult<ushort> ReadUInt16(string address, byte? slaveId = null);
        Task<PlcResult<ushort>> ReadUInt16Async(string address, byte? slaveId = null);

        PlcResult<ushort[]> ReadUInt16(string address, ushort quantity, byte? slaveId = null);
        Task<PlcResult<ushort[]>> ReadUInt16Async(string address, ushort quantity, byte? slaveId = null);

        PlcResult WriteUInt16(string address, ushort value, byte? slaveId = null);
        Task<PlcResult> WriteUInt16Async(string address, ushort value, byte? slaveId = null);

        PlcResult WriteUInt16(string address, ushort[] values, byte? slaveId = null);
        Task<PlcResult> WriteUInt16Async(string address, ushort[] values, byte? slaveId = null);

        #endregion

        #region 32-Bit Integer (Int32 & UInt32) Read & Write

        PlcResult<int> ReadInt32(string address, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<int>> ReadInt32Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult<int[]> ReadInt32(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<int[]>> ReadInt32Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteInt32(string address, int value, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteInt32Async(string address, int value, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteInt32(string address, int[] values, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteInt32Async(string address, int[] values, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult<uint> ReadUInt32(string address, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<uint>> ReadUInt32Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult<uint[]> ReadUInt32(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<uint[]>> ReadUInt32Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteUInt32(string address, uint value, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteUInt32Async(string address, uint value, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteUInt32(string address, uint[] values, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteUInt32Async(string address, uint[] values, byte? slaveId = null, EndianFormat? byteOrder = null);

        #endregion

        #region 64-Bit Integer (Int64 & UInt64) Read & Write

        PlcResult<long> ReadInt64(string address, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<long>> ReadInt64Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult<long[]> ReadInt64(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<long[]>> ReadInt64Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteInt64(string address, long value, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteInt64Async(string address, long value, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteInt64(string address, long[] values, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteInt64Async(string address, long[] values, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult<ulong> ReadUInt64(string address, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<ulong>> ReadUInt64Async(string address, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult<ulong[]> ReadUInt64(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<ulong[]>> ReadUInt64Async(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteUInt64(string address, ulong value, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteUInt64Async(string address, ulong value, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteUInt64(string address, ulong[] values, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteUInt64Async(string address, ulong[] values, byte? slaveId = null, EndianFormat? byteOrder = null);

        #endregion

        #region Floating-Point (Float & Double) Read & Write

        PlcResult<float> ReadFloat(string address, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<float>> ReadFloatAsync(string address, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult<float[]> ReadFloat(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<float[]>> ReadFloatAsync(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteFloat(string address, float value, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteFloatAsync(string address, float value, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteFloat(string address, float[] values, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteFloatAsync(string address, float[] values, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult<double> ReadDouble(string address, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<double>> ReadDoubleAsync(string address, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult<double[]> ReadDouble(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult<double[]>> ReadDoubleAsync(string address, ushort quantity, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteDouble(string address, double value, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteDoubleAsync(string address, double value, byte? slaveId = null, EndianFormat? byteOrder = null);

        PlcResult WriteDouble(string address, double[] values, byte? slaveId = null, EndianFormat? byteOrder = null);
        Task<PlcResult> WriteDoubleAsync(string address, double[] values, byte? slaveId = null, EndianFormat? byteOrder = null);

        #endregion

        #region String, Raw Words & Raw Bytes Read & Write

        PlcResult<string> ReadString(string address, ushort length, byte? slaveId = null, Encoding? encoding = null);
        Task<PlcResult<string>> ReadStringAsync(string address, ushort length, byte? slaveId = null, Encoding? encoding = null);

        PlcResult<string> ReadString(string address, ushort length, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null);
        Task<PlcResult<string>> ReadStringAsync(string address, ushort length, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null);

        PlcResult WriteString(string address, string value, byte? slaveId = null, Encoding? encoding = null);
        Task<PlcResult> WriteStringAsync(string address, string value, byte? slaveId = null, Encoding? encoding = null);

        /// <summary>
        /// Writes a string into a fixed character area. Shorter text is padded with 0x00 and longer text is truncated.
        /// </summary>
        PlcResult WriteString(string address, string value, ushort characterLength, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null);

        /// <summary>
        /// Writes a string into a fixed character area. Shorter text is padded with 0x00 and longer text is truncated.
        /// </summary>
        Task<PlcResult> WriteStringAsync(string address, string value, ushort characterLength, StringDataFormat dataFormat, byte? slaveId = null, Encoding? encoding = null);

        PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null);
        Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null);

        PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null);
        Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null);

        PlcResult<byte[]> ReadBytes(string address, ushort byteCount, byte? slaveId = null);
        Task<PlcResult<byte[]>> ReadBytesAsync(string address, ushort byteCount, byte? slaveId = null);

        PlcResult WriteBytes(string address, byte[] values, byte? slaveId = null);
        Task<PlcResult> WriteBytesAsync(string address, byte[] values, byte? slaveId = null);

        #endregion
    }
}
