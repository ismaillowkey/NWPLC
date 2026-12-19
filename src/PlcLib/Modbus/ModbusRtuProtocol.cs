using System;

namespace NWPLC.PlcLib.Modbus
{
    /// <summary>
    /// Builder and parser for Modbus RTU frames (slave id + PDU + CRC-16), used over serial RS-232/RS-485.
    /// </summary>
    public static class ModbusRtuProtocol
    {
        private const int MaxCoilReadQuantity = 2000;
        private const int MaxRegisterReadQuantity = 125;
        private const int MaxCoilWriteQuantity = 1968;
        private const int MaxRegisterWriteQuantity = 123;

        /// <summary>
        /// Builds a read request frame for FC 01, 02, 03 or 04.
        /// </summary>
        public static byte[] BuildReadRequest(byte slaveId, ModbusFunctionCode functionCode, ushort startAddress, ushort quantity)
        {
            if (functionCode != ModbusFunctionCode.ReadCoils &&
                functionCode != ModbusFunctionCode.ReadDiscreteInputs &&
                functionCode != ModbusFunctionCode.ReadHoldingRegisters &&
                functionCode != ModbusFunctionCode.ReadInputRegisters)
            {
                throw new ArgumentException("Function code must be a read function (01, 02, 03, 04).", nameof(functionCode));
            }

            if (functionCode == ModbusFunctionCode.ReadCoils || functionCode == ModbusFunctionCode.ReadDiscreteInputs)
            {
                if (quantity == 0 || quantity > MaxCoilReadQuantity)
                {
                    throw new ArgumentOutOfRangeException(nameof(quantity), "Coil/discrete quantity must be between 1 and 2000.");
                }
            }
            else
            {
                if (quantity == 0 || quantity > MaxRegisterReadQuantity)
                {
                    throw new ArgumentOutOfRangeException(nameof(quantity), "Register quantity must be between 1 and 125.");
                }
            }

            byte[] frame = new byte[8];
            frame[0] = slaveId;
            frame[1] = (byte)functionCode;
            frame[2] = (byte)(startAddress >> 8);
            frame[3] = (byte)startAddress;
            frame[4] = (byte)(quantity >> 8);
            frame[5] = (byte)quantity;
            ModbusCrc16.AppendToFrame(frame);
            return frame;
        }

        /// <summary>
        /// Builds a Write Single Coil request frame (FC 05).
        /// </summary>
        public static byte[] BuildWriteSingleCoilRequest(byte slaveId, ushort address, bool value)
        {
            byte[] frame = new byte[8];
            frame[0] = slaveId;
            frame[1] = (byte)ModbusFunctionCode.WriteSingleCoil;
            frame[2] = (byte)(address >> 8);
            frame[3] = (byte)address;
            if (value)
            {
                frame[4] = 0xFF;
                frame[5] = 0x00;
            }
            else
            {
                frame[4] = 0x00;
                frame[5] = 0x00;
            }
            ModbusCrc16.AppendToFrame(frame);
            return frame;
        }

        /// <summary>
        /// Builds a Write Single Register request frame (FC 06).
        /// </summary>
        public static byte[] BuildWriteSingleRegisterRequest(byte slaveId, ushort address, ushort value)
        {
            byte[] frame = new byte[8];
            frame[0] = slaveId;
            frame[1] = (byte)ModbusFunctionCode.WriteSingleRegister;
            frame[2] = (byte)(address >> 8);
            frame[3] = (byte)address;
            frame[4] = (byte)(value >> 8);
            frame[5] = (byte)value;
            ModbusCrc16.AppendToFrame(frame);
            return frame;
        }

        /// <summary>
        /// Builds a Write Multiple Coils request frame (FC 15 / 0x0F).
        /// </summary>
        public static byte[] BuildWriteMultipleCoilsRequest(byte slaveId, ushort startAddress, bool[] values)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Coils values array cannot be null or empty.", nameof(values));
            }

            if (values.Length > MaxCoilWriteQuantity)
            {
                throw new ArgumentOutOfRangeException(nameof(values), "Coil quantity must be 1968 or less.");
            }

            ushort quantity = (ushort)values.Length;
            int byteCount = (quantity + 7) / 8;
            byte[] frame = new byte[9 + byteCount + 2];
            frame[0] = slaveId;
            frame[1] = (byte)ModbusFunctionCode.WriteMultipleCoils;
            frame[2] = (byte)(startAddress >> 8);
            frame[3] = (byte)startAddress;
            frame[4] = (byte)(quantity >> 8);
            frame[5] = (byte)quantity;
            frame[6] = (byte)byteCount;

            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                {
                    frame[7 + (i / 8)] |= (byte)(1 << (i % 8));
                }
            }

            ModbusCrc16.AppendToFrame(frame);
            return frame;
        }

        /// <summary>
        /// Builds a Write Multiple Registers request frame (FC 16 / 0x10).
        /// </summary>
        public static byte[] BuildWriteMultipleRegistersRequest(byte slaveId, ushort startAddress, ushort[] values)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Registers values array cannot be null or empty.", nameof(values));
            }

            if (values.Length > MaxRegisterWriteQuantity)
            {
                throw new ArgumentOutOfRangeException(nameof(values), "Register quantity must be 123 or less.");
            }

            ushort quantity = (ushort)values.Length;
            int byteCount = quantity * 2;
            byte[] frame = new byte[9 + byteCount + 2];
            frame[0] = slaveId;
            frame[1] = (byte)ModbusFunctionCode.WriteMultipleRegisters;
            frame[2] = (byte)(startAddress >> 8);
            frame[3] = (byte)startAddress;
            frame[4] = (byte)(quantity >> 8);
            frame[5] = (byte)quantity;
            frame[6] = (byte)byteCount;

            int offset = 7;
            for (int i = 0; i < values.Length; i++)
            {
                frame[offset] = (byte)(values[i] >> 8);
                frame[offset + 1] = (byte)values[i];
                offset += 2;
            }

            ModbusCrc16.AppendToFrame(frame);
            return frame;
        }

        /// <summary>
        /// Validates a complete RTU response (unit id + function + payload + CRC-16) and returns the payload.
        /// For read responses the payload starts with the byte count, matching the TCP parser helpers.
        /// </summary>
        public static PlcResult<byte[]> ValidateResponse(byte[] frame, byte expectedSlaveId, byte expectedFunctionCode)
        {
            if (frame == null || frame.Length < 5)
            {
                return PlcResult.Fail<byte[]>("Incomplete or empty Modbus RTU response (Length < 5 bytes).", PlcErrorCode.InvalidResponse);
            }

            ushort computedCrc = ModbusCrc16.Compute(frame, 0, frame.Length - 2);
            ushort receivedCrc = (ushort)(frame[frame.Length - 2] | (frame[frame.Length - 1] << 8));
            if (computedCrc != receivedCrc)
            {
                return PlcResult.Fail<byte[]>(
                    "Modbus RTU CRC mismatch: computed 0x" + computedCrc.ToString("X4") +
                    ", received 0x" + receivedCrc.ToString("X4") + ".",
                    PlcErrorCode.InvalidResponse);
            }

            if (frame[0] != expectedSlaveId)
            {
                return PlcResult.Fail<byte[]>(
                    "Modbus RTU slave id mismatch: expected " + expectedSlaveId + ", received " + frame[0] + ".",
                    PlcErrorCode.InvalidResponse);
            }

            byte responseFunction = frame[1];
            if (responseFunction == (byte)(expectedFunctionCode | 0x80))
            {
                byte exceptionCode = frame[2];
                return PlcResult.Fail<byte[]>(
                    "Modbus Exception Code 0x" + exceptionCode.ToString("X2") + " (" +
                    ModbusTcpProtocol.GetModbusExceptionMessage(exceptionCode) + ")",
                    PlcErrorCode.ProtocolError);
            }

            if (responseFunction != expectedFunctionCode)
            {
                return PlcResult.Fail<byte[]>(
                    "Unexpected Modbus function code: expected 0x" + expectedFunctionCode.ToString("X2") +
                    ", received 0x" + responseFunction.ToString("X2") + ".",
                    PlcErrorCode.InvalidResponse);
            }

            int payloadLength = frame.Length - 4;
            byte[] payload = new byte[payloadLength];
            if (payloadLength > 0)
            {
                Array.Copy(frame, 2, payload, 0, payloadLength);
            }
            return PlcResult.Ok(payload);
        }
    }
}