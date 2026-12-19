using System;

namespace NWPLC.PlcLib.Siemens
{
    /// <summary>
    /// Builder and parser for Siemens S7comm frames transported over ISO-on-TCP (TPKT/COTP, default port 102).
    /// Implements COTP connection request, S7 Setup Communication, Read Var and Write Var with
    /// byte-granular addressing for the I, Q, M and DB areas.
    /// </summary>
    public static class SiemensS7Protocol
    {
        private const byte ProtocolId = 0x32;
        private const byte RosctrJob = 0x01;
        private const byte RosctrAckData = 0x03;

        private const int TpktHeaderLength = 4;
        private const int CotpDataHeaderLength = 3;
        private const int S7HeaderLength = 10;
        private const int S7AckHeaderLength = 12;

        /// <summary>
        /// Builds the COTP Connection Request (CR) for a Siemens CPU at the given rack and slot.
        /// </summary>
        public static byte[] BuildConnectionRequest(int rack, int slot)
        {
            int remoteLow = ((rack & 0x07) << 5) | (slot & 0x1F);
            ushort remoteTsap = (ushort)(0x0100 | remoteLow);
            ushort localTsap = 0x0100;

            byte[] cotp = new byte[18];
            cotp[0] = 0x11;
            cotp[1] = 0xE0;
            cotp[2] = 0x00;
            cotp[3] = 0x00;
            cotp[4] = 0x00;
            cotp[5] = 0x01;
            cotp[6] = 0x00;
            cotp[7] = 0xC1;
            cotp[8] = 0x02;
            cotp[9] = (byte)(localTsap >> 8);
            cotp[10] = (byte)localTsap;
            cotp[11] = 0xC2;
            cotp[12] = 0x02;
            cotp[13] = (byte)(remoteTsap >> 8);
            cotp[14] = (byte)remoteTsap;
            cotp[15] = 0xC0;
            cotp[16] = 0x01;
            cotp[17] = 0x0A;

            return BuildTpkt(cotp);
        }

        /// <summary>
        /// Validates a COTP Connection Confirm (CC) response.
        /// </summary>
        public static PlcResult ParseConnectionResponse(byte[] frame)
        {
            if (frame == null || frame.Length < 7)
            {
                return PlcResult.Fail("COTP connection response is too short.", PlcErrorCode.InvalidResponse);
            }

            if (frame[0] != 0x03)
            {
                return PlcResult.Fail("Invalid TPKT version in connection response.", PlcErrorCode.InvalidResponse);
            }

            int packetLength = (frame[2] << 8) | frame[3];
            if (packetLength != frame.Length)
            {
                return PlcResult.Fail(
                    "TPKT length mismatch in connection response: header " + packetLength +
                    " bytes, received " + frame.Length + " bytes.",
                    PlcErrorCode.InvalidResponse);
            }

            if ((frame[5] & 0xF0) != 0xD0)
            {
                return PlcResult.Fail(
                    "Siemens PLC rejected the COTP connection (expected Connection Confirm, received PDU type 0x" +
                    frame[5].ToString("X2") + ").",
                    PlcErrorCode.ConnectionFailed);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Builds the S7 Setup Communication job requesting the given PDU size.
        /// </summary>
        public static byte[] BuildSetupCommunicationRequest(ushort pduReference, ushort requestedPduSize)
        {
            byte[] parameters = new byte[8];
            parameters[0] = 0xF0;
            parameters[1] = 0x00;
            parameters[2] = 0x00;
            parameters[3] = 0x01;
            parameters[4] = 0x00;
            parameters[5] = 0x01;
            parameters[6] = (byte)(requestedPduSize >> 8);
            parameters[7] = (byte)requestedPduSize;

            byte[] pdu = BuildS7Job(RosctrJob, pduReference, parameters, null);
            return WrapCotpData(pdu);
        }

        /// <summary>
        /// Parses the Setup Communication response and returns the negotiated PDU size.
        /// </summary>
        public static PlcResult<ushort> ParseSetupCommunicationResponse(byte[] frame)
        {
            int s7Offset;
            PlcResult validation = ValidateDataFrame(frame, out s7Offset);
            if (!validation.IsSuccess)
            {
                return PlcResult.Fail<ushort>(validation.ErrorMessage, validation.ErrorCode);
            }

            if (frame[s7Offset + 1] != RosctrAckData)
            {
                return PlcResult.Fail<ushort>("Unexpected S7 response type for setup communication.", PlcErrorCode.InvalidResponse);
            }

            byte errorClass = frame[s7Offset + 10];
            byte errorCode = frame[s7Offset + 11];
            if (errorClass != 0 || errorCode != 0)
            {
                return PlcResult.Fail<ushort>(
                    "S7 setup communication failed: " + DescribeS7HeaderError(errorClass, errorCode),
                    PlcErrorCode.ProtocolError);
            }

            int paramLength = (frame[s7Offset + 6] << 8) | frame[s7Offset + 7];
            int paramOffset = s7Offset + S7AckHeaderLength;
            if (paramLength < 8 || paramOffset + 8 > frame.Length)
            {
                return PlcResult.Fail<ushort>("S7 setup communication response is malformed.", PlcErrorCode.InvalidResponse);
            }

            ushort pduSize = (ushort)((frame[paramOffset + 6] << 8) | frame[paramOffset + 7]);
            if (pduSize < 240)
            {
                return PlcResult.Fail<ushort>(
                    "Siemens PLC negotiated an unusable PDU size: " + pduSize + " bytes.",
                    PlcErrorCode.InvalidResponse);
            }

            if (pduSize > 960)
            {
                pduSize = 960;
            }

            return PlcResult.Ok(pduSize);
        }

        /// <summary>
        /// Builds a Read Var request for the given area, DB number, byte offset and byte count.
        /// </summary>
        public static byte[] BuildReadRequest(
            SiemensS7Area area,
            int dbNumber,
            int byteOffset,
            int byteCount,
            ushort pduReference)
        {
            byte[] parameters = new byte[14];
            parameters[0] = 0x04;
            parameters[1] = 0x01;
            WriteVariableItem(parameters, 2, area, dbNumber, byteOffset * 8, 0x02, byteCount);

            byte[] pdu = BuildS7Job(RosctrJob, pduReference, parameters, null);
            return WrapCotpData(pdu);
        }

        /// <summary>
        /// Builds a Write Var request for the given area, DB number, byte offset and payload.
        /// </summary>
        public static byte[] BuildWriteRequest(
            SiemensS7Area area,
            int dbNumber,
            int byteOffset,
            byte[] data,
            ushort pduReference)
        {
            if (data == null || data.Length == 0)
            {
                throw new ArgumentException("Write payload cannot be null or empty.", nameof(data));
            }

            byte[] parameters = new byte[14];
            parameters[0] = 0x05;
            parameters[1] = 0x01;
            WriteVariableItem(parameters, 2, area, dbNumber, byteOffset * 8, 0x02, data.Length);

            int bitLength = data.Length * 8;
            int padding = 0;
            if ((data.Length % 2) != 0)
            {
                padding = 1;
            }

            byte[] dataItem = new byte[4 + data.Length + padding];
            dataItem[0] = 0x00;
            dataItem[1] = 0x04;
            dataItem[2] = (byte)(bitLength >> 8);
            dataItem[3] = (byte)bitLength;
            Array.Copy(data, 0, dataItem, 4, data.Length);

            byte[] pdu = BuildS7Job(RosctrJob, pduReference, parameters, dataItem);
            return WrapCotpData(pdu);
        }

        /// <summary>
        /// Builds a Write Var request that sets or clears a single bit (M, I, Q or DB bit).
        /// </summary>
        public static byte[] BuildWriteBitRequest(
            SiemensS7Area area,
            int dbNumber,
            int byteOffset,
            int bitIndex,
            bool value,
            ushort pduReference)
        {
            int bitAddress = (byteOffset * 8) + bitIndex;

            byte[] parameters = new byte[14];
            parameters[0] = 0x05;
            parameters[1] = 0x01;
            WriteVariableItem(parameters, 2, area, dbNumber, bitAddress, 0x01, 1);

            byte bitValue = 0x00;
            if (value)
            {
                bitValue = 0x01;
            }

            byte[] dataItem = new byte[5];
            dataItem[0] = 0x00;
            dataItem[1] = 0x03;
            dataItem[2] = 0x00;
            dataItem[3] = 0x01;
            dataItem[4] = bitValue;

            byte[] pdu = BuildS7Job(RosctrJob, pduReference, parameters, dataItem);
            return WrapCotpData(pdu);
        }

        /// <summary>
        /// Parses a Read Var response and returns exactly the expected number of payload bytes.
        /// </summary>
        public static PlcResult<byte[]> ParseReadResponse(byte[] frame, int expectedBytes)
        {
            int s7Offset;
            PlcResult validation = ValidateDataFrame(frame, out s7Offset);
            if (!validation.IsSuccess)
            {
                return PlcResult.Fail<byte[]>(validation.ErrorMessage, validation.ErrorCode);
            }

            if (frame[s7Offset + 1] != RosctrAckData)
            {
                return PlcResult.Fail<byte[]>("Unexpected S7 response type for read.", PlcErrorCode.InvalidResponse);
            }

            byte errorClass = frame[s7Offset + 10];
            byte errorCode = frame[s7Offset + 11];
            if (errorClass != 0 || errorCode != 0)
            {
                return PlcResult.Fail<byte[]>(
                    "S7 read failed: " + DescribeS7HeaderError(errorClass, errorCode),
                    PlcErrorCode.ProtocolError);
            }

            int paramLength = (frame[s7Offset + 6] << 8) | frame[s7Offset + 7];
            int dataOffset = s7Offset + S7AckHeaderLength + paramLength;
            if (dataOffset + 4 > frame.Length)
            {
                return PlcResult.Fail<byte[]>("S7 read response is truncated.", PlcErrorCode.InvalidResponse);
            }

            byte returnCode = frame[dataOffset];
            if (returnCode != 0xFF)
            {
                return PlcResult.Fail<byte[]>(
                    "S7 read item rejected: " + DescribeItemError(returnCode),
                    PlcErrorCode.ProtocolError);
            }

            int bitLength = (frame[dataOffset + 2] << 8) | frame[dataOffset + 3];
            int payloadLength = (bitLength + 7) / 8;
            int payloadOffset = dataOffset + 4;

            if (payloadOffset + payloadLength > frame.Length)
            {
                return PlcResult.Fail<byte[]>("S7 read payload is truncated.", PlcErrorCode.InvalidResponse);
            }

            if (payloadLength < expectedBytes)
            {
                return PlcResult.Fail<byte[]>(
                    "S7 read returned " + payloadLength + " bytes but " + expectedBytes + " were expected.",
                    PlcErrorCode.InvalidResponse);
            }

            byte[] result = new byte[expectedBytes];
            Array.Copy(frame, payloadOffset, result, 0, expectedBytes);
            return PlcResult.Ok(result);
        }

        /// <summary>
        /// Parses a Write Var response and validates the per-item return code.
        /// </summary>
        public static PlcResult ParseWriteResponse(byte[] frame)
        {
            int s7Offset;
            PlcResult validation = ValidateDataFrame(frame, out s7Offset);
            if (!validation.IsSuccess)
            {
                return validation;
            }

            if (frame[s7Offset + 1] != RosctrAckData)
            {
                return PlcResult.Fail("Unexpected S7 response type for write.", PlcErrorCode.InvalidResponse);
            }

            byte errorClass = frame[s7Offset + 10];
            byte errorCode = frame[s7Offset + 11];
            if (errorClass != 0 || errorCode != 0)
            {
                return PlcResult.Fail(
                    "S7 write failed: " + DescribeS7HeaderError(errorClass, errorCode),
                    PlcErrorCode.ProtocolError);
            }

            int paramLength = (frame[s7Offset + 6] << 8) | frame[s7Offset + 7];
            int dataOffset = s7Offset + S7AckHeaderLength + paramLength;
            if (dataOffset >= frame.Length)
            {
                return PlcResult.Fail("S7 write response is truncated.", PlcErrorCode.InvalidResponse);
            }

            byte returnCode = frame[dataOffset];
            if (returnCode != 0xFF)
            {
                return PlcResult.Fail(
                    "S7 write item rejected: " + DescribeItemError(returnCode),
                    PlcErrorCode.ProtocolError);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Returns a human-readable description of an S7 header error class/code pair.
        /// </summary>
        public static string DescribeS7HeaderError(byte errorClass, byte errorCode)
        {
            string className;
            if (errorClass == 0x81)
            {
                className = "application relationship error";
            }
            else if (errorClass == 0x82)
            {
                className = "object definition error";
            }
            else if (errorClass == 0x83)
            {
                className = "no resources available";
            }
            else if (errorClass == 0x84)
            {
                className = "service processing error";
            }
            else if (errorClass == 0x85)
            {
                className = "supplies error";
            }
            else if (errorClass == 0x87)
            {
                className = "access error";
            }
            else
            {
                className = "unknown error class";
            }

            return className + " (class 0x" + errorClass.ToString("X2") + ", code 0x" + errorCode.ToString("X2") + ")";
        }

        /// <summary>
        /// Returns a human-readable description of an S7 per-item return code.
        /// </summary>
        public static string DescribeItemError(byte returnCode)
        {
            if (returnCode == 0x01)
            {
                return "hardware fault (0x01)";
            }
            if (returnCode == 0x03)
            {
                return "access not allowed (0x03)";
            }
            if (returnCode == 0x05)
            {
                return "address out of range or invalid (0x05)";
            }
            if (returnCode == 0x06)
            {
                return "data type not supported (0x06)";
            }
            if (returnCode == 0x07)
            {
                return "data type inconsistent (0x07)";
            }
            if (returnCode == 0x0A)
            {
                return "object does not exist (0x0A)";
            }

            return "return code 0x" + returnCode.ToString("X2");
        }

        private static PlcResult ValidateDataFrame(byte[] frame, out int s7Offset)
        {
            s7Offset = 0;

            if (frame == null || frame.Length < TpktHeaderLength + CotpDataHeaderLength + S7AckHeaderLength)
            {
                return PlcResult.Fail("S7 response frame is too short.", PlcErrorCode.InvalidResponse);
            }

            if (frame[0] != 0x03)
            {
                return PlcResult.Fail("Invalid TPKT version in S7 response.", PlcErrorCode.InvalidResponse);
            }

            int packetLength = (frame[2] << 8) | frame[3];
            if (packetLength != frame.Length)
            {
                return PlcResult.Fail(
                    "TPKT length mismatch in S7 response: header " + packetLength +
                    " bytes, received " + frame.Length + " bytes.",
                    PlcErrorCode.InvalidResponse);
            }

            if (frame[4] != 0x02)
            {
                return PlcResult.Fail("Invalid COTP data header in S7 response.", PlcErrorCode.InvalidResponse);
            }

            s7Offset = TpktHeaderLength + CotpDataHeaderLength;

            if (frame[s7Offset] != ProtocolId)
            {
                return PlcResult.Fail(
                    "Unexpected S7 protocol identifier 0x" + frame[s7Offset].ToString("X2") + ".",
                    PlcErrorCode.InvalidResponse);
            }

            return PlcResult.Ok();
        }

        private static void WriteVariableItem(
            byte[] destination,
            int destinationOffset,
            SiemensS7Area area,
            int dbNumber,
            int bitAddress,
            byte transportSize,
            int count)
        {
            destination[destinationOffset] = 0x12;
            destination[destinationOffset + 1] = 0x0A;
            destination[destinationOffset + 2] = 0x10;
            destination[destinationOffset + 3] = transportSize;
            destination[destinationOffset + 4] = (byte)(count >> 8);
            destination[destinationOffset + 5] = (byte)count;
            destination[destinationOffset + 6] = (byte)(dbNumber >> 8);
            destination[destinationOffset + 7] = (byte)dbNumber;
            destination[destinationOffset + 8] = (byte)area;
            destination[destinationOffset + 9] = (byte)(bitAddress >> 16);
            destination[destinationOffset + 10] = (byte)(bitAddress >> 8);
            destination[destinationOffset + 11] = (byte)bitAddress;
        }

        private static byte[] BuildS7Job(byte rosctr, ushort pduReference, byte[] parameters, byte[]? data)
        {
            int dataLength = 0;
            if (data != null)
            {
                dataLength = data.Length;
            }

            byte[] pdu = new byte[S7HeaderLength + parameters.Length + dataLength];
            pdu[0] = ProtocolId;
            pdu[1] = rosctr;
            pdu[2] = 0x00;
            pdu[3] = 0x00;
            pdu[4] = (byte)(pduReference >> 8);
            pdu[5] = (byte)pduReference;
            pdu[6] = (byte)(parameters.Length >> 8);
            pdu[7] = (byte)parameters.Length;
            pdu[8] = (byte)(dataLength >> 8);
            pdu[9] = (byte)dataLength;

            Array.Copy(parameters, 0, pdu, S7HeaderLength, parameters.Length);
            if (dataLength > 0 && data != null)
            {
                Array.Copy(data, 0, pdu, S7HeaderLength + parameters.Length, dataLength);
            }

            return pdu;
        }

        private static byte[] WrapCotpData(byte[] s7Pdu)
        {
            byte[] frame = new byte[TpktHeaderLength + CotpDataHeaderLength + s7Pdu.Length];
            int totalLength = frame.Length;

            frame[0] = 0x03;
            frame[1] = 0x00;
            frame[2] = (byte)(totalLength >> 8);
            frame[3] = (byte)totalLength;
            frame[4] = 0x02;
            frame[5] = 0xF0;
            frame[6] = 0x80;

            Array.Copy(s7Pdu, 0, frame, TpktHeaderLength + CotpDataHeaderLength, s7Pdu.Length);
            return frame;
        }

        private static byte[] BuildTpkt(byte[] cotpPayload)
        {
            byte[] frame = new byte[TpktHeaderLength + cotpPayload.Length];
            int totalLength = frame.Length;

            frame[0] = 0x03;
            frame[1] = 0x00;
            frame[2] = (byte)(totalLength >> 8);
            frame[3] = (byte)totalLength;
            Array.Copy(cotpPayload, 0, frame, TpktHeaderLength, cotpPayload.Length);
            return frame;
        }
    }
}