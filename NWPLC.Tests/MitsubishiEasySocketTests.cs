using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC;
using Xunit;

namespace NWPLC.Tests
{
    public class MitsubishiEasySocketTests
    {
        [Fact]
        public void WireFrame_DirectLocalCpu_MatchesMelsoftHeader()
        {
            int port = GetFreeTcpPort();
            using MockEasySocketTcpServer server = new MockEasySocketTcpServer(port);
            server.Start();

            using NWMitsubishiEasySocket client = new NWMitsubishiEasySocket("127.0.0.1", port);
            client.ConnectTimeout = 2000;
            client.ReceiveTimeout = 2000;

            Assert.True(client.Connect().IsSuccess);
            PlcResult<ushort[]> readRes = client.ReadWords("D100", quantity: 2);
            Assert.True(readRes.IsSuccess, readRes.ErrorMessage);

            byte[] pkt = server.LastRequestPacket;
            Assert.Equal(47, pkt.Length);
            Assert.Equal(0x57, pkt[0]);
            Assert.Equal(0x00, pkt[1]);
            Assert.Equal(1, BitConverter.ToUInt16(pkt, 2));
            Assert.Equal(0x51, pkt[5]); // local Net=0, Pc=FF sets bit 0x40 on 0x11 -> 0x51
            Assert.Equal(0x11, pkt[6]);
            Assert.Equal(0x00, pkt[9]);
            Assert.Equal(0xFF, pkt[10]);
            Assert.Equal(0x03FF, BitConverter.ToUInt16(pkt, 11));
            Assert.Equal(0x03FE, BitConverter.ToUInt16(pkt, 15));
            Assert.Equal(26, BitConverter.ToUInt16(pkt, 19)); // 12 + 14
            Assert.Equal(0x1C, pkt[21]);
            Assert.Equal(0x03FF, BitConverter.ToUInt16(pkt, 25));
            Assert.Equal(0x04, pkt[32]);
            Assert.Equal(0x04, pkt[33]);
            Assert.Equal(0x01, pkt[34]);
            Assert.Equal(0xA8, pkt[39]); // D register code
            Assert.Equal(0x00, pkt[40]);
            Assert.Equal(100, BitConverter.ToInt32(pkt, 41));
            Assert.Equal(2, BitConverter.ToUInt16(pkt, 45));
        }

        [Fact]
        public void WireFrame_MotionRegisterAndOtherStation_EncodesRoutingAndE0()
        {
            int port = GetFreeTcpPort();
            using MockEasySocketTcpServer server = new MockEasySocketTcpServer(port);
            server.Start();

            using NWMitsubishiEasySocket client = new NWMitsubishiEasySocket(
                "127.0.0.1",
                port,
                useUdp: false,
                networkNumber: 1,
                pcNumber: 2,
                destinationModuleIo: 0x03E1);

            Assert.True(client.Connect().IsSuccess);
            PlcResult<ushort[]> readRes = client.ReadWords("#120", quantity: 4);
            Assert.True(readRes.IsSuccess, readRes.ErrorMessage);

            byte[] pkt = server.LastRequestPacket;
            Assert.Equal(0x11, pkt[5]); // routed Net != 0
            Assert.Equal(0x01, pkt[9]);
            Assert.Equal(0x02, pkt[10]);
            Assert.Equal(0x03E1, BitConverter.ToUInt16(pkt, 11));
            Assert.Equal(0x03E1, BitConverter.ToUInt16(pkt, 25));
            Assert.Equal(0xE0, pkt[39]); // '#' MotionRegister device code
            Assert.Equal(0x00, pkt[40]);
            Assert.Equal(120, BitConverter.ToInt32(pkt, 41));
            Assert.Equal(4, BitConverter.ToUInt16(pkt, 45));
        }

        [Fact]
        public void WireFrame_ExtendedAddressAndZr_HandledProperly()
        {
            int port = GetFreeTcpPort();
            using MockEasySocketTcpServer server = new MockEasySocketTcpServer(port);
            server.Start();

            using NWMitsubishiEasySocket client = new NWMitsubishiEasySocket("127.0.0.1", port);
            Assert.True(client.Connect().IsSuccess);

            Assert.True(client.ReadWords("D70000", quantity: 1).IsSuccess);
            byte[] extPkt = server.LastRequestPacket;
            Assert.Equal(0xA8, extPkt[39]);
            Assert.Equal(0xA8, extPkt[40]);
            Assert.Equal(70000, BitConverter.ToInt32(extPkt, 41));

            Assert.True(client.ReadWords("ZR70000", quantity: 1).IsSuccess);
            byte[] zrPkt = server.LastRequestPacket;
            Assert.Equal(0xB0, zrPkt[39]);
            Assert.Equal(0x00, zrPkt[40]);
            Assert.Equal(70000, BitConverter.ToInt32(zrPkt, 41));
        }

        [Fact]
        public async Task TcpClient_ReadWriteWordsBitsAndMotionRegister_RoundTrips()
        {
            int port = GetFreeTcpPort();
            using MockEasySocketTcpServer server = new MockEasySocketTcpServer(port);
            server.Start();

            using NWMitsubishiEasySocket client = new NWMitsubishiEasySocket(
                "127.0.0.1",
                port,
                useUdp: false,
                networkNumber: 0,
                pcNumber: 0xFF,
                destinationModuleIo: 0x03E1);
            client.ConnectTimeout = 2000;
            client.ReceiveTimeout = 2000;
            client.AutoReconnect = false;

            PlcResult conn = await client.ConnectAsync();
            Assert.True(conn.IsSuccess, conn.ErrorMessage);

            // Word write & read on D0
            PlcResult wD0 = client.WriteInt16("D0", 12345);
            Assert.True(wD0.IsSuccess, wD0.ErrorMessage);
            var rD0 = await client.ReadInt16Async("D0");
            Assert.True(rD0.IsSuccess, rD0.ErrorMessage);
            Assert.Equal((short)12345, rD0.Data);

            // Motion register '#' write & read on CPU 2
            PlcResult wMotion = await client.WriteInt32Async("#10", -987654);
            Assert.True(wMotion.IsSuccess, wMotion.ErrorMessage);
            var rMotion = client.ReadInt32("#10");
            Assert.True(rMotion.IsSuccess, rMotion.ErrorMessage);
            Assert.Equal(-987654, rMotion.Data);

            // Bit write (14 02) & bit read (04 01) on M20
            PlcResult wBit = client.WriteBool("M20", true);
            Assert.True(wBit.IsSuccess, wBit.ErrorMessage);
            var rBit = await client.ReadBoolAsync("M20");
            Assert.True(rBit.IsSuccess, rBit.ErrorMessage);
            Assert.True(rBit.Data);

            // Bit-in-word on #20.3
            PlcResult wBiw = await client.WriteBoolAsync("#20.3", true);
            Assert.True(wBiw.IsSuccess, wBiw.ErrorMessage);
            var rBiw = client.ReadBool("#20.3");
            Assert.True(rBiw.IsSuccess, rBiw.ErrorMessage);
            Assert.True(rBiw.Data);

            client.Disconnect();
        }

        [Fact]
        public async Task UdpClient_WithAckFlag_SendsD1AckAndReadsData()
        {
            int port = GetFreeUdpPort();
            using UdpClient server = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));

            bool ackReceived = false;
            ushort ackSeq = 0;

            Task serverTask = Task.Run(async () =>
            {
                UdpReceiveResult req = await server.ReceiveAsync();
                ushort seq = BitConverter.ToUInt16(req.Buffer, 2);

                byte[] resp = new byte[43];
                resp[0] = 0xD7;
                resp[1] = 0x40; // request 3-byte 0xD1 ACK
                resp[2] = (byte)(seq & 0xFF);
                resp[3] = (byte)((seq >> 8) & 0xFF);
                BitConverter.GetBytes((ushort)22).CopyTo(resp, 19);
                resp[21] = 0x9C;
                resp[25] = 0x00;
                resp[26] = 0x00;
                resp[41] = 0x39;
                resp[42] = 0x05; // 1337

                await server.SendAsync(resp, resp.Length, req.RemoteEndPoint);

                UdpReceiveResult ack = await server.ReceiveAsync();
                if (ack.Buffer.Length == 3 && ack.Buffer[0] == 0xD1 && ack.Buffer[1] == 0xC0)
                {
                    ackReceived = true;
                    ackSeq = ack.Buffer[2];
                }
            });

            using NWMitsubishiEasySocket client = new NWMitsubishiEasySocket("127.0.0.1", port, useUdp: true);
            client.ReceiveTimeout = 2000;
            Assert.True(client.Connect().IsSuccess);

            var r = await client.ReadInt16Async("#0");
            Assert.True(r.IsSuccess, r.ErrorMessage);
            Assert.Equal((short)1337, r.Data);

            await serverTask;
            Assert.True(ackReceived);
            Assert.Equal((ushort)1, ackSeq);
        }

        [Fact]
        public async Task AutoReconnect_OnDroppedConnection_ReconnectsAndRetriesReadAndWrite()
        {
            int port = GetFreeTcpPort();
            using MockEasySocketTcpServer server = new MockEasySocketTcpServer(port);
            server.DropNextRequestCount = 1;
            server.Start();

            using NWMitsubishiEasySocket client = new NWMitsubishiEasySocket("127.0.0.1", port);
            client.ConnectTimeout = 2000;
            client.ReceiveTimeout = 2000;
            client.AutoReconnect = true;

            Assert.True(client.Connect().IsSuccess);

            // First write hits dropped socket, reconnects once, and succeeds on retry.
            PlcResult writeRes = client.WriteInt16("D50", 777);
            Assert.True(writeRes.IsSuccess, writeRes.ErrorMessage);

            // Trigger another drop before async read.
            server.DropNextRequestCount = 1;
            var readRes = await client.ReadInt16Async("D50");
            Assert.True(readRes.IsSuccess, readRes.ErrorMessage);
            Assert.Equal((short)777, readRes.Data);
        }

        [Fact]
        public void TcpClient_PlcErrorEndCode_ReturnsFailureWithoutRetryLoop()
        {
            int port = GetFreeTcpPort();
            using MockEasySocketTcpServer server = new MockEasySocketTcpServer(port);
            server.ForcedEndCode = 0xC05B;
            server.Start();

            using NWMitsubishiEasySocket client = new NWMitsubishiEasySocket("127.0.0.1", port);
            client.AutoReconnect = true;
            Assert.True(client.Connect().IsSuccess);

            var res = client.ReadInt16("#0");
            Assert.False(res.IsSuccess);
            Assert.Equal(0xC05B, res.ErrorCode);
            Assert.Contains("0xC05B", res.ErrorMessage);
        }

        [Fact]
        public void TcpClient_PlcOwnResponseSequence_Succeeds()
        {
            int port = GetFreeTcpPort();
            using MockEasySocketTcpServer server = new MockEasySocketTcpServer(port);
            server.ForcedResponseSequence = 42;
            server.Start();

            using NWMitsubishiEasySocket client = new NWMitsubishiEasySocket("127.0.0.1", port);
            Assert.True(client.Connect().IsSuccess);
            Assert.True(client.WriteInt16("D0", 786).IsSuccess);

            var readRes = client.ReadInt16("D0");
            Assert.True(readRes.IsSuccess, readRes.ErrorMessage);
            Assert.Equal((short)786, readRes.Data);
        }

        private static int GetFreeTcpPort()
        {
            TcpListener l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int p = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return p;
        }

        private static int GetFreeUdpPort()
        {
            using UdpClient u = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            return ((IPEndPoint)u.Client.LocalEndPoint!).Port;
        }

        private sealed class MockEasySocketTcpServer : IDisposable
        {
            private readonly TcpListener _listener;
            private readonly CancellationTokenSource _cts = new CancellationTokenSource();
            private readonly Dictionary<string, ushort> _words = new Dictionary<string, ushort>();
            private readonly Dictionary<string, bool> _bits = new Dictionary<string, bool>();

            public int DropNextRequestCount { get; set; }
            public ushort ForcedEndCode { get; set; }
            public ushort? ForcedResponseSequence { get; set; }
            public byte[] LastRequestPacket { get; private set; } = Array.Empty<byte>();

            public MockEasySocketTcpServer(int port)
            {
                _listener = new TcpListener(IPAddress.Loopback, port);
            }

            public void Start()
            {
                _listener.Start();
                _ = Task.Run(AcceptLoopAsync);
            }

            private async Task AcceptLoopAsync()
            {
                while (!_cts.IsCancellationRequested)
                {
                    try
                    {
                        TcpClient client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                        _ = Task.Run(() => HandleClientAsync(client));
                    }
                    catch
                    {
                        break;
                    }
                }
            }

            private async Task HandleClientAsync(TcpClient client)
            {
                using (client)
                {
                    NetworkStream stream = client.GetStream();
                    byte[] header = new byte[21];
                    while (!_cts.IsCancellationRequested)
                    {
                        int hRead = await ReadExactAsync(stream, header, 0, 21).ConfigureAwait(false);
                        if (hRead < 21)
                        {
                            break;
                        }

                        int rem = BitConverter.ToUInt16(header, 19);
                        byte[] req = new byte[21 + rem];
                        Buffer.BlockCopy(header, 0, req, 0, 21);
                        if (rem > 0)
                        {
                            int pRead = await ReadExactAsync(stream, req, 21, rem).ConfigureAwait(false);
                            if (pRead < rem)
                            {
                                break;
                            }
                        }

                        LastRequestPacket = req;

                        if (DropNextRequestCount > 0)
                        {
                            DropNextRequestCount--;
                            client.Close();
                            break;
                        }

                        byte[] resp = ProcessPacket(req);
                        await stream.WriteAsync(resp, 0, resp.Length).ConfigureAwait(false);
                        await stream.FlushAsync().ConfigureAwait(false);
                    }
                }
            }

            private byte[] ProcessPacket(byte[] req)
            {
                ushort seq = BitConverter.ToUInt16(req, 2);
                if (ForcedResponseSequence.HasValue)
                {
                    seq = ForcedResponseSequence.Value;
                }

                byte cmd0 = req[33];
                byte cmd1 = req[34];

                if (ForcedEndCode != 0)
                {
                    return BuildResponse(seq, cmd0, cmd1, ForcedEndCode, Array.Empty<byte>());
                }

                if (cmd0 == 0x04 && cmd1 == 0x01)
                {
                    byte devCode = req[39];
                    uint startAddr = BitConverter.ToUInt32(req, 41);
                    ushort count = BitConverter.ToUInt16(req, 45);
                    byte[] data = new byte[count * 2];

                    bool isBit = devCode == 0x90 || devCode == 0x9C || devCode == 0x9D || devCode == 0xA0;
                    for (int i = 0; i < count; i++)
                    {
                        ushort val = 0;
                        if (isBit)
                        {
                            for (int b = 0; b < 16; b++)
                            {
                                string key = $"{devCode:X2}:{(uint)(startAddr + (i * 16) + b)}";
                                if (_bits.TryGetValue(key, out bool bitVal) && bitVal)
                                {
                                    val |= (ushort)(1 << b);
                                }
                            }
                        }
                        else
                        {
                            string key = $"{devCode:X2}:{startAddr + i}";
                            _words.TryGetValue(key, out val);
                        }

                        data[i * 2] = (byte)(val & 0xFF);
                        data[(i * 2) + 1] = (byte)((val >> 8) & 0xFF);
                    }

                    return BuildResponse(seq, cmd0, cmd1, 0, data);
                }

                if (cmd0 == 0x14 && cmd1 == 0x01)
                {
                    byte devCode = req[39];
                    uint startAddr = BitConverter.ToUInt32(req, 41);
                    ushort count = BitConverter.ToUInt16(req, 45);

                    for (int i = 0; i < count; i++)
                    {
                        ushort val = BitConverter.ToUInt16(req, 47 + (i * 2));
                        _words[$"{devCode:X2}:{startAddr + i}"] = val;
                    }

                    return BuildResponse(seq, cmd0, cmd1, 0, Array.Empty<byte>());
                }

                if (cmd0 == 0x14 && cmd1 == 0x02)
                {
                    byte bitCount = req[40];
                    int valuesOffset = 33 + 10 + (bitCount * 10);
                    for (int i = 0; i < bitCount; i++)
                    {
                        int entryPos = 33 + 10 + (i * 10);
                        byte devCode = req[entryPos];
                        uint addr = BitConverter.ToUInt32(req, entryPos + 2);
                        int bytePos = valuesOffset + ((i / 16) * 2) + ((i % 16) / 8);
                        bool val = (req[bytePos] & (1 << (i % 8))) != 0;
                        _bits[$"{devCode:X2}:{addr}"] = val;
                    }

                    return BuildResponse(seq, cmd0, cmd1, 0, Array.Empty<byte>());
                }

                return BuildResponse(seq, cmd0, cmd1, 0xC059, Array.Empty<byte>());
            }

            private static byte[] BuildResponse(ushort seq, byte cmd0, byte cmd1, ushort endCode, byte[] data)
            {
                byte[] resp = new byte[41 + data.Length];
                resp[0] = 0xD7;
                resp[1] = 0x00;
                BitConverter.GetBytes(seq).CopyTo(resp, 2);
                BitConverter.GetBytes((ushort)(20 + data.Length)).CopyTo(resp, 19);
                resp[21] = 0x9C;
                // Real MELSEC-Q responses carry header bytes such as 0x06, 0x40 at [25..26],
                // while the actual 16-bit endCode sits at [39..40] (35 + 4).
                resp[25] = 0x06;
                resp[26] = 0x40;
                resp[35] = (byte)(cmd0 | 0x80);
                resp[36] = cmd1;
                BitConverter.GetBytes(endCode).CopyTo(resp, 39);
                if (data.Length > 0)
                {
                    Buffer.BlockCopy(data, 0, resp, 41, data.Length);
                }

                return resp;
            }

            private static async Task<int> ReadExactAsync(NetworkStream stream, byte[] buf, int offset, int count)
            {
                int total = 0;
                while (total < count)
                {
                    int n = await stream.ReadAsync(buf, offset + total, count - total).ConfigureAwait(false);
                    if (n == 0)
                    {
                        return total;
                    }

                    total += n;
                }

                return total;
            }

            public void Dispose()
            {
                _cts.Cancel();
                try { _listener.Stop(); } catch { }
            }
        }
    }
}
