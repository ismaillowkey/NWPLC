using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using NWPLC.PlcLibServer.Modbus;
using Xunit;

namespace NWPLC.Tests
{
    public class ModbusRtuOverTcpTests
    {
        [Fact]
        public async Task TwoSlaves_ReadAndWriteIndependentMemory()
        {
            int port = GetFreePort();
            using var server = new NWModbusRTUOverTCPServer("127.0.0.1", port, 2);
            Assert.True(server.WriteHoldingRegister(slaveId: 1, address: 0, value: 111));
            Assert.True(server.WriteHoldingRegister(slaveId: 2, address: 0, value: 222));
            Assert.True(server.Start().IsSuccess);

            using var client = new NWModbusRTUOverTCP("127.0.0.1", port);
            Assert.True((await client.ConnectAsync()).IsSuccess);
            var first = client.ReadWords("4x1", quantity: 1, slaveId: 1);
            var second = await client.ReadWordsAsync("4x1", quantity: 1, slaveId: 2);
            Assert.True(first.IsSuccess, first.ErrorMessage);
            Assert.True(second.IsSuccess, second.ErrorMessage);
            Assert.Equal((ushort)111, first.Data[0]);
            Assert.Equal((ushort)222, second.Data[0]);

            var written = await client.WriteWordsAsync("4x1", new ushort[] { 333 }, slaveId: 2);
            Assert.True(written.IsSuccess, written.ErrorMessage);
            Assert.Equal((ushort)111, server.ReadHoldingRegister(slaveId: 1, address: 0));
            Assert.Equal((ushort)333, server.ReadHoldingRegister(slaveId: 2, address: 0));
        }

        [Fact]
        public async Task WordMethods_RejectBitAreaAddresses()
        {
            using var rtu = new NWModbusRTUOverTCP();
            using var tcp = new NWModbusTcp();

            Assert.Equal(PlcErrorCode.NotSupported, rtu.ReadWords("0x1", quantity: 1).ErrorCode);
            Assert.Equal(PlcErrorCode.NotSupported, (await rtu.ReadWordsAsync("1x1", quantity: 1)).ErrorCode);
            Assert.Equal(PlcErrorCode.NotSupported, rtu.WriteWords("0x1", new ushort[] { 55 }).ErrorCode);
            Assert.Equal(PlcErrorCode.NotSupported, (await rtu.WriteWordsAsync("0x1", new ushort[] { 55 })).ErrorCode);

            Assert.Equal(PlcErrorCode.NotSupported, tcp.ReadWords("0x1", quantity: 1).ErrorCode);
            Assert.Equal(PlcErrorCode.NotSupported, (await tcp.ReadWordsAsync("1x1", quantity: 1)).ErrorCode);
            Assert.Equal(PlcErrorCode.NotSupported, tcp.WriteWords("0x1", new ushort[] { 55 }).ErrorCode);
            Assert.Equal(PlcErrorCode.NotSupported, (await tcp.WriteWordsAsync("0x1", new ushort[] { 55 })).ErrorCode);
        }

        [Fact]
        public void ThrowingObservers_DoNotBreakRtuResponse()
        {
            int port = GetFreePort();
            using var server = new NWModbusRTUOverTCPServer("127.0.0.1", port);
            Assert.True(server.WriteHoldingRegister(slaveId: 1, address: 0, value: 99));
            server.ClientConnected += (sender, client) => throw new InvalidOperationException("observer");
            server.RequestReceived += (sender, request) => throw new InvalidOperationException("observer");
            server.ClientDisconnected += (sender, client) => throw new InvalidOperationException("observer");
            Assert.True(server.Start().IsSuccess);

            using var client = new NWModbusRTUOverTCP("127.0.0.1", port);
            Assert.True(client.Connect().IsSuccess);
            var result = client.ReadWords("4x1", quantity: 1);
            Assert.True(result.IsSuccess, result.ErrorMessage);
            Assert.Equal((ushort)99, result.Data[0]);
            client.Disconnect();
        }

        private static int GetFreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}
