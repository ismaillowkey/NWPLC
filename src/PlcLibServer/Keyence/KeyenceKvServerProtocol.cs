using System;
using System.Globalization;
using System.Text;
using NWPLC.PlcLib.Keyence;

namespace NWPLC.PlcLibServer.Keyence
{
    /// <summary>A single Upper Link command received by the KV TCP server.</summary>
    public sealed class KeyenceKvServerRequest : EventArgs
    {
        public string RemoteEndPoint { get; }
        public string Command { get; }
        public string Address { get; }
        public int Count { get; }
        public string Response { get; }

        internal KeyenceKvServerRequest(string remoteEndPoint, string command, string address, int count, string response)
        {
            RemoteEndPoint = remoteEndPoint;
            Command = command;
            Address = address;
            Count = count;
            Response = response;
        }

        public override string ToString()
        {
            return "Keyence [" + RemoteEndPoint + "] " + Command + " " + Address +
                " count=" + Count.ToString(CultureInfo.InvariantCulture) + " -> " + Response;
        }
    }

    internal static class KeyenceKvServerProtocol
    {
        internal const string Terminator = "\r\n";

        internal static string Execute(string line, KeyenceKvServerMemory memory, ref bool isRunMode,
            string remoteEndPoint, out KeyenceKvServerRequest request)
        {
            string[] parts = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            string command = parts.Length > 0 ? parts[0].ToUpperInvariant() : string.Empty;
            string address = parts.Length > 1 ? parts[1] : string.Empty;
            int count = 1;
            string response = "E1";

            if (parts.Length == 1 && command == "?K")
            {
                response = "52"; // KV-5000 model number.
            }
            else if (parts.Length == 1 && command == "?M")
            {
                response = isRunMode ? "1" : "0";
            }
            else if (parts.Length == 1 && command == "M0")
            {
                isRunMode = false;
                response = "OK";
            }
            else if (parts.Length == 1 && command == "M1")
            {
                isRunMode = true;
                response = "OK";
            }
            else if ((command == "RD" && parts.Length == 2) ||
                     (command == "RDS" && parts.Length == 3))
            {
                if (command == "RDS" && !TryParseCount(parts[2], out count))
                {
                    response = "E1";
                }
                else
                {
                    response = Read(memory, address, count);
                }
            }
            else if ((command == "WR" && parts.Length == 3) ||
                     (command == "WRS" && parts.Length >= 4))
            {
                int valuesAt = 2;
                if (command == "WRS")
                {
                    valuesAt = 3;
                    if (!TryParseCount(parts[2], out count) || parts.Length != count + 3)
                    {
                        response = "E1";
                    }
                    else
                    {
                        response = Write(memory, address, parts, valuesAt, count);
                    }
                }
                else
                {
                    response = Write(memory, address, parts, valuesAt, count);
                }
            }
            else if ((command == "ST" || command == "RS") && parts.Length == 2)
            {
                response = SetBit(memory, address, command == "ST");
            }

            request = new KeyenceKvServerRequest(remoteEndPoint, command, address, count, response);
            return response;
        }

        private static bool TryParseCount(string text, out int count)
        {
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out count))
            {
                return count > 0 && count <= ushort.MaxValue;
            }
            return false;
        }

        private static string Read(KeyenceKvServerMemory memory, string text, int count)
        {
            KeyenceAddress address;
            try
            {
                address = KeyenceAddress.Parse(text);
            }
            catch
            {
                return "E0";
            }

            if (address.BitIndex >= 0)
            {
                int wordCount = (address.BitIndex + count + 15) / 16;
                if (!memory.TryReadWords(address.DeviceType, address.DeviceIndex, wordCount, out ushort[] bitWords))
                {
                    return "E0";
                }
                StringBuilder bitResponse = new StringBuilder();
                for (int i = 0; i < count; i++)
                {
                    int linearBit = address.BitIndex + i;
                    if (i > 0) bitResponse.Append(' ');
                    bitResponse.Append(((bitWords[linearBit / 16] >> (linearBit % 16)) & 1) != 0 ? '1' : '0');
                }
                return bitResponse.ToString();
            }

            KeyenceDataFormat format = address.DataFormat;
            bool isBitDevice = KeyenceKvServerMemory.IsBitDevice(address.DeviceType);
            if (isBitDevice && format == KeyenceDataFormat.None)
            {
                if (!memory.TryReadBits(address.DeviceType, address.DeviceIndex, count, out bool[] bits))
                {
                    return "E0";
                }
                StringBuilder bitResponse = new StringBuilder();
                for (int i = 0; i < bits.Length; i++)
                {
                    if (i > 0) bitResponse.Append(' ');
                    bitResponse.Append(bits[i] ? '1' : '0');
                }
                return bitResponse.ToString();
            }

            int width = GetWordWidth(format);
            if (width == 0 || (long)count * width > int.MaxValue)
            {
                return "E1";
            }

            ushort[] words;
            if (isBitDevice)
            {
                if (width != 1 || !memory.TryReadBits(address.DeviceType, address.DeviceIndex, count * 16, out bool[] bits))
                {
                    return "E0";
                }
                words = PackBits(bits);
            }
            else if (!memory.TryReadWords(address.DeviceType, address.DeviceIndex, count * width, out words))
            {
                return "E0";
            }

            StringBuilder response = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                if (i > 0) response.Append(' ');
                response.Append(FormatValue(words, i * width, format));
            }
            return response.ToString();
        }

        private static string Write(KeyenceKvServerMemory memory, string text, string[] parts, int valuesAt, int count)
        {
            KeyenceAddress address;
            try
            {
                address = KeyenceAddress.Parse(text);
            }
            catch
            {
                return "E0";
            }

            if (address.BitIndex >= 0)
            {
                int wordCount = (address.BitIndex + count + 15) / 16;
                if (!memory.TryReadWords(address.DeviceType, address.DeviceIndex, wordCount, out ushort[] words))
                {
                    return "E0";
                }
                for (int i = 0; i < count; i++)
                {
                    if (!TryParseBit(parts[valuesAt + i], out bool bit)) return "E1";
                    int linearBit = address.BitIndex + i;
                    int word = linearBit / 16;
                    int mask = 1 << (linearBit % 16);
                    if (bit) words[word] = (ushort)(words[word] | mask);
                    else words[word] = (ushort)(words[word] & ~mask);
                }
                return memory.TryWriteWords(address.DeviceType, address.DeviceIndex, words) ? "OK" : "E0";
            }

            KeyenceDataFormat format = address.DataFormat;
            bool isBitDevice = KeyenceKvServerMemory.IsBitDevice(address.DeviceType);
            if (isBitDevice && format == KeyenceDataFormat.None)
            {
                bool[] bits = new bool[count];
                for (int i = 0; i < count; i++)
                {
                    if (!TryParseBit(parts[valuesAt + i], out bits[i])) return "E1";
                }
                return memory.TryWriteBits(address.DeviceType, address.DeviceIndex, bits) ? "OK" : "E0";
            }

            int width = GetWordWidth(format);
            if (width == 0 || (long)count * width > int.MaxValue)
            {
                return "E1";
            }
            ushort[] wordsToWrite = new ushort[count * width];
            for (int i = 0; i < count; i++)
            {
                if (!TryParseValue(parts[valuesAt + i], format, out ushort[] valueWords)) return "E1";
                Array.Copy(valueWords, 0, wordsToWrite, i * width, width);
            }

            if (isBitDevice)
            {
                if (width != 1) return "E1";
                return memory.TryWriteBits(address.DeviceType, address.DeviceIndex, UnpackBits(wordsToWrite)) ? "OK" : "E0";
            }
            return memory.TryWriteWords(address.DeviceType, address.DeviceIndex, wordsToWrite) ? "OK" : "E0";
        }

        private static string SetBit(KeyenceKvServerMemory memory, string text, bool value)
        {
            KeyenceAddress address;
            try
            {
                address = KeyenceAddress.Parse(text);
            }
            catch
            {
                return "E0";
            }
            if (!KeyenceKvServerMemory.IsBitDevice(address.DeviceType) || address.BitIndex >= 0)
            {
                return "E0";
            }
            return memory.TryWriteBits(address.DeviceType, address.DeviceIndex, new[] { value }) ? "OK" : "E0";
        }

        private static int GetWordWidth(KeyenceDataFormat format)
        {
            if (format == KeyenceDataFormat.DWordSigned || format == KeyenceDataFormat.DWordUnsigned ||
                format == KeyenceDataFormat.Float) return 2;
            if (format == KeyenceDataFormat.Double) return 4;
            return 1;
        }

        private static string FormatValue(ushort[] words, int offset, KeyenceDataFormat format)
        {
            ushort word = words[offset];
            if (format == KeyenceDataFormat.WordSigned)
            {
                short value = unchecked((short)word);
                return value.ToString("+00000;-00000;+00000", CultureInfo.InvariantCulture);
            }
            if (format == KeyenceDataFormat.Hex) return word.ToString("X4", CultureInfo.InvariantCulture);
            if (format == KeyenceDataFormat.DWordSigned || format == KeyenceDataFormat.DWordUnsigned ||
                format == KeyenceDataFormat.Float)
            {
                byte[] bytes = ByteTransformHelper.WordsTo32BitLittleEndianBytes(words[offset], words[offset + 1], EndianFormat.ABCD);
                if (format == KeyenceDataFormat.DWordSigned)
                    return BitConverter.ToInt32(bytes, 0).ToString(CultureInfo.InvariantCulture);
                if (format == KeyenceDataFormat.DWordUnsigned)
                    return BitConverter.ToUInt32(bytes, 0).ToString(CultureInfo.InvariantCulture);
                return BitConverter.ToSingle(bytes, 0).ToString("R", CultureInfo.InvariantCulture);
            }
            if (format == KeyenceDataFormat.Double)
            {
                byte[] bytes = ByteTransformHelper.WordsTo64BitLittleEndianBytes(words[offset], words[offset + 1], words[offset + 2], words[offset + 3], EndianFormat.ABCD);
                return BitConverter.ToDouble(bytes, 0).ToString("R", CultureInfo.InvariantCulture);
            }
            return word.ToString("D5", CultureInfo.InvariantCulture);
        }

        private static bool TryParseValue(string text, KeyenceDataFormat format, out ushort[] words)
        {
            words = Array.Empty<ushort>();
            if (format == KeyenceDataFormat.Hex)
            {
                if (!ushort.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort hex)) return false;
                words = new[] { hex };
                return true;
            }
            if (format == KeyenceDataFormat.WordSigned)
            {
                if (!short.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out short signed)) return false;
                words = new[] { unchecked((ushort)signed) };
                return true;
            }
            if (format == KeyenceDataFormat.DWordSigned)
            {
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int signed)) return false;
                words = ByteTransformHelper.LittleEndian32BitBytesToWords(BitConverter.GetBytes(signed), EndianFormat.ABCD);
                return true;
            }
            if (format == KeyenceDataFormat.DWordUnsigned)
            {
                if (!uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint unsigned)) return false;
                words = ByteTransformHelper.LittleEndian32BitBytesToWords(BitConverter.GetBytes(unsigned), EndianFormat.ABCD);
                return true;
            }
            if (format == KeyenceDataFormat.Float)
            {
                if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)) return false;
                words = ByteTransformHelper.LittleEndian32BitBytesToWords(BitConverter.GetBytes(value), EndianFormat.ABCD);
                return true;
            }
            if (format == KeyenceDataFormat.Double)
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) return false;
                words = ByteTransformHelper.LittleEndian64BitBytesToWords(BitConverter.GetBytes(value), EndianFormat.ABCD);
                return true;
            }
            if (!ushort.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort word)) return false;
            words = new[] { word };
            return true;
        }

        private static bool TryParseBit(string text, out bool value)
        {
            value = text == "1";
            return text == "0" || text == "1";
        }

        private static ushort[] PackBits(bool[] bits)
        {
            ushort[] words = new ushort[bits.Length / 16];
            for (int i = 0; i < bits.Length; i++)
            {
                if (bits[i]) words[i / 16] = (ushort)(words[i / 16] | (1 << (i % 16)));
            }
            return words;
        }

        private static bool[] UnpackBits(ushort[] words)
        {
            bool[] bits = new bool[words.Length * 16];
            for (int i = 0; i < bits.Length; i++)
            {
                bits[i] = ((words[i / 16] >> (i % 16)) & 1) != 0;
            }
            return bits;
        }
    }
}
