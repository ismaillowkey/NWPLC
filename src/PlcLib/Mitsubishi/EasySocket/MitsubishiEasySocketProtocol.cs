using System;

namespace NWPLC.PlcLib.Mitsubishi
{
    /// <summary>
    /// Internal frame builder, device address encoder, and response parser for the
    /// MELSOFT EasySocket Q-series binary Ethernet protocol (TCP port 5007 / UDP port 5006).
    /// </summary>
    internal static class MitsubishiEasySocketProtocol
    {
        internal const int RequestHeaderSize = 33;
        internal const int OuterHeaderSize = 21;
        internal const int ResponseSubheaderSize = 35;
        internal const int ResponseDataOffset = 41; // 35 + 6

        /// <summary>
        /// Builds the 6-byte EasySocket device descriptor from a device code and numeric point index.
        /// Format: [0]=deviceCode, [1]=extCode (0x00 for 16-bit range or ZR; deviceCode when > 0xFFFF),
        /// [2..5]=32-bit little-endian point address.
        /// </summary>
        internal static byte[] EncodeDevice6Bytes(byte deviceCode, int deviceIndex, int pointSpan)
        {
            byte[] dev = new byte[6];
            uint pointAddress = (uint)deviceIndex;

            dev[0] = deviceCode;

            if (deviceCode == 0xB0)
            {
                // ZR already uses direct 32-bit indexing with extCode = 0x00.
                dev[1] = 0x00;
            }
            else if (pointAddress + (uint)pointSpan > 0xFFFF)
            {
                dev[1] = deviceCode;
            }
            else
            {
                dev[1] = 0x00;
            }

            dev[2] = (byte)(pointAddress & 0xFF);
            dev[3] = (byte)((pointAddress >> 8) & 0xFF);
            dev[4] = (byte)((pointAddress >> 16) & 0xFF);
            dev[5] = (byte)((pointAddress >> 24) & 0xFF);

            return dev;
        }

        /// <summary>
        /// Builds an inner DeviceRead command payload (14 bytes: 04 01 00 00 00 00 + dev[6] + count[2]).
        /// </summary>
        internal static byte[] BuildDeviceReadCommand(byte deviceCode, int startIndex, ushort wordCount)
        {
            byte[] cmd = new byte[14];
            byte[] dev = EncodeDevice6Bytes(deviceCode, startIndex, wordCount);

            cmd[0] = 0x04;
            cmd[1] = 0x01;
            cmd[2] = 0x00;
            cmd[3] = 0x00;
            cmd[4] = 0x00;
            cmd[5] = 0x00;

            Buffer.BlockCopy(dev, 0, cmd, 6, 6);

            cmd[12] = (byte)(wordCount & 0xFF);
            cmd[13] = (byte)((wordCount >> 8) & 0xFF);

            return cmd;
        }

        /// <summary>
        /// Builds an inner DeviceWrite command payload (14 + values.Length * 2 bytes:
        /// 14 01 00 00 00 00 + dev[6] + count[2] + 16-bit LE words).
        /// </summary>
        internal static byte[] BuildDeviceWriteCommand(byte deviceCode, int startIndex, ushort[] values)
        {
            ushort count = (ushort)values.Length;
            byte[] cmd = new byte[14 + (count * 2)];
            byte[] dev = EncodeDevice6Bytes(deviceCode, startIndex, count);

            cmd[0] = 0x14;
            cmd[1] = 0x01;
            cmd[2] = 0x00;
            cmd[3] = 0x00;
            cmd[4] = 0x00;
            cmd[5] = 0x00;

            Buffer.BlockCopy(dev, 0, cmd, 6, 6);

            cmd[12] = (byte)(count & 0xFF);
            cmd[13] = (byte)((count >> 8) & 0xFF);

            for (int i = 0; i < count; i++)
            {
                int offset = 14 + (i * 2);
                cmd[offset] = (byte)(values[i] & 0xFF);
                cmd[offset + 1] = (byte)((values[i] >> 8) & 0xFF);
            }

            return cmd;
        }

        /// <summary>
        /// Builds a Random Bit Write command payload (14 02 00 00 00 00 + counts + bit entries + packed value)
        /// used for writing a single bit or sequential bit array via MELSOFT EasySocket.
        /// </summary>
        internal static byte[] BuildBitWriteCommand(byte deviceCode, int startIndex, bool[] values)
        {
            byte bitCount = (byte)values.Length;
            int valueBytes = ((values.Length + 15) / 16) * 2;
            int entriesOffset = 10;
            int valuesOffset = entriesOffset + (bitCount * 10);
            byte[] cmd = new byte[valuesOffset + valueBytes];

            cmd[0] = 0x14;
            cmd[1] = 0x02;
            cmd[2] = 0x00;
            cmd[3] = 0x00;
            cmd[4] = 0x00;
            cmd[5] = 0x00;
            cmd[6] = 0x00;     // word write count
            cmd[7] = bitCount; // bit write count
            cmd[8] = 0x00;     // dword write count
            cmd[9] = 0x00;

            for (int i = 0; i < bitCount; i++)
            {
                byte[] dev = EncodeDevice6Bytes(deviceCode, startIndex + i, 1);
                int entryPos = entriesOffset + (i * 10);
                Buffer.BlockCopy(dev, 0, cmd, entryPos, 6);
                // Bytes +6..+9 in each 10-byte random entry remain 0x00.
            }

            // Pack 16 bits per little-endian ushort word.
            for (int i = 0; i < bitCount; i++)
            {
                if (values[i])
                {
                    int wordIndex = i / 16;
                    int bitIndex = i % 16;
                    int bytePos = valuesOffset + (wordIndex * 2) + (bitIndex / 8);
                    cmd[bytePos] |= (byte)(1 << (bitIndex % 8));
                }
            }

            return cmd;
        }

        /// <summary>
        /// Wraps an inner EasySocket command payload with the 33-byte MELSOFT Qn Ethernet header.
        /// </summary>
        internal static byte[] BuildPacket(
            ushort sequenceNumber,
            byte networkNumber,
            byte pcNumber,
            ushort destinationModuleIo,
            byte destinationModuleStation,
            byte[] innerCommand)
        {
            byte[] packet = new byte[RequestHeaderSize + innerCommand.Length];
            ushort maskedIo = (ushort)(destinationModuleIo & 0x03FF);
            ushort lengthAfter21 = (ushort)(12 + innerCommand.Length);

            packet[0] = 0x57;
            packet[1] = 0x00;
            packet[2] = (byte)(sequenceNumber & 0xFF);
            packet[3] = (byte)((sequenceNumber >> 8) & 0xFF);
            packet[4] = 0x00;

            if (networkNumber == 0 && pcNumber == 0xFF)
            {
                packet[5] = 0x51;
            }
            else
            {
                packet[5] = 0x11;
            }

            packet[6] = 0x11;
            packet[7] = 0x07;
            packet[8] = 0x00;
            packet[9] = networkNumber;
            packet[10] = pcNumber;
            packet[11] = (byte)(maskedIo & 0xFF);
            packet[12] = (byte)((maskedIo >> 8) & 0xFF);
            packet[13] = 0x00;
            packet[14] = 0x00;
            packet[15] = 0xFE;
            packet[16] = 0x03;
            packet[17] = 0x00;
            packet[18] = 0x00;
            packet[19] = (byte)(lengthAfter21 & 0xFF);
            packet[20] = (byte)((lengthAfter21 >> 8) & 0xFF);

            packet[21] = 0x1C;
            packet[22] = 0xA8;
            packet[23] = 0x0A;
            packet[24] = 0x08;
            packet[25] = (byte)(maskedIo & 0xFF);
            packet[26] = (byte)((maskedIo >> 8) & 0xFF);
            packet[27] = (byte)(destinationModuleStation & 0x0F);
            packet[28] = 0x00;
            packet[29] = 0x00;
            packet[30] = 0x00;
            packet[31] = 0x00;
            packet[32] = 0x04;

            Buffer.BlockCopy(innerCommand, 0, packet, RequestHeaderSize, innerCommand.Length);
            return packet;
        }

        /// <summary>
        /// Checks whether an incoming UDP datagram requests a 3-byte MELSOFT acknowledgement packet.
        /// </summary>
        internal static bool NeedsUdpAck(byte[] response, int length)
        {
            if (length < 3)
            {
                return false;
            }

            return (response[1] & 0x40) != 0;
        }

        /// <summary>
        /// Builds the 3-byte UDP acknowledgement frame ([0xD1, resp[1] | 0x80, resp[2]]).
        /// </summary>
        internal static byte[] BuildUdpAck(byte[] response)
        {
            return new byte[]
            {
                0xD1,
                (byte)(response[1] | 0x80),
                response[2]
            };
        }

        /// <summary>
        /// Extracts the payload length encoded after the 21-byte outer MELSOFT header.
        /// </summary>
        internal static int GetPayloadLengthAfterOuterHeader(byte[] header)
        {
            if (header == null || header.Length < OuterHeaderSize)
            {
                return -1;
            }

            return header[19] | (header[20] << 8);
        }

        /// <summary>
        /// Validates a MELSOFT EasySocket response frame and extracts the data payload bytes.
        /// </summary>
        internal static PlcResult<byte[]> ValidateAndExtractPayload(
            byte[] response,
            int responseLength,
            ushort expectedSequence,
            int expectedDataBytes)
        {
            // Keep parameter for signature compatibility; real Mitsubishi Q PLCs return
            // their own internal frame counter at bytes [2..3] instead of echoing request seq.
            _ = expectedSequence;

            if (response == null || responseLength < ResponseDataOffset)
            {
                string rawHex = FormatRawHex(response, responseLength);
                return PlcResult.Fail<byte[]>(
                    $"EasySocket response too short ({responseLength} bytes; expected at least {ResponseDataOffset} bytes). RAW: {rawHex}",
                    PlcErrorCode.InvalidResponse);
            }

            if (response[0] != 0xD7 && response[0] != 0x57)
            {
                string rawHex = FormatRawHex(response, responseLength);
                return PlcResult.Fail<byte[]>(
                    $"Invalid EasySocket response subheader: 0x{response[0]:X2} (expected 0xD7 or 0x57). RAW: {rawHex}",
                    PlcErrorCode.InvalidResponse);
            }

            int declaredAfter21 = response[19] | (response[20] << 8);
            if (responseLength - OuterHeaderSize < declaredAfter21)
            {
                string rawHex = FormatRawHex(response, responseLength);
                return PlcResult.Fail<byte[]>(
                    $"EasySocket response truncated: received {responseLength} bytes, declared {OuterHeaderSize + declaredAfter21} bytes. RAW: {rawHex}",
                    PlcErrorCode.InvalidResponse);
            }

            ushort endCode = (ushort)(response[39] | (response[40] << 8));
            if (endCode != 0)
            {
                return PlcResult.Fail<byte[]>(
                    $"EasySocket error end code: 0x{endCode:X4} ({DescribeEndCode(endCode)}).",
                    endCode);
            }

            if (expectedDataBytes == 0)
            {
                return PlcResult.Ok(Array.Empty<byte>());
            }

            int requiredLength = ResponseDataOffset + expectedDataBytes;
            if (responseLength < requiredLength)
            {
                string rawHex = FormatRawHex(response, responseLength);
                return PlcResult.Fail<byte[]>(
                    $"EasySocket response payload truncated: received {responseLength} bytes, need at least {requiredLength} bytes. RAW: {rawHex}",
                    PlcErrorCode.InvalidResponse);
            }

            byte[] payload = new byte[expectedDataBytes];
            Buffer.BlockCopy(response, ResponseDataOffset, payload, 0, expectedDataBytes);
            return PlcResult.Ok(payload);
        }

        private static string FormatRawHex(byte[]? buffer, int length)
        {
            if (buffer == null || length <= 0)
            {
                return "<empty>";
            }

            int count = length;
            if (count > buffer.Length)
            {
                count = buffer.Length;
            }
            if (count > 96)
            {
                count = 96;
            }

            return BitConverter.ToString(buffer, 0, count);
        }

        /// <summary>
        /// Returns a concise human-readable description for common Mitsubishi end codes.
        /// </summary>
        internal static string DescribeEndCode(ushort endCode)
        {
            if (endCode == 0xC051) return "Read/write point count is out of range";
            if (endCode == 0xC056) return "Read/write request exceeds maximum address range";
            if (endCode == 0xC059) return "Command or subcommand not supported by target module";
            if (endCode == 0xC05B) return "CPU module cannot read or write the specified device";
            if (endCode == 0xC05C) return "Invalid request content or subcommand for this device";
            if (endCode == 0xC05F) return "Command cannot be executed on target network or station";
            if (endCode == 0xC060) return "Request content error";
            if (endCode == 0xC061) return "Request data length does not match character count";
            return $"Code 0x{endCode:X4}";
        }
    }
}
