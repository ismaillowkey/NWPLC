using System;
using System.Text;

namespace NWPLC
{
    /// <summary>
    /// Centralized helper for transforming data between 16-bit word arrays (ushort[]) / raw byte arrays (byte[])
    /// and C# numerical data types (short, ushort, int, uint, long, ulong, float, double, string)
    /// based on EndianFormat settings (ABCD, CDAB, BADC, DCBA).
    /// Inspired by IByteTransform in HslCommunication.
    /// </summary>
    public static class ByteTransformHelper
    {
        /// <summary>
        /// Converts an array of 16-bit words (Big-Endian per register) into a raw byte array.
        /// </summary>
        public static byte[] WordsToRawBytes(ushort[] words)
        {
            if (words == null || words.Length == 0)
            {
                return new byte[0];
            }

            byte[] raw = new byte[words.Length * 2];
            for (int i = 0; i < words.Length; i++)
            {
                raw[i * 2] = (byte)(words[i] >> 8);
                raw[(i * 2) + 1] = (byte)(words[i] & 0xFF);
            }
            return raw;
        }

        /// <summary>
        /// Converts a raw byte array into an array of 16-bit words (Big-Endian per register).
        /// </summary>
        public static ushort[] RawBytesToWords(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return new ushort[0];
            }

            int wordCount = (bytes.Length + 1) / 2;
            ushort[] words = new ushort[wordCount];
            for (int i = 0; i < wordCount; i++)
            {
                byte high = bytes[i * 2];
                byte low = 0x00;
                if ((i * 2) + 1 < bytes.Length)
                {
                    low = bytes[(i * 2) + 1];
                }
                words[i] = (ushort)((high << 8) | low);
            }
            return words;
        }

        /// <summary>
        /// Converts 2 words (4 bytes) into x86/x64 CPU Little-Endian byte order for 32-bit BitConverter.
        /// </summary>
        public static byte[] WordsTo32BitLittleEndianBytes(ushort w0, ushort w1, EndianFormat format)
        {
            byte a = (byte)(w0 >> 8);
            byte b = (byte)(w0 & 0xFF);
            byte c = (byte)(w1 >> 8);
            byte d = (byte)(w1 & 0xFF);

            if (format == EndianFormat.ABCD)
            {
                return new byte[] { d, c, b, a };
            }
            else if (format == EndianFormat.CDAB)
            {
                return new byte[] { b, a, d, c };
            }
            else if (format == EndianFormat.BADC)
            {
                return new byte[] { c, d, a, b };
            }
            else
            {
                // DCBA
                return new byte[] { a, b, c, d };
            }
        }

        /// <summary>
        /// Converts 4 Little-Endian bytes from 32-bit BitConverter into 2 words (ushort[2]) according to EndianFormat.
        /// </summary>
        public static ushort[] LittleEndian32BitBytesToWords(byte[] leBytes, EndianFormat format)
        {
            byte d = leBytes[0];
            byte c = leBytes[1];
            byte b = leBytes[2];
            byte a = leBytes[3];

            byte b0;
            byte b1;
            byte b2;
            byte b3;

            if (format == EndianFormat.ABCD)
            {
                b0 = a;
                b1 = b;
                b2 = c;
                b3 = d;
            }
            else if (format == EndianFormat.CDAB)
            {
                b0 = c;
                b1 = d;
                b2 = a;
                b3 = b;
            }
            else if (format == EndianFormat.BADC)
            {
                b0 = b;
                b1 = a;
                b2 = d;
                b3 = c;
            }
            else
            {
                // DCBA
                b0 = d;
                b1 = c;
                b2 = b;
                b3 = a;
            }

            ushort w0 = (ushort)((b0 << 8) | b1);
            ushort w1 = (ushort)((b2 << 8) | b3);
            return new ushort[] { w0, w1 };
        }

        /// <summary>
        /// Converts 4 words (8 bytes) into x86/x64 CPU Little-Endian byte order for 64-bit BitConverter.
        /// </summary>
        public static byte[] WordsTo64BitLittleEndianBytes(ushort w0, ushort w1, ushort w2, ushort w3, EndianFormat format)
        {
            byte[] raw = new byte[8];
            raw[0] = (byte)(w0 >> 8);
            raw[1] = (byte)(w0 & 0xFF);
            raw[2] = (byte)(w1 >> 8);
            raw[3] = (byte)(w1 & 0xFF);
            raw[4] = (byte)(w2 >> 8);
            raw[5] = (byte)(w2 & 0xFF);
            raw[6] = (byte)(w3 >> 8);
            raw[7] = (byte)(w3 & 0xFF);

            if (format == EndianFormat.ABCD)
            {
                return new byte[] { raw[7], raw[6], raw[5], raw[4], raw[3], raw[2], raw[1], raw[0] };
            }
            else if (format == EndianFormat.CDAB)
            {
                // Word swap 16-bit: [W0, W1, W2, W3] represents [LowWord..HighWord]
                return new byte[] { raw[1], raw[0], raw[3], raw[2], raw[5], raw[4], raw[7], raw[6] };
            }
            else if (format == EndianFormat.BADC)
            {
                return new byte[] { raw[6], raw[7], raw[4], raw[5], raw[2], raw[3], raw[0], raw[1] };
            }
            else
            {
                // DCBA
                return new byte[] { raw[0], raw[1], raw[2], raw[3], raw[4], raw[5], raw[6], raw[7] };
            }
        }

        /// <summary>
        /// Converts 8 Little-Endian bytes from 64-bit BitConverter into 4 words (ushort[4]) according to EndianFormat.
        /// </summary>
        public static ushort[] LittleEndian64BitBytesToWords(byte[] leBytes, EndianFormat format)
        {
            byte[] ordered;

            if (format == EndianFormat.ABCD)
            {
                ordered = new byte[]
                {
                    leBytes[7], leBytes[6],
                    leBytes[5], leBytes[4],
                    leBytes[3], leBytes[2],
                    leBytes[1], leBytes[0]
                };
            }
            else if (format == EndianFormat.CDAB)
            {
                ordered = new byte[]
                {
                    leBytes[1], leBytes[0],
                    leBytes[3], leBytes[2],
                    leBytes[5], leBytes[4],
                    leBytes[7], leBytes[6]
                };
            }
            else if (format == EndianFormat.BADC)
            {
                ordered = new byte[]
                {
                    leBytes[6], leBytes[7],
                    leBytes[4], leBytes[5],
                    leBytes[2], leBytes[3],
                    leBytes[0], leBytes[1]
                };
            }
            else
            {
                // DCBA
                ordered = new byte[]
                {
                    leBytes[0], leBytes[1],
                    leBytes[2], leBytes[3],
                    leBytes[4], leBytes[5],
                    leBytes[6], leBytes[7]
                };
            }

            ushort[] words = new ushort[4];
            for (int i = 0; i < 4; i++)
            {
                words[i] = (ushort)((ordered[i * 2] << 8) | ordered[(i * 2) + 1]);
            }
            return words;
        }

        #region Array Conversions from Words

        public static short[] WordsToInt16Array(ushort[] words)
        {
            short[] result = new short[words.Length];
            for (int i = 0; i < words.Length; i++)
            {
                result[i] = (short)words[i];
            }
            return result;
        }

        public static ushort[] Int16ArrayToWords(short[] values)
        {
            ushort[] result = new ushort[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                result[i] = (ushort)values[i];
            }
            return result;
        }

        public static int[] WordsToInt32Array(ushort[] words, EndianFormat format)
        {
            int count = words.Length / 2;
            int[] result = new int[count];
            for (int i = 0; i < count; i++)
            {
                byte[] le = WordsTo32BitLittleEndianBytes(words[i * 2], words[(i * 2) + 1], format);
                result[i] = BitConverter.ToInt32(le, 0);
            }
            return result;
        }

        public static ushort[] Int32ArrayToWords(int[] values, EndianFormat format)
        {
            ushort[] words = new ushort[values.Length * 2];
            for (int i = 0; i < values.Length; i++)
            {
                byte[] le = BitConverter.GetBytes(values[i]);
                ushort[] pair = LittleEndian32BitBytesToWords(le, format);
                words[i * 2] = pair[0];
                words[(i * 2) + 1] = pair[1];
            }
            return words;
        }

        public static uint[] WordsToUInt32Array(ushort[] words, EndianFormat format)
        {
            int count = words.Length / 2;
            uint[] result = new uint[count];
            for (int i = 0; i < count; i++)
            {
                byte[] le = WordsTo32BitLittleEndianBytes(words[i * 2], words[(i * 2) + 1], format);
                result[i] = BitConverter.ToUInt32(le, 0);
            }
            return result;
        }

        public static ushort[] UInt32ArrayToWords(uint[] values, EndianFormat format)
        {
            ushort[] words = new ushort[values.Length * 2];
            for (int i = 0; i < values.Length; i++)
            {
                byte[] le = BitConverter.GetBytes(values[i]);
                ushort[] pair = LittleEndian32BitBytesToWords(le, format);
                words[i * 2] = pair[0];
                words[(i * 2) + 1] = pair[1];
            }
            return words;
        }

        public static long[] WordsToInt64Array(ushort[] words, EndianFormat format)
        {
            int count = words.Length / 4;
            long[] result = new long[count];
            for (int i = 0; i < count; i++)
            {
                int idx = i * 4;
                byte[] le = WordsTo64BitLittleEndianBytes(words[idx], words[idx + 1], words[idx + 2], words[idx + 3], format);
                result[i] = BitConverter.ToInt64(le, 0);
            }
            return result;
        }

        public static ushort[] Int64ArrayToWords(long[] values, EndianFormat format)
        {
            ushort[] words = new ushort[values.Length * 4];
            for (int i = 0; i < values.Length; i++)
            {
                byte[] le = BitConverter.GetBytes(values[i]);
                ushort[] quad = LittleEndian64BitBytesToWords(le, format);
                int idx = i * 4;
                words[idx] = quad[0];
                words[idx + 1] = quad[1];
                words[idx + 2] = quad[2];
                words[idx + 3] = quad[3];
            }
            return words;
        }

        public static ulong[] WordsToUInt64Array(ushort[] words, EndianFormat format)
        {
            int count = words.Length / 4;
            ulong[] result = new ulong[count];
            for (int i = 0; i < count; i++)
            {
                int idx = i * 4;
                byte[] le = WordsTo64BitLittleEndianBytes(words[idx], words[idx + 1], words[idx + 2], words[idx + 3], format);
                result[i] = BitConverter.ToUInt64(le, 0);
            }
            return result;
        }

        public static ushort[] UInt64ArrayToWords(ulong[] values, EndianFormat format)
        {
            ushort[] words = new ushort[values.Length * 4];
            for (int i = 0; i < values.Length; i++)
            {
                byte[] le = BitConverter.GetBytes(values[i]);
                ushort[] quad = LittleEndian64BitBytesToWords(le, format);
                int idx = i * 4;
                words[idx] = quad[0];
                words[idx + 1] = quad[1];
                words[idx + 2] = quad[2];
                words[idx + 3] = quad[3];
            }
            return words;
        }

        public static float[] WordsToFloatArray(ushort[] words, EndianFormat format)
        {
            int count = words.Length / 2;
            float[] result = new float[count];
            for (int i = 0; i < count; i++)
            {
                byte[] le = WordsTo32BitLittleEndianBytes(words[i * 2], words[(i * 2) + 1], format);
                result[i] = BitConverter.ToSingle(le, 0);
            }
            return result;
        }

        public static ushort[] FloatArrayToWords(float[] values, EndianFormat format)
        {
            ushort[] words = new ushort[values.Length * 2];
            for (int i = 0; i < values.Length; i++)
            {
                byte[] le = BitConverter.GetBytes(values[i]);
                ushort[] pair = LittleEndian32BitBytesToWords(le, format);
                words[i * 2] = pair[0];
                words[(i * 2) + 1] = pair[1];
            }
            return words;
        }

        public static double[] WordsToDoubleArray(ushort[] words, EndianFormat format)
        {
            int count = words.Length / 4;
            double[] result = new double[count];
            for (int i = 0; i < count; i++)
            {
                int idx = i * 4;
                byte[] le = WordsTo64BitLittleEndianBytes(words[idx], words[idx + 1], words[idx + 2], words[idx + 3], format);
                result[i] = BitConverter.ToDouble(le, 0);
            }
            return result;
        }

        public static ushort[] DoubleArrayToWords(double[] values, EndianFormat format)
        {
            ushort[] words = new ushort[values.Length * 4];
            for (int i = 0; i < values.Length; i++)
            {
                byte[] le = BitConverter.GetBytes(values[i]);
                ushort[] quad = LittleEndian64BitBytesToWords(le, format);
                int idx = i * 4;
                words[idx] = quad[0];
                words[idx + 1] = quad[1];
                words[idx + 2] = quad[2];
                words[idx + 3] = quad[3];
            }
            return words;
        }

        /// <summary>
        /// Converts an array of 16-bit registers into a string according to character storage format
        /// (1 register = 1 character on high byte, 1 register = 2 characters non-swap, or swap).
        /// </summary>
        public static string WordsToString(ushort[] words, StringDataFormat dataFormat, Encoding? encoding = null)
        {
            if (words == null || words.Length == 0)
            {
                return string.Empty;
            }

            Encoding enc;
            if (encoding != null)
            {
                enc = encoding;
            }
            else
            {
                enc = Encoding.ASCII;
            }

            byte[] rawBytes;
            if (dataFormat == StringDataFormat.OneRegisterIs1Character)
            {
                // One character per register, only high byte (bits 8-15) is used.
                rawBytes = new byte[words.Length];
                for (int i = 0; i < words.Length; i++)
                {
                    rawBytes[i] = (byte)((words[i] >> 8) & 0xFF);
                }
            }
            else if (dataFormat == StringDataFormat.OneRegisterIs2CharacterSwap)
            {
                // Two characters per register, low byte first then high byte.
                rawBytes = new byte[words.Length * 2];
                for (int i = 0; i < words.Length; i++)
                {
                    rawBytes[i * 2] = (byte)(words[i] & 0xFF);
                    rawBytes[(i * 2) + 1] = (byte)((words[i] >> 8) & 0xFF);
                }
            }
            else
            {
                // OneRegisterIs2CharacterNonSwap: high byte first then low byte.
                rawBytes = WordsToRawBytes(words);
            }

            string text = enc.GetString(rawBytes);
            int nullIdx = text.IndexOf('\0');
            if (nullIdx >= 0)
            {
                return text.Substring(0, nullIdx);
            }
            return text;
        }

        public static string WordsToString(ushort[] words, Encoding? encoding = null)
        {
            return WordsToString(words, StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding);
        }

        public static ushort[] StringToWords(string value, Encoding? encoding = null)
        {
            if (string.IsNullOrEmpty(value))
            {
                return new ushort[] { 0x0000 };
            }

            Encoding enc;
            if (encoding != null)
            {
                enc = encoding;
            }
            else
            {
                enc = Encoding.ASCII;
            }

            byte[] textBytes = enc.GetBytes(value);
            return RawBytesToWords(textBytes);
        }

        /// <summary>
        /// Converts a string into 16-bit registers using the specified character storage format.
        /// The result always covers <paramref name="characterLength"/> characters (encoded bytes),
        /// so shorter text is padded with 0x00 and longer text is truncated.
        /// </summary>
        public static ushort[] StringToWords(string value, ushort characterLength, StringDataFormat dataFormat, Encoding? encoding = null)
        {
            if (characterLength == 0)
            {
                return new ushort[0];
            }

            Encoding enc;
            if (encoding != null)
            {
                enc = encoding;
            }
            else
            {
                enc = Encoding.ASCII;
            }

            string text = value ?? string.Empty;
            byte[] textBytes = enc.GetBytes(text);

            // The target area is fixed, so text is truncated or padded with 0x00 up to characterLength bytes.
            byte[] area = new byte[characterLength];
            int copyLength = textBytes.Length;
            if (copyLength > characterLength)
            {
                copyLength = characterLength;
            }
            Array.Copy(textBytes, 0, area, 0, copyLength);

            if (dataFormat == StringDataFormat.OneRegisterIs1Character)
            {
                // One character per register, stored in the high byte.
                ushort[] oneCharWords = new ushort[characterLength];
                for (int i = 0; i < characterLength; i++)
                {
                    oneCharWords[i] = (ushort)(area[i] << 8);
                }
                return oneCharWords;
            }

            ushort[] words = RawBytesToWords(area);
            if (dataFormat == StringDataFormat.OneRegisterIs2CharacterSwap)
            {
                // Two characters per register, low byte first then high byte.
                for (int i = 0; i < words.Length; i++)
                {
                    ushort word = words[i];
                    words[i] = (ushort)(((word & 0xFF) << 8) | ((word >> 8) & 0xFF));
                }
            }

            // OneRegisterIs2CharacterNonSwap keeps the high byte first order from RawBytesToWords.
            return words;
        }

        #endregion
    }
}
