using System;
using System.Net;
using System.Net.Sockets;
using NWPLC;
using Xunit;

namespace NWPLC.Tests
{
    public class MitsubishiServerTransportTests
    {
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