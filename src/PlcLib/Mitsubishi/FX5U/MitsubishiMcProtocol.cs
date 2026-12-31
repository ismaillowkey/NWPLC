using System;
using System.Collections.Generic;
using System.Text;

namespace NWPLC.PlcLib.Mitsubishi
{
    /// <summary>
    /// Builder and parser for Mitsubishi MC Protocol 3E frame (binary) over TCP.
    /// Frame layout follows the MELSEC Communication Protocol reference manual (SH-080008):
    /// request subheader 0x5000, response subheader 0xD000, batch read command 0x0401, batch write command 0x1401,
    /// sub-command 0x0000 (word units) and 0x0001 (bit units).
    /// </summary>
    public static class MitsubishiMcProtocol
    {
        /// <summary>Request subheader for the 3E binary frame (bytes 0x50 0x00).</summary>
        public const ushort RequestSubHeader = 0x0050;

        /// <summary>Response subheader for the 3E binary frame (bytes 0xD0 0x00).</summary>
        public const ushort ResponseSubHeader = 0x00D0;

        /// <summary>Batch read command (0x0401).</summary>
        public const ushort CommandBatchRead = 0x0401;

        /// <summary>Batch write command (0x1401).</summary>
        public const ushort CommandBatchWrite = 0x1401;

        /// <summary>Sub-command for word units (0x0000).</summary>
        public const ushort SubCommandWord = 0x0000;

        /// <summary>Sub-command for bit units (0x0001).</summary>
        public const ushort SubCommandBit = 0x0001;

        /// <summary>Maximum number of word points in one batch read/write request.</summary>
        public const int MaxWordPoints = 960;

        /// <summary>Maximum number of bit points in one batch read/write request.</summary>
        public const int MaxBitPoints = 7168;

        /// <summary>Length of the 3E binary request header, excluding the request data length field content.</summary>
        public const int RequestHeaderLength = 9;

        /// <summary>Length of the 3E binary response header up to and including the request data length field.</summary>
        public const int ResponseHeaderLength = 9;

        /// <summary>
        /// Builds a 3E binary batch read request (command 0x0401).
        /// </summary>
        public static byte[] BuildBatchRead(
            MitsubishiAddress address,
            ushort points,
            bool bitUnits,
            byte networkNumber,
            byte pcNumber,
            ushort destinationModuleIo,
            byte destinationModuleStation,
            ushort monitoringTimer)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }

            if (bitUnits)
            {
                return BuildRequestCore(
                    address,
                    points,
                    CommandBatchRead,
                    SubCommandBit,
                    networkNumber,
                    pcNumber,
                    destinationModuleIo,
                    destinationModuleStation,
                    monitoringTimer,
                    null);
            }

            return BuildRequestCore(
                address,
                points,
                CommandBatchRead,
                SubCommandWord,
                networkNumber,
                pcNumber,
                destinationModuleIo,
                destinationModuleStation,
                monitoringTimer,
                null);
        }

        /// <summary>
        /// Builds a 3E binary batch write request (command 0x1401).
        /// For word units the payload is one little-endian 16-bit word per point.
        /// Bit units use two points per byte, high nibble first.
        /// </summary>
        public static byte[] BuildBatchWrite(
            MitsubishiAddress address,
            ushort[]? wordValues,
            bool[]? bitValues,
            byte networkNumber,
            byte pcNumber,
            ushort destinationModuleIo,
            byte destinationModuleStation,
            ushort monitoringTimer)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }

            if (bitValues != null)
            {
                if (bitValues.Length == 0)
                {
                    throw new ArgumentException("Bit values cannot be empty.", nameof(bitValues));
                }

                byte[] bitPayload = BitsToPayload(bitValues);

                return BuildRequestCore(
                    address,
                    (ushort)bitValues.Length,
                    CommandBatchWrite,
                    SubCommandBit,
                    networkNumber,
                    pcNumber,
                    destinationModuleIo,
                    destinationModuleStation,
                    monitoringTimer,
                    bitPayload);
            }

            if (wordValues == null || wordValues.Length == 0)
            {
                throw new ArgumentException("Word values cannot be null or empty.", nameof(wordValues));
            }

            byte[] wordPayload = new byte[wordValues.Length * 2];
            for (int i = 0; i < wordValues.Length; i++)
            {
                wordPayload[(i * 2)] = (byte)(wordValues[i] & 0xFF);
                wordPayload[(i * 2) + 1] = (byte)((wordValues[i] >> 8) & 0xFF);
            }

            return BuildRequestCore(
                address,
                (ushort)wordValues.Length,
                CommandBatchWrite,
                SubCommandWord,
                networkNumber,
                pcNumber,
                destinationModuleIo,
                destinationModuleStation,
                monitoringTimer,
                wordPayload);
        }

        private static byte[] BuildRequestCore(
            MitsubishiAddress address,
            ushort points,
            ushort command,
            ushort subCommand,
            byte networkNumber,
            byte pcNumber,
            ushort destinationModuleIo,
            byte destinationModuleStation,
            ushort monitoringTimer,
            byte[]? extraPayload)
        {
            // Device number is sent as a 3-byte little-endian value followed by a 1-byte device code
            // and a 2-byte little-endian point count. When a bit-in-word access is used, the word
            // device is addressed as (wordIndex * 16 + bitIndex) using the underlying word device code.
            int deviceNumber = address.DeviceIndex;
            byte deviceCode = address.DeviceCode;

            if (address.IsBitInWord)
            {
                deviceNumber = (address.DeviceIndex * 16) + address.BitIndex;
            }

            if (deviceNumber < 0 || deviceNumber > 0xFFFFFF)
            {
                throw new ArgumentOutOfRangeException(nameof(address), "Device number exceeds the 24-bit MC Protocol field.");
            }

            List<byte> body = new List<byte>(16);

            // Monitoring timer (2 bytes, little-endian), unit 250 ms.
            body.Add((byte)(monitoringTimer & 0xFF));
            body.Add((byte)((monitoringTimer >> 8) & 0xFF));

            // Command (2 bytes) + sub-command (2 bytes).
            body.Add((byte)(command & 0xFF));
            body.Add((byte)((command >> 8) & 0xFF));
            body.Add((byte)(subCommand & 0xFF));
            body.Add((byte)((subCommand >> 8) & 0xFF));

            // Device number (3 bytes little-endian).
            body.Add((byte)(deviceNumber & 0xFF));
            body.Add((byte)((deviceNumber >> 8) & 0xFF));
            body.Add((byte)((deviceNumber >> 16) & 0xFF));

            // Device code (1 byte).
            body.Add(deviceCode);

            // Number of device points (2 bytes little-endian).
            body.Add((byte)(points & 0xFF));
            body.Add((byte)((points >> 8) & 0xFF));

            if (extraPayload != null)
            {
                body.AddRange(extraPayload);
            }

            byte[] frame = new byte[RequestHeaderLength + body.Count];

            // Subheader 0x5000, little-endian on the wire.
            frame[0] = (byte)(RequestSubHeader & 0xFF);
            frame[1] = (byte)((RequestSubHeader >> 8) & 0xFF);
            frame[2] = networkNumber;
            frame[3] = pcNumber;
            frame[4] = (byte)(destinationModuleIo & 0xFF);
            frame[5] = (byte)((destinationModuleIo >> 8) & 0xFF);
            frame[6] = destinationModuleStation;

            // Request data length (2 bytes little-endian) = body length.
            frame[7] = (byte)(body.Count & 0xFF);
            frame[8] = (byte)((body.Count >> 8) & 0xFF);

            body.CopyTo(frame, RequestHeaderLength);
            return frame;
        }

        /// <summary>
        /// Parses a 3E binary response frame and returns the payload bytes after the end code.
        /// </summary>
        public static PlcResult<byte[]> ParseResponse(byte[] response, int expectedMinimumLength)
        {
            if (response == null || response.Length == 0)
            {
                return PlcResult.Fail<byte[]>("Received an empty response from the Mitsubishi PLC.");
            }

            if (expectedMinimumLength < 0)
            {
                expectedMinimumLength = 0;
            }

            if (response.Length < expectedMinimumLength)
            {
                return PlcResult.Fail<byte[]>(
                    "Incomplete response from the Mitsubishi PLC: expected at least " +
                    expectedMinimumLength + " bytes but received " + response.Length + " bytes.");
            }

            if (response.Length < ResponseHeaderLength + 2)
            {
                return PlcResult.Fail<byte[]>("Response is too short to contain the 3E header.");
            }

            ushort subHeader = (ushort)(response[0] | (response[1] << 8));
            if (subHeader != ResponseSubHeader)
            {
                return PlcResult.Fail<byte[]>(
                    "Unexpected response subheader 0x" + subHeader.ToString("X4") +
                    " (expected 0x" + ResponseSubHeader.ToString("X4") + ").");
            }

            ushort dataLength = (ushort)(response[7] | (response[8] << 8));

            if (response.Length < ResponseHeaderLength + dataLength)
            {
                return PlcResult.Fail<byte[]>(
                    "Response data length mismatch: header declares " + dataLength +
                    " bytes but only " + (response.Length - ResponseHeaderLength) + " bytes were received.");
            }

            int endCodeIndex = ResponseHeaderLength;
            ushort endCode = (ushort)(response[endCodeIndex] | (response[(endCodeIndex + 1)] << 8));

            if (endCode != 0x0000)
            {
                return PlcResult.Fail<byte[]>(
                    "Mitsubishi PLC returned error end code 0x" + endCode.ToString("X4") +
                    ": " + DescribeEndCode(endCode));
            }

            int payloadLength = dataLength - 2;
            if (payloadLength <= 0)
            {
                return PlcResult.Ok(new byte[0]);
            }

            if (response.Length < ResponseHeaderLength + 2 + payloadLength)
            {
                return PlcResult.Fail<byte[]>("Response payload is truncated.");
            }

            byte[] payload = new byte[payloadLength];
            Array.Copy(response, ResponseHeaderLength + 2, payload, 0, payloadLength);
            return PlcResult.Ok(payload);
        }

        /// <summary>
        /// Converts a word-unit payload (little-endian 16-bit words) into an array of ushort values.
        /// </summary>
        public static ushort[] PayloadToWords(byte[] payload, int wordCount)
        {
            if (payload == null)
            {
                return new ushort[0];
            }

            ushort[] words = new ushort[wordCount];
            for (int i = 0; i < wordCount; i++)
            {
                int lowIndex = i * 2;
                int highIndex = lowIndex + 1;

                if (highIndex >= payload.Length)
                {
                    break;
                }

                words[i] = (ushort)(payload[lowIndex] | (payload[highIndex] << 8));
            }

            return words;
        }

        // MC 3E uses the same packed representation for bit reads and writes.
        internal static byte[] BitsToPayload(bool[] bits)
        {
            if (bits == null || bits.Length == 0)
            {
                return new byte[0];
            }

            byte[] payload = new byte[(bits.Length + 1) / 2];
            for (int i = 0; i < bits.Length; i++)
            {
                if (!bits[i])
                {
                    continue;
                }

                if (i % 2 == 0)
                {
                    payload[i / 2] |= 0x10;
                }
                else
                {
                    payload[i / 2] |= 0x01;
                }
            }

            return payload;
        }

        /// <summary>
        /// Converts a bit-unit payload (packed nibbles, high nibble first) into an array of bool values.
        /// </summary>
        public static bool[] PayloadToBits(byte[] payload, int bitCount)
        {
            if (payload == null)
            {
                return new bool[0];
            }

            bool[] bits = new bool[bitCount];
            for (int i = 0; i < bitCount; i++)
            {
                int byteIndex = i / 2;

                if (byteIndex >= payload.Length)
                {
                    break;
                }

                int nibble;
                if ((i % 2) == 0)
                {
                    nibble = (payload[byteIndex] >> 4) & 0x0F;
                }
                else
                {
                    nibble = payload[byteIndex] & 0x0F;
                }

                if (nibble == 0x01)
                {
                    bits[i] = true;
                }
                else
                {
                    bits[i] = false;
                }
            }

            return bits;
        }

        /// <summary>
        /// Returns the expected response length for a batch read of the given point count.
        /// </summary>
        public static int GetExpectedReadResponseLength(int points, bool bitUnits)
        {
            int payloadLength;
            if (bitUnits)
            {
                payloadLength = (points + 1) / 2;
            }
            else
            {
                payloadLength = points * 2;
            }

            return ResponseHeaderLength + 2 + payloadLength;
        }

        /// <summary>
        /// Returns a human readable description for common MC Protocol end codes.
        /// </summary>
        public static string DescribeEndCode(ushort endCode)
        {
            if (endCode == 0xC050)
            {
                return "ASCII/binary mode mismatch between request and PLC.";
            }
            if (endCode == 0xC051)
            {
                return "Number of device points exceeds the maximum allowed.";
            }
            if (endCode == 0xC052)
            {
                return "Request data length does not match the actual data size.";
            }
            if (endCode == 0xC053)
            {
                return "Command or sub-command is not supported by the PLC.";
            }
            if (endCode == 0xC056)
            {
                return "Device number or device code is out of range.";
            }
            if (endCode == 0xC058)
            {
                return "Request could not be processed because the PLC is busy.";
            }
            if (endCode == 0xC059)
            {
                return "Command cannot be processed in the current PLC operating mode.";
            }
            if (endCode == 0xC05B)
            {
                return "Target device is write-protected or not writable.";
            }
            if (endCode == 0xC05C)
            {
                return "Request data content is invalid.";
            }
            if (endCode == 0xC061)
            {
                return "Request data length does not match the number of device points.";
            }
            if (endCode == 0xC06F)
            {
                return "MC Protocol frame could not be received correctly.";
            }
            return "Undefined error end code.";
        }

        /// <summary>
        /// Returns a hexadecimal dump of the given bytes, used for verbose error messages.
        /// </summary>
        public static string ToHexString(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder(data.Length * 3);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(' ');
                }
                sb.Append(data[i].ToString("X2"));
            }
            return sb.ToString();
        }
    }
}