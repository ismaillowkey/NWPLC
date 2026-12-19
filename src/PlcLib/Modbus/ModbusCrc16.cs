using System;

namespace NWPLC.PlcLib.Modbus
{
    /// <summary>
    /// Modbus RTU CRC-16 checksum calculator using the standard polynomial 0xA001.
    /// </summary>
    public static class ModbusCrc16
    {
        private static readonly ushort[] CrcTable = new ushort[256];

        static ModbusCrc16()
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
        /// Computes the CRC-16 over a portion of a buffer.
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
        /// Appends the CRC-16 (low byte first) to the last two bytes of a pre-sized frame.
        /// </summary>
        public static void AppendToFrame(byte[] frame)
        {
            if (frame == null || frame.Length < 2)
            {
                throw new ArgumentException("Frame must contain at least two CRC bytes.", nameof(frame));
            }

            ushort crc = Compute(frame, 0, frame.Length - 2);
            frame[frame.Length - 2] = (byte)(crc & 0xFF);
            frame[frame.Length - 1] = (byte)(crc >> 8);
        }
    }
}