using System;
using System.Collections.Generic;
using NWPLC.PlcLib.Mitsubishi;

namespace NWPLC.PlcLibServer.Mitsubishi
{
    /// <summary>
    /// Server side counterpart of <see cref="MitsubishiMcProtocol"/>.
    /// Decodes 3E binary requests coming from an MC Protocol client and builds the
    /// matching 3E binary responses (subheader 0xD000).
    /// </summary>
    public static class MitsubishiMcServerProtocol
    {
        /// <summary>End code returned when the request was processed successfully.</summary>
        public const ushort EndCodeSuccess = 0x0000;

        /// <summary>End code: number of device points exceeds the maximum allowed.</summary>
        public const ushort EndCodePointCountExceeded = 0xC051;

        /// <summary>End code: request data length does not match the actual data size.</summary>
        public const ushort EndCodeLengthMismatch = 0xC052;

        /// <summary>End code: command or sub-command is not supported.</summary>
        public const ushort EndCodeUnsupportedCommand = 0xC053;

        /// <summary>End code: device number or device code is out of range.</summary>
        public const ushort EndCodeDeviceOutOfRange = 0xC056;

        /// <summary>End code: request data content is invalid.</summary>
        public const ushort EndCodeInvalidData = 0xC05C;

        /// <summary>End code: request data length does not match the number of device points.</summary>
        public const ushort EndCodeLengthVsPointsMismatch = 0xC061;

        /// <summary>End code: MC Protocol frame could not be received correctly.</summary>
        public const ushort EndCodeFrameError = 0xC06F;

        /// <summary>Shortest possible batch read request body: timer + cmd + sub + device + points.</summary>
        private const int MinimumRequestBodyLength = 12;

        /// <summary>
        /// Parses a complete 3E binary request frame (header + body).
        /// Returns false and sets <paramref name="endCode"/> when the frame is invalid.
        /// </summary>
        public static bool TryParseRequest(
            byte[] frame,
            int offset,
            int count,
            out MitsubishiMcServerRequest? request,
            out ushort endCode,
            out string errorMessage)
        {
            request = null;
            endCode = EndCodeSuccess;
            errorMessage = string.Empty;

            if (frame == null)
            {
                endCode = EndCodeFrameError;
                errorMessage = "Request buffer is null.";
                return false;
            }

            if (offset < 0 || count < 0 || offset + count > frame.Length)
            {
                endCode = EndCodeFrameError;
                errorMessage = "Request buffer range is outside the buffer.";
                return false;
            }

            if (count < MitsubishiMcProtocol.RequestHeaderLength + MinimumRequestBodyLength)
            {
                endCode = EndCodeFrameError;
                errorMessage = "Request frame is too short to be a valid MC 3E batch request.";
                return false;
            }

            ushort subHeader = ReadUInt16LittleEndian(frame, offset);
            if (subHeader != MitsubishiMcProtocol.RequestSubHeader)
            {
                endCode = EndCodeFrameError;
                errorMessage = "Unexpected request subheader 0x" + subHeader.ToString("X4") +
                               " (expected 0x" + MitsubishiMcProtocol.RequestSubHeader.ToString("X4") + ").";
                return false;
            }

            ushort declaredLength = ReadUInt16LittleEndian(frame, offset + 7);
            int actualLength = count - MitsubishiMcProtocol.RequestHeaderLength;

            if (declaredLength != actualLength)
            {
                endCode = EndCodeLengthMismatch;
                errorMessage = "Request data length field says " + declaredLength +
                               " bytes but " + actualLength + " bytes were read.";
                return false;
            }

            int bodyOffset = offset + MitsubishiMcProtocol.RequestHeaderLength;

            MitsubishiMcServerRequest parsed = new MitsubishiMcServerRequest();
            parsed.NetworkNumber = frame[offset + 2];
            parsed.PcNumber = frame[offset + 3];
            parsed.DestinationModuleIo = ReadUInt16LittleEndian(frame, offset + 4);
            parsed.DestinationModuleStation = frame[offset + 6];
            parsed.MonitoringTimer = ReadUInt16LittleEndian(frame, bodyOffset);
            parsed.Command = ReadUInt16LittleEndian(frame, bodyOffset + 2);
            parsed.SubCommand = ReadUInt16LittleEndian(frame, bodyOffset + 4);
            parsed.DeviceNumber = ReadUInt24LittleEndian(frame, bodyOffset + 6);
            parsed.DeviceCode = frame[bodyOffset + 9];
            parsed.Points = ReadUInt16LittleEndian(frame, bodyOffset + 10);

            int payloadLength = declaredLength - MinimumRequestBodyLength;
            if (payloadLength > 0)
            {
                byte[] payload = new byte[payloadLength];
                Array.Copy(frame, bodyOffset + MinimumRequestBodyLength, payload, 0, payloadLength);
                parsed.Payload = payload;
            }

            request = parsed;
            return true;
        }

        /// <summary>
        /// Validates a parsed request against command support, point limits, device table
        /// and payload sizing. Calls <c>errorMessage</c> with a description when it fails.
        /// </summary>
        public static bool ValidateRequest(
            MitsubishiMcServerRequest request,
            out ushort endCode,
            out string errorMessage)
        {
            endCode = EndCodeSuccess;
            errorMessage = string.Empty;

            if (request == null)
            {
                endCode = EndCodeFrameError;
                errorMessage = "Request is null.";
                return false;
            }

            bool supportedCommand = request.IsRead || request.IsWrite;
            if (!supportedCommand)
            {
                endCode = EndCodeUnsupportedCommand;
                errorMessage = "Command 0x" + request.Command.ToString("X4") +
                               " is not supported. Only 0x0401 (batch read) and 0x1401 (batch write) are handled.";
                return false;
            }

            bool supportedSubCommand = request.IsWordUnits || request.IsBitUnits;
            if (!supportedSubCommand)
            {
                endCode = EndCodeUnsupportedCommand;
                errorMessage = "Sub-command 0x" + request.SubCommand.ToString("X4") +
                               " is not supported. Only 0x0000 (word units) and 0x0001 (bit units) are handled.";
                return false;
            }

            if (request.Points <= 0)
            {
                endCode = EndCodePointCountExceeded;
                errorMessage = "Device point count must be at least 1.";
                return false;
            }

            if (request.IsWordUnits)
            {
                if (request.Points > MitsubishiMcProtocol.MaxWordPoints)
                {
                    endCode = EndCodePointCountExceeded;
                    errorMessage = "Requested " + request.Points + " word points but the maximum is " +
                                   MitsubishiMcProtocol.MaxWordPoints + ".";
                    return false;
                }
            }
            else
            {
                if (request.Points > MitsubishiMcProtocol.MaxBitPoints)
                {
                    endCode = EndCodePointCountExceeded;
                    errorMessage = "Requested " + request.Points + " bit points but the maximum is " +
                                   MitsubishiMcProtocol.MaxBitPoints + ".";
                    return false;
                }
            }

            MitsubishiMcDeviceInfo? device;
            if (!MitsubishiMcDeviceCatalog.TryGet(request.DeviceCode, out device) || device == null)
            {
                endCode = EndCodeDeviceOutOfRange;
                errorMessage = "Unknown device code 0x" + request.DeviceCode.ToString("X2") + ".";
                return false;
            }

            // A bit device can only be addressed with bit units and a word device only with word units.
            // The MC protocol rejects the mismatch instead of silently converting it.
            if (request.IsBitUnits && !device.IsBitDevice)
            {
                endCode = EndCodeDeviceOutOfRange;
                errorMessage = "Device " + device.Name + " is a word device and cannot be read or written with bit units.";
                return false;
            }

            if (request.IsWordUnits && device.IsBitDevice)
            {
                endCode = EndCodeDeviceOutOfRange;
                errorMessage = "Device " + device.Name + " is a bit device and cannot be read or written with word units.";
                return false;
            }

            long lastIndex = (long)request.DeviceNumber + request.Points - 1;
            if (lastIndex > device.MaxIndex)
            {
                endCode = EndCodeDeviceOutOfRange;
                errorMessage = "Request range " + request.DeviceNumber + ".." + lastIndex +
                               " exceeds the last address " + device.MaxIndex + " of device " + device.Name + ".";
                return false;
            }

            if (request.IsWrite)
            {
                int expectedPayloadLength;
                if (request.IsWordUnits)
                {
                    expectedPayloadLength = request.Points * 2;
                }
                else
                {
                    // Bit writes carry one byte per point, unlike bit reads which pack nibbles.
                    expectedPayloadLength = request.Points;
                }

                if (request.Payload.Length != expectedPayloadLength)
                {
                    endCode = EndCodeLengthVsPointsMismatch;
                    errorMessage = "Write payload is " + request.Payload.Length +
                                   " bytes but " + request.Points + " points require " +
                                   expectedPayloadLength + " bytes.";
                    return false;
                }
            }
            else
            {
                if (request.Payload.Length != 0)
                {
                    endCode = EndCodeInvalidData;
                    errorMessage = "A batch read request must not carry a data payload (" +
                                   request.Payload.Length + " unexpected bytes).";
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Builds a normal response frame with the given end code and optional data section.
        /// </summary>
        public static byte[] BuildResponse(MitsubishiMcServerRequest request, ushort endCode, byte[]? payload)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            int payloadLength = 0;
            if (payload != null)
            {
                payloadLength = payload.Length;
            }

            // Response data length = end code (2 bytes) + payload.
            int responseDataLength = 2 + payloadLength;
            byte[] frame = new byte[MitsubishiMcProtocol.ResponseHeaderLength + responseDataLength];

            frame[0] = (byte)(MitsubishiMcProtocol.ResponseSubHeader & 0xFF);
            frame[1] = (byte)((MitsubishiMcProtocol.ResponseSubHeader >> 8) & 0xFF);
            frame[2] = request.NetworkNumber;
            frame[3] = request.PcNumber;
            frame[4] = (byte)(request.DestinationModuleIo & 0xFF);
            frame[5] = (byte)((request.DestinationModuleIo >> 8) & 0xFF);
            frame[6] = request.DestinationModuleStation;

            frame[7] = (byte)(responseDataLength & 0xFF);
            frame[8] = (byte)((responseDataLength >> 8) & 0xFF);

            frame[9] = (byte)(endCode & 0xFF);
            frame[10] = (byte)((endCode >> 8) & 0xFF);

            if (payloadLength > 0)
            {
                Array.Copy(payload!, 0, frame, MitsubishiMcProtocol.ResponseHeaderLength + 2, payloadLength);
            }

            return frame;
        }

        /// <summary>
        /// Builds an error response when the request could not be decoded at all.
        /// Uses conservative zero header fields because no request data is available.
        /// </summary>
        public static byte[] BuildErrorResponse(ushort endCode)
        {
            byte[] frame = new byte[MitsubishiMcProtocol.ResponseHeaderLength + 2];

            frame[0] = (byte)(MitsubishiMcProtocol.ResponseSubHeader & 0xFF);
            frame[1] = (byte)((MitsubishiMcProtocol.ResponseSubHeader >> 8) & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0xFF;
            frame[4] = 0xFF;
            frame[5] = 0x03;
            frame[6] = 0x00;

            // Only the end code travels back; the data length is 2.
            frame[7] = 0x02;
            frame[8] = 0x00;

            frame[9] = (byte)(endCode & 0xFF);
            frame[10] = (byte)((endCode >> 8) & 0xFF);

            return frame;
        }

        /// <summary>
        /// Encodes word values into the MC word-unit data section (little-endian 16-bit words).
        /// </summary>
        public static byte[] EncodeWordPayload(ushort[] words)
        {
            if (words == null || words.Length == 0)
            {
                return new byte[0];
            }

            byte[] payload = new byte[words.Length * 2];

            for (int i = 0; i < words.Length; i++)
            {
                payload[i * 2] = (byte)(words[i] & 0xFF);
                payload[(i * 2) + 1] = (byte)((words[i] >> 8) & 0xFF);
            }

            return payload;
        }

        /// <summary>
        /// Encodes bit values into the MC bit-unit read data section.
        /// MC Protocol packs two bits per byte with the first point in the high nibble.
        /// </summary>
        public static byte[] EncodeBitReadPayload(bool[] bits)
        {
            if (bits == null || bits.Length == 0)
            {
                return new byte[0];
            }

            int byteCount = (bits.Length + 1) / 2;
            byte[] payload = new byte[byteCount];

            for (int i = 0; i < bits.Length; i++)
            {
                int byteIndex = i / 2;
                int nibbleValue;

                if (bits[i])
                {
                    nibbleValue = 0x01;
                }
                else
                {
                    nibbleValue = 0x00;
                }

                if ((i % 2) == 0)
                {
                    // Even points occupy the high nibble.
                    payload[byteIndex] = (byte)((payload[byteIndex] & 0x0F) | (nibbleValue << 4));
                }
                else
                {
                    // Odd points occupy the low nibble.
                    payload[byteIndex] = (byte)((payload[byteIndex] & 0xF0) | nibbleValue);
                }
            }

            return payload;
        }

        /// <summary>
        /// Decodes a word-unit write payload into 16-bit word values.
        /// </summary>
        public static ushort[] DecodeWordPayload(byte[] payload, int pointCount)
        {
            if (payload == null)
            {
                return new ushort[0];
            }

            ushort[] words = new ushort[pointCount];

            for (int i = 0; i < pointCount; i++)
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

        /// <summary>
        /// Decodes a bit-unit write payload into boolean values.
        /// Bit writes carry one byte per point where any non-zero value means ON.
        /// </summary>
        public static bool[] DecodeBitWritePayload(byte[] payload, int pointCount)
        {
            if (payload == null)
            {
                return new bool[0];
            }

            bool[] bits = new bool[pointCount];

            for (int i = 0; i < pointCount; i++)
            {
                if (i >= payload.Length)
                {
                    break;
                }

                if (payload[i] != 0x00)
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
        /// Describes an end code in words, mirrored from the client side helper.
        /// </summary>
        public static string DescribeEndCode(ushort endCode)
        {
            return MitsubishiMcProtocol.DescribeEndCode(endCode);
        }

        private static ushort ReadUInt16LittleEndian(byte[] buffer, int index)
        {
            return (ushort)(buffer[index] | (buffer[index + 1] << 8));
        }

        private static int ReadUInt24LittleEndian(byte[] buffer, int index)
        {
            return buffer[index] | (buffer[index + 1] << 8) | (buffer[index + 2] << 16);
        }
    }
}