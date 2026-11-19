using System;

namespace NWPLC.PlcLib.Haiwell
{
    /// <summary>
    /// Modbus RTU CRC-16 checksum calculator using standard polynomial 0xA001.
    /// </summary>
    public static class HaiwellCrc16
    {
        private static readonly ushort[] CrcTable = new ushort[256];

        static HaiwellCrc16()
        {
            for (ushort i = 0; i < 256; i++)
            {
                ushort value = i;
                for (int j = 0; j < 8; j++)
                {
                    if ((value & 1) != 0)
                    {
                        value = (ushort)((value >> 1) ^ 0xA001);
                    }
                    else
                    {
                        value = (ushort)(value >> 1);
                    }
                }
                CrcTable[i] = value;
            }
        }

        /// <summary>
        /// Computes CRC-16 checksum from a portion of a byte buffer.
        /// </summary>
        public static ushort Compute(byte[] data, int offset, int length)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            ushort crc = 0xFFFF;
            int end = offset + length;
            for (int i = offset; i < end; i++)
            {
                byte tableIndex = (byte)(crc ^ data[i]);
                crc = (ushort)((crc >> 8) ^ CrcTable[tableIndex]);
            }
            return crc;
        }

        /// <summary>
        /// Computes CRC-16 checksum of an entire byte buffer.
        /// </summary>
        public static ushort Compute(byte[] data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }
            return Compute(data, 0, data.Length);
        }

        /// <summary>
        /// Verifies whether the last 2 bytes of the buffer match the calculated CRC-16 (Low Byte first).
        /// </summary>
        public static bool CheckCrc(byte[] buffer, int length)
        {
            if (buffer == null || length < 4)
            {
                return false;
            }

            ushort calculated = Compute(buffer, 0, length - 2);
            byte expectedLow = (byte)(calculated & 0xFF);
            byte expectedHigh = (byte)((calculated >> 8) & 0xFF);

            if (buffer[length - 2] == expectedLow && buffer[length - 1] == expectedHigh)
            {
                return true;
            }

            return false;
        }
    }
}
