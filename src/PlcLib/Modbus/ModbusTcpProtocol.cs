using System;
using System.Threading;

namespace NWPLC.PlcLib.Modbus
{
    /// <summary>
    /// Builder and parser for Modbus TCP Application Data Unit (ADU) packets.
    /// </summary>
    public static class ModbusTcpProtocol
    {
        private static int _transactionCounter = 0;

        /// <summary>
        /// Generates a thread-safe incrementing 16-bit Transaction ID.
        /// </summary>
        public static ushort NextTransactionId()
        {
            int next = Interlocked.Increment(ref _transactionCounter);
            return (ushort)(next & 0xFFFF);
        }

        #region Frame Builders

        /// <summary>
        /// Builds a standard Modbus TCP read frame (FC 01, 02, 03, or 04).
        /// </summary>
        public static byte[] BuildReadFrame(ushort txId, byte unitId, ModbusFunctionCode fc, ushort startAddress, ushort quantity)
        {
            byte[] frame = new byte[12];

            // MBAP Header
            frame[0] = (byte)(txId >> 8);
            frame[1] = (byte)(txId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = 0x00;
            frame[5] = 0x06;
            frame[6] = unitId;

            // PDU
            frame[7] = (byte)fc;
            frame[8] = (byte)(startAddress >> 8);
            frame[9] = (byte)(startAddress & 0xFF);
            frame[10] = (byte)(quantity >> 8);
            frame[11] = (byte)(quantity & 0xFF);

            return frame;
        }

        /// <summary>
        /// Builds a Write Single Coil frame (FC 05).
        /// </summary>
        public static byte[] BuildWriteSingleCoilFrame(ushort txId, byte unitId, ushort address, bool value)
        {
            byte[] frame = new byte[12];

            // MBAP Header
            frame[0] = (byte)(txId >> 8);
            frame[1] = (byte)(txId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = 0x00;
            frame[5] = 0x06;
            frame[6] = unitId;

            // PDU
            frame[7] = (byte)ModbusFunctionCode.WriteSingleCoil;
            frame[8] = (byte)(address >> 8);
            frame[9] = (byte)(address & 0xFF);

            if (value == true)
            {
                frame[10] = 0xFF;
                frame[11] = 0x00;
            }
            else
            {
                frame[10] = 0x00;
                frame[11] = 0x00;
            }

            return frame;
        }

        /// <summary>
        /// Builds a Write Single Holding Register frame (FC 06).
        /// </summary>
        public static byte[] BuildWriteSingleRegisterFrame(ushort txId, byte unitId, ushort address, ushort value)
        {
            byte[] frame = new byte[12];

            // MBAP Header
            frame[0] = (byte)(txId >> 8);
            frame[1] = (byte)(txId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = 0x00;
            frame[5] = 0x06;
            frame[6] = unitId;

            // PDU
            frame[7] = (byte)ModbusFunctionCode.WriteSingleRegister;
            frame[8] = (byte)(address >> 8);
            frame[9] = (byte)(address & 0xFF);
            frame[10] = (byte)(value >> 8);
            frame[11] = (byte)(value & 0xFF);

            return frame;
        }

        /// <summary>
        /// Builds a Write Multiple Coils frame (FC 15 / 0x0F).
        /// </summary>
        public static byte[] BuildWriteMultipleCoilsFrame(ushort txId, byte unitId, ushort startAddress, bool[] values)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Coils values array cannot be null or empty.", nameof(values));
            }

            ushort quantity = (ushort)values.Length;
            byte byteCount = (byte)((quantity + 7) / 8);
            ushort pduLength = (ushort)(1 + 2 + 2 + 1 + byteCount);
            ushort totalLength = (ushort)(6 + 1 + pduLength);

            byte[] frame = new byte[totalLength];

            // MBAP Header
            frame[0] = (byte)(txId >> 8);
            frame[1] = (byte)(txId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = (byte)((pduLength + 1) >> 8);
            frame[5] = (byte)((pduLength + 1) & 0xFF);
            frame[6] = unitId;

            // PDU
            frame[7] = (byte)ModbusFunctionCode.WriteMultipleCoils;
            frame[8] = (byte)(startAddress >> 8);
            frame[9] = (byte)(startAddress & 0xFF);
            frame[10] = (byte)(quantity >> 8);
            frame[11] = (byte)(quantity & 0xFF);
            frame[12] = byteCount;

            for (int i = 0; i < values.Length; i++)
            {
                int currentByte = 13 + (i / 8);
                int bitPosition = i % 8;

                if (values[i] == true)
                {
                    frame[currentByte] |= (byte)(1 << bitPosition);
                }
            }

            return frame;
        }

        /// <summary>
        /// Builds a Write Multiple Holding Registers frame (FC 16 / 0x10).
        /// </summary>
        public static byte[] BuildWriteMultipleRegistersFrame(ushort txId, byte unitId, ushort startAddress, ushort[] values)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Registers values array cannot be null or empty.", nameof(values));
            }

            ushort quantity = (ushort)values.Length;
            byte byteCount = (byte)(quantity * 2);
            ushort pduLength = (ushort)(1 + 2 + 2 + 1 + byteCount);
            ushort totalLength = (ushort)(6 + 1 + pduLength);

            byte[] frame = new byte[totalLength];

            // MBAP Header
            frame[0] = (byte)(txId >> 8);
            frame[1] = (byte)(txId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = (byte)((pduLength + 1) >> 8);
            frame[5] = (byte)((pduLength + 1) & 0xFF);
            frame[6] = unitId;

            // PDU
            frame[7] = (byte)ModbusFunctionCode.WriteMultipleRegisters;
            frame[8] = (byte)(startAddress >> 8);
            frame[9] = (byte)(startAddress & 0xFF);
            frame[10] = (byte)(quantity >> 8);
            frame[11] = (byte)(quantity & 0xFF);
            frame[12] = byteCount;

            int offset = 13;
            for (int i = 0; i < values.Length; i++)
            {
                frame[offset++] = (byte)(values[i] >> 8);
                frame[offset++] = (byte)(values[i] & 0xFF);
            }

            return frame;
        }

        /// <summary>
        /// Membangun frame Read Device Identification (FC 43 / 14 - MEI Type 0x0E).
        /// </summary>
        public static byte[] BuildReadDeviceIdentificationFrame(ushort txId, byte unitId, byte readDeviceIdCode = 0x01, byte objectId = 0x00)
        {
            byte[] frame = new byte[11];

            frame[0] = (byte)(txId >> 8);
            frame[1] = (byte)(txId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = 0x00;
            frame[5] = 0x05;
            frame[6] = unitId;

            frame[7] = (byte)ModbusFunctionCode.ReadDeviceIdentification;
            frame[8] = 0x0E;
            frame[9] = readDeviceIdCode;
            frame[10] = objectId;

            return frame;
        }

        #endregion

        #region Response Parsers

        /// <summary>
        /// Validates MBAP header and checks standard Modbus exception codes.
        /// </summary>
        public static PlcResult<byte[]> ValidateAndExtractPayload(byte[] response, ushort expectedTxId, byte expectedUnitId, byte expectedFc)
        {
            if (response == null || response.Length < 9)
            {
                return PlcResult.Fail<byte[]>("Incomplete or empty Modbus TCP response (Length < 9 bytes).", -101);
            }

            ushort respTxId = (ushort)((response[0] << 8) | response[1]);
            ushort protocolId = (ushort)((response[2] << 8) | response[3]);
            byte respFc = response[7];

            if (respTxId != expectedTxId)
            {
                return PlcResult.Fail<byte[]>(
                    "Modbus Transaction ID mismatch: Expected " + expectedTxId + ", Received " + respTxId + ".", -102);
            }

            if (protocolId != 0x0000)
            {
                return PlcResult.Fail<byte[]>("Invalid Modbus Protocol ID: Expected 0x0000.", -103);
            }

            // Check if response is a Modbus Exception (FC | 0x80)
            if (respFc == (expectedFc | 0x80))
            {
                byte exceptionCode = response[8];
                string exMsg = GetModbusExceptionMessage(exceptionCode);
                return PlcResult.Fail<byte[]>("Modbus Exception Code 0x" + exceptionCode.ToString("X2") + " (" + exMsg + ")", exceptionCode);
            }

            if (respFc != expectedFc)
            {
                return PlcResult.Fail<byte[]>(
                    "Unexpected Function Code: Expected 0x" + expectedFc.ToString("X2") + ", Received 0x" + respFc.ToString("X2"), -104);
            }

            int payloadLength = response.Length - 8;
            byte[] payload = new byte[payloadLength];
            Array.Copy(response, 8, payload, 0, payloadLength);

            return PlcResult.Ok(payload);
        }

        /// <summary>
        /// Parses coil or discrete input boolean values from FC 01 / FC 02 payload.
        /// </summary>
        public static PlcResult<bool[]> ParseCoilsPayload(byte[] payload, ushort quantity)
        {
            if (payload == null || payload.Length < 2)
            {
                return PlcResult.Fail<bool[]>("Invalid coil payload response.", -105);
            }

            bool[] result = new bool[quantity];

            for (int i = 0; i < quantity; i++)
            {
                int byteIndex = 1 + (i / 8);
                if (byteIndex < payload.Length)
                {
                    int bitIndex = i % 8;
                    if ((payload[byteIndex] & (1 << bitIndex)) != 0)
                    {
                        result[i] = true;
                    }
                    else
                    {
                        result[i] = false;
                    }
                }
            }

            return PlcResult.Ok(result);
        }

        /// <summary>
        /// Parses 16-bit words (ushort) from FC 03 / FC 04 payload.
        /// </summary>
        public static PlcResult<ushort[]> ParseRegistersPayload(byte[] payload, ushort quantity)
        {
            if (payload == null || payload.Length < 1)
            {
                return PlcResult.Fail<ushort[]>("Invalid register payload response.", -105);
            }

            if (payload.Length < 1 + (quantity * 2))
            {
                return PlcResult.Fail<ushort[]>("Register payload length does not match requested quantity.", -106);
            }

            ushort[] result = new ushort[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int idx = 1 + (i * 2);
                result[i] = (ushort)((payload[idx] << 8) | payload[idx + 1]);
            }

            return PlcResult.Ok(result);
        }

        /// <summary>
        /// Returns an explanatory description for standard Modbus exception codes.
        /// </summary>
        public static string GetModbusExceptionMessage(byte exceptionCode)
        {
            if (exceptionCode == 0x01)
            {
                return "Illegal Function (Function code not supported by device)";
            }
            else if (exceptionCode == 0x02)
            {
                return "Illegal Data Address (Target address is out of range or unmapped)";
            }
            else if (exceptionCode == 0x03)
            {
                return "Illegal Data Value (Value not allowed or quantity out of range)";
            }
            else if (exceptionCode == 0x04)
            {
                return "Slave Device Failure (Unrecoverable error in target device)";
            }
            else if (exceptionCode == 0x05)
            {
                return "Acknowledge (Operation accepted and being processed)";
            }
            else if (exceptionCode == 0x06)
            {
                return "Slave Device Busy (Device is currently engaged)";
            }
            else if (exceptionCode == 0x08)
            {
                return "Memory Parity Error";
            }
            else if (exceptionCode == 0x0A)
            {
                return "Gateway Path Unavailable";
            }
            else if (exceptionCode == 0x0B)
            {
                return "Gateway Target Device Failed to Respond";
            }
            else
            {
                return "Unknown Modbus Exception Code";
            }
        }

        #endregion
    }
}
