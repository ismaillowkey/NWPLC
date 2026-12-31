using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using NWPLC;
using NWPLC.PlcLib.Mitsubishi;
using NWPLC.PlcLibServer.Mitsubishi;
using Xunit;

namespace NWPLC.Tests
{
    public class MitsubishiServerTransportTests
    {
        [Theory]
        [InlineData(new bool[] { true }, new byte[] { 0x10 })]
        [InlineData(new bool[] { false, true }, new byte[] { 0x01 })]
        [InlineData(new bool[] { true, false, true }, new byte[] { 0x10, 0x10 })]
        [InlineData(new bool[] { true, true, false, false }, new byte[] { 0x11, 0x00 })]
        public void Fx5u_BitWrite_UsesHighNibbleFirst(bool[] bits, byte[] payload)
        {
            byte[] frame = MitsubishiMcProtocol.BuildBatchWrite(
                MitsubishiAddress.Parse("M10"), null, bits, 0, 0xFF, 0x03FF, 0, 0x0010);

            byte[] expected = new byte[]
            {
                0x50, 0x00, 0x00, 0xFF, 0xFF, 0x03, 0x00, (byte)(12 + payload.Length), 0x00,
                0x10, 0x00, 0x01, 0x14, 0x01, 0x00, 0x0A, 0x00, 0x00, 0x90, (byte)bits.Length, 0x00
            };
            Assert.Equal(expected, frame[..21]);
            Assert.Equal(payload, frame[21..]);
            Assert.Equal(bits, MitsubishiMcServerProtocol.DecodeBitWritePayload(payload, bits.Length));
        }

        [Fact]
        public void Fx5u_ServerRejectsUnpackedBitWrite()
        {
            byte[] frame =
            {
                0x50, 0x00, 0x00, 0xFF, 0xFF, 0x03, 0x00, 0x0E, 0x00,
                0x10, 0x00, 0x01, 0x14, 0x01, 0x00, 0x0A, 0x00, 0x00, 0x90, 0x02, 0x00,
                0x01, 0x00
            };
            Assert.True(MitsubishiMcServerProtocol.TryParseRequest(
                frame, 0, frame.Length, out var request, out _, out string error), error);
            Assert.False(MitsubishiMcServerProtocol.ValidateRequest(request!, out ushort endCode, out _));
            Assert.Equal(MitsubishiMcServerProtocol.EndCodeLengthVsPointsMismatch, endCode);
        }

        [Fact]
        public async Task Fx5u_WriteRange_ValidatesBeforeSendingAnyFrame()
        {
            int port = GetFreeTcpPort();
            using var server = new NWMitsubishiFX5UEthernetServer("127.0.0.1", port);
            int requests = 0;
            server.RequestReceived += (_, _) => System.Threading.Interlocked.Increment(ref requests);
            var start = server.Start();
            Assert.True(start.IsSuccess, start.ErrorMessage);
            using var client = new NWMitsubishiFX5UEthernet("127.0.0.1", port);
            var connect = client.Connect();
            Assert.True(connect.IsSuccess, connect.ErrorMessage);

            short[] words = new short[961];
            Array.Fill(words, (short)1234);
            foreach (var result in new[]
            {
                client.WriteInt16("D7990", new short[100]),
                await client.WriteInt16Async("D7990", new short[100]),
                client.WriteInt16("D7040", words),
                await client.WriteInt16Async("D7040", words),
                client.WriteBool("M32767", new bool[2]),
                await client.WriteBoolAsync("M25600", new bool[7169])
            })
            {
                Assert.False(result.IsSuccess);
                Assert.Equal(PlcErrorCode.InvalidQuantity, result.ErrorCode);
            }
            Assert.Equal(0, requests);
            Assert.True(server.Devices.TryReadWords(0xA8, 7040, 960, out var untouched));
            Assert.Equal(new ushort[960], untouched);

            var exact = client.WriteInt16("D7990", new short[10]);
            Assert.True(exact.IsSuccess, exact.ErrorMessage);
            Assert.Equal(1, requests);

            var split = await client.WriteInt16Async("D7039", words);
            Assert.True(split.IsSuccess, split.ErrorMessage);
            Assert.Equal(3, requests);
            Assert.True(server.Devices.TryReadWords(0xA8, 7039, 961, out var written));
            Assert.All(written, value => Assert.Equal(1234, value));
        }

        [Fact]
        public void TcpServer_DefaultTransport_RoundTrip()
        {
            int port = GetFreeTcpPort();

            using (NWMitsubishiFX5UEthernetServer server = new NWMitsubishiFX5UEthernetServer("127.0.0.1", port))
            {
                Assert.False(server.IsUDP);
                PlcResult startResult = server.Start();
                Assert.True(startResult.IsSuccess, startResult.ErrorMessage);

                using (NWMitsubishiFX5UEthernet client = new NWMitsubishiFX5UEthernet("127.0.0.1", port))
                {
                    client.ConnectTimeout = 2000;
                    client.ReceiveTimeout = 2000;

                    PlcResult connectResult = client.Connect();
                    Assert.True(connectResult.IsSuccess, connectResult.ErrorMessage);

                    PlcResult writeResult = client.WriteWords("D200", new ushort[] { 0x5678 });
                    Assert.True(writeResult.IsSuccess, writeResult.ErrorMessage);

                    PlcResult<ushort[]> readResult = client.ReadWords("D200", 1);
                    Assert.True(readResult.IsSuccess, readResult.ErrorMessage);
                    Assert.Equal(0x5678, readResult.Data[0]);

                    bool[] bits = { false, true, true };
                    var writeBits = client.WriteBool("M10", bits);
                    Assert.True(writeBits.IsSuccess, writeBits.ErrorMessage);
                    var readBits = client.ReadBool("M10", quantity: 3);
                    Assert.True(readBits.IsSuccess, readBits.ErrorMessage);
                    Assert.Equal(bits, readBits.Data);

                    client.Disconnect();
                }

                server.Stop();
                Assert.False(server.IsRunning);
            }
        }

        [Fact]
        public void UdpServer_IsUDP_RoundTrip()
        {
            int port = GetFreeUdpPort();

            using (NWMitsubishiFX5UEthernetServer server = new NWMitsubishiFX5UEthernetServer("127.0.0.1", port))
            {
                server.IsUDP = true;
                PlcResult startResult = server.Start();
                Assert.True(startResult.IsSuccess, startResult.ErrorMessage);
                Assert.True(server.IsUDP);
                Assert.True(server.IsRunning);

                using (NWMitsubishiQJ71E71Ethernet client = new NWMitsubishiQJ71E71Ethernet("127.0.0.1", port, false, true))
                {
                    client.ConnectTimeout = 2000;
                    client.ReceiveTimeout = 2000;

                    PlcResult connectResult = client.Connect();
                    Assert.True(connectResult.IsSuccess, connectResult.ErrorMessage);

                    PlcResult writeResult = client.WriteWords("D100", new ushort[] { 0x1234 });
                    Assert.True(writeResult.IsSuccess, writeResult.ErrorMessage);

                    PlcResult<ushort[]> readResult = client.ReadWords("D100", 1);
                    Assert.True(readResult.IsSuccess, readResult.ErrorMessage);
                    Assert.Equal(0x1234, readResult.Data[0]);

                    ushort[] memory;
                    Assert.True(server.Devices.TryReadWords(0xA8, 100, 1, out memory));
                    Assert.Equal(0x1234, memory[0]);

                    client.Disconnect();
                }

                server.Stop();
                Assert.False(server.IsRunning);
            }
        }

        [Fact]
        public void UdpServer_BitWrite_RoundTrip()
        {
            int port = GetFreeUdpPort();

            using (NWMitsubishiFX5UEthernetServer server = new NWMitsubishiFX5UEthernetServer("127.0.0.1", port))
            {
                server.IsUDP = true;
                PlcResult startResult = server.Start();
                Assert.True(startResult.IsSuccess, startResult.ErrorMessage);

                using (NWMitsubishiQJ71E71Ethernet client = new NWMitsubishiQJ71E71Ethernet("127.0.0.1", port, false, true))
                {
                    client.ConnectTimeout = 2000;
                    client.ReceiveTimeout = 2000;
                    Assert.True(client.Connect().IsSuccess);

                    PlcResult writeResult = client.WriteBool("M10", true);
                    Assert.True(writeResult.IsSuccess, writeResult.ErrorMessage);

                    PlcResult<bool> readResult = client.ReadBool("M10");
                    Assert.True(readResult.IsSuccess, readResult.ErrorMessage);
                    Assert.True(readResult.Data);

                    client.Disconnect();
                }

                server.Stop();
            }
        }

        private static int GetFreeTcpPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static int GetFreeUdpPort()
        {
            UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            int port = ((IPEndPoint)udp.Client.LocalEndPoint).Port;
            udp.Close();
            return port;
        }
    }
}
