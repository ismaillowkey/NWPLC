using System;
using System.Threading;

namespace NWPLC.PlcLib.Delta
{
    /// <summary>
    /// Static Modbus TCP protocol frame builder and response validator for Delta DVP-Series PLCs.
    /// </summary>
    public static class DeltaModbusProtocol
    {
        private static int _transactionIdCounter = 0;

        /// <summary>
        /// Generates a sequential, thread-safe 16-bit Transaction ID (1..32767).
        /// </summary>
        public static ushort NextTransactionId()
        {
            int next = Interlocked.Increment(ref _transactionIdCounter);
            ushort txId = (ushort)(next & 0x7FFF);
            if (txId == 0)
            {
                txId = 1;
            }
            return txId;
        }

        /// <summary>
        /// Builds a Modbus TCP Read Request frame (FC 0x01, 0x02, or 0x03).
        /// </summary>
        public static byte[] BuildReadRequest(
            ushort transactionId,
            byte stationId,
            byte functionCode,
            ushort startAddress,
            ushort count)
        {
            byte[] frame = new byte[12];
            frame[0] = (byte)(transactionId >> 8);
            frame[1] = (byte)(transactionId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = 0x00;
            frame[5] = 0x06;
            frame[6] = stationId;
            frame[7] = functionCode;
            frame[8] = (byte)(startAddress >> 8);
            frame[9] = (byte)(startAddress & 0xFF);
            frame[10] = (byte)(count >> 8);
            frame[11] = (byte)(count & 0xFF);
            return frame;
        }

        /// <summary>
        /// Builds a Modbus TCP Write Single Coil Request frame (FC 0x05).
        /// </summary>
        public static byte[] BuildWriteSingleCoilRequest(
            ushort transactionId,
            byte stationId,
            ushort address,
            bool value)
        {
            byte[] frame = new byte[12];
            frame[0] = (byte)(transactionId >> 8);
            frame[1] = (byte)(transactionId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = 0x00;
            frame[5] = 0x06;
            frame[6] = stationId;
            frame[7] = 0x05;
            frame[8] = (byte)(address >> 8);
            frame[9] = (byte)(address & 0xFF);

            if (value)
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
        /// Builds a Modbus TCP Write Multiple Coils Request frame (FC 0x0F).
        /// </summary>
        public static byte[] BuildWriteMultipleCoilsRequest(
            ushort transactionId,
            byte stationId,
            ushort address,
            bool[] values)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Values array cannot be null or empty.", nameof(values));
            }

            ushort coilCount = (ushort)values.Length;
            int byteCount = (coilCount + 7) / 8;
            ushort mbapLength = (ushort)(7 + byteCount);

            byte[] frame = new byte[13 + byteCount];
            frame[0] = (byte)(transactionId >> 8);
            frame[1] = (byte)(transactionId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = (byte)(mbapLength >> 8);
            frame[5] = (byte)(mbapLength & 0xFF);
            frame[6] = stationId;
            frame[7] = 0x0F;
            frame[8] = (byte)(address >> 8);
            frame[9] = (byte)(address & 0xFF);
            frame[10] = (byte)(coilCount >> 8);
            frame[11] = (byte)(coilCount & 0xFF);
            frame[12] = (byte)byteCount;

            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                {
                    int byteIdx = 13 + (i / 8);
                    int bitIdx = i % 8;
                    frame[byteIdx] = (byte)(frame[byteIdx] | (1 << bitIdx));
                }
            }

            return frame;
        }

        /// <summary>
        /// Builds a Modbus TCP Write Multiple Registers Request frame (FC 0x10) for standard 16-bit word devices.
        /// </summary>
        public static byte[] BuildWriteMultipleRegistersRequest(
            ushort transactionId,
            byte stationId,
            ushort address,
            ushort[] values)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Values array cannot be null or empty.", nameof(values));
            }

            ushort registerCount = (ushort)values.Length;
            byte byteCount = (byte)(values.Length * 2);
            ushort mbapLength = (ushort)(7 + byteCount);

            byte[] frame = new byte[13 + byteCount];
            frame[0] = (byte)(transactionId >> 8);
            frame[1] = (byte)(transactionId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = (byte)(mbapLength >> 8);
            frame[5] = (byte)(mbapLength & 0xFF);
            frame[6] = stationId;
            frame[7] = 0x10;
            frame[8] = (byte)(address >> 8);
            frame[9] = (byte)(address & 0xFF);
            frame[10] = (byte)(registerCount >> 8);
            frame[11] = (byte)(registerCount & 0xFF);
            frame[12] = byteCount;

            for (int i = 0; i < values.Length; i++)
            {
                frame[13 + (i * 2)] = (byte)(values[i] >> 8);
                frame[13 + (i * 2) + 1] = (byte)(values[i] & 0xFF);
            }

            return frame;
        }

        /// <summary>
        /// Builds a Modbus TCP Write Multiple Registers Request frame (FC 0x10) for Delta 32-bit counters (C200..C255),
        /// where each counter register address consumes 4 payload bytes on the wire.
        /// </summary>
        public static byte[] BuildWrite32BitCounterRequest(
            ushort transactionId,
            byte stationId,
            ushort address,
            ushort[] cdabWordPairs)
        {
            if (cdabWordPairs == null || cdabWordPairs.Length == 0 || (cdabWordPairs.Length % 2) != 0)
            {
                throw new ArgumentException("32-bit counter values must contain an even, non-empty number of 16-bit words.", nameof(cdabWordPairs));
            }

            ushort counterCount = (ushort)(cdabWordPairs.Length / 2);
            byte byteCount = (byte)(cdabWordPairs.Length * 2);
            ushort mbapLength = (ushort)(7 + byteCount);

            byte[] frame = new byte[13 + byteCount];
            frame[0] = (byte)(transactionId >> 8);
            frame[1] = (byte)(transactionId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = (byte)(mbapLength >> 8);
            frame[5] = (byte)(mbapLength & 0xFF);
            frame[6] = stationId;
            frame[7] = 0x10;
            frame[8] = (byte)(address >> 8);
            frame[9] = (byte)(address & 0xFF);
            frame[10] = (byte)(counterCount >> 8);
            frame[11] = (byte)(counterCount & 0xFF);
            frame[12] = byteCount;

            // Convert CDAB host word pair [LowWord, HighWord] into wire [HighWord_BE, LowWord_BE] matching Delta C200..C255
            for (int i = 0; i < counterCount; i++)
            {
                ushort lowWord = cdabWordPairs[i * 2];
                ushort highWord = cdabWordPairs[(i * 2) + 1];
                int baseOffset = 13 + (i * 4);
                frame[baseOffset] = (byte)(highWord >> 8);
                frame[baseOffset + 1] = (byte)(highWord & 0xFF);
                frame[baseOffset + 2] = (byte)(lowWord >> 8);
                frame[baseOffset + 3] = (byte)(lowWord & 0xFF);
            }

            return frame;
        }

        /// <summary>
        /// Decodes 4-byte-per-counter payload returned for Delta 32-bit counters (C200..C255) into host CDAB word pairs.
        /// </summary>
        public static ushort[] Decode32BitCounterWords(byte[] payload, int counterCount)
        {
            ushort[] words = new ushort[counterCount * 2];
            for (int i = 0; i < counterCount; i++)
            {
                int baseOffset = i * 4;
                // Wire sends [HighWord_H, HighWord_L, LowWord_H, LowWord_L]; map into CDAB [LowWord, HighWord]
                ushort highWord = (ushort)((payload[baseOffset] << 8) | payload[baseOffset + 1]);
                ushort lowWord = (ushort)((payload[baseOffset + 2] << 8) | payload[baseOffset + 3]);
                words[i * 2] = lowWord;
                words[(i * 2) + 1] = highWord;
            }
            return words;
        }

        /// <summary>
        /// Validates a complete Modbus TCP response frame and extracts the PDU bytes starting at the function code.
        /// </summary>
        public static PlcResult<byte[]> ValidateAndExtractPdu(
            byte[] responseFrame,
            ushort expectedTransactionId,
            byte expectedStationId,
            byte expectedFunctionCode)
        {
            if (responseFrame == null || responseFrame.Length < 9)
            {
                int len = 0;
                if (responseFrame != null)
                {
                    len = responseFrame.Length;
                }
                return PlcResult.Fail<byte[]>("Modbus TCP response frame too short: " + len + " bytes.", PlcErrorCode.InvalidResponse);
            }

            ushort respTxId = (ushort)((responseFrame[0] << 8) | responseFrame[1]);
            if (respTxId != expectedTransactionId)
            {
                return PlcResult.Fail<byte[]>(
                    "Transaction ID mismatch. Expected " + expectedTransactionId + ", received " + respTxId + ".",
                    PlcErrorCode.InvalidResponse);
            }

            byte respStation = responseFrame[6];
            if (respStation != expectedStationId)
            {
                return PlcResult.Fail<byte[]>(
                    "Station / Unit ID mismatch. Expected " + expectedStationId + ", received " + respStation + ".",
                    PlcErrorCode.InvalidResponse);
            }

            byte respFc = responseFrame[7];
            if (respFc == (byte)(expectedFunctionCode + 0x80))
            {
                byte exceptionCode = 0;
                if (responseFrame.Length > 8)
                {
                    exceptionCode = responseFrame[8];
                }
                string desc = GetModbusExceptionDescription(exceptionCode);
                return PlcResult.Fail<byte[]>(
                    "Delta DVP PLC returned Modbus Exception 0x" + exceptionCode.ToString("X2") + " (" + desc + ").",
                    PlcErrorCode.ProtocolError);
            }

            if (respFc != expectedFunctionCode)
            {
                return PlcResult.Fail<byte[]>(
                    "Unexpected Function Code received. Expected 0x" + expectedFunctionCode.ToString("X2") +
                    ", received 0x" + respFc.ToString("X2") + ".",
                    PlcErrorCode.InvalidResponse);
            }

            int pduLen = responseFrame.Length - 7;
            byte[] pdu = new byte[pduLen];
            Array.Copy(responseFrame, 7, pdu, 0, pduLen);
            return PlcResult.Ok(pdu);
        }

        /// <summary>
        /// Converts a Modbus exception code to a readable description.
        /// </summary>
        public static string GetModbusExceptionDescription(byte code)
        {
            if (code == 0x01)
            {
                return "Illegal Function: The function code is not supported.";
            }
            if (code == 0x02)
            {
                return "Illegal Data Address: The register or coil address is invalid for this Delta DVP PLC.";
            }
            if (code == 0x03)
            {
                return "Illegal Data Value: The data value or count is out of range.";
            }
            if (code == 0x04)
            {
                return "Slave Device Failure: Unrecoverable PLC device failure.";
            }
            if (code == 0x05)
            {
                return "Acknowledge: Request accepted and being processed.";
            }
            if (code == 0x06)
            {
                return "Slave Device Busy: PLC is busy processing another command.";
            }

            return "Modbus exception code: 0x" + code.ToString("X2");
        }
    }
}
