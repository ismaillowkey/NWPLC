using System;
using System.Text;

namespace NWPLC.PlcLib.Siemens
{
    /// <summary>
    /// Encoder and decoder for the Siemens S7 STRING format.
    /// An S7 STRING is stored as [maximum length][actual length][characters...] in consecutive bytes.
    /// </summary>
    public static class SiemensS7String
    {
        /// <summary>Number of header bytes before the character data (max length + actual length).</summary>
        public const int HeaderLength = 2;

        /// <summary>Maximum character capacity allowed by the S7 STRING header.</summary>
        public const int MaxLength = 254;

        /// <summary>
        /// Encodes a value into an S7 STRING payload of exactly <paramref name="maxLength"/> + 2 bytes.
        /// Remaining characters are zero-padded.
        /// </summary>
        public static byte[] Encode(string value, int maxLength, Encoding? encoding)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            if (maxLength <= 0 || maxLength > MaxLength)
            {
                throw new ArgumentException(
                    "S7 STRING maximum length must be between 1 and " + MaxLength + " characters.",
                    nameof(maxLength));
            }

            Encoding encoder = encoding;
            if (encoder == null)
            {
                encoder = Encoding.ASCII;
            }

            byte[] text = encoder.GetBytes(value);
            if (text.Length > maxLength)
            {
                throw new ArgumentException(
                    "String value (" + text.Length + " bytes) exceeds the S7 STRING maximum length (" +
                    maxLength + ").",
                    nameof(value));
            }

            byte[] payload = new byte[HeaderLength + maxLength];
            payload[0] = (byte)maxLength;
            payload[1] = (byte)text.Length;
            Array.Copy(text, 0, payload, HeaderLength, text.Length);
            return payload;
        }

        /// <summary>
        /// Decodes an S7 STRING payload ([max][actual][chars...]) into a string.
        /// </summary>
        public static PlcResult<string> Decode(byte[] raw, Encoding? encoding)
        {
            if (raw == null || raw.Length < HeaderLength)
            {
                return PlcResult.Fail<string>(
                    "S7 STRING payload is missing the 2-byte length header.",
                    PlcErrorCode.InvalidResponse);
            }

            int maxLength = raw[0];
            int actualLength = raw[1];

            if (actualLength > maxLength)
            {
                return PlcResult.Fail<string>(
                    "S7 STRING header is inconsistent: actual length " + actualLength +
                    " exceeds maximum length " + maxLength + ".",
                    PlcErrorCode.InvalidResponse);
            }

            if (actualLength > raw.Length - HeaderLength)
            {
                return PlcResult.Fail<string>(
                    "S7 STRING payload is truncated: header declares " + actualLength +
                    " characters but only " + (raw.Length - HeaderLength) + " bytes were read.",
                    PlcErrorCode.InvalidResponse);
            }

            Encoding decoder = encoding;
            if (decoder == null)
            {
                decoder = Encoding.ASCII;
            }

            string text = decoder.GetString(raw, HeaderLength, actualLength);
            return PlcResult<string>.Ok(text);
        }
    }
}