using System;
using System.Globalization;
using System.Text;
using NWPLC.PlcLib.Idec;

namespace NWPLC.PlcLibServer.Idec
{
    /// <summary>
    /// Server side counterpart of <see cref="IdecModbusProtocol"/> and
    /// <see cref="IdecMaintenanceProtocol"/>.
    /// Decodes requests coming from an IDEC client and builds the matching responses
    /// for both transports the IDEC client can speak:
    /// Modbus TCP (port 502) and IDEC Maintenance / Computer Link ASCII (port 2101).
    /// </summary>
    public static class IdecServerProtocol
    {
        #region Modbus constants

        /// <summary>Modbus function code: read coils (bit devices).</summary>
        public const byte FunctionReadCoils = 0x01;

        /// <summary>Modbus function code: read discrete inputs (X devices).</summary>
        public const byte FunctionReadDiscreteInputs = 0x02;

        /// <summary>Modbus function code: read holding registers (word devices).</summary>
        public const byte FunctionReadHoldingRegisters = 0x03;

        /// <summary>Modbus function code: write single coil.</summary>
        public const byte FunctionWriteSingleCoil = 0x05;

        /// <summary>Modbus function code: write single register.</summary>
        public const byte FunctionWriteSingleRegister = 0x06;

        /// <summary>Modbus function code: write multiple coils.</summary>
        public const byte FunctionWriteMultipleCoils = 0x0F;

        /// <summary>Modbus function code: write multiple registers.</summary>
        public const byte FunctionWriteMultipleRegisters = 0x10;

        /// <summary>Modbus exception: the function code is not supported.</summary>
        public const byte ExceptionIllegalFunction = 0x01;

        /// <summary>Modbus exception: the address range is not mapped.</summary>
        public const byte ExceptionIllegalDataAddress = 0x02;

        /// <summary>Modbus exception: the quantity or value is invalid.</summary>
        public const byte ExceptionIllegalDataValue = 0x03;

        /// <summary>Modbus TCP header length: transaction + protocol + length + unit id.</summary>
        public const int MbapHeaderLength = 7;

        /// <summary>Largest coil quantity a Modbus read may request.</summary>
        public const int MaxModbusBitQuantity = 2000;

        /// <summary>Largest register quantity a Modbus read may request.</summary>
        public const int MaxModbusWordQuantity = 125;

        #endregion

        #region Maintenance constants

        /// <summary>ENQ control character that starts a Maintenance ASCII request.</summary>
        public const byte Enq = IdecMaintenanceProtocol.ENQ;

        /// <summary>ACK control character that starts a successful Maintenance ASCII response.</summary>
        public const byte Ack = IdecMaintenanceProtocol.ACK;

        /// <summary>NAK control character that starts a rejected Maintenance ASCII response.</summary>
        public const byte Nak = IdecMaintenanceProtocol.NAK;

        /// <summary>CR control character that terminates a Maintenance ASCII frame.</summary>
        public const byte Cr = IdecMaintenanceProtocol.CR;

        /// <summary>Normal completion status digit placed at index 3 of an ACK response.</summary>
        public const char StatusNormal = '0';

        /// <summary>Error completion status digit placed at index 3 of an ACK response.</summary>
        public const char StatusError = '2';

        #endregion

        #region Modbus parsing

        /// <summary>
        /// Parses a complete Modbus TCP request frame (MBAP header + PDU).
        /// Returns false and sets <paramref name="exceptionCode"/> when the frame cannot be served.
        /// </summary>
        public static bool TryParseModbusRequest(
            byte[] frame,
            int offset,
            int count,
            out IdecServerRequest? request,
            out byte exceptionCode,
            out string errorMessage)
        {
            request = null;
            exceptionCode = ExceptionIllegalDataValue;
            errorMessage = string.Empty;

            if (frame == null)
            {
                errorMessage = "Request buffer is null.";
                return false;
            }

            if (offset < 0 || count < 0 || offset + count > frame.Length)
            {
                errorMessage = "Request buffer range is outside the buffer.";
                return false;
            }

            if (count < MbapHeaderLength + 2)
            {
                errorMessage = "Modbus frame is too short to contain a PDU.";
                return false;
            }

            ushort protocolId = ReadUInt16BigEndian(frame, offset + 2);
            if (protocolId != 0x0000)
            {
                errorMessage = "Modbus protocol id must be 0x0000, found 0x" + protocolId.ToString("X4") + ".";
                return false;
            }

            int declaredLength = ReadUInt16BigEndian(frame, offset + 4);
            if (declaredLength != count - 6)
            {
                errorMessage = "Modbus length field " + declaredLength + " does not match the received " + (count - 6) + " bytes.";
                return false;
            }

            byte functionCode = frame[offset + 7];
            int pduLength = count - MbapHeaderLength;

            IdecServerRequest parsed = new IdecServerRequest();
            parsed.Transport = IdecServerTransport.ModbusTcp;
            parsed.Station = frame[offset + 6];
            parsed.ModbusFunctionCode = functionCode;

            switch (functionCode)
            {
                case FunctionReadCoils:
                case FunctionReadDiscreteInputs:
                    {
                        if (pduLength < 5)
                        {
                            errorMessage = "Modbus read request PDU is too short.";
                            return false;
                        }

                        int startAddress = ReadUInt16BigEndian(frame, offset + 8);
                        int quantity = ReadUInt16BigEndian(frame, offset + 10);

                        if (quantity < 1 || quantity > MaxModbusBitQuantity)
                        {
                            exceptionCode = ExceptionIllegalDataValue;
                            errorMessage = "Modbus bit quantity " + quantity + " is outside 1.." + MaxModbusBitQuantity + ".";
                            return false;
                        }

                        IdecServerArea bitArea;
                        if (!TryMapModbusToArea(functionCode, startAddress, out bitArea))
                        {
                            exceptionCode = ExceptionIllegalDataAddress;
                            errorMessage = "Modbus address " + startAddress + " is not mapped for function " + functionCode + ".";
                            return false;
                        }

                        parsed.IsRead = true;
                        parsed.IsBitAccess = true;
                        parsed.Area = bitArea;
                        parsed.RawAddress = startAddress;
                        parsed.StartIndex = startAddress;
                        parsed.Count = quantity;
                        break;
                    }

                case FunctionReadHoldingRegisters:
                    {
                        if (pduLength < 5)
                        {
                            errorMessage = "Modbus read holding registers PDU is too short.";
                            return false;
                        }

                        int startAddress = ReadUInt16BigEndian(frame, offset + 8);
                        int quantity = ReadUInt16BigEndian(frame, offset + 10);

                        if (quantity < 1 || quantity > MaxModbusWordQuantity)
                        {
                            exceptionCode = ExceptionIllegalDataValue;
                            errorMessage = "Modbus register quantity " + quantity + " is outside 1.." + MaxModbusWordQuantity + ".";
                            return false;
                        }

                        IdecServerArea wordArea;
                        if (!TryMapModbusToArea(functionCode, startAddress, out wordArea))
                        {
                            exceptionCode = ExceptionIllegalDataAddress;
                            errorMessage = "Modbus address " + startAddress + " is not mapped for function " + functionCode + ".";
                            return false;
                        }

                        parsed.IsRead = true;
                        parsed.IsBitAccess = false;
                        parsed.Area = wordArea;
                        parsed.RawAddress = startAddress;
                        parsed.StartIndex = startAddress;
                        parsed.Count = quantity;
                        break;
                    }

                case FunctionWriteSingleCoil:
                    {
                        if (pduLength < 5)
                        {
                            errorMessage = "Modbus write single coil PDU is too short.";
                            return false;
                        }

                        int coilAddress = ReadUInt16BigEndian(frame, offset + 8);
                        int coilValue = ReadUInt16BigEndian(frame, offset + 10);

                        if (coilValue != 0xFF00 && coilValue != 0x0000)
                        {
                            exceptionCode = ExceptionIllegalDataValue;
                            errorMessage = "Modbus single coil value must be 0xFF00 or 0x0000.";
                            return false;
                        }

                        IdecServerArea coilArea;
                        if (!TryMapModbusToArea(functionCode, coilAddress, out coilArea))
                        {
                            exceptionCode = ExceptionIllegalDataAddress;
                            errorMessage = "Modbus address " + coilAddress + " is not mapped for function " + functionCode + ".";
                            return false;
                        }

                        parsed.IsRead = false;
                        parsed.IsBitAccess = true;
                        parsed.Area = coilArea;
                        parsed.RawAddress = coilAddress;
                        parsed.StartIndex = coilAddress;
                        parsed.Count = 1;
                        parsed.BitValues = new bool[] { coilValue == 0xFF00 };
                        break;
                    }

                case FunctionWriteSingleRegister:
                    {
                        if (pduLength < 5)
                        {
                            errorMessage = "Modbus write single register PDU is too short.";
                            return false;
                        }

                        int registerAddress = ReadUInt16BigEndian(frame, offset + 8);
                        ushort registerValue = ReadUInt16BigEndian(frame, offset + 10);

                        IdecServerArea registerArea;
                        if (!TryMapModbusToArea(functionCode, registerAddress, out registerArea))
                        {
                            exceptionCode = ExceptionIllegalDataAddress;
                            errorMessage = "Modbus address " + registerAddress + " is not mapped for function " + functionCode + ".";
                            return false;
                        }

                        parsed.IsRead = false;
                        parsed.IsBitAccess = false;
                        parsed.Area = registerArea;
                        parsed.RawAddress = registerAddress;
                        parsed.StartIndex = registerAddress;
                        parsed.Count = 1;
                        parsed.WordValues = new ushort[] { registerValue };
                        break;
                    }

                case FunctionWriteMultipleCoils:
                    {
                        if (pduLength < 6)
                        {
                            errorMessage = "Modbus write multiple coils PDU is too short.";
                            return false;
                        }

                        int startAddress = ReadUInt16BigEndian(frame, offset + 8);
                        int quantity = ReadUInt16BigEndian(frame, offset + 10);
                        int byteCount = frame[offset + 12];
                        int expectedBytes = (quantity + 7) / 8;

                        if (quantity < 1 || quantity > MaxModbusBitQuantity)
                        {
                            exceptionCode = ExceptionIllegalDataValue;
                            errorMessage = "Modbus coil quantity " + quantity + " is outside 1.." + MaxModbusBitQuantity + ".";
                            return false;
                        }

                        if (byteCount != expectedBytes || pduLength < 6 + byteCount)
                        {
                            exceptionCode = ExceptionIllegalDataValue;
                            errorMessage = "Modbus coil byte count " + byteCount + " does not match quantity " + quantity + ".";
                            return false;
                        }

                        IdecServerArea coilArea;
                        if (!TryMapModbusToArea(FunctionReadCoils, startAddress, out coilArea))
                        {
                            exceptionCode = ExceptionIllegalDataAddress;
                            errorMessage = "Modbus address " + startAddress + " is not mapped for coils.";
                            return false;
                        }

                        bool[] values = new bool[quantity];
                        for (int i = 0; i < quantity; i++)
                        {
                            byte packed = frame[offset + 13 + (i / 8)];
                            values[i] = ((packed >> (i % 8)) & 1) != 0;
                        }

                        parsed.IsRead = false;
                        parsed.IsBitAccess = true;
                        parsed.Area = coilArea;
                        parsed.RawAddress = startAddress;
                        parsed.StartIndex = startAddress;
                        parsed.Count = quantity;
                        parsed.BitValues = values;
                        break;
                    }

                case FunctionWriteMultipleRegisters:
                    {
                        if (pduLength < 6)
                        {
                            errorMessage = "Modbus write multiple registers PDU is too short.";
                            return false;
                        }

                        int startAddress = ReadUInt16BigEndian(frame, offset + 8);
                        int quantity = ReadUInt16BigEndian(frame, offset + 10);
                        int byteCount = frame[offset + 12];

                        if (quantity < 1 || quantity > MaxModbusWordQuantity)
                        {
                            exceptionCode = ExceptionIllegalDataValue;
                            errorMessage = "Modbus register quantity " + quantity + " is outside 1.." + MaxModbusWordQuantity + ".";
                            return false;
                        }

                        if (byteCount != quantity * 2 || pduLength < 6 + byteCount)
                        {
                            exceptionCode = ExceptionIllegalDataValue;
                            errorMessage = "Modbus register byte count " + byteCount + " does not match quantity " + quantity + ".";
                            return false;
                        }

                        IdecServerArea registerArea;
                        if (!TryMapModbusToArea(FunctionReadHoldingRegisters, startAddress, out registerArea))
                        {
                            exceptionCode = ExceptionIllegalDataAddress;
                            errorMessage = "Modbus address " + startAddress + " is not mapped for holding registers.";
                            return false;
                        }

                        ushort[] values = new ushort[quantity];
                        for (int i = 0; i < quantity; i++)
                        {
                            values[i] = ReadUInt16BigEndian(frame, offset + 13 + (i * 2));
                        }

                        parsed.IsRead = false;
                        parsed.IsBitAccess = false;
                        parsed.Area = registerArea;
                        parsed.RawAddress = startAddress;
                        parsed.StartIndex = startAddress;
                        parsed.Count = quantity;
                        parsed.WordValues = values;
                        break;
                    }

                default:
                    {
                        exceptionCode = ExceptionIllegalFunction;
                        errorMessage = "Modbus function code 0x" + functionCode.ToString("X2") + " is not supported.";
                        return false;
                    }
            }

            IdecServerDeviceInfo info;
            if (IdecServerDeviceCatalog.TryGetByArea(parsed.Area, out info))
            {
                parsed.DeviceCode = info.ProtocolCode;
            }

            request = parsed;
            exceptionCode = 0;
            return true;
        }

        /// <summary>
        /// Maps a Modbus function code plus start address back to an IDEC memory area.
        /// </summary>
        /// <remarks>
        /// The IDEC client sends <c>IdecAddress.AddressNumber</c> as the raw Modbus offset and lets the
        /// function code separate bit access from word access, so every bit device shares one address
        /// space and every word device shares another. When two devices could match, the first entry of
        /// the priority list wins: M before Y before R before T before C for coils, and
        /// D before T before C for registers.
        /// </remarks>
        public static bool TryMapModbusToArea(byte functionCode, int address, out IdecServerArea area)
        {
            area = IdecServerArea.InternalRelayM;

            if (address < 0)
            {
                return false;
            }

            if (functionCode == FunctionReadDiscreteInputs)
            {
                area = IdecServerArea.InputX;
                return true;
            }

            if (functionCode == FunctionReadCoils ||
                functionCode == FunctionWriteSingleCoil ||
                functionCode == FunctionWriteMultipleCoils)
            {
                IdecServerArea[] coilPriority = new IdecServerArea[]
                {
                    IdecServerArea.InternalRelayM,
                    IdecServerArea.OutputY,
                    IdecServerArea.ShiftRegisterR,
                    IdecServerArea.TimerContactT,
                    IdecServerArea.CounterContactC
                };

                for (int i = 0; i < coilPriority.Length; i++)
                {
                    if (address <= IdecServerDeviceCatalog.GetMaxIndex(coilPriority[i], IdecPlcModel.FC6A))
                    {
                        area = coilPriority[i];
                        return true;
                    }
                }

                area = IdecServerArea.InternalRelayM;
                return true;
            }

            if (functionCode == FunctionReadHoldingRegisters ||
                functionCode == FunctionWriteSingleRegister ||
                functionCode == FunctionWriteMultipleRegisters)
            {
                IdecServerArea[] registerPriority = new IdecServerArea[]
                {
                    IdecServerArea.DataRegisterD,
                    IdecServerArea.TimerWordT,
                    IdecServerArea.CounterWordC
                };

                for (int i = 0; i < registerPriority.Length; i++)
                {
                    if (address <= IdecServerDeviceCatalog.GetMaxIndex(registerPriority[i], IdecPlcModel.FC6A))
                    {
                        area = registerPriority[i];
                        return true;
                    }
                }

                area = IdecServerArea.DataRegisterD;
                return true;
            }

            return false;
        }

        #endregion

        #region Maintenance parsing

        /// <summary>
        /// Parses one complete Maintenance ASCII request frame
        /// (<c>ENQ + station + command + device + address + count + [data] + BCC + CR</c>).
        /// Returns false and sets <paramref name="errorCode"/> when the frame must be answered with NAK.
        /// </summary>
        public static bool TryParseMaintenanceRequest(
            byte[] frame,
            int offset,
            int count,
            out IdecServerRequest? request,
            out string errorCode,
            out string errorMessage)
        {
            request = null;
            errorCode = "01";
            errorMessage = string.Empty;

            if (frame == null)
            {
                errorMessage = "Request buffer is null.";
                return false;
            }

            if (offset < 0 || count < 0 || offset + count > frame.Length)
            {
                errorMessage = "Request buffer range is outside the buffer.";
                return false;
            }

            // Shortest valid frame: ENQ + station(2) + cmd(2) + device(1) + BCC(2) + CR (e.g. 0RS probe).
            if (count < 9)
            {
                errorMessage = "Maintenance frame is too short.";
                return false;
            }

            if (frame[offset] != Enq)
            {
                errorMessage = "Maintenance frame must start with ENQ (0x05).";
                return false;
            }

            if (frame[offset + count - 1] != Cr)
            {
                errorMessage = "Maintenance frame must end with CR (0x0D).";
                return false;
            }

            int payloadLength = count - 4;
            string payload = Encoding.ASCII.GetString(frame, offset + 1, payloadLength);

            string receivedBcc = Encoding.ASCII.GetString(frame, offset + 1 + payloadLength, 2);
            string computedBcc = IdecMaintenanceProtocol.CalculateBcc(frame, offset, 1 + payloadLength);

            if (!string.Equals(receivedBcc, computedBcc, StringComparison.OrdinalIgnoreCase))
            {
                errorCode = "02";
                errorMessage = "BCC mismatch: received " + receivedBcc + ", computed " + computedBcc + ".";
                return false;
            }

            if (payload.Length < 5)
            {
                errorCode = "03";
                errorMessage = "Maintenance payload '" + payload + "' is too short.";
                return false;
            }

            string probeStation = payload.Substring(0, 2);
            string probeCommand = payload.Substring(2, 2);
            char probeDevice = payload[4];
            string probeRest = payload.Substring(5);

            byte parsedProbeStation;
            bool probeStationValid = byte.TryParse(probeStation, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedProbeStation);

            // Handle 1-bit lowercase commands (FC6A / MicroSmart / EasyBuilder Pro):
            // x, y, m, a, r, d, e. Note: 'a' maps to Internal Relay M with hexadecimal address.
            bool isOneBitCommand =
                probeDevice == 'x' ||
                probeDevice == 'y' ||
                probeDevice == 'm' ||
                probeDevice == 'a' ||
                probeDevice == 'r' ||
                probeDevice == 'd' ||
                probeDevice == 'e';

            bool isReadProbe = string.Equals(probeCommand, "0R", StringComparison.OrdinalIgnoreCase);
            bool isWriteProbe = string.Equals(probeCommand, "0W", StringComparison.OrdinalIgnoreCase);

            if (isOneBitCommand && (isReadProbe || isWriteProbe))
            {
                if (!probeStationValid)
                {
                    errorCode = "05";
                    errorMessage = "Station '" + probeStation + "' is not a valid hexadecimal station number.";
                    return false;
                }

                IdecServerArea bitArea;
                if (!TryMapOneBitDevice(probeDevice, out bitArea))
                {
                    errorCode = "04";
                    errorMessage = "Device code '" + probeDevice + "' is not supported by this server.";
                    return false;
                }

                NumberStyles addrStyle = NumberStyles.Integer;
                if (probeDevice == 'a')
                {
                    addrStyle = NumberStyles.HexNumber;
                }

                if (isReadProbe)
                {
                    int oneBitAddr;
                    if (int.TryParse(probeRest, addrStyle, CultureInfo.InvariantCulture, out oneBitAddr) && oneBitAddr >= 0)
                    {
                        IdecServerRequest oneBitRead = new IdecServerRequest();
                        oneBitRead.Transport = IdecServerTransport.MaintenanceAscii;
                        oneBitRead.Station = parsedProbeStation;
                        oneBitRead.IsRead = true;
                        oneBitRead.IsBitAccess = true;
                        oneBitRead.Area = bitArea;
                        oneBitRead.DeviceCode = probeDevice.ToString();
                        oneBitRead.RawAddress = oneBitAddr;
                        oneBitRead.StartIndex = oneBitAddr;
                        oneBitRead.Count = 1;
                        oneBitRead.RawText = payload;

                        request = oneBitRead;
                        errorCode = string.Empty;
                        return true;
                    }
                }
                else
                {
                    if (probeRest.Length >= 5 && (probeRest[probeRest.Length - 1] == '0' || probeRest[probeRest.Length - 1] == '1'))
                    {
                        string addrText = probeRest.Substring(0, probeRest.Length - 1);
                        int oneBitAddr;
                        if (int.TryParse(addrText, addrStyle, CultureInfo.InvariantCulture, out oneBitAddr) && oneBitAddr >= 0)
                        {
                            bool bitVal = probeRest[probeRest.Length - 1] == '1';

                            IdecServerRequest oneBitWrite = new IdecServerRequest();
                            oneBitWrite.Transport = IdecServerTransport.MaintenanceAscii;
                            oneBitWrite.Station = parsedProbeStation;
                            oneBitWrite.IsRead = false;
                            oneBitWrite.IsBitAccess = true;
                            oneBitWrite.Area = bitArea;
                            oneBitWrite.DeviceCode = probeDevice.ToString();
                            oneBitWrite.RawAddress = oneBitAddr;
                            oneBitWrite.StartIndex = oneBitAddr;
                            oneBitWrite.Count = 1;
                            oneBitWrite.BitValues = new bool[] { bitVal };
                            oneBitWrite.RawText = payload;

                            request = oneBitWrite;
                            errorCode = string.Empty;
                            return true;
                        }
                    }
                }

                errorCode = "03";
                errorMessage = "One-bit maintenance payload '" + payload + "' is not valid.";
                return false;
            }

            string stationText;
            string command;
            char deviceCode;
            int addressNumber;
            int countField;
            string dataPart;

            if (!TrySplitMaintenancePayload(
                payload,
                out stationText,
                out command,
                out deviceCode,
                out addressNumber,
                out countField,
                out dataPart))
            {
                errorCode = "03";
                errorMessage = "Maintenance payload '" + payload + "' is not a recognised request.";
                return false;
            }

            bool isWrite = string.Equals(command, "0W", StringComparison.OrdinalIgnoreCase);

            // Timer ('_') and Counter ('`') N-item info read used by EasyBuilder Pro and WindLDR.
            if (deviceCode == '_' || deviceCode == '`')
            {
                if (isWrite)
                {
                    errorCode = "04";
                    errorMessage = "Write is not supported for device code '" + deviceCode + "'.";
                    return false;
                }

                if (countField < 1)
                {
                    errorCode = "06";
                    errorMessage = "Timer/Counter info count must be at least 1.";
                    return false;
                }

                byte tcStation;
                if (!byte.TryParse(stationText, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out tcStation))
                {
                    errorCode = "05";
                    errorMessage = "Station '" + stationText + "' is not a valid hexadecimal station number.";
                    return false;
                }

                IdecServerArea tcArea = IdecServerArea.TimerWordT;
                if (deviceCode == '`')
                {
                    tcArea = IdecServerArea.CounterWordC;
                }

                IdecServerRequest tcRequest = new IdecServerRequest();
                tcRequest.Transport = IdecServerTransport.MaintenanceAscii;
                tcRequest.Station = tcStation;
                tcRequest.IsRead = true;
                tcRequest.IsBitAccess = false;
                tcRequest.Area = tcArea;
                tcRequest.DeviceCode = deviceCode.ToString();
                tcRequest.RawAddress = addressNumber;
                tcRequest.StartIndex = addressNumber;
                tcRequest.Count = countField;
                tcRequest.RawText = payload;

                request = tcRequest;
                errorCode = string.Empty;
                return true;
            }

            bool isBitAccess;
            IdecServerArea area;

            if (!TryResolveMaintenanceDevice(deviceCode, command, countField, dataPart, out isBitAccess, out area))
            {
                errorCode = "04";
                errorMessage = "Device code '" + deviceCode + "' is not supported by this server.";
                return false;
            }

            byte station;
            if (!byte.TryParse(stationText, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out station))
            {
                errorCode = "05";
                errorMessage = "Station '" + stationText + "' is not a valid hexadecimal station number.";
                return false;
            }

            IdecServerRequest parsed = new IdecServerRequest();
            parsed.Transport = IdecServerTransport.MaintenanceAscii;
            parsed.Station = station;
            parsed.IsRead = !isWrite;
            parsed.IsBitAccess = isBitAccess;
            parsed.Area = area;
            parsed.DeviceCode = deviceCode.ToString();
            parsed.RawAddress = addressNumber;
            parsed.StartIndex = addressNumber;
            parsed.RawText = payload;

            bool isPackedByteBit = IsPackedByteBitDevice(deviceCode);

            if (isBitAccess)
            {
                if (isWrite)
                {
                    if (isPackedByteBit && dataPart.Length == countField * 2)
                    {
                        bool[] packedBits = new bool[countField * 8];
                        for (int byteIdx = 0; byteIdx < countField; byteIdx++)
                        {
                            string byteHex = dataPart.Substring(byteIdx * 2, 2);
                            byte packedByte;
                            if (!byte.TryParse(byteHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out packedByte))
                            {
                                errorCode = "06";
                                errorMessage = "Bit byte value '" + byteHex + "' is not valid hexadecimal.";
                                return false;
                            }

                            for (int bitIdx = 0; bitIdx < 8; bitIdx++)
                            {
                                packedBits[(byteIdx * 8) + bitIdx] = ((packedByte >> bitIdx) & 1) == 1;
                            }
                        }

                        parsed.Count = packedBits.Length;
                        parsed.BitValues = packedBits;
                    }
                    else
                    {
                        bool[] writeBits = new bool[dataPart.Length];
                        for (int i = 0; i < dataPart.Length; i++)
                        {
                            writeBits[i] = dataPart[i] == '1';
                        }

                        parsed.Count = writeBits.Length;
                        parsed.BitValues = writeBits;
                    }
                }
                else
                {
                    if (countField < 1)
                    {
                        errorCode = "06";
                        errorMessage = "Bit count must be at least 1.";
                        return false;
                    }

                    if (isPackedByteBit)
                    {
                        // N-byte bit reads specify byte count (8 bits per byte, LSB-first).
                        parsed.Count = countField * 8;
                    }
                    else
                    {
                        parsed.Count = countField;
                    }
                }
            }
            else
            {
                if (isWrite)
                {
                    if (dataPart.Length < 2 || (dataPart.Length % 2) != 0)
                    {
                        errorCode = "06";
                        errorMessage = "Word write payload '" + dataPart + "' does not contain valid byte pairs.";
                        return false;
                    }

                    int wordCount = dataPart.Length / 4;
                    if (wordCount > 0)
                    {
                        ushort[] values = new ushort[wordCount];
                        for (int i = 0; i < wordCount; i++)
                        {
                            string hexWord = dataPart.Substring(i * 4, 4);
                            ushort value;
                            if (!ushort.TryParse(hexWord, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value))
                            {
                                errorCode = "06";
                                errorMessage = "Word value '" + hexWord + "' is not valid hexadecimal.";
                                return false;
                            }
                            values[i] = value;
                        }

                        parsed.Count = wordCount;
                        parsed.WordValues = values;
                    }
                    else
                    {
                        // Single trailing high byte write (odd byte count). Handled in NWIdecTcpServer.
                        parsed.Count = 1;
                        parsed.WordValues = new ushort[0];
                    }
                }
                else
                {
                    if (countField < 1)
                    {
                        errorCode = "06";
                        errorMessage = "Word read byte count must be at least 1.";
                        return false;
                    }

                    parsed.Count = (countField + 1) / 2;
                }
            }

            request = parsed;
            errorCode = string.Empty;
            return true;
        }

        /// <summary>
        /// Handles Maintenance ASCII handshake / status probes sent by HMIs such as EasyBuilder Pro
        /// (<c>0RS</c>, <c>0RE</c>, <c>0RK</c>, <c>0RN</c>).
        /// </summary>
        public static bool TryHandleMaintenanceProbe(
            byte[] frame,
            int offset,
            int count,
            out byte[]? response)
        {
            response = null;
            if (frame == null || count < 9 || offset < 0 || offset + count > frame.Length)
            {
                return false;
            }

            if (frame[offset] != Enq || frame[offset + count - 1] != Cr)
            {
                return false;
            }

            int payloadLength = count - 4;
            if (payloadLength != 5)
            {
                return false;
            }

            string payload = Encoding.ASCII.GetString(frame, offset + 1, payloadLength);
            string receivedBcc = Encoding.ASCII.GetString(frame, offset + 1 + payloadLength, 2);
            string computedBcc = IdecMaintenanceProtocol.CalculateBcc(frame, offset, 1 + payloadLength);
            if (!string.Equals(receivedBcc, computedBcc, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string station = payload.Substring(0, 2);
            string command = payload.Substring(2, 2);
            char dev = payload[4];

            if (!string.Equals(command, "0R", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (dev == 'S')
            {
                response = BuildAck(station, "1");
                return true;
            }

            if (dev == 'E')
            {
                response = BuildAck(station, "0000");
                return true;
            }

            if (dev == 'K')
            {
                response = BuildAck(station, "00010001");
                return true;
            }

            if (dev == 'N')
            {
                response = BuildAck(station, "0100");
                return true;
            }

            return false;
        }

        /// <summary>
        /// Returns true when the device code carries N-byte packed bit data (8 bits per byte, LSB-first).
        /// </summary>
        public static bool IsPackedByteBitDevice(char deviceCode)
        {
            if (deviceCode == 'l')
            {
                return true;
            }

            char upper = char.ToUpperInvariant(deviceCode);
            return upper == 'X' || upper == 'Y' || upper == 'M' || upper == 'R';
        }

        private static bool TryMapOneBitDevice(char deviceCode, out IdecServerArea area)
        {
            switch (deviceCode)
            {
                case 'x':
                    area = IdecServerArea.InputX;
                    return true;
                case 'y':
                    area = IdecServerArea.OutputY;
                    return true;
                case 'm':
                case 'a':
                    area = IdecServerArea.InternalRelayM;
                    return true;
                case 'r':
                    area = IdecServerArea.ShiftRegisterR;
                    return true;
                case 'd':
                    area = IdecServerArea.TimerContactT;
                    return true;
                case 'e':
                    area = IdecServerArea.CounterContactC;
                    return true;
                default:
                    area = IdecServerArea.InternalRelayM;
                    return false;
            }
        }

        /// <summary>
        /// Splits the ASCII payload (everything between ENQ and BCC) into its fields.
        /// The address field is variable width because the client formats it with <c>"D4"</c>,
        /// which grows past four characters for device numbers above 9999.
        /// </summary>
        private static bool TrySplitMaintenancePayload(
            string payload,
            out string stationText,
            out string command,
            out char deviceCode,
            out int addressNumber,
            out int countField,
            out string dataPart)
        {
            stationText = string.Empty;
            command = string.Empty;
            deviceCode = ' ';
            addressNumber = 0;
            countField = 0;
            dataPart = string.Empty;

            if (payload.Length < 10)
            {
                return false;
            }

            stationText = payload.Substring(0, 2);
            command = payload.Substring(2, 2);
            deviceCode = payload[4];

            string rest = payload.Substring(5);
            bool isRead = string.Equals(command, "0R", StringComparison.OrdinalIgnoreCase);

            // Lowercase 'l' addresses Internal Relay M using hexadecimal numbering in WindLDR/EBPro.
            bool isHexAddress = deviceCode == 'l';

            for (int addressLength = 4; addressLength <= rest.Length - 2; addressLength++)
            {
                string addressPart = rest.Substring(0, addressLength);
                bool validAddress;
                if (isHexAddress)
                {
                    validAddress = IsAllHexDigits(addressPart);
                }
                else
                {
                    validAddress = IsAllDigits(addressPart);
                }

                if (!validAddress)
                {
                    continue;
                }

                string countPart = rest.Substring(addressLength, 2);
                int parsedCount;
                if (!int.TryParse(countPart, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedCount))
                {
                    continue;
                }

                string candidateData = rest.Substring(addressLength + 2);

                bool consistent;
                if (isRead)
                {
                    consistent = candidateData.Length == 0;
                }
                else
                {
                    // Bit writes carry one character per point or two hex chars per byte; word writes carry two hex chars per byte.
                    consistent = candidateData.Length == parsedCount || candidateData.Length == parsedCount * 2;
                }

                if (!consistent)
                {
                    continue;
                }

                if (isHexAddress)
                {
                    addressNumber = int.Parse(addressPart, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                }
                else
                {
                    addressNumber = int.Parse(addressPart, NumberStyles.Integer, CultureInfo.InvariantCulture);
                }
                countField = parsedCount;
                dataPart = candidateData;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Resolves the device letter plus the request shape into a memory area and bit/word mode.
        /// </summary>
        /// <remarks>
        /// The IDEC client encodes TP/TC both as <c>"T"</c> and CP/CC both as <c>"C"</c>, so the only
        /// way to tell a timer contact from a timer register is the request shape: a read whose count
        /// field is 1 and a write whose payload is a single character address bits, everything else
        /// addresses words.
        /// </remarks>
        private static bool TryResolveMaintenanceDevice(
            char deviceCode,
            string command,
            int countField,
            string dataPart,
            out bool isBitAccess,
            out IdecServerArea area)
        {
            isBitAccess = false;
            area = IdecServerArea.DataRegisterD;

            bool isWrite = string.Equals(command, "0W", StringComparison.OrdinalIgnoreCase);

            // Lowercase 'l' (0x6C) MUST be checked before ToUpperInvariant:
            // In WindLDR SimPLC and EasyBuilder Pro it addresses Internal Relay M (hex index).
            if (deviceCode == 'l')
            {
                isBitAccess = true;
                area = IdecServerArea.InternalRelayM;
                return true;
            }

            switch (char.ToUpperInvariant(deviceCode))
            {
                case 'X':
                    isBitAccess = true;
                    area = IdecServerArea.InputX;
                    return true;

                case 'Y':
                    isBitAccess = true;
                    area = IdecServerArea.OutputY;
                    return true;

                case 'M':
                    isBitAccess = true;
                    area = IdecServerArea.InternalRelayM;
                    return true;

                case 'R':
                    isBitAccess = true;
                    area = IdecServerArea.ShiftRegisterR;
                    return true;

                case 'D':
                case 'A':
                    isBitAccess = false;
                    area = IdecServerArea.DataRegisterD;
                    return true;

                case 'T':
                    if (isWrite)
                    {
                        isBitAccess = dataPart.Length == 1;
                    }
                    else
                    {
                        isBitAccess = countField == 1;
                    }

                    if (isBitAccess)
                    {
                        area = IdecServerArea.TimerContactT;
                    }
                    else
                    {
                        area = IdecServerArea.TimerWordT;
                    }
                    return true;

                case 'C':
                    if (isWrite)
                    {
                        isBitAccess = dataPart.Length == 1;
                    }
                    else
                    {
                        isBitAccess = countField == 1;
                    }

                    if (isBitAccess)
                    {
                        area = IdecServerArea.CounterContactC;
                    }
                    else
                    {
                        area = IdecServerArea.CounterWordC;
                    }
                    return true;

                default:
                    return false;
            }
        }

        private static bool IsAllDigits(string text)
        {
            if (text.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsAllHexDigits(string text)
        {
            if (text.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                bool isDigit = c >= '0' && c <= '9';
                bool isUpperHex = c >= 'A' && c <= 'F';
                bool isLowerHex = c >= 'a' && c <= 'f';
                if (!isDigit && !isUpperHex && !isLowerHex)
                {
                    return false;
                }
            }

            return true;
        }

        #endregion

        #region Modbus response building

        /// <summary>
        /// Builds a Modbus exception response (<c>function | 0x80</c> + exception code).
        /// </summary>
        public static byte[] BuildModbusExceptionResponse(byte[] requestFrame, byte exceptionCode)
        {
            byte functionCode = 0x01;
            byte unitId = 0x00;
            byte txHigh = 0x00;
            byte txLow = 0x00;

            if (requestFrame != null && requestFrame.Length >= 8)
            {
                txHigh = requestFrame[0];
                txLow = requestFrame[1];
                unitId = requestFrame[6];
                functionCode = requestFrame[7];
            }

            byte[] response = new byte[9];
            response[0] = txHigh;
            response[1] = txLow;
            response[2] = 0x00;
            response[3] = 0x00;
            response[4] = 0x00;
            response[5] = 0x03;
            response[6] = unitId;
            response[7] = (byte)(functionCode | 0x80);
            response[8] = exceptionCode;
            return response;
        }

        /// <summary>
        /// Builds a Modbus read response for coils / discrete inputs.
        /// </summary>
        public static byte[] BuildModbusReadBitsResponse(byte[] requestFrame, bool[] values)
        {
            int byteCount = (values.Length + 7) / 8;
            byte[] response = new byte[9 + byteCount];

            response[0] = requestFrame[0];
            response[1] = requestFrame[1];
            response[2] = 0x00;
            response[3] = 0x00;
            response[4] = (byte)((byteCount + 3) >> 8);
            response[5] = (byte)((byteCount + 3) & 0xFF);
            response[6] = requestFrame[6];
            response[7] = requestFrame[7];
            response[8] = (byte)byteCount;

            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                {
                    response[9 + (i / 8)] |= (byte)(1 << (i % 8));
                }
            }

            return response;
        }

        /// <summary>
        /// Builds a Modbus read response for holding registers.
        /// </summary>
        public static byte[] BuildModbusReadWordsResponse(byte[] requestFrame, ushort[] values)
        {
            int byteCount = values.Length * 2;
            byte[] response = new byte[9 + byteCount];

            response[0] = requestFrame[0];
            response[1] = requestFrame[1];
            response[2] = 0x00;
            response[3] = 0x00;
            response[4] = (byte)((byteCount + 3) >> 8);
            response[5] = (byte)((byteCount + 3) & 0xFF);
            response[6] = requestFrame[6];
            response[7] = requestFrame[7];
            response[8] = (byte)byteCount;

            for (int i = 0; i < values.Length; i++)
            {
                WriteUInt16BigEndian(response, 9 + (i * 2), values[i]);
            }

            return response;
        }

        /// <summary>
        /// Builds the Modbus write acknowledgement by echoing the first twelve bytes of the request
        /// (MBAP header + function code + address + value or count), which is exactly what the
        /// Modbus specification requires for FC 05, 06, 0F and 10.
        /// </summary>
        public static byte[] BuildModbusWriteEcho(byte[] requestFrame)
        {
            if (requestFrame == null)
            {
                throw new ArgumentNullException(nameof(requestFrame));
            }

            if (requestFrame.Length < 12)
            {
                throw new ArgumentException("Modbus write request must be at least 12 bytes.", nameof(requestFrame));
            }

            byte[] response = new byte[12];
            Array.Copy(requestFrame, 0, response, 0, 12);
            return response;
        }

        #endregion

        #region Maintenance response building

        /// <summary>
        /// Builds a Maintenance ASCII ACK response carrying word values as 4 hex characters each (big-endian).
        /// </summary>
        public static byte[] BuildMaintenanceReadWordsResponse(string stationText, ushort[] values)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                builder.Append(values[i].ToString("X4", CultureInfo.InvariantCulture));
            }

            return BuildAck(stationText, builder.ToString());
        }

        /// <summary>
        /// Builds a Maintenance ASCII ACK response carrying word values truncated to an exact byte count
        /// (supports odd byte reads for D/A registers).
        /// </summary>
        public static byte[] BuildMaintenanceReadWordsByByteCountResponse(string stationText, ushort[] values, int byteCount)
        {
            StringBuilder builder = new StringBuilder(values.Length * 4);
            for (int i = 0; i < values.Length; i++)
            {
                builder.Append(values[i].ToString("X4", CultureInfo.InvariantCulture));
            }

            string data = builder.ToString();
            int expectedHexChars = byteCount * 2;
            if (expectedHexChars > 0 && data.Length > expectedHexChars)
            {
                data = data.Substring(0, expectedHexChars);
            }

            return BuildAck(stationText, data);
        }

        /// <summary>
        /// Builds a Maintenance ASCII ACK response carrying Timer ('_') or Counter ('`') N-item info.
        /// Each item is 10 hex characters: current(4 BE) + preset(4 BE) + flags(2).
        /// </summary>
        public static byte[] BuildMaintenanceReadTimerCounterInfoResponse(
            string stationText,
            ushort[] currents,
            ushort[] presets,
            bool[] contacts)
        {
            int count = currents.Length;
            StringBuilder builder = new StringBuilder(count * 10);

            for (int i = 0; i < count; i++)
            {
                ushort currentVal = currents[i];
                ushort presetVal = 0;
                if (presets != null && i < presets.Length)
                {
                    presetVal = presets[i];
                }

                byte flags = 0x00;
                if (contacts != null && i < contacts.Length && contacts[i])
                {
                    flags = (byte)(flags | 0x80);
                }

                builder.Append(currentVal.ToString("X4", CultureInfo.InvariantCulture));
                builder.Append(presetVal.ToString("X4", CultureInfo.InvariantCulture));
                builder.Append(flags.ToString("X2", CultureInfo.InvariantCulture));
            }

            return BuildAck(stationText, builder.ToString());
        }

        /// <summary>
        /// Builds a Maintenance ASCII ACK response carrying raw payload text (e.g. 1-bit "0"/"1").
        /// </summary>
        public static byte[] BuildMaintenanceRawAck(string stationText, string payload)
        {
            return BuildAck(stationText, payload);
        }

        /// <summary>
        /// Builds a Maintenance ASCII ACK response carrying bit values packed into bytes (LSB-first hex).
        /// </summary>
        public static byte[] BuildMaintenanceReadPackedBitsResponse(string stationText, bool[] values, int byteCount)
        {
            StringBuilder builder = new StringBuilder(byteCount * 2);
            for (int byteIdx = 0; byteIdx < byteCount; byteIdx++)
            {
                int bVal = 0;
                for (int bitIdx = 0; bitIdx < 8; bitIdx++)
                {
                    int pos = (byteIdx * 8) + bitIdx;
                    if (pos < values.Length && values[pos])
                    {
                        bVal = bVal | (1 << bitIdx);
                    }
                }
                builder.Append(bVal.ToString("X2", CultureInfo.InvariantCulture));
            }

            return BuildAck(stationText, builder.ToString());
        }

        /// <summary>
        /// Builds a Maintenance ASCII ACK response carrying bit values as 2 hex characters each.
        /// </summary>
        public static byte[] BuildMaintenanceReadBitsResponse(string stationText, bool[] values)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                {
                    builder.Append("01");
                }
                else
                {
                    builder.Append("00");
                }
            }

            return BuildAck(stationText, builder.ToString());
        }

        /// <summary>
        /// Builds the Maintenance ASCII ACK that acknowledges a write request.
        /// </summary>
        public static byte[] BuildMaintenanceWriteResponse(string stationText)
        {
            return BuildAck(stationText, string.Empty);
        }

        /// <summary>
        /// Builds a Maintenance ASCII NAK response with station, two-character error code, BCC, and CR.
        /// </summary>
        public static byte[] BuildMaintenanceNak(string stationText, string errorCode)
        {
            string station = stationText;
            if (string.IsNullOrEmpty(station) || station.Length != 2)
            {
                station = "FF";
            }

            string code = errorCode;
            if (string.IsNullOrEmpty(code) || code.Length != 2)
            {
                code = "01";
            }

            string bodyText = new string((char)Nak, 1) + station + code;
            return AppendBccAndCr(bodyText);
        }

        private static byte[] BuildAck(string stationText, string payload)
        {
            string station = stationText;
            if (string.IsNullOrEmpty(station) || station.Length != 2)
            {
                station = "FF";
            }

            string bodyText = new string((char)Ack, 1)
                + station
                + StatusNormal
                + payload;

            return AppendBccAndCr(bodyText);
        }

        private static byte[] AppendBccAndCr(string bodyText)
        {
            byte[] body = Encoding.ASCII.GetBytes(bodyText);
            string bcc = IdecMaintenanceProtocol.CalculateBcc(body, 0, body.Length);
            byte[] bccBytes = Encoding.ASCII.GetBytes(bcc);

            byte[] frame = new byte[body.Length + 3];
            Array.Copy(body, 0, frame, 0, body.Length);
            frame[body.Length] = bccBytes[0];
            frame[body.Length + 1] = bccBytes[1];
            frame[frame.Length - 1] = Cr;
            return frame;
        }

        #endregion

        #region Helpers

        /// <summary>
        /// Describes a Modbus exception code for logging.
        /// </summary>
        public static string DescribeException(byte exceptionCode)
        {
            switch (exceptionCode)
            {
                case ExceptionIllegalFunction:
                    return "Illegal function";
                case ExceptionIllegalDataAddress:
                    return "Illegal data address";
                case ExceptionIllegalDataValue:
                    return "Illegal data value";
                default:
                    return "Exception 0x" + exceptionCode.ToString("X2");
            }
        }

        private static ushort ReadUInt16BigEndian(byte[] buffer, int offset)
        {
            return (ushort)((buffer[offset] << 8) | buffer[offset + 1]);
        }

        private static void WriteUInt16BigEndian(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)(value >> 8);
            buffer[offset + 1] = (byte)(value & 0xFF);
        }

        #endregion
    }
}