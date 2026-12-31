using System;
using NWPLC;
using NWPLC.PlcLib.Siemens;
using Xunit;

namespace NWPLC.Tests
{
    public class SiemensS7AddressTests
    {
        [Theory]
        [InlineData("M0.5", SiemensS7Area.Memory, 0, 0, 5)]
        [InlineData("I2.1", SiemensS7Area.Inputs, 0, 2, 1)]
        [InlineData("Q0.7", SiemensS7Area.Outputs, 0, 0, 7)]
        [InlineData("M0", SiemensS7Area.Memory, 0, 0, 0)]
        [InlineData("DB1.DBX10.2", SiemensS7Area.DataBlock, 1, 10, 2)]
        [InlineData("DB1.DBX10", SiemensS7Area.DataBlock, 1, 10, 0)]
        [InlineData("db1.dbx10.2", SiemensS7Area.DataBlock, 1, 10, 2)]
        public void Parse_BitAddresses(string address, SiemensS7Area area, int db, int offset, int bit)
        {
            SiemensS7Address parsed = SiemensS7Address.Parse(address);

            Assert.Equal(area, parsed.Area);
            Assert.Equal(db, parsed.DbNumber);
            Assert.Equal(offset, parsed.ByteOffset);
            Assert.Equal(bit, parsed.BitIndex);
            Assert.True(parsed.IsBit);
            Assert.Equal((offset * 8) + bit, parsed.BitAddress);
        }

        [Theory]
        [InlineData("MB0", SiemensS7Area.Memory, 0, 0, SiemensS7ElementSize.Byte, 1)]
        [InlineData("MW100", SiemensS7Area.Memory, 0, 100, SiemensS7ElementSize.Word, 2)]
        [InlineData("MD200", SiemensS7Area.Memory, 0, 200, SiemensS7ElementSize.DWord, 4)]
        [InlineData("MF0", SiemensS7Area.Memory, 0, 0, SiemensS7ElementSize.DWord, 4)]
        [InlineData("mf4000", SiemensS7Area.Memory, 0, 4000, SiemensS7ElementSize.DWord, 4)]
        [InlineData("ML300", SiemensS7Area.Memory, 0, 300, SiemensS7ElementSize.LReal, 8)]
        [InlineData("IB0", SiemensS7Area.Inputs, 0, 0, SiemensS7ElementSize.Byte, 1)]
        [InlineData("IW4", SiemensS7Area.Inputs, 0, 4, SiemensS7ElementSize.Word, 2)]
        [InlineData("QB2", SiemensS7Area.Outputs, 0, 2, SiemensS7ElementSize.Byte, 1)]
        [InlineData("QW6", SiemensS7Area.Outputs, 0, 6, SiemensS7ElementSize.Word, 2)]
        [InlineData("DB1.DBB5", SiemensS7Area.DataBlock, 1, 5, SiemensS7ElementSize.Byte, 1)]
        [InlineData("DB1.DBW6", SiemensS7Area.DataBlock, 1, 6, SiemensS7ElementSize.Word, 2)]
        [InlineData("DB1.DBD8", SiemensS7Area.DataBlock, 1, 8, SiemensS7ElementSize.DWord, 4)]
        [InlineData("DB1.DBL12", SiemensS7Area.DataBlock, 1, 12, SiemensS7ElementSize.LReal, 8)]
        [InlineData("DB1.W10", SiemensS7Area.DataBlock, 1, 10, SiemensS7ElementSize.Word, 2)]
        public void Parse_ElementAddresses(
            string address,
            SiemensS7Area area,
            int db,
            int offset,
            SiemensS7ElementSize size,
            int byteLength)
        {
            SiemensS7Address parsed = SiemensS7Address.Parse(address);

            Assert.Equal(area, parsed.Area);
            Assert.Equal(db, parsed.DbNumber);
            Assert.Equal(offset, parsed.ByteOffset);
            Assert.Equal(size, parsed.ElementSize);
            Assert.Equal(byteLength, parsed.ByteLength);
            Assert.False(parsed.IsBit);
            Assert.Equal(offset * 8, parsed.BitAddress);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void Parse_EmptyAddress_ThrowsArgumentException(string address)
        {
            Assert.Throws<ArgumentException>(() => SiemensS7Address.Parse(address));
        }

        [Theory]
        [InlineData("X0.0")]
        [InlineData("M0.8")]
        [InlineData("MW1.0")]
        [InlineData("MF1.0")]
        [InlineData("MF")]
        [InlineData("IF0")]
        [InlineData("QF0")]
        [InlineData("DB1.DBF0")]
        [InlineData("MW")]
        [InlineData("M")]
        [InlineData("DB0.DBW0")]
        [InlineData("DB1")]
        [InlineData("DB1.DBX0.9")]
        [InlineData("I0.0.0")]
        [InlineData("MW-1")]
        public void Parse_InvalidAddress_ThrowsFormatException(string address)
        {
            Assert.Throws<FormatException>(() => SiemensS7Address.Parse(address));
        }

        [Fact]
        public void ToString_ReturnsCanonicalForm()
        {
            Assert.Equal("MW100", SiemensS7Address.Parse("mw100").ToString());
            Assert.Equal("MD200", SiemensS7Address.Parse("s=1;mf200").ToString());
            Assert.Equal("M0.5", SiemensS7Address.Parse("M0.5").ToString());
            Assert.Equal("DB1.DBX10.2", SiemensS7Address.Parse("db1.dbx10.2").ToString());
            Assert.Equal("DB1.DBW6", SiemensS7Address.Parse("DB1.DBW6").ToString());
        }
    }

    public class SiemensS7ProtocolTests
    {
        [Fact]
        public void BuildConnectionRequest_Rack0Slot1_MatchesS7Handshake()
        {
            byte[] frame = SiemensS7Protocol.BuildConnectionRequest(0, 1);

            byte[] expected = new byte[]
            {
                0x03, 0x00, 0x00, 0x16,
                0x11, 0xE0, 0x00, 0x00, 0x00, 0x01, 0x00,
                0xC1, 0x02, 0x01, 0x00,
                0xC2, 0x02, 0x01, 0x01,
                0xC0, 0x01, 0x0A
            };

            Assert.Equal(expected, frame);
        }

        [Fact]
        public void BuildSetupCommunicationRequest_Requests960Bytes()
        {
            byte[] frame = SiemensS7Protocol.BuildSetupCommunicationRequest(1, 960);

            byte[] expected = new byte[]
            {
                0x03, 0x00, 0x00, 0x19,
                0x02, 0xF0, 0x80,
                0x32, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x08, 0x00, 0x00,
                0xF0, 0x00, 0x00, 0x01, 0x00, 0x01, 0x03, 0xC0
            };

            Assert.Equal(expected, frame);
        }

        [Fact]
        public void BuildReadRequest_MW100_FourBytes_UsesMemoryAreaAndBitAddress800()
        {
            byte[] frame = SiemensS7Protocol.BuildReadRequest(SiemensS7Area.Memory, 0, 100, 4, 7);

            byte[] expected = new byte[]
            {
                0x03, 0x00, 0x00, 0x1F,
                0x02, 0xF0, 0x80,
                0x32, 0x01, 0x00, 0x00, 0x00, 0x07, 0x00, 0x0E, 0x00, 0x00,
                0x04, 0x01,
                0x12, 0x0A, 0x10, 0x02, 0x00, 0x04, 0x00, 0x00, 0x83, 0x00, 0x03, 0x20
            };

            Assert.Equal(expected, frame);
        }

        [Fact]
        public void BuildWriteBitRequest_M0_5_SetsSingleBit()
        {
            byte[] frame = SiemensS7Protocol.BuildWriteBitRequest(SiemensS7Area.Memory, 0, 0, 5, true, 9);

            byte[] expected = new byte[]
            {
                0x03, 0x00, 0x00, 0x24,
                0x02, 0xF0, 0x80,
                0x32, 0x01, 0x00, 0x00, 0x00, 0x09, 0x00, 0x0E, 0x00, 0x05,
                0x05, 0x01,
                0x12, 0x0A, 0x10, 0x01, 0x00, 0x01, 0x00, 0x00, 0x83, 0x00, 0x00, 0x05,
                0x00, 0x03, 0x00, 0x01, 0x01
            };

            Assert.Equal(expected, frame);
        }

        [Fact]
        public void ParseSetupCommunicationResponse_ReturnsNegotiatedPdu()
        {
            byte[] frame = new byte[]
            {
                0x03, 0x00, 0x00, 0x1B,
                0x02, 0xF0, 0x80,
                0x32, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x08, 0x00, 0x00,
                0x00, 0x00,
                0xF0, 0x00, 0x00, 0x01, 0x00, 0x01, 0x03, 0xC0
            };

            PlcResult<ushort> result = SiemensS7Protocol.ParseSetupCommunicationResponse(frame);

            Assert.True(result.IsSuccess);
            Assert.Equal(960, result.Data);
        }

        [Fact]
        public void ParseReadResponse_32Bytes_ReturnsPayload()
        {
            byte[] payload = new byte[32];
            for (int i = 0; i < payload.Length; i++)
            {
                payload[i] = (byte)i;
            }

            byte[] frame = BuildReadResponseFrame(payload, 0xFF);

            PlcResult<byte[]> result = SiemensS7Protocol.ParseReadResponse(frame, 32);

            Assert.True(result.IsSuccess);
            Assert.Equal(payload, result.Data);
        }

        [Fact]
        public void ParseReadResponse_ItemError_ReturnsProtocolError()
        {
            byte[] payload = new byte[4];
            byte[] frame = BuildReadResponseFrame(payload, 0x05);

            PlcResult<byte[]> result = SiemensS7Protocol.ParseReadResponse(frame, 4);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.ProtocolError, result.ErrorCode);
            Assert.Contains("0x05", result.ErrorMessage);
        }

        [Fact]
        public void ParseReadResponse_HeaderError_ReturnsProtocolError()
        {
            byte[] payload = new byte[4];
            byte[] frame = BuildReadResponseFrame(payload, 0xFF);
            frame[17] = 0x85;
            frame[18] = 0x01;

            PlcResult<byte[]> result = SiemensS7Protocol.ParseReadResponse(frame, 4);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.ProtocolError, result.ErrorCode);
        }

        [Fact]
        public void ParseReadResponse_ShortPayload_ReturnsInvalidResponse()
        {
            byte[] payload = new byte[2];
            byte[] frame = BuildReadResponseFrame(payload, 0xFF);

            PlcResult<byte[]> result = SiemensS7Protocol.ParseReadResponse(frame, 4);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidResponse, result.ErrorCode);
        }

        [Fact]
        public void ParseWriteResponse_ReturnCodeFF_Succeeds()
        {
            byte[] frame = new byte[]
            {
                0x03, 0x00, 0x00, 0x16,
                0x02, 0xF0, 0x80,
                0x32, 0x03, 0x00, 0x00, 0x00, 0x07, 0x00, 0x02, 0x00, 0x01,
                0x00, 0x00,
                0x05, 0x01,
                0xFF
            };

            PlcResult result = SiemensS7Protocol.ParseWriteResponse(frame);

            Assert.True(result.IsSuccess);
        }

        [Fact]
        public void ParseWriteResponse_ItemError_ReturnsProtocolError()
        {
            byte[] frame = new byte[]
            {
                0x03, 0x00, 0x00, 0x16,
                0x02, 0xF0, 0x80,
                0x32, 0x03, 0x00, 0x00, 0x00, 0x07, 0x00, 0x02, 0x00, 0x01,
                0x00, 0x00,
                0x05, 0x01,
                0x03
            };

            PlcResult result = SiemensS7Protocol.ParseWriteResponse(frame);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.ProtocolError, result.ErrorCode);
        }

        [Fact]
        public void ParseConnectionResponse_ConnectionConfirm_Succeeds()
        {
            byte[] frame = new byte[]
            {
                0x03, 0x00, 0x00, 0x16,
                0x11, 0xD0, 0x00, 0x01, 0x00, 0x01, 0x00,
                0xC0, 0x01, 0x0A,
                0xC1, 0x02, 0x01, 0x00,
                0xC2, 0x02, 0x01, 0x01
            };

            PlcResult result = SiemensS7Protocol.ParseConnectionResponse(frame);

            Assert.True(result.IsSuccess);
        }

        [Fact]
        public void ParseConnectionResponse_RejectedRequest_Fails()
        {
            byte[] frame = new byte[]
            {
                0x03, 0x00, 0x00, 0x0B,
                0x06, 0x80, 0x00, 0x00, 0x00, 0x01, 0x00
            };

            PlcResult result = SiemensS7Protocol.ParseConnectionResponse(frame);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.ConnectionFailed, result.ErrorCode);
        }

        private static byte[] BuildReadResponseFrame(byte[] payload, byte returnCode)
        {
            int totalLength = 4 + 3 + 12 + 2 + 4 + payload.Length + (payload.Length % 2);
            byte[] frame = new byte[totalLength];
            frame[0] = 0x03;
            frame[1] = 0x00;
            frame[2] = (byte)(totalLength >> 8);
            frame[3] = (byte)totalLength;
            frame[4] = 0x02;
            frame[5] = 0xF0;
            frame[6] = 0x80;
            frame[7] = 0x32;
            frame[8] = 0x03;
            frame[9] = 0x00;
            frame[10] = 0x00;
            frame[11] = 0x00;
            frame[12] = 0x07;
            frame[13] = 0x00;
            frame[14] = 0x02;
            frame[15] = 0x00;
            frame[16] = (byte)(4 + payload.Length + (payload.Length % 2));
            frame[17] = 0x00;
            frame[18] = 0x00;
            frame[19] = 0x04;
            frame[20] = 0x01;
            frame[21] = returnCode;
            frame[22] = 0x04;
            frame[23] = (byte)((payload.Length * 8) >> 8);
            frame[24] = (byte)(payload.Length * 8);
            Array.Copy(payload, 0, frame, 25, payload.Length);
            return frame;
        }
    }

    public class NWSiemensS7TcpTests
    {
        [Fact]
        public void Defaults_MatchSiemensS7TcpConvention()
        {
            NWSiemensS7Tcp plc = new NWSiemensS7Tcp();

            Assert.IsAssignableFrom<IPlcClient>(plc);
            Assert.False(plc.IsConnected);
            Assert.True(plc.AutoReconnect);
            Assert.Equal(EndianFormat.ABCD, plc.ByteOrder);
            Assert.Equal("192.168.0.1", plc.IpAddress);
            Assert.Equal(102, plc.Port);
            Assert.Equal(0, plc.Rack);
            Assert.Equal(1, plc.Slot);
            Assert.Equal(480, plc.NegotiatedPduSize);
        }

        [Fact]
        public void ReadWords_InvalidAddress_ReturnsInvalidAddress()
        {
            NWSiemensS7Tcp plc = new NWSiemensS7Tcp();

            PlcResult<ushort[]> result = plc.ReadWords("NOT_AN_ADDRESS", 1);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidAddress, result.ErrorCode);
        }

        [Fact]
        public void ReadWords_ZeroQuantity_ReturnsInvalidQuantity()
        {
            NWSiemensS7Tcp plc = new NWSiemensS7Tcp();

            PlcResult<ushort[]> result = plc.ReadWords("MW0", 0);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidQuantity, result.ErrorCode);
        }

        [Fact]
        public void WriteBool_WordAddress_ReturnsInvalidAddress()
        {
            NWSiemensS7Tcp plc = new NWSiemensS7Tcp();

            PlcResult result = plc.WriteBool("MW0", true);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidAddress, result.ErrorCode);
        }

        [Fact]
        public void ReadBool_InvalidBitIndex_ReturnsInvalidAddress()
        {
            NWSiemensS7Tcp plc = new NWSiemensS7Tcp();

            PlcResult<bool[]> result = plc.ReadBool("M0.8", (ushort)1);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidAddress, result.ErrorCode);
        }

        [Fact]
        public void ReadString_InvalidAddress_ReturnsInvalidAddress()
        {
            NWSiemensS7Tcp plc = new NWSiemensS7Tcp();

            PlcResult<string> result = plc.ReadString("NOT_AN_ADDRESS", 10);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidAddress, result.ErrorCode);
        }

        [Fact]
        public void WriteString_InvalidAddress_ReturnsInvalidAddress()
        {
            NWSiemensS7Tcp plc = new NWSiemensS7Tcp();

            PlcResult result = plc.WriteString(
                "NOT_AN_ADDRESS",
                "ABC",
                10,
                StringDataFormat.OneRegisterIs2CharacterNonSwap);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidAddress, result.ErrorCode);
        }

        [Fact]
        public void ReadBytes_ZeroCount_ReturnsEmptyArray()
        {
            NWSiemensS7Tcp plc = new NWSiemensS7Tcp();

            PlcResult<byte[]> result = plc.ReadBytes("DB1.DBB0", 0);

            Assert.True(result.IsSuccess);
            Assert.Empty(result.Data);
        }
    }

    public class SiemensS7StringTests
    {
        [Fact]
        public void Encode_WritesHeaderAndPadsToMaxLength()
        {
            byte[] payload = SiemensS7String.Encode("ABC", 6, null);

            Assert.Equal(8, payload.Length);
            Assert.Equal(6, payload[0]);
            Assert.Equal(3, payload[1]);
            Assert.Equal((byte)'A', payload[2]);
            Assert.Equal((byte)'B', payload[3]);
            Assert.Equal((byte)'C', payload[4]);
            Assert.Equal(0, payload[5]);
            Assert.Equal(0, payload[6]);
            Assert.Equal(0, payload[7]);
        }

        [Fact]
        public void Decode_ReturnsActualCharactersOnly()
        {
            byte[] payload = SiemensS7String.Encode("Line-1", 16, null);

            PlcResult<string> result = SiemensS7String.Decode(payload, null);

            Assert.True(result.IsSuccess);
            Assert.Equal("Line-1", result.Data);
        }

        [Fact]
        public void Decode_ActualGreaterThanMax_ReturnsInvalidResponse()
        {
            byte[] payload = new byte[] { 4, 9, (byte)'A', (byte)'B', (byte)'C', (byte)'D' };

            PlcResult<string> result = SiemensS7String.Decode(payload, null);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidResponse, result.ErrorCode);
        }

        [Fact]
        public void Decode_TruncatedPayload_ReturnsInvalidResponse()
        {
            byte[] payload = new byte[] { 10, 5, (byte)'A', (byte)'B' };

            PlcResult<string> result = SiemensS7String.Decode(payload, null);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidResponse, result.ErrorCode);
        }

        [Fact]
        public void Encode_ValueLongerThanMax_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => SiemensS7String.Encode("TOO LONG", 4, null));
        }

        [Fact]
        public void Encode_InvalidMaxLength_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => SiemensS7String.Encode("A", 0, null));
            Assert.Throws<ArgumentException>(() => SiemensS7String.Encode("A", 255, null));
        }
    }
}
