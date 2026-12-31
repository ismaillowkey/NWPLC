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
            return bccByte.ToString("X2", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Builds a read register/word message packet for IDEC Maintenance protocol.
        /// </summary>
        public static byte[] BuildReadWordFrame(byte station, IdecAddress address, ushort wordCount)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }

            string stationText = FormatStation(station);
            char deviceCode;
            string formattedAddress;
            int countField;

            if (address.DeviceType == IdecDeviceType.TimerPreset || address.DeviceType == IdecDeviceType.TimerCurrent)
            {
                // Timer info reads use '_' with item count (10 hex chars per item: current, preset, flags).
                deviceCode = '_';
                formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                countField = wordCount;
            }
            else if (address.DeviceType == IdecDeviceType.CounterPreset || address.DeviceType == IdecDeviceType.CounterCurrent)
            {
                // Counter info reads use '`' with item count (10 hex chars per item: current, preset, flags).
                deviceCode = '`';
                formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                countField = wordCount;
            }
            else
            {
                GetWordDeviceCodeAndAddress(address, out deviceCode, out formattedAddress);
                countField = wordCount * 2;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append((char)ENQ);
            sb.Append(stationText);
            sb.Append("0R");
            sb.Append(deviceCode);
            sb.Append(formattedAddress);
            sb.Append(countField.ToString("X2", CultureInfo.InvariantCulture));

            return AppendBccAndCr(sb.ToString());
        }

        /// <summary>
        /// Builds a read bit/relay message packet for IDEC Maintenance protocol.
        /// </summary>
        public static byte[] BuildReadBitFrame(byte station, IdecAddress address, ushort bitCount)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }

            string stationText = FormatStation(station);

            if (bitCount <= 1)
            {
                char singleCode;
                string singleAddress;
                bool includesCountField;
                GetSingleBitDeviceCodeAndAddress(address, isWrite: false, out singleCode, out singleAddress, out includesCountField);

                StringBuilder singleBuilder = new StringBuilder();
                singleBuilder.Append((char)ENQ);
                singleBuilder.Append(stationText);
                singleBuilder.Append("0R");
                singleBuilder.Append(singleCode);
                singleBuilder.Append(singleAddress);
                if (includesCountField)
                {
                    singleBuilder.Append("01");
                }

                return AppendBccAndCr(singleBuilder.ToString());
            }

            char multiCode;
            string multiAddress;
            int countValue;
            GetMultiBitDeviceCodeAndAddress(address, bitCount, out multiCode, out multiAddress, out countValue);

            StringBuilder multiBuilder = new StringBuilder();
            multiBuilder.Append((char)ENQ);
            multiBuilder.Append(stationText);
            multiBuilder.Append("0R");
            multiBuilder.Append(multiCode);
            multiBuilder.Append(multiAddress);
            multiBuilder.Append(countValue.ToString("X2", CultureInfo.InvariantCulture));

            return AppendBccAndCr(multiBuilder.ToString());
        }

        /// <summary>
        /// Builds a write single or multiple registers/words message packet for IDEC Maintenance protocol.
        /// </summary>
        public static byte[] BuildWriteWordFrame(byte station, IdecAddress address, ushort[] values)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }

            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Values to write cannot be null or empty.", nameof(values));
            }

            string stationText = FormatStation(station);
            char deviceCode;
            string formattedAddress;
            GetWordDeviceCodeAndAddress(address, out deviceCode, out formattedAddress);

            int byteCount = values.Length * 2;

            StringBuilder sb = new StringBuilder();
            sb.Append((char)ENQ);
            sb.Append(stationText);
            sb.Append("0W");
            sb.Append(deviceCode);
            sb.Append(formattedAddress);
            sb.Append(byteCount.ToString("X2", CultureInfo.InvariantCulture));

            for (int i = 0; i < values.Length; i++)
            {
                sb.Append(values[i].ToString("X4", CultureInfo.InvariantCulture));
            }

            return AppendBccAndCr(sb.ToString());
        }

        /// <summary>
        /// Builds a write bit/relay message packet for IDEC Maintenance protocol.
        /// </summary>
        public static byte[] BuildWriteBitFrame(byte station, IdecAddress address, bool value)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }

            string stationText = FormatStation(station);
            char deviceCode;
            string formattedAddress;
            bool includesCountField;
            GetSingleBitDeviceCodeAndAddress(address, isWrite: true, out deviceCode, out formattedAddress, out includesCountField);

            StringBuilder sb = new StringBuilder();
            sb.Append((char)ENQ);
            sb.Append(stationText);
            sb.Append("0W");
            sb.Append(deviceCode);
            sb.Append(formattedAddress);
            if (includesCountField)
            {
                sb.Append("01");
            }

            if (value)
            {
                sb.Append("1");
            }
            else
            {
                sb.Append("0");
            }

            return AppendBccAndCr(sb.ToString());
        }

        /// <summary>
        /// Validates and extracts word data response from IDEC PLC reply frame.
        /// </summary>
        public static PlcResult<ushort[]> ParseReadWordResponse(byte[] response, int length, ushort expectedCount)
        {
            return ParseReadWordResponse(response, length, expectedCount, IdecDeviceType.DataRegister);
        }

        /// <summary>
        /// Validates and extracts word data response from IDEC PLC reply frame for the specified device type.
        /// </summary>
        public static PlcResult<ushort[]> ParseReadWordResponse(
            byte[] response,
            int length,
            ushort expectedCount,
            IdecDeviceType deviceType)
        {
            int payloadStart;
            int payloadLength;
            PlcResult validation = ValidateAckFrame(response, length, out payloadStart, out payloadLength);
            if (!validation.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(validation.ErrorMessage, validation.ErrorCode);
            }

            bool isTimerOrCounterInfo =
                deviceType == IdecDeviceType.TimerCurrent ||
                deviceType == IdecDeviceType.TimerPreset ||
                deviceType == IdecDeviceType.CounterCurrent ||
                deviceType == IdecDeviceType.CounterPreset;

            if (isTimerOrCounterInfo)
            {
                int neededInfoChars = expectedCount * 10;
                if (payloadLength < neededInfoChars)
                {
                    return PlcResult.Fail<ushort[]>(
                        "The timer/counter response data is too short for " + expectedCount + " items.",
                        PlcErrorCode.InvalidResponse);
                }

                // Each 10-char info item contains: current(4 BE) + preset(4 BE) + flags(2).
                int fieldOffset = 0;
                if (deviceType == IdecDeviceType.TimerPreset || deviceType == IdecDeviceType.CounterPreset)
                {
                    fieldOffset = 4;
                }

                ushort[] infoWords = new ushort[expectedCount];
                for (int i = 0; i < expectedCount; i++)
                {
                    int charIdx = payloadStart + (i * 10) + fieldOffset;
                    string hexWord = Encoding.ASCII.GetString(response, charIdx, 4);
                    ushort val;
                    if (!ushort.TryParse(hexWord, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
                    {
                        return PlcResult.Fail<ushort[]>(
                            "Failed to parse the hexadecimal timer/counter value at index " + i + ": " + hexWord,
                            PlcErrorCode.InvalidResponse);
                    }
                    infoWords[i] = val;
                }

                return PlcResult.Ok(infoWords);
            }

            int neededChars = expectedCount * 4;
            if (payloadLength < neededChars)
            {
                return PlcResult.Fail<ushort[]>(
                    "The response data is too short for " + expectedCount + " words.",
                    PlcErrorCode.InvalidResponse);
            }

            ushort[] words = new ushort[expectedCount];
            for (int i = 0; i < expectedCount; i++)
            {
                int charIdx = payloadStart + (i * 4);
                string hexWord = Encoding.ASCII.GetString(response, charIdx, 4);
                ushort val;
                if (!ushort.TryParse(hexWord, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
                {
                    return PlcResult.Fail<ushort[]>(
                        "Failed to parse the hexadecimal word value at index " + i + ": " + hexWord,
                        PlcErrorCode.InvalidResponse);
                }
                words[i] = val;
            }

            return PlcResult.Ok(words);
        }

        /// <summary>
        /// Validates and extracts a single bit value from an IDEC Maintenance ASCII reply frame.
        /// </summary>
        public static PlcResult<bool> ParseReadBitResponse(byte[] response, int length, IdecDeviceType deviceType)
        {
            int payloadStart;
            int payloadLength;
            PlcResult validation = ValidateAckFrame(response, length, out payloadStart, out payloadLength);
            if (!validation.IsSuccess)
            {
                return PlcResult.Fail<bool>(validation.ErrorMessage, validation.ErrorCode);
            }

            if (deviceType == IdecDeviceType.TimerContact || deviceType == IdecDeviceType.CounterContact)
            {
                // Timer ('_') and Counter ('`') N-item info returns 10 hex chars: current(4) + preset(4) + flags(2).
                if (payloadLength >= 10)
                {
                    string flagsHex = Encoding.ASCII.GetString(response, payloadStart + 8, 2);
                    int flagsValue;
                    if (!int.TryParse(flagsHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out flagsValue))
                    {
                        return PlcResult.Fail<bool>(
                            "Failed to parse IDEC bit status flags: " + flagsHex,
                            PlcErrorCode.InvalidResponse);
                    }

                    bool contactActive = (flagsValue & 0x80) != 0;
                    return PlcResult.Ok(contactActive);
                }
            }

            if (payloadLength == 1)
            {
                char bitChar = (char)response[payloadStart];
                if (bitChar == '1')
                {
                    return PlcResult.Ok(true);
                }
                if (bitChar == '0')
                {
                    return PlcResult.Ok(false);
                }

                return PlcResult.Fail<bool>(
                    "Invalid IDEC bit response character: '" + bitChar + "'.",
                    PlcErrorCode.InvalidResponse);
            }

            if (payloadLength >= 2)
            {
                string hexStr = Encoding.ASCII.GetString(response, payloadStart, 2);
                int val;
                if (!int.TryParse(hexStr, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
                {
                    return PlcResult.Fail<bool>(
                        "Failed to parse the hexadecimal IDEC bit value: " + hexStr,
                        PlcErrorCode.InvalidResponse);
                }

                return PlcResult.Ok((val & 0x01) != 0);
            }

            return PlcResult.Fail<bool>(
                "The IDEC PLC Maintenance ASCII bit read response contains no bit payload.",
                PlcErrorCode.InvalidResponse);
        }

        /// <summary>
        /// Validates an IDEC Maintenance ASCII write acknowledgement frame (ACK, status, BCC, and CR).
        /// </summary>
        public static PlcResult ParseWriteResponse(byte[] response, int length)
        {
            int payloadStart;
            int payloadLength;
            return ValidateAckFrame(response, length, out payloadStart, out payloadLength);
        }

        private static PlcResult ValidateAckFrame(byte[] response, int length, out int payloadStart, out int payloadLength)
        {
            payloadStart = 0;
            payloadLength = 0;

            if (response == null || length < 4)
            {
                return PlcResult.Fail("The IDEC PLC response is empty or too short.", PlcErrorCode.InvalidResponse);
            }

            if (response[0] == NAK)
            {
                string errCode = "Unknown";
                if (length >= 5)
                {
                    errCode = Encoding.ASCII.GetString(response, 3, 2);
                }
                else if (length >= 3)
                {
                    errCode = Encoding.ASCII.GetString(response, 1, 2);
                }

                if (length >= 8 && response[length - 1] == CR)
                {
                    string nakReceivedBcc = Encoding.ASCII.GetString(response, length - 3, 2);
                    string nakExpectedBcc = CalculateBcc(response, 0, length - 3);
                    if (!string.Equals(nakReceivedBcc, nakExpectedBcc, StringComparison.OrdinalIgnoreCase))
                    {
                        return PlcResult.Fail(
                            "The IDEC PLC responded with NAK (error code: " + errCode + ") and an invalid BCC.",
                            PlcErrorCode.ProtocolError);
                    }
                }

                return PlcResult.Fail("The IDEC PLC responded with NAK. Error code: " + errCode, PlcErrorCode.ProtocolError);
            }

            if (response[0] != ACK)
            {
                return PlcResult.Fail(
                    "The IDEC Maintenance ASCII response frame does not start with ACK/NAK (first byte: 0x" + response[0].ToString("X2", CultureInfo.InvariantCulture) + ").",
                    PlcErrorCode.InvalidResponse);
            }

            if (length < 7 || response[length - 1] != CR)
            {
                return PlcResult.Fail(
                    "The IDEC Maintenance ASCII ACK frame is too short or does not end with CR.",
                    PlcErrorCode.InvalidResponse);
            }

            string receivedBcc = Encoding.ASCII.GetString(response, length - 3, 2);
            string expectedBcc = CalculateBcc(response, 0, length - 3);
            if (!string.Equals(receivedBcc, expectedBcc, StringComparison.OrdinalIgnoreCase))
            {
                return PlcResult.Fail(
                    "IDEC Maintenance ASCII response BCC mismatch (received " + receivedBcc + ", expected " + expectedBcc + ").",
                    PlcErrorCode.InvalidResponse);
            }

            if (response[3] != '0')
            {
                char statusChar = (char)response[3];
                return PlcResult.Fail(
                    "The IDEC PLC returned Maintenance ASCII error status: '" + statusChar + "'.",
                    PlcErrorCode.ProtocolError);
            }

            payloadStart = 4;
            payloadLength = (length - 3) - payloadStart;
            return PlcResult.Ok();
        }

        private static string FormatStation(byte station)
        {
            if (station == 0)
            {
                return "FF";
            }

            return station.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static void GetWordDeviceCodeAndAddress(IdecAddress address, out char deviceCode, out string formattedAddress)
        {
            switch (address.DeviceType)
            {
                case IdecDeviceType.DataRegister:
                case IdecDeviceType.DataRegisterBit:
                    deviceCode = 'A';
                    formattedAddress = address.AddressNumber.ToString("X4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.InternalRelay:
                    deviceCode = 'l';
                    formattedAddress = ConvertToGroupBitValue(address.AddressNumber).ToString("X4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.Input:
                    deviceCode = 'X';
                    formattedAddress = ConvertToGroupBitValue(address.AddressNumber).ToString("D4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.Output:
                    deviceCode = 'Y';
                    formattedAddress = ConvertToGroupBitValue(address.AddressNumber).ToString("D4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.ShiftRegister:
                    deviceCode = 'R';
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.TimerPreset:
                case IdecDeviceType.TimerContact:
                    deviceCode = 'T';
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.TimerCurrent:
                    deviceCode = 't';
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.CounterPreset:
                case IdecDeviceType.CounterContact:
                    deviceCode = 'C';
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.CounterCurrent:
                    deviceCode = 'c';
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    break;

                default:
                    deviceCode = 'A';
                    formattedAddress = address.AddressNumber.ToString("X4", CultureInfo.InvariantCulture);
                    break;
            }
        }

        private static void GetSingleBitDeviceCodeAndAddress(
            IdecAddress address,
            bool isWrite,
            out char deviceCode,
            out string formattedAddress,
            out bool includesCountField)
        {
            switch (address.DeviceType)
            {
                case IdecDeviceType.Input:
                    if (isWrite)
                    {
                        deviceCode = 'x';
                        includesCountField = false;
                    }
                    else
                    {
                        deviceCode = 'X';
                        includesCountField = true;
                    }
                    formattedAddress = ConvertToGroupBitValue(address.AddressNumber).ToString("D4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.Output:
                    if (isWrite)
                    {
                        deviceCode = 'y';
                        includesCountField = false;
                    }
                    else
                    {
                        deviceCode = 'Y';
                        includesCountField = true;
                    }
                    formattedAddress = ConvertToGroupBitValue(address.AddressNumber).ToString("D4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.InternalRelay:
                    if (isWrite)
                    {
                        deviceCode = 'a';
                        includesCountField = false;
                    }
                    else
                    {
                        deviceCode = 'l';
                        includesCountField = true;
                    }
                    formattedAddress = ConvertToGroupBitValue(address.AddressNumber).ToString("X4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.ShiftRegister:
                    if (isWrite)
                    {
                        deviceCode = 'r';
                        includesCountField = false;
                    }
                    else
                    {
                        deviceCode = 'R';
                        includesCountField = true;
                    }
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    break;

                case IdecDeviceType.TimerContact:
                    if (isWrite)
                    {
                        deviceCode = 'T';
                    }
                    else
                    {
                        deviceCode = '_';
                    }
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    includesCountField = true;
                    break;

                case IdecDeviceType.CounterContact:
                    if (isWrite)
                    {
                        deviceCode = 'C';
                    }
                    else
                    {
                        deviceCode = '`';
                    }
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    includesCountField = true;
                    break;

                default:
                    GetWordDeviceCodeAndAddress(address, out deviceCode, out formattedAddress);
                    includesCountField = true;
                    break;
            }
        }

        private static void GetMultiBitDeviceCodeAndAddress(
            IdecAddress address,
            ushort bitCount,
            out char deviceCode,
            out string formattedAddress,
            out int countValue)
        {
            int packedBytes = (bitCount + 7) / 8;

            switch (address.DeviceType)
            {
                case IdecDeviceType.Input:
                    deviceCode = 'X';
                    formattedAddress = ConvertToGroupBitValue(address.AddressNumber).ToString("D4", CultureInfo.InvariantCulture);
                    countValue = packedBytes;
                    break;

                case IdecDeviceType.Output:
                    deviceCode = 'Y';
                    formattedAddress = ConvertToGroupBitValue(address.AddressNumber).ToString("D4", CultureInfo.InvariantCulture);
                    countValue = packedBytes;
                    break;

                case IdecDeviceType.InternalRelay:
                    deviceCode = 'l';
                    formattedAddress = ConvertToGroupBitValue(address.AddressNumber).ToString("X4", CultureInfo.InvariantCulture);
                    countValue = packedBytes;
                    break;

                case IdecDeviceType.ShiftRegister:
                    deviceCode = 'R';
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    countValue = packedBytes;
                    break;

                case IdecDeviceType.TimerContact:
                    deviceCode = '_';
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    countValue = bitCount;
                    break;

                case IdecDeviceType.CounterContact:
                    deviceCode = '`';
                    formattedAddress = address.AddressNumber.ToString("D4", CultureInfo.InvariantCulture);
                    countValue = bitCount;
                    break;

                default:
                    GetWordDeviceCodeAndAddress(address, out deviceCode, out formattedAddress);
                    countValue = bitCount;
                    break;
            }
        }

        /// <summary>
        /// Converts a linear 0-based bit index to IDEC decimal-group + bit (0..7) numbering,
        /// skipping digits 8 and 9 in the ones place (e.g. 7 -> 7, 8 -> 10, 15 -> 17, 64 -> 80).
        /// </summary>
        private static int ConvertToGroupBitValue(int linearBitIndex)
        {
            int groupIndex = linearBitIndex / 8;
            int bitIndex = linearBitIndex % 8;
            return (groupIndex * 10) + bitIndex;
        }

        private static byte[] AppendBccAndCr(string messageWithEnq)
        {
            byte[] msgBytes = Encoding.ASCII.GetBytes(messageWithEnq);
            string bcc = CalculateBcc(msgBytes, 0, msgBytes.Length);
            byte[] bccBytes = Encoding.ASCII.GetBytes(bcc);

            byte[] frame = new byte[msgBytes.Length + 2 + 1];
            Array.Copy(msgBytes, 0, frame, 0, msgBytes.Length);
            Array.Copy(bccBytes, 0, frame, msgBytes.Length, 2);
            frame[frame.Length - 1] = CR;

            return frame;
        }
    }
}
