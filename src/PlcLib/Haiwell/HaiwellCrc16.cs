using System;

namespace NWPLC.PlcLib.Haiwell
{
    /// <summary>
    /// Penghitung checksum CRC-16 Modbus RTU menggunakan polinomial standar 0xA001.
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
        /// Menghitung nilai CRC-16 dari sebagian buffer byte.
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
        /// Menghitung nilai CRC-16 dari seluruh buffer byte.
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
        /// Memverifikasi apakah 2 byte terakhir pada buffer cocok dengan perhitungan CRC-16 (Low Byte terlebih dahulu).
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
