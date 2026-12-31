using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using NWPLC.PlcLib.Schneider;
using Xunit;

namespace NWPLC.Tests
{
    public class SchneiderM221TcpTests
    {
        [Theory]
        [InlineData("%Q0.0")]
        [InlineData("1#%I0.0")]
        [InlineData("s=1;%qx0.1")]
        [InlineData("IX10")]
        public async Task PhysicalIoWritesAreRejectedBeforeConnecting(string address)
        {
            using var client = new NWSchneiderM221Tcp("127.0.0.1", autoReconnect: false);
            Assert.Equal(PlcErrorCode.InvalidAddress, client.WriteBool(address, true).ErrorCode);
            Assert.Equal(PlcErrorCode.InvalidAddress, (await client.WriteBoolAsync(address, new[] { true, false })).ErrorCode);
            Assert.False(client.IsConnected);
            Assert.Equal(0, SchneiderAddress.Parse("%Q0.0", SchneiderPlcModel.M241).AddressNumber);
            Assert.Equal(0, SchneiderAddress.Parse("%I0.0", SchneiderPlcModel.M251).AddressNumber);
        }

        [Theory]
        [InlineData("%I0.0", "01 5A 00 74 01 81 00 00 00 01", "01 5A 00 FE 01 00 01")]
        [InlineData("%Q0.0", "01 5A 00 74 01 82 00 00 00 01", "01 5A 00 FE 01 00 01")]
        [InlineData("2#%I1.12", "02 5A 00 74 01 81 00 01 0C 01", "02 5A 00 FE 01 00 01")]
        [InlineData("s=3;%q001012", "03 5A 00 74 01 82 00 01 0C 01", "03 5A 00 FE 01 00 01")]
        [InlineData("%IX1.7", "01 02 00 0F 00 01", "01 02 01 01")]
        [InlineData("%QX17", "01 01 00 0F 00 01", "01 01 01 01")]
        [InlineData("%M0", "01 01 00 00 00 01", "01 01 01 01")]
        public async Task ReadIoUsesExpectedFrame(string address, string requestHex, string responseHex)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var client = new NWSchneiderM221Tcp("127.0.0.1", port);
            Assert.True((await client.ConnectAsync()).IsSuccess);
            using var peer = await listener.AcceptTcpClientAsync();
            using var stream = peer.GetStream();
            var expected = Convert.FromHexString(requestHex.Replace(" ", ""));
            var response = Convert.FromHexString(responseHex.Replace(" ", ""));

            for (int pass = 0; pass < 2; pass++)
            {
                Task<PlcResult<bool>> pending;
                if (pass == 0)
                {
                    pending = client.ReadBoolAsync(address);
                }
                else
                {
                    pending = Task.Run(() => client.ReadBool(address));
                }
                using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(3));
                var header = new byte[6];
                await stream.ReadExactlyAsync(header, timeout.Token);
                Assert.Equal(new byte[] { 0, 0, 0, (byte)expected.Length }, header[2..]);
                var request = new byte[expected.Length];
                await stream.ReadExactlyAsync(request, timeout.Token);
                Assert.Equal(expected, request);
                header[5] = (byte)response.Length;
                await stream.WriteAsync(header.Concat(response).ToArray(), timeout.Token);
                var result = await pending;
                Assert.True(result.IsSuccess, result.ErrorMessage);
                Assert.True(result.Data);
            }
        }

        [Theory]
        [InlineData("%I256.0")]
        [InlineData("%Q0.256")]
        [InlineData("%IX0.8")]
        [InlineData("%QX8192.0")]
        public void OutOfRangeIoIsRejectedLocally(string address)
        {
            using var client = new NWSchneiderM221Tcp("127.0.0.1");
            client.AutoReconnect = false;
            Assert.Equal(PlcErrorCode.InvalidAddress, client.ReadBool(address).ErrorCode);
        }

        [Fact]
        public async Task IoBitsAreDecodedIndividuallyAndErrorsDoNotReturnFalseData()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var client = new NWSchneiderM221Tcp("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
            Assert.True((await client.ConnectAsync()).IsSuccess);
            using var peer = await listener.AcceptTcpClientAsync();
            using var stream = peer.GetStream();
            using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(4));
            var pending = client.ReadBoolAsync("%I0.0", quantity: 2);
            byte[] frame = new byte[21];
            await stream.ReadExactlyAsync(frame, timeout.Token);
            Assert.Equal(Convert.FromHexString("0000000F015A00740281000000018100000101"), frame[2..]);
            var response = Convert.FromHexString("000000000009015A00FE0200010000");
            Array.Copy(frame, response, 2);
            await stream.WriteAsync(response, timeout.Token);
            var result = await pending;
            Assert.True(result.IsSuccess, result.ErrorMessage);
            Assert.Equal(new[] { true, false }, result.Data);

            var failed = client.ReadBoolAsync("%Q0.0");
            await stream.ReadExactlyAsync(frame.AsMemory(0, 16), timeout.Token);
            var rejected = Convert.FromHexString("00000000000301DA01");
            Array.Copy(frame, rejected, 2);
            await stream.WriteAsync(rejected, timeout.Token);
            Assert.False((await failed).IsSuccess);
        }

        [Fact]
        public async Task OnlyM221HandlesValidIoDescriptors()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            async Task CheckFrame(NetworkStream stream, string request, string expected)
            {
                using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(3));
                await stream.WriteAsync(Convert.FromHexString(request), timeout.Token);
                var reply = Convert.FromHexString(expected);
                var actual = new byte[reply.Length];
                await stream.ReadExactlyAsync(actual, timeout.Token);
                Assert.Equal(reply, actual);
            }

            const string readInput = "12340000000A015A0074018100000001";
            using (var modbus = new NWModbusTCPServer("127.0.0.1", port))
            {
                Assert.True(modbus.Start().IsSuccess);
                using var raw = new TcpClient();
                await raw.ConnectAsync(IPAddress.Loopback, port);
                await CheckFrame(raw.GetStream(), readInput, "12340000000301DA01");
            }

            using var m221 = new NWSchneiderM221ServerTcp("127.0.0.1", port);
            Assert.True(m221.WriteBool("I0.0", true).IsSuccess);
            Assert.True(m221.Start().IsSuccess);
            using var peer = new TcpClient();
            await peer.ConnectAsync(IPAddress.Loopback, port);
            var stream = peer.GetStream();
            await CheckFrame(stream, "000100000005015A007401", "00010000000301DA03");
            await CheckFrame(stream, "00020000000A015A0074018300000001", "00020000000301DA02");
            await CheckFrame(stream, "00030000000A015A0074018100000002", "00030000000301DA03");
            await CheckFrame(stream, "00040000000A025A0074018100000001", "00040000000302DA0B");
            await CheckFrame(stream, readInput, "123400000007015A00FE010001");
        }

        [Fact]
        public async Task M221IoIsIndependentWithOrWithoutPercent()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            using var server = new NWSchneiderM221ServerTcp("127.0.0.1", port);
            var inputs = new bool[51];
            inputs[0] = true;
            inputs[47] = true;
            inputs[49] = true;
            Assert.True(server.WriteBool("I0.0", inputs).IsSuccess);
            Assert.True(server.WriteBool("%Q0.0", new[] { false, true }).IsSuccess);
            Assert.True(server.WriteBool("Q1.0", true).IsSuccess);
            Assert.True(server.WriteBool("M0", false).IsSuccess);
            Assert.Equal(inputs, server.ReadBool("%I0.0", quantity: 51).Data);
            Assert.True(server.ReadBool("q001000").Data);
            Assert.False(server.ReadBool("%Q0.0").Data);
            Assert.False(server.WriteBool("I0.255", new[] { true, true }).IsSuccess);
            Assert.False(server.ReadBool("I0.255").Data);
            Assert.False(server.ReadBool("2#%I0.0").IsSuccess);
            Assert.False(server.ReadBool("%Q256.0").IsSuccess);

            Assert.True(server.Start().IsSuccess);
            using var client = new NWSchneiderM221Tcp("127.0.0.1", port);
            Assert.True((await client.ConnectAsync()).IsSuccess);
            var batch = await client.ReadBoolAsync("%I0.0", quantity: 51);
            Assert.True(batch.IsSuccess, batch.ErrorMessage);
            Assert.Equal(inputs, batch.Data);
            Assert.Equal(new[] { false, true }, client.ReadBool("Q0.0", quantity: 2).Data);
            Assert.True(client.ReadBool("I0.0").Data);
            Assert.True((await client.ReadBoolAsync("%Q1.0")).Data);
            Assert.False(client.ReadBool("M0").Data);

            Assert.True(server.WriteBool("%I0.0", false).IsSuccess);
            Assert.True(server.WriteBool("Q0.0", true).IsSuccess);
            Assert.False(client.ReadBool("%I0.0").Data);
            Assert.True((await client.ReadBoolAsync("%Q0.0")).Data);
            Assert.False(client.ReadBool("%M0").Data);
            Assert.True(client.WriteBool("M0", true).IsSuccess);
            Assert.False(server.ReadBool("I0.0").Data);
            Assert.True(server.ReadBool("Q0.0").Data);
            Assert.Equal(PlcErrorCode.InvalidAddress, client.WriteBool("Q0.0", false).ErrorCode);
            Assert.True(server.ReadBool("%Q0.0").Data);
        }

        [Fact]
        public async Task M221ClientAndServerShareInternalMemoryOverTcp()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            using var server = new NWSchneiderM221ServerTcp("127.0.0.1", port);
            Assert.False(typeof(IPlcClient).IsAssignableFrom(typeof(NWSchneiderM221ServerTcp)));
            Assert.True(server.WriteBool("%M0", true).IsSuccess);
            Assert.True(server.WriteWords("%MW0", new ushort[] { 0x1234, 0x5678 }).IsSuccess);
            Assert.True((await server.StartAsync()).IsSuccess);
            using var client = new NWSchneiderM221Tcp("127.0.0.1", port);
            var connected = await client.ConnectAsync();
            Assert.True(connected.IsSuccess, connected.ErrorMessage);
            Assert.True(client.ReadBool("%M0").Data);
            Assert.Equal(PlcErrorCode.InvalidAddress, client.WriteBool("%Q0.0", false).ErrorCode);
            Assert.True(server.ReadBool("%M0").Data);
            Assert.Equal(new ushort[] { 0x1234, 0x5678 }, (await client.ReadWordsAsync("%MW0", quantity: 2)).Data);

            var bits = new[] { true, false, true, true, false, false, true, false, true };
            Assert.True((await client.WriteBoolAsync("%M7", bits)).IsSuccess);
            Assert.Equal(bits, server.ReadBool("%M7", 9).Data);
            Assert.Equal(bits, client.ReadBool("1x7", quantity: 9).Data);
            Assert.True(client.WriteBool("%M7", false).IsSuccess);
            Assert.False(server.ReadBool("%M7").Data);
            Assert.True(client.WriteWords("%MW2", new ushort[] { 100, 200 }).IsSuccess);
            Assert.Equal(new ushort[] { 100, 200 }, server.ReadWords("%MD1", 2).Data);
            Assert.True(server.WriteBool("%MW2.0", true).IsSuccess);
            Assert.Equal(new ushort[] { 101, 200 }, client.ReadWords("3x2", quantity: 2).Data);
            Assert.True((await client.WriteBoolAsync("%MW2.1", true)).IsSuccess);
            Assert.Equal(new ushort[] { 103 }, server.ReadWords("%MW2", 1).Data);
            Assert.True(server.WriteBool("%Q0.0", true).IsSuccess);
            Assert.True(client.ReadBool("Q0.0").Data);
            Assert.False(server.WriteWords("%MW65535", new ushort[] { 1, 2 }).IsSuccess);
            client.Disconnect();
            await server.StopAsync();
            Assert.False(server.IsRunning);
        }
    }
}
