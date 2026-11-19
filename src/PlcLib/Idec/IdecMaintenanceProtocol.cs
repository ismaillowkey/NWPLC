using System;
using System.Globalization;
using System.Text;

namespace NWPLC.PlcLib.Idec
{
    /// <summary>
    /// Frame builder and parser for IDEC Computer Link / Maintenance ASCII protocol (Port 2101).
    /// </summary>
    public static class IdecMaintenanceProtocol
    {
        /// <summary>ENQ control character (0x05).</summary>
        public const byte ENQ = 0x05;

        /// <summary>STX control character (0x02).</summary>
        public const byte STX = 0x02;

        /// <summary>ETX control character (0x03).</summary>
        public const byte ETX = 0x03;

        /// <summary>ACK control character (0x06).</summary>
        public const byte ACK = 0x06;

        /// <summary>NAK control character (0x15).</summary>
        public const byte NAK = 0x15;

        /// <summary>CR control character (0x0D).</summary>
        public const byte CR = 0x0D;

        /// <summary>
        /// Calculates BCC (Block Check Character) for IDEC ASCII packet via XOR operation.
        /// </summary>
        public static string CalculateBcc(byte[] buffer, int offset, int length)
        {
            int bcc = 0;
            for (int i = 0; i < length; i++)
            {
                bcc = bcc ^ buffer[offset + i];
            }
            int bccByte = bcc & 0xFF;
            return bccByte.ToString("X2");
        }

        /// <summary>
        /// Builds a read register/word message packet for IDEC Maintenance protocol.
        /// </summary>
        public static byte[] BuildReadWordFrame(byte station, IdecAddress address, ushort wordCount)
        {
            string devStr;
            if (station == 0)
            {
                devStr = "FF";
            }
            else
            {
                devStr = station.ToString("X2");
            }

            int byteCount = wordCount * 2;

            StringBuilder sb = new StringBuilder();
            sb.Append((char)ENQ);
            sb.Append(devStr);
            sb.Append("0R");
            sb.Append(address.ProtocolCode);
            sb.Append(address.AddressNumber.ToString("D4"));
            sb.Append(byteCount.ToString("X2"));

            byte[] msgBytes = Encoding.ASCII.GetBytes(sb.ToString());
            string bcc = CalculateBcc(msgBytes, 0, msgBytes.Length);
            byte[] bccBytes = Encoding.ASCII.GetBytes(bcc);

            byte[] frame = new byte[msgBytes.Length + 2 + 1];
            Array.Copy(msgBytes, 0, frame, 0, msgBytes.Length);
            Array.Copy(bccBytes, 0, frame, msgBytes.Length, 2);
            frame[frame.Length - 1] = CR;

            return frame;
        }

        /// <summary>
        /// Builds a read bit/relay message packet for IDEC Maintenance protocol.
        /// </summary>
        public static byte[] BuildReadBitFrame(byte station, IdecAddress address, ushort bitCount)
        {
            string devStr;
            if (station == 0)
            {
                devStr = "FF";
            }
            else
            {
                devStr = station.ToString("X2");
            }

            StringBuilder sb = new StringBuilder();
            sb.Append((char)ENQ);
            sb.Append(devStr);
            sb.Append("0R");
            sb.Append(address.ProtocolCode);
            sb.Append(address.AddressNumber.ToString("D4"));
            sb.Append(bitCount.ToString("X2"));

            byte[] msgBytes = Encoding.ASCII.GetBytes(sb.ToString());
            string bcc = CalculateBcc(msgBytes, 0, msgBytes.Length);
            byte[] bccBytes = Encoding.ASCII.GetBytes(bcc);

            byte[] frame = new byte[msgBytes.Length + 2 + 1];
            Array.Copy(msgBytes, 0, frame, 0, msgBytes.Length);
            Array.Copy(bccBytes, 0, frame, msgBytes.Length, 2);
            frame[frame.Length - 1] = CR;

            return frame;
        }

        /// <summary>
        /// Builds a write single or multiple registers/words message packet for IDEC Maintenance protocol.
        /// </summary>
        public static byte[] BuildWriteWordFrame(byte station, IdecAddress address, ushort[] values)
        {
            string devStr;
            if (station == 0)
            {
                devStr = "FF";
            }
            else
            {
                devStr = station.ToString("X2");
            }

            int byteCount = values.Length * 2;

            StringBuilder sb = new StringBuilder();
            sb.Append((char)ENQ);
            sb.Append(devStr);
            sb.Append("0W");
            sb.Append(address.ProtocolCode);
            sb.Append(address.AddressNumber.ToString("D4"));
            sb.Append(byteCount.ToString("X2"));

            for (int i = 0; i < values.Length; i++)
            {
                sb.Append(values[i].ToString("X4"));
            }

            byte[] msgBytes = Encoding.ASCII.GetBytes(sb.ToString());
            string bcc = CalculateBcc(msgBytes, 0, msgBytes.Length);
            byte[] bccBytes = Encoding.ASCII.GetBytes(bcc);

            byte[] frame = new byte[msgBytes.Length + 2 + 1];
            Array.Copy(msgBytes, 0, frame, 0, msgBytes.Length);
            Array.Copy(bccBytes, 0, frame, msgBytes.Length, 2);
            frame[frame.Length - 1] = CR;

            return frame;
        }

        /// <summary>
        /// Builds a write bit/relay message packet for IDEC Maintenance protocol.
        /// </summary>
        public static byte[] BuildWriteBitFrame(byte station, IdecAddress address, bool value)
        {
            string devStr;
            if (station == 0)
            {
                devStr = "FF";
            }
            else
            {
                devStr = station.ToString("X2");
            }

            StringBuilder sb = new StringBuilder();
            sb.Append((char)ENQ);
            sb.Append(devStr);
            sb.Append("0W");
            sb.Append(address.ProtocolCode);
            sb.Append(address.AddressNumber.ToString("D4"));
            sb.Append("01");

            if (value)
            {
                sb.Append("1");
            }
            else
            {
                sb.Append("0");
            }

            byte[] msgBytes = Encoding.ASCII.GetBytes(sb.ToString());
            string bcc = CalculateBcc(msgBytes, 0, msgBytes.Length);
            byte[] bccBytes = Encoding.ASCII.GetBytes(bcc);

            byte[] frame = new byte[msgBytes.Length + 2 + 1];
            Array.Copy(msgBytes, 0, frame, 0, msgBytes.Length);
            Array.Copy(bccBytes, 0, frame, msgBytes.Length, 2);
            frame[frame.Length - 1] = CR;

            return frame;
        }

        /// <summary>
        /// Validates and extracts word data response from IDEC PLC reply frame.
        /// </summary>
        public static PlcResult<ushort[]> ParseReadWordResponse(byte[] response, int length, ushort expectedCount)
        {
            if (response == null || length < 4)
            {
                return PlcResult.Fail<ushort[]>("Respon dari PLC IDEC kosong atau terlalu pendek.", -1);
            }

            if (response[0] == NAK)
            {
                string errCode = "Unknown";
                if (length >= 3)
                {
                    errCode = Encoding.ASCII.GetString(response, 1, 2);
                }
                return PlcResult.Fail<ushort[]>("PLC IDEC merespon dengan NAK. Kode error: " + errCode, -2);
            }

            int dataStart;
            if (response[0] == ACK)
            {
                dataStart = 4;
            }
            else if (response[0] == STX)
            {
                dataStart = 5;
            }
            else
            {
                dataStart = 4;
            }

            int neededChars = expectedCount * 4;
            if (length - dataStart < neededChars)
            {
                return PlcResult.Fail<ushort[]>("Panjang data balasan tidak mencukupi untuk " + expectedCount + " word.", -3);
            }

            ushort[] words = new ushort[expectedCount];
            for (int i = 0; i < expectedCount; i++)
            {
                int charIdx = dataStart + (i * 4);
                string hexWord = Encoding.ASCII.GetString(response, charIdx, 4);
                ushort val;
                if (!ushort.TryParse(hexWord, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
                {
                    return PlcResult.Fail<ushort[]>("Gagal mengurai nilai hex word pada indeks " + i + ": " + hexWord, -4);
                }
                words[i] = val;
            }

            return PlcResult.Ok(words);
        }
    }
}
