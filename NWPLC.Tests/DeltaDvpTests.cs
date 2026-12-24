using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using NWPLC.PlcLib.Delta;
using Xunit;

namespace NWPLC.Tests
{
    public class DeltaDvpTests
    {
        [Fact]
        public void Client_DefaultsToManualConnectionForBothEntryPoints()
        {
            using var client = new NWDeltaDVPEthernet();
            using var shortcut = new NWDelta();
            Assert.False(client.AutoReconnect);
            Assert.False(shortcut.AutoReconnect);
            Assert.Equal(EndianFormat.CDAB, client.ByteOrder);
        }

        [Fact]
        public void Parse_MapsNativeDevicesAndBoundariesAccurately()
        {
            DeltaAddress x10 = DeltaAddress.Parse("X10");
            Assert.Equal(DeltaDeviceType.X, x10.DeviceType);
            Assert.Equal(8, x10.DeviceIndex);
            Assert.Equal((ushort)0x0408, DeltaAddress.GetModbusAddress(x10.DeviceType, x10.DeviceIndex));
            Assert.Equal((byte)0x02, x10.GetBitReadFunctionCode());
            Assert.True(x10.IsReadOnly);

            DeltaAddress y377 = DeltaAddress.Parse("Y377");
            Assert.Equal(DeltaDeviceType.Y, y377.DeviceType);
            Assert.Equal(255, y377.DeviceIndex);
            Assert.Equal((ushort)0x05FF, DeltaAddress.GetModbusAddress(y377.DeviceType, y377.DeviceIndex));
            Assert.Equal((byte)0x01, y377.GetBitReadFunctionCode());
            Assert.False(y377.IsReadOnly);

            DeltaAddress m1535 = DeltaAddress.Parse("M1535");
            DeltaAddress m1536 = DeltaAddress.Parse("M1536");
            Assert.Equal((ushort)0x0DFF, DeltaAddress.GetModbusAddress(m1535.DeviceType, m1535.DeviceIndex));
            Assert.Equal((ushort)0xB000, DeltaAddress.GetModbusAddress(m1536.DeviceType, m1536.DeviceIndex));

            DeltaAddress s50 = DeltaAddress.Parse("S50");
            Assert.Equal((ushort)50, DeltaAddress.GetModbusAddress(s50.DeviceType, s50.DeviceIndex));

            DeltaAddress t10 = DeltaAddress.Parse("T10");
            Assert.Equal((ushort)(0x0600 + 10), DeltaAddress.GetModbusAddress(t10.DeviceType, t10.DeviceIndex));

            DeltaAddress c25 = DeltaAddress.Parse("C25");
            Assert.Equal((ushort)(0x0E00 + 25), DeltaAddress.GetModbusAddress(c25.DeviceType, c25.DeviceIndex));

            DeltaAddress d4095 = DeltaAddress.Parse("D4095");
            DeltaAddress d4096 = DeltaAddress.Parse("D4096");
            DeltaAddress d11999 = DeltaAddress.Parse("D11999");
            Assert.Equal((ushort)0x1FFF, DeltaAddress.GetModbusAddress(d4095.DeviceType, d4095.DeviceIndex));
            Assert.Equal((ushort)0x9000, DeltaAddress.GetModbusAddress(d4096.DeviceType, d4096.DeviceIndex));
            Assert.Equal((ushort)0xAEDF, DeltaAddress.GetModbusAddress(d11999.DeviceType, d11999.DeviceIndex));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public async Task Client_RetriesIdenticalRequestOnceForReadsAndWrites(bool asynchronous, bool write)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            int requestLength = 12;
            if (write)
            {
                requestLength = 15;
            }

            var serverTask = Task.Run(async () =>
            {
                var firstRequest = new byte[requestLength];
                using (var firstClient = await listener.AcceptTcpClientAsync())
                using (var stream = firstClient.GetStream())
                {
                    await stream.ReadExactlyAsync(firstRequest);
                }

                using (var secondClient = await listener.AcceptTcpClientAsync())
                using (var stream = secondClient.GetStream())
                {
                    var retryRequest = new byte[requestLength];
                    await stream.ReadExactlyAsync(retryRequest);
                    Assert.Equal(firstRequest, retryRequest);

                    byte[] response;
                    if (write)
                    {
                        response = new byte[12];
                        Array.Copy(retryRequest, response, response.Length);
                        response[5] = 6;
                    }
                    else
                    {
                        response = new byte[]
                        {
                            retryRequest[0], retryRequest[1], 0, 0, 0, 5,
                            retryRequest[6], 3, 2, 0, 123
                        };
                    }
                    await stream.WriteAsync(response);
                }
            });

            try
            {
                using var client = new NWDeltaDVPEthernet("127.0.0.1", port: port);
                client.AutoReconnect = true;
                Assert.True((await client.ConnectAsync()).IsSuccess);
                if (write)
                {
                    if (asynchronous)
                    {
                        var result = await client.WriteWordsAsync("D0", new ushort[] { 123 });
                        Assert.True(result.IsSuccess, result.ErrorMessage);
                    }
                    else
                    {
                        var result = client.WriteWords("D0", new ushort[] { 123 });
                        Assert.True(result.IsSuccess, result.ErrorMessage);
                    }
                }
                else if (asynchronous)
                {
                    var result = await client.ReadWordsAsync("D0", quantity: 1);
                    Assert.True(result.IsSuccess, result.ErrorMessage);
                    Assert.Equal((ushort)123, result.Data[0]);
                }
                else
                {
                    var result = client.ReadWords("D0", quantity: 1);
                    Assert.True(result.IsSuccess, result.ErrorMessage);
                    Assert.Equal((ushort)123, result.Data[0]);
                }
                await serverTask.WaitAsync(TimeSpan.FromSeconds(10));
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public void Parse_SupportsStationPrefixesBitInWordAndExplicitAliases()
        {
            DeltaAddress prefixed = DeltaAddress.Parse("3#D100.5");
            Assert.Equal((byte)3, prefixed.StationIdOverride);
            Assert.Equal(DeltaDeviceType.D, prefixed.DeviceType);
            Assert.Equal(100, prefixed.DeviceIndex);
            Assert.Equal(5, prefixed.BitIndex);
            Assert.False(prefixed.IsWordArea);

            DeltaAddress sPrefix = DeltaAddress.Parse("s=7;M200");
            Assert.Equal((byte)7, sPrefix.StationIdOverride);
            Assert.Equal(DeltaDeviceType.M, sPrefix.DeviceType);
            Assert.Equal(200, sPrefix.DeviceIndex);

            DeltaAddress c32 = DeltaAddress.Parse("C_32Bit200");
            Assert.Equal(DeltaDeviceType.C_32Bit, c32.DeviceType);
            Assert.Equal(200, c32.DeviceIndex);
            Assert.True(c32.IsWordArea);
        }

        [Theory]
        [InlineData("X8")]
        [InlineData("Y400")]
        [InlineData("M4096")]
        [InlineData("S1024")]
        [InlineData("T256")]
        [InlineData("C256")]
        [InlineData("D12000")]
        [InlineData("C_32Bit199")]
        [InlineData("D100.16")]
        public void Parse_ThrowsForInvalidOctalOrOutOfRangeAddresses(string invalidAddress)
        {
            Assert.ThrowsAny<Exception>(() => DeltaAddress.Parse(invalidAddress));
        }

        [Fact]
        public void Protocol_EncodesAndDecodes32BitCountersSymmetrically()
        {
            // Host CDAB word pairs for value 0x12345678 -> [LowWord=0x5678, HighWord=0x1234]
            ushort[] cdabWords = new ushort[] { 0x5678, 0x1234 };
            byte[] frame = DeltaModbusProtocol.BuildWrite32BitCounterRequest(10, 1, 0x0EC8, cdabWords);

            Assert.Equal(17, frame.Length);
            Assert.Equal((byte)0x10, frame[7]);   // FC 0x10 Write Multiple Registers
            Assert.Equal((byte)0x0E, frame[8]);   // C200 high byte
            Assert.Equal((byte)0xC8, frame[9]);   // C200 low byte
            Assert.Equal((byte)0x00, frame[10]);  // register count = 1
            Assert.Equal((byte)0x01, frame[11]);
            Assert.Equal((byte)0x04, frame[12]);  // byte count = 4

            // Wire expects [HighWord_H, HighWord_L, LowWord_H, LowWord_L]
            Assert.Equal((byte)0x12, frame[13]);
            Assert.Equal((byte)0x34, frame[14]);
            Assert.Equal((byte)0x56, frame[15]);
            Assert.Equal((byte)0x78, frame[16]);

            byte[] wirePayload = new byte[] { 0x12, 0x34, 0x56, 0x78 };
            ushort[] decoded = DeltaModbusProtocol.Decode32BitCounterWords(wirePayload, 1);
            Assert.Equal(cdabWords, decoded);
        }

        [Fact]
        public async Task Client_RejectsWriteToReadOnlyX_AndHandlesLoopbackWordAndAutoReconnect()
        {
            using var clientForX = new NWDeltaDVPEthernet("127.0.0.1", 502);
            clientForX.AutoReconnect = false;
            var xWrite = clientForX.WriteBool("X0", true);
            Assert.False(xWrite.IsSuccess);
            Assert.Equal(PlcErrorCode.NotSupported, xWrite.ErrorCode);

            var xWriteAsync = await clientForX.WriteBoolAsync("X7", true);
            Assert.False(xWriteAsync.IsSuccess);
            Assert.Equal(PlcErrorCode.NotSupported, xWriteAsync.ErrorCode);

            // Loopback TCP test verifying FC 0x10/0x03 mapping on D4096 (0x9000) and AutoReconnect retry
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            int connectionCount = 0;
            byte[] firstRequest = new byte[12];

            Task serverTask = Task.Run(async () =>
            {
                // Read the complete request before dropping the connection to verify an identical retry.
                using (TcpClient c1 = await listener.AcceptTcpClientAsync())
                {
                    connectionCount++;
                    using (NetworkStream firstStream = c1.GetStream())
                    {
                        await firstStream.ReadExactlyAsync(firstRequest);
                    }
                    c1.Close();
                }

                // Second connection answers D4096 read (FC 0x03 at 0x9000) with Int16 -123 (0xFF85)
                using (TcpClient c2 = await listener.AcceptTcpClientAsync())
                using (NetworkStream ns = c2.GetStream())
                {
                    connectionCount++;
                    byte[] req = new byte[12];
                    int total = 0;
                    while (total < 12)
                    {
                        int r = await ns.ReadAsync(req, total, 12 - total);
                        if (r <= 0) break;
                        total += r;
                    }

                    Assert.Equal(12, total);
                    Assert.Equal(firstRequest, req);
                    Assert.Equal((byte)0x03, req[7]);
                    Assert.Equal((byte)0x90, req[8]);
                    Assert.Equal((byte)0x00, req[9]);

                    byte[] resp = new byte[]
                    {
                        req[0], req[1], 0x00, 0x00, 0x00, 0x05, req[6], 0x03, 0x02, 0xFF, 0x85
                    };
                    await ns.WriteAsync(resp, 0, resp.Length);
                    await ns.FlushAsync();
                }
            });

            try
            {
                using var plc = new NWDeltaDVPEthernet("127.0.0.1", port);
                plc.AutoReconnect = true;
                var conn = await plc.ConnectAsync();
                Assert.True(conn.IsSuccess);

                var res = await plc.ReadInt16Async("D4096");
                Assert.True(res.IsSuccess);
                Assert.Equal((short)-123, res.Data);
                Assert.Equal(2, connectionCount);
            }
            finally
            {
                await serverTask;
                listener.Stop();
            }
        }
    }
}
