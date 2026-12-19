using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using NWPLC.PlcLib.Keyence;
using Xunit;

namespace NWPLC.Tests
{
    public class KeyenceKvTcpServerTests
    {
        [Fact]
        public async Task KeyenceClient_RoundTripsWordsBitsAndMode_AgainstServer()
        {
            int port = GetFreePort();
            using var server = new KeyenceKVTCPServer("127.0.0.1", port);
            Assert.False(typeof(IPlcClient).IsAssignableFrom(typeof(KeyenceKVTCPServer)));
            Assert.True(server.Devices.TryWriteWords(KeyenceDeviceType.DM, 100, new ushort[] { 1234, 5678 }));
            Assert.True(server.Start().IsSuccess);

            using var client = new NWKeyenceTcp("127.0.0.1", port);
            Assert.True((await client.ConnectAsync()).IsSuccess);

            var initial = await client.ReadWordsAsync("DM100", quantity: 2);
            Assert.True(initial.IsSuccess, initial.ErrorMessage);
            Assert.Equal(new ushort[] { 1234, 5678 }, initial.Data);

            var writeWords = await client.WriteWordsAsync("DM100", new ushort[] { 34, 65535 });
            Assert.True(writeWords.IsSuccess, writeWords.ErrorMessage);
            var words = client.ReadWords("DM100", quantity: 2);
            Assert.Equal(new ushort[] { 34, 65535 }, words.Data);

            Assert.True((await client.WriteBoolAsync("MR0", true)).IsSuccess);
            Assert.True((await client.ReadBoolAsync("MR0")).Data);
            Assert.True(client.WriteBool("DM100.3", true).IsSuccess);
            Assert.Equal((ushort)42, client.ReadUInt16("DM100").Data);

            Assert.Equal("52", client.GetCpuModel().Data);
            Assert.Equal(KeyencePlcMode.Run, client.GetPlcMode().Data);
            Assert.True(client.SetPlcMode(KeyencePlcMode.Program).IsSuccess);
            Assert.Equal(KeyencePlcMode.Program, (await client.GetPlcModeAsync()).Data);
            Assert.True((await client.SetPlcModeAsync(KeyencePlcMode.Run)).IsSuccess);
            Assert.Equal(KeyencePlcMode.Run, client.GetPlcMode().Data);

            var badAddress = client.ExecuteCommand("RD QQ0");
            Assert.Equal("E0", badAddress.Data);
            var badCount = client.ExecuteCommand("WRS DM100.U 2 99");
            Assert.Equal("E1", badCount.Data);

            client.Disconnect();
            server.Stop();
            Assert.True(server.Start().IsSuccess);
            Assert.True(client.Connect().IsSuccess);
            Assert.Equal((ushort)42, client.ReadUInt16("DM100").Data);
        }

        [Fact]
        public void UpperLink_ReadsFragmentedCommands_AndHonorsBitChannelBoundary()
        {
            int port = GetFreePort();
            using var server = new KeyenceKVTCPServer("127.0.0.1", port);
            Assert.True(server.Devices.TryWriteBits(KeyenceDeviceType.R, 15, new bool[] { true, false, true }));
            Assert.True(server.Start().IsSuccess);

            using var socket = new TcpClient();
            socket.Connect(IPAddress.Loopback, port);
            socket.ReceiveTimeout = 3000;
            using NetworkStream stream = socket.GetStream();
            byte[] part1 = Encoding.ASCII.GetBytes("RDS R15");
            byte[] part2 = Encoding.ASCII.GetBytes(" 3\r");
            stream.Write(part1, 0, part1.Length);
            stream.Write(part2, 0, part2.Length);

            Assert.Equal("1 0 1", ReadResponse(stream));
            Assert.True(server.Devices.TryReadBits(KeyenceDeviceType.R, 100, 2, out bool[] nextChannel));
            Assert.Equal(new bool[] { false, true }, nextChannel);
        }

        private static string ReadResponse(NetworkStream stream)
        {
            StringBuilder response = new StringBuilder();
            while (true)
            {
                int next = stream.ReadByte();
                if (next < 0 || next == '\r') break;
                response.Append((char)next);
            }
            return response.ToString();
        }

        private static int GetFreePort()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }
    }
}
