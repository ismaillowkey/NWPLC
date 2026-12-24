using System;
using NWPLC;
using NWPLC.PlcLib.Modbus;
using Xunit;

namespace NWPLC.Tests
{
    public class ModbusRtuProtocolTests
    {
        [Fact]
        public void Crc16_KnownVector_ReadOneHoldingRegister()
        {
            byte[] request = ModbusRtuProtocol.BuildReadRequest(0x01, ModbusFunctionCode.ReadHoldingRegisters, 0x0000, 0x0001);

            byte[] expected = new byte[] { 0x01, 0x03, 0x00, 0x00, 0x00, 0x01, 0x84, 0x0A };
            Assert.Equal(expected, request);
        }

        [Fact]
        public void BuildReadRequest_ReadCoils_HasSlaveFunctionAddressQuantityAndCrc()
        {
            byte[] request = ModbusRtuProtocol.BuildReadRequest(0x02, ModbusFunctionCode.ReadCoils, 0x0010, 0x0008);

            Assert.Equal(8, request.Length);
            Assert.Equal(0x02, request[0]);
            Assert.Equal((byte)ModbusFunctionCode.ReadCoils, request[1]);
            Assert.Equal(0x00, request[2]);
            Assert.Equal(0x10, request[3]);
            Assert.Equal(0x00, request[4]);
            Assert.Equal(0x08, request[5]);

            ushort crc = ModbusCrc16.Compute(request, 0, 6);
            Assert.Equal((byte)(crc & 0xFF), request[6]);
            Assert.Equal((byte)(crc >> 8), request[7]);
        }

        [Fact]
        public void BuildReadRequest_CoilQuantityAbove2000_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ModbusRtuProtocol.BuildReadRequest(1, ModbusFunctionCode.ReadCoils, 0, 2001));
        }

        [Fact]
        public void BuildReadRequest_RegisterQuantityAbove125_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ModbusRtuProtocol.BuildReadRequest(1, ModbusFunctionCode.ReadHoldingRegisters, 0, 126));
        }

        [Fact]
        public void BuildWriteSingleCoil_True_UsesFF00()
        {
            byte[] request = ModbusRtuProtocol.BuildWriteSingleCoilRequest(0x01, 0x0005, true);

            Assert.Equal(0xFF, request[4]);
            Assert.Equal(0x00, request[5]);

            ushort crc = ModbusCrc16.Compute(request, 0, 6);
            Assert.Equal((byte)(crc & 0xFF), request[6]);
            Assert.Equal((byte)(crc >> 8), request[7]);
        }

        [Fact]
        public void BuildWriteSingleRegister_EncodesValueBigEndian()
        {
            byte[] request = ModbusRtuProtocol.BuildWriteSingleRegisterRequest(0x01, 0x0001, 0x1234);

            Assert.Equal(0x12, request[4]);
            Assert.Equal(0x34, request[5]);

            ushort crc = ModbusCrc16.Compute(request, 0, 6);
            Assert.Equal((byte)(crc & 0xFF), request[6]);
            Assert.Equal((byte)(crc >> 8), request[7]);
        }

        [Fact]
        public void BuildWriteMultipleRegisters_EncodesByteCountAndPayload()
        {
            byte[] request = ModbusRtuProtocol.BuildWriteMultipleRegistersRequest(
                0x01, 0x0010, new ushort[] { 0x1122, 0x3344 });

            Assert.Equal(0x10, request[3]);
            Assert.Equal(0x00, request[4]);
            Assert.Equal(0x02, request[5]);
            Assert.Equal(0x04, request[6]);
            Assert.Equal(0x11, request[7]);
            Assert.Equal(0x22, request[8]);
            Assert.Equal(0x33, request[9]);
            Assert.Equal(0x44, request[10]);
            Assert.Equal(13, request.Length);
        }

        [Fact]
        public void ValidateResponse_ReadHoldingRegisters_ReturnsPayload()
        {
            byte[] body = new byte[] { 0x01, 0x03, 0x02, 0x12, 0x34 };
            byte[] frame = AppendCrc(body);

            PlcResult<byte[]> result = ModbusRtuProtocol.ValidateResponse(frame, 0x01, (byte)ModbusFunctionCode.ReadHoldingRegisters);

            Assert.True(result.IsSuccess);
            Assert.Equal(3, result.Data.Length);
            Assert.Equal(0x02, result.Data[0]);

            PlcResult<ushort[]> words = ModbusTcpProtocol.ParseRegistersPayload(result.Data, 1);
            Assert.True(words.IsSuccess);
            Assert.Equal(0x1234, words.Data[0]);
        }

        [Fact]
        public void ValidateResponse_Exception_ReturnsProtocolError()
        {
            byte[] body = new byte[] { 0x01, 0x83, 0x02 };
            byte[] frame = AppendCrc(body);

            PlcResult<byte[]> result = ModbusRtuProtocol.ValidateResponse(frame, 0x01, (byte)ModbusFunctionCode.ReadHoldingRegisters);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.ProtocolError, result.ErrorCode);
            Assert.Contains("0x02", result.ErrorMessage);
        }

        [Fact]
        public void ValidateResponse_CrcMismatch_ReturnsInvalidResponse()
        {
            byte[] body = new byte[] { 0x01, 0x03, 0x02, 0x12, 0x34 };
            byte[] frame = AppendCrc(body);
            frame[frame.Length - 1] ^= 0xFF;

            PlcResult<byte[]> result = ModbusRtuProtocol.ValidateResponse(frame, 0x01, (byte)ModbusFunctionCode.ReadHoldingRegisters);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidResponse, result.ErrorCode);
        }

        [Fact]
        public void ValidateResponse_SlaveMismatch_ReturnsInvalidResponse()
        {
            byte[] body = new byte[] { 0x02, 0x03, 0x02, 0x12, 0x34 };
            byte[] frame = AppendCrc(body);

            PlcResult<byte[]> result = ModbusRtuProtocol.ValidateResponse(frame, 0x01, (byte)ModbusFunctionCode.ReadHoldingRegisters);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidResponse, result.ErrorCode);
        }

        private static byte[] AppendCrc(byte[] body)
        {
            byte[] frame = new byte[body.Length + 2];
            Array.Copy(body, 0, frame, 0, body.Length);
            ModbusCrc16.AppendToFrame(frame);
            return frame;
        }
    }

    public class NWModbusRTUTests
    {
        [Fact]
        public void Defaults_MatchModbusSerialConvention()
        {
            NWModbusRTU client = new NWModbusRTU();

            Assert.IsAssignableFrom<IPlcClient>(client);
            Assert.False(client.IsConnected);
            Assert.True(client.AutoReconnect);
            Assert.Equal("COM1", client.PortName);
            Assert.Equal(9600, client.BaudRate);
            Assert.Equal(1, client.SlaveId);
            Assert.Equal(EndianFormat.CDAB, client.ByteOrder);
            Assert.False(client.ZeroBasedAddressing);
        }

        [Fact]
        public void ReadWords_InvalidAddress_ReturnsInvalidAddress()
        {
            NWModbusRTU client = new NWModbusRTU();

            PlcResult<ushort[]> result = client.ReadWords("NOT_AN_ADDRESS", 1);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidAddress, result.ErrorCode);
        }

        [Fact]
        public void ReadWords_ZeroQuantity_ReturnsInvalidQuantity()
        {
            NWModbusRTU client = new NWModbusRTU();

            PlcResult<ushort[]> result = client.ReadWords("4x0001", 0);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidQuantity, result.ErrorCode);
        }

        [Fact]
        public void ReadWords_NotConnected_ReturnsNotConnected()
        {
            NWModbusRTU client = new NWModbusRTU("COM_TEST_PORT");
            client.AutoReconnect = false;

            PlcResult<ushort[]> result = client.ReadWords("4x0001", 1);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.NotConnected, result.ErrorCode);
        }

        [Fact]
        public void WriteBool_DiscreteInput_ReturnsNotSupported()
        {
            NWModbusRTU client = new NWModbusRTU();

            PlcResult result = client.WriteBool("1x0001", true);

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.NotSupported, result.ErrorCode);
        }

        [Fact]
        public void WriteWords_InputRegister_ReturnsNotSupported()
        {
            NWModbusRTU client = new NWModbusRTU();

            PlcResult result = client.WriteWords("3x0001", new ushort[] { 1 });

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.NotSupported, result.ErrorCode);
        }

        [Fact]
        public void OpenNonexistentPort_ReturnsConnectionFailed()
        {
            NWModbusRTU client = new NWModbusRTU("COM_DOES_NOT_EXIST");

            PlcResult result = client.Connect();

            Assert.False(result.IsSuccess);
            Assert.Equal(PlcErrorCode.ConnectionFailed, result.ErrorCode);
            Assert.False(client.IsConnected);
        }

        [Fact]
        public void ObsoleteAlias_NWModbusSerial_InheritsNWModbusRTUAndPreservesBoolArgs()
        {
#pragma warning disable CS0618
            ObsoleteAttribute? obsolete = (ObsoleteAttribute?)Attribute.GetCustomAttribute(
                typeof(NWModbusSerial),
                typeof(ObsoleteAttribute));

            Assert.NotNull(obsolete);
            Assert.Equal("Use NWModbusRTU instead.", obsolete!.Message);
            Assert.False(obsolete.IsError);

            NWModbusSerial alias = new NWModbusSerial(
                portName: "COM_ALIAS",
                baudRate: 19200,
                slaveId: 2,
                zeroBasedAddressing: false,
                autoReconnect: true);
#pragma warning restore CS0618

            Assert.IsAssignableFrom<NWModbusRTU>(alias);
            Assert.Equal("COM_ALIAS", alias.PortName);
            Assert.Equal(19200, alias.BaudRate);
            Assert.Equal(2, alias.SlaveId);
            Assert.False(alias.ZeroBasedAddressing);
            Assert.True(alias.AutoReconnect);
        }
    }
}