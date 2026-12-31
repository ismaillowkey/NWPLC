using System;

namespace NWPLC.PlcLib.Haiwell
{
    /// <summary>
    /// Modbus frame builder and parser for Haiwell PLC communication (Modbus TCP, Modbus UDP, and Modbus RTU).
    /// </summary>
    public static class HaiwellModbusProtocol
    {
        /// <summary>
        /// Builds a Modbus read request frame (FC 0x01, 0x02, 0x03, 0x04).
        /// </summary>
        public static byte[] BuildReadRequest(
            HaiwellTransportType transportType,
            ushort transactionId,
            byte stationId,
            byte functionCode,
            ushort startAddress,
            ushort count)
        {
            byte[] pdu = new byte[5];
            pdu[0] = functionCode;
            pdu[1] = (byte)((startAddress >> 8) & 0xFF);
            pdu[2] = (byte)(startAddress & 0xFF);
            pdu[3] = (byte)((count >> 8) & 0xFF);
            pdu[4] = (byte)(count & 0xFF);

            return WrapPdu(transportType, transactionId, stationId, pdu);
        }

        /// <summary>
        /// Builds a Modbus write single coil request frame (FC 0x05).
        /// </summary>
        public static byte[] BuildWriteSingleCoilRequest(
            HaiwellTransportType transportType,
            ushort transactionId,
            byte stationId,
            ushort address,
            bool value)
        {
            byte[] pdu = new byte[5];
            pdu[0] = 0x05;
            pdu[1] = (byte)((address >> 8) & 0xFF);
            pdu[2] = (byte)(address & 0xFF);

            if (value)
            {
                pdu[3] = 0xFF;
                pdu[4] = 0x00;
            }
            else
            {
                pdu[3] = 0x00;
                pdu[4] = 0x00;
            }

            return WrapPdu(transportType, transactionId, stationId, pdu);
        }

        /// <summary>
        /// Builds a Modbus write single register request frame (FC 0x06).
        /// </summary>
        public static byte[] BuildWriteSingleRegisterRequest(
            HaiwellTransportType transportType,
            ushort transactionId,
            byte stationId,
            ushort address,
            ushort registerValue)
        {
            byte[] pdu = new byte[5];
            pdu[0] = 0x06;
            pdu[1] = (byte)((address >> 8) & 0xFF);
            pdu[2] = (byte)(address & 0xFF);
            pdu[3] = (byte)((registerValue >> 8) & 0xFF);
            pdu[4] = (byte)(registerValue & 0xFF);

            return WrapPdu(transportType, transactionId, stationId, pdu);
        }

        /// <summary>
        /// Builds a Modbus write multiple coils request frame (FC 0x0F).
        /// </summary>
        public static byte[] BuildWriteMultipleCoilsRequest(
            HaiwellTransportType transportType,
            ushort transactionId,
            byte stationId,
            ushort address,
            bool[] values)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Values array cannot be null or empty.", nameof(values));
            }

            ushort count = (ushort)values.Length;
            int byteCount = (count + 7) / 8;

            byte[] pdu = new byte[6 + byteCount];
            pdu[0] = 0x0F;
            pdu[1] = (byte)((address >> 8) & 0xFF);
            pdu[2] = (byte)(address & 0xFF);
            pdu[3] = (byte)((count >> 8) & 0xFF);
            pdu[4] = (byte)(count & 0xFF);
            pdu[5] = (byte)byteCount;

            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                {
                    int byteIndex = 6 + (i / 8);
                    int bitIndex = i % 8;
                    pdu[byteIndex] |= (byte)(1 << bitIndex);
                }
            }

            return WrapPdu(transportType, transactionId, stationId, pdu);
        }

        /// <summary>
        /// Builds a Modbus write multiple registers request frame (FC 0x10).
        /// </summary>
        public static byte[] BuildWriteMultipleRegistersRequest(
            HaiwellTransportType transportType,
            ushort transactionId,
            byte stationId,
            ushort address,
            byte[] rawBytes)
        {
            if (rawBytes == null || rawBytes.Length == 0)
            {
                throw new ArgumentException("Raw bytes cannot be null or empty.", nameof(rawBytes));
            }

            if (rawBytes.Length % 2 != 0)
            {
                throw new ArgumentException("Raw bytes length must be an even number (2 bytes per 16-bit register).", nameof(rawBytes));
            }

            // Standard Modbus FC 0x10 byte count is 1 byte (max 123 registers / 246 bytes).
            if (rawBytes.Length > 246)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rawBytes),
                    "Write multiple registers payload exceeds the Modbus limit of 246 bytes (123 registers). Received: " + rawBytes.Length + " bytes.");
            }

            ushort registerCount = (ushort)(rawBytes.Length / 2);
            byte byteCount = (byte)rawBytes.Length;

            byte[] pdu = new byte[6 + rawBytes.Length];
            pdu[0] = 0x10;
            pdu[1] = (byte)((address >> 8) & 0xFF);
            pdu[2] = (byte)(address & 0xFF);
            pdu[3] = (byte)((registerCount >> 8) & 0xFF);
            pdu[4] = (byte)(registerCount & 0xFF);
            pdu[5] = byteCount;

            Array.Copy(rawBytes, 0, pdu, 6, rawBytes.Length);

            return WrapPdu(transportType, transactionId, stationId, pdu);
        }

        /// <summary>
        /// Wraps a Modbus PDU with MBAP Header (TCP/UDP) or Station ID + CRC-16 (Serial RTU).
        /// </summary>
        public static byte[] WrapPdu(HaiwellTransportType transportType, ushort transactionId, byte stationId, byte[] pdu)
        {
            if (transportType == HaiwellTransportType.SerialRtu)
            {
                byte[] rtuFrame = new byte[1 + pdu.Length + 2];
                rtuFrame[0] = stationId;
                Array.Copy(pdu, 0, rtuFrame, 1, pdu.Length);

                ushort crc = HaiwellCrc16.Compute(rtuFrame, 0, 1 + pdu.Length);
                rtuFrame[rtuFrame.Length - 2] = (byte)(crc & 0xFF);
                rtuFrame[rtuFrame.Length - 1] = (byte)((crc >> 8) & 0xFF);

                return rtuFrame;
            }
            else
            {
                ushort mbapLength = (ushort)(1 + pdu.Length);
                byte[] tcpFrame = new byte[7 + pdu.Length];

                tcpFrame[0] = (byte)((transactionId >> 8) & 0xFF);
                tcpFrame[1] = (byte)(transactionId & 0xFF);
                tcpFrame[2] = 0x00;
                tcpFrame[3] = 0x00;
                tcpFrame[4] = (byte)((mbapLength >> 8) & 0xFF);
                tcpFrame[5] = (byte)(mbapLength & 0xFF);
                tcpFrame[6] = stationId;

                Array.Copy(pdu, 0, tcpFrame, 7, pdu.Length);

                return tcpFrame;
            }
        }

        /// <summary>
        /// Extracts and validates the PDU from a Haiwell PLC response frame.
        /// </summary>
        public static PlcResult<byte[]> ExtractPdu(
            HaiwellTransportType transportType,
            byte[] responseBuffer,
            int responseLength,
            ushort expectedTransactionId,
            byte expectedStationId,
            byte expectedFunctionCode)
        {
            if (responseBuffer == null || responseLength <= 0)
            {
                return PlcResult.Fail<byte[]>("Empty response received from Haiwell PLC.");
            }

            int pduStart = 0;
            int pduLength = 0;

            if (transportType == HaiwellTransportType.SerialRtu)
            {
                if (responseLength < 5)
                {
                    return PlcResult.Fail<byte[]>("RTU response frame too short: " + responseLength + " bytes.");
                }

                bool crcValid = HaiwellCrc16.CheckCrc(responseBuffer, responseLength);
                if (!crcValid)
                {
                    return PlcResult.Fail<byte[]>("Modbus RTU CRC-16 checksum verification failed.");
                }

                byte responseStation = responseBuffer[0];
                if (responseStation != expectedStationId)
                {
                    return PlcResult.Fail<byte[]>("Station ID mismatch. Expected " + expectedStationId + ", received " + responseStation + ".");
                }

                pduStart = 1;
                pduLength = responseLength - 3;
            }
            else
            {
                if (responseLength < 8)
                {
                    return PlcResult.Fail<byte[]>("Modbus TCP/UDP response frame too short: " + responseLength + " bytes.");
                }

                ushort respTransactionId = (ushort)((responseBuffer[0] << 8) | responseBuffer[1]);
                if (respTransactionId != expectedTransactionId)
                {
                    return PlcResult.Fail<byte[]>("Transaction ID mismatch. Expected " + expectedTransactionId + ", received " + respTransactionId + ".");
                }

                byte responseStation = responseBuffer[6];
                if (responseStation != expectedStationId)
                {
                    return PlcResult.Fail<byte[]>("Station / Unit ID mismatch. Expected " + expectedStationId + ", received " + responseStation + ".");
                }

                pduStart = 7;
                pduLength = responseLength - 7;
            }

            if (pduLength <= 0)
            {
                return PlcResult.Fail<byte[]>("No PDU payload in response frame.");
            }

            byte responseFunctionCode = responseBuffer[pduStart];

            if (responseFunctionCode == (byte)(expectedFunctionCode + 0x80))
            {
                byte exceptionCode = 0;
                if (pduLength >= 2)
                {
                    exceptionCode = responseBuffer[pduStart + 1];
                }
                string exceptionDescription = GetModbusExceptionDescription(exceptionCode);
                return PlcResult.Fail<byte[]>(
                    "Haiwell PLC returned Modbus Exception 0x" + exceptionCode.ToString("X2") + " (" + exceptionDescription + ").",
                    exceptionCode);
            }

            if (responseFunctionCode != expectedFunctionCode)
            {
                return PlcResult.Fail<byte[]>(
                    "Unexpected Function Code received. Expected 0x" + expectedFunctionCode.ToString("X2") +
                    ", received 0x" + responseFunctionCode.ToString("X2") + ".");
            }

            byte[] pdu = new byte[pduLength];
            Array.Copy(responseBuffer, pduStart, pdu, 0, pduLength);

            return PlcResult.Ok(pdu);
        }

        /// <summary>
        /// Converts a Modbus exception code to a human-readable description.
        /// </summary>
        public static string GetModbusExceptionDescription(byte code)
        {
            if (code == 0x01)
            {
                return "Illegal Function: The function code received is not supported or allowed.";
            }
            else if (code == 0x02)
            {
                return "Illegal Data Address: The data address received is not in the valid range for this Haiwell PLC.";
            }
            else if (code == 0x03)
            {
                return "Illegal Data Value: The value in the query data field is not permissible.";
            }
            else if (code == 0x04)
            {
                return "Slave Device Failure: An unrecoverable error occurred while the PLC was attempting to perform the requested action.";
            }
            else if (code == 0x05)
            {
                return "Acknowledge: The PLC has accepted the request and is processing it.";
            }
            else if (code == 0x06)
            {
                return "Slave Device Busy: The PLC is engaged in processing a long-duration program command.";
            }
            else if (code == 0x08)
            {
                return "Memory Parity Error: The PLC attempted to read extended memory, but detected a parity error.";
            }
            else if (code == 0x0A)
            {
                return "Gateway Path Unavailable: Specialized gateway path is unavailable.";
            }
            else if (code == 0x0B)
            {
                return "Gateway Target Device Failed to Respond.";
            }
            else
            {
                return "Unknown Modbus exception code: 0x" + code.ToString("X2");
            }
        }
    }
}
