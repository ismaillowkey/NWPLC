using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC;
using NWPLC.PlcLib.Haiwell;
using NWPLC.PlcLib.Idec;
using NWPLC.PlcLib.Keyence;
using NWPLC.PlcLib.Mitsubishi;
using NWPLC.PlcLib.Modbus;
using NWPLC.PlcLib.Omron;
using NWPLC.PlcLib.Schneider;
using Xunit;

namespace NWPLC.Tests
{
    public class NWPlcUnitTests
    {
        [Fact]
        public void AllPlcClients_ImplementIPlcClient_AndDefaultAutoReconnectIsTrue()
        {
            IPlcClient[] clients = new IPlcClient[]
            {
                new NWModbusTcp("127.0.0.1", 502),
                new NWModbusRTU("COM1", 9600),
                new NWModbusRTUOverTCP("127.0.0.1", 502),
                new NWHaiwellTcp("127.0.0.1", 502),
                new NWHaiwellUdp("127.0.0.1", 502),
                new NWHaiwellSerial("COM1", 9600),
                new NWIdecFC6ATcp("127.0.0.1", 2101),
                new NWIdecMicroSmartTcp("127.0.0.1", 502),
                new NWIdecMicroTcp("127.0.0.1", 502),
                new NWKeyenceTcp("127.0.0.1", 8501),
                new NWKeyenceUdp("127.0.0.1", 8501),
                new NWSchneiderM221Tcp("127.0.0.1", 502),
                new NWSchneiderM241Tcp("127.0.0.1", 502),
                new NWSchneiderM251Tcp("127.0.0.1", 502),
                new NWOmronFinsTcp("127.0.0.1", 9600),
                new NWOmronFinsUdp("127.0.0.1", 9600),
                new NWOmronSerial("COM1", 9600),
                new NWOmronUsb(),
                new NWMitsubishiFX5UEthernet("127.0.0.1", 5007),
                new NWMitsubishiFX3UEthernet("127.0.0.1", 5000),
                new NWMitsubishiQJ71E71Ethernet("127.0.0.1", 5000),
                new NWMitsubishiMelsecQ("127.0.0.1", 5000),
                new NWMitsubishiEasySocket("127.0.0.1", 5007),
                new NWModbus("127.0.0.1", 502),
                new NWOmron("127.0.0.1", 9600),
                new NWHaiwell("127.0.0.1", 502),
                new NWIdec("127.0.0.1", 2101),
                new NWKeyence("127.0.0.1", 8501),
                new NWSchneider("127.0.0.1", 502),
                new NWMitsubishi("127.0.0.1", 5007),
                new NWSiemens("127.0.0.1", 102),
                new NWDeltaDVPEthernet("127.0.0.1", 502),
                new NWDelta("127.0.0.1", 502)
            };

            foreach (IPlcClient client in clients)
            {
                Assert.True(client.AutoReconnect);
                Assert.False(client.IsConnected);
                client.Dispose();
            }
        }

        [Fact]
        public void AddressParsers_ParseStationOverrides_AndFormatsCorrectly()
        {
            // 1. Modbus
            ModbusAddress mb1 = ModbusAddress.Parse("2#4x100");
            Assert.Equal((byte)2, mb1.StationNumber);
            Assert.Equal(ModbusDeviceType.HoldingRegister, mb1.DeviceType);
            Assert.Equal(100, mb1.AddressNumber);

            ModbusAddress mb2 = ModbusAddress.Parse("s=5;4x200.3");
            Assert.Equal((byte)5, mb2.StationNumber);
            Assert.Equal(ModbusDeviceType.HoldingRegisterBit, mb2.DeviceType);
            Assert.Equal(200, mb2.AddressNumber);
            Assert.Equal(3, mb2.BitIndex);

            // 2. Haiwell
            HaiwellAddress hw = HaiwellAddress.Parse("3#V100.7");
            Assert.Equal((byte)3, hw.StationIdOverride);
            Assert.Equal(HaiwellDeviceType.V, hw.DeviceType);
            Assert.Equal(100, hw.DeviceIndex);
            Assert.Equal(7, hw.BitIndex);

            // 3. IDEC
            IdecAddress idec = IdecAddress.Parse("4#D150.12");
            Assert.Equal(IdecDeviceType.DataRegisterBit, idec.DeviceType);
            Assert.Equal(150, idec.AddressNumber);
            Assert.Equal(12, idec.BitIndex);

            // 4. Keyence
            KeyenceAddress kv = KeyenceAddress.Parse("DM100");
            Assert.Equal(KeyenceDeviceType.DM, kv.DeviceType);
            Assert.Equal(100, kv.DeviceIndex);

            // 5. Schneider
            SchneiderAddress sch = SchneiderAddress.Parse("6#%MW100.5");
            Assert.Equal((byte)6, sch.StationOverride);
            Assert.Equal(SchneiderDeviceType.MemoryWordBit, sch.DeviceType);
            Assert.Equal(100, sch.AddressNumber);
            Assert.Equal(5, sch.BitIndex);

            // 6. Omron
            OmronAddress omr = OmronAddress.Parse("7#D200.15");
            Assert.Equal((byte)7, omr.StationOverride);
            Assert.Equal(OmronDeviceType.DMBit, omr.DeviceType);
            Assert.Equal(200, omr.AddressNumber);
            Assert.Equal(15, omr.BitIndex);
            Assert.True(omr.IsBitAddress);
        }

        [Fact]
        public void ByteTransformHelper_RoundTripsAllDataTypes_AndEndianFormats()
        {
            EndianFormat[] formats = new EndianFormat[]
            {
                EndianFormat.ABCD,
                EndianFormat.CDAB,
                EndianFormat.BADC,
                EndianFormat.DCBA
            };

            foreach (EndianFormat fmt in formats)
            {
                int[] int32Values = new int[] { -12345678, 0, 87654321 };
                ushort[] int32Words = ByteTransformHelper.Int32ArrayToWords(int32Values, fmt);
                int[] int32Decoded = ByteTransformHelper.WordsToInt32Array(int32Words, fmt);
                Assert.Equal(int32Values, int32Decoded);

                float[] floatValues = new float[] { 230.5f, -50.25f, 1234.75f };
                ushort[] floatWords = ByteTransformHelper.FloatArrayToWords(floatValues, fmt);
                float[] floatDecoded = ByteTransformHelper.WordsToFloatArray(floatWords, fmt);
                for (int i = 0; i < floatValues.Length; i++)
                {
                    Assert.Equal(floatValues[i], floatDecoded[i], 3);
                }

                long[] int64Values = new long[] { -9876543210123L, 1234567890123L };
                ushort[] int64Words = ByteTransformHelper.Int64ArrayToWords(int64Values, fmt);
                long[] int64Decoded = ByteTransformHelper.WordsToInt64Array(int64Words, fmt);
                Assert.Equal(int64Values, int64Decoded);

                double[] doubleValues = new double[] { 3.14159265358979, -271.8281828459 };
                ushort[] doubleWords = ByteTransformHelper.DoubleArrayToWords(doubleValues, fmt);
                double[] doubleDecoded = ByteTransformHelper.WordsToDoubleArray(doubleWords, fmt);
                for (int i = 0; i < doubleValues.Length; i++)
                {
                    Assert.Equal(doubleValues[i], doubleDecoded[i], 8);
                }
            }

            string text = "NWPLC-UNIFIED";
            ushort[] strWords = ByteTransformHelper.StringToWords(text);
            string decodedText = ByteTransformHelper.WordsToString(strWords);
            Assert.Equal(text, decodedText);
        }

        [Fact]
        public async Task NWModbusTcp_MultiSlaveGateway_BatchReadAndWrite_AndTimeoutResilience()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            using CancellationTokenSource cts = new CancellationTokenSource();

            // Simulated Modbus TCP-to-RTU Gateway:
            // Slave 1 & Slave 2 respond normally; Slave 99 simulates a dead RS485 slave (no response -> timeout).
            Task serverTask = Task.Run(async () =>
            {
                try
                {
                    using TcpClient serverClient = await listener.AcceptTcpClientAsync();
                    using NetworkStream stream = serverClient.GetStream();
                    byte[] buf = new byte[512];

                    while (!cts.IsCancellationRequested)
                    {
                        int n = await stream.ReadAsync(buf, 0, buf.Length, cts.Token);
                        if (n < 12)
                        {
                            break;
                        }

                        byte txHi = buf[0];
                        byte txLo = buf[1];
                        byte unitId = buf[6];
                        byte fc = buf[7];
                        ushort count = (ushort)((buf[10] << 8) | buf[11]);

                        if (unitId == 99)
                        {
                            // Simulate dead RS485 power meter behind gateway (do not reply)
                            continue;
                        }

                        if (fc == 0x03)
                        {
                            // Read Holding Registers: return [unitId * 100 + i]
                            byte byteCount = (byte)(count * 2);
                            byte[] resp = new byte[9 + byteCount];
                            resp[0] = txHi;
                            resp[1] = txLo;
                            resp[4] = 0;
                            resp[5] = (byte)(3 + byteCount);
                            resp[6] = unitId;
                            resp[7] = fc;
                            resp[8] = byteCount;
                            for (int i = 0; i < count; i++)
                            {
                                ushort val = (ushort)((unitId * 100) + i);
                                resp[9 + (i * 2)] = (byte)(val >> 8);
                                resp[10 + (i * 2)] = (byte)(val & 0xFF);
                            }
                            await stream.WriteAsync(resp, 0, resp.Length, cts.Token);
                        }
                        else if (fc == 0x01)
                        {
                            // Read Coils
                            byte byteCount = (byte)((count + 7) / 8);
                            byte[] resp = new byte[9 + byteCount];
                            resp[0] = txHi;
                            resp[1] = txLo;
                            resp[4] = 0;
                            resp[5] = (byte)(3 + byteCount);
                            resp[6] = unitId;
                            resp[7] = fc;
                            resp[8] = byteCount;
                            resp[9] = 0b0000_0101; // bit 0 = true, bit 1 = false, bit 2 = true
                            await stream.WriteAsync(resp, 0, resp.Length, cts.Token);
                        }
                    }
                }
                catch
                {
                }
            });

            using IPlcClient plc = new NWModbusTcp("127.0.0.1", port, slaveId: 1);
            plc.ReceiveTimeout = 300;
            Assert.True(plc.AutoReconnect);

            PlcResult connRes = await plc.ConnectAsync();
            Assert.True(connRes.IsSuccess);
            Assert.True(plc.IsConnected);

            // 1. Read from default Slave 1
            PlcResult<short[]> s1Res = await plc.ReadInt16Async("4x1", quantity: 3);
            Assert.True(s1Res.IsSuccess);
            Assert.Equal(new short[] { 100, 101, 102 }, s1Res.Data);

            // 2. Read from Slave 2 via optional slaveId parameter
            PlcResult<short[]> s2Res = plc.ReadInt16("4x1", quantity: 3, slaveId: 2);
            Assert.True(s2Res.IsSuccess);
            Assert.Equal(new short[] { 200, 201, 202 }, s2Res.Data);

            // 3. Read from Slave 3 via Weintek string prefix "3#4x1"
            PlcResult<short> s3Res = await plc.ReadInt16Async("3#4x1");
            Assert.True(s3Res.IsSuccess);
            Assert.Equal((short)300, s3Res.Data);

            // 4. Read from dead Slave 99 -> should fail with timeout, but keep gateway TCP connection alive!
            PlcResult<short> deadRes = await plc.ReadInt16Async("4x1", slaveId: 99);
            Assert.False(deadRes.IsSuccess);
            Assert.True(plc.IsConnected);

            // 5. Immediately read from healthy Slave 2 again over the same TCP connection!
            PlcResult<bool[]> boolRes = await plc.ReadBoolAsync("0x1", quantity: 3, slaveId: 2);
            Assert.True(boolRes.IsSuccess);
            Assert.Equal(new bool[] { true, false, true }, boolRes.Data);

            cts.Cancel();
            listener.Stop();
        }

        [Fact]
        public async Task NWModbusTcp_MultiThreadSyncAndAsync_TimeoutKeepsSingleConnection_AndDisconnectReconnectsWithoutOverlap()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            using CancellationTokenSource cts = new CancellationTokenSource();
            int acceptCount = 0;
            int activeClients = 0;
            int maxConcurrentClients = 0;
            int dropNextRequest = 0;

            Task serverTask = Task.Run(async () =>
            {
                try
                {
                    while (!cts.IsCancellationRequested)
                    {
                        TcpClient serverClient = await listener.AcceptTcpClientAsync();
                        Interlocked.Increment(ref acceptCount);
                        int current = Interlocked.Increment(ref activeClients);
                        if (current > maxConcurrentClients)
                        {
                            Interlocked.Exchange(ref maxConcurrentClients, current);
                        }

                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                using (serverClient)
                                using (NetworkStream stream = serverClient.GetStream())
                                {
                                    byte[] buf = new byte[512];
                                    while (!cts.IsCancellationRequested)
                                    {
                                        int n = await stream.ReadAsync(buf, 0, buf.Length, cts.Token);
                                        if (n < 12)
                                        {
                                            break;
                                        }

                                        if (Interlocked.Exchange(ref dropNextRequest, 0) == 1)
                                        {
                                            // Simulate real TCP disconnect from gateway
                                            break;
                                        }

                                        byte txHi = buf[0];
                                        byte txLo = buf[1];
                                        byte unitId = buf[6];
                                        byte fc = buf[7];

                                        if (unitId == 99)
                                        {
                                            // Offline slave behind gateway: do not reply (timeout only)
                                            continue;
                                        }

                                        byte[] resp = new byte[11];
                                        resp[0] = txHi;
                                        resp[1] = txLo;
                                        resp[4] = 0;
                                        resp[5] = 5;
                                        resp[6] = unitId;
                                        resp[7] = fc;
                                        resp[8] = 2;
                                        resp[9] = 0;
                                        resp[10] = (byte)(40 + unitId);
                                        await stream.WriteAsync(resp, 0, resp.Length, cts.Token);
                                    }
                                }
                            }
                            catch
                            {
                            }
                            finally
                            {
                                Interlocked.Decrement(ref activeClients);
                            }
                        });
                    }
                }
                catch
                {
                }
            });

            using NWModbusTcp plc = new NWModbusTcp("127.0.0.1", port, slaveId: 1);
            plc.ReceiveTimeout = 200;
            Assert.True(plc.AutoReconnect);

            PlcResult conn = await plc.ConnectAsync();
            Assert.True(conn.IsSuccess);

            // Phase 1: 5 concurrent callers (mixed sync & async) including offline Slave 99 timeout.
            // Gateway TCP socket must stay open (acceptCount == 1).
            Task[] phase1 = new Task[5];
            phase1[0] = Task.Run(() => plc.ReadInt16("4x1", slaveId: 99));
            phase1[1] = plc.ReadInt16Async("4x1", slaveId: 1);
            phase1[2] = Task.Run(() => plc.ReadInt16("4x1", slaveId: 2));
            phase1[3] = plc.ReadInt16Async("4x1", slaveId: 3);
            phase1[4] = Task.Run(() => plc.ReadInt16("4x1", slaveId: 4));
            await Task.WhenAll(phase1);

            Assert.Equal(1, acceptCount);
            Assert.Equal(1, maxConcurrentClients);
            Assert.True(plc.IsConnected);

            // Phase 2: Real TCP disconnect while 5 callers hit sync & async concurrently.
            // AutoReconnect must recover without overlapping connections.
            Interlocked.Exchange(ref dropNextRequest, 1);
            Task<PlcResult<short>>[] phase2 = new Task<PlcResult<short>>[5];
            phase2[0] = Task.Run(() => plc.ReadInt16("4x1", slaveId: 1));
            phase2[1] = plc.ReadInt16Async("4x1", slaveId: 1);
            phase2[2] = Task.Run(() => plc.ReadInt16("4x1", slaveId: 1));
            phase2[3] = plc.ReadInt16Async("4x1", slaveId: 1);
            phase2[4] = Task.Run(() => plc.ReadInt16("4x1", slaveId: 1));
            PlcResult<short>[] results = await Task.WhenAll(phase2);

            foreach (PlcResult<short> r in results)
            {
                Assert.True(r.IsSuccess);
                Assert.Equal((short)41, r.Data);
            }
            Assert.Equal(1, maxConcurrentClients);

            cts.Cancel();
            listener.Stop();
            await serverTask;
        }

        [Fact]
        public async Task NWMitsubishiFX5UEthernet_MultiThreadSyncAndAsync_TimeoutReconnectsWithSingleActiveClient()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            using CancellationTokenSource cts = new CancellationTokenSource();
            int activeClients = 0;
            int maxConcurrentClients = 0;
            int timeoutFirstRequest = 1;

            Task serverTask = Task.Run(async () =>
            {
                try
                {
                    while (!cts.IsCancellationRequested)
                    {
                        TcpClient serverClient = await listener.AcceptTcpClientAsync();
                        int current = Interlocked.Increment(ref activeClients);
                        if (current > maxConcurrentClients)
                        {
                            Interlocked.Exchange(ref maxConcurrentClients, current);
                        }

                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                using (serverClient)
                                using (NetworkStream stream = serverClient.GetStream())
                                {
                                    byte[] buf = new byte[512];
                                    while (!cts.IsCancellationRequested)
                                    {
                                        int n = await stream.ReadAsync(buf, 0, buf.Length, cts.Token);
                                        if (n <= 0)
                                        {
                                            break;
                                        }

                                        if (Interlocked.Exchange(ref timeoutFirstRequest, 0) == 1)
                                        {
                                            // Hold socket open without replying -> triggers MC 3E ReceiveTimeout
                                            continue;
                                        }

                                        // MC 3E binary response: D0 00 | Net(0) | PC(FF) | IO(FF 03) | St(0) | DataLen(4) | EndCode(00 00) | Word(0x007B = 123)
                                        byte[] resp = new byte[]
                                        {
                                            0xD0, 0x00, 0x00, 0xFF, 0xFF, 0x03, 0x00,
                                            0x04, 0x00, 0x00, 0x00, 0x7B, 0x00
                                        };
                                        await stream.WriteAsync(resp, 0, resp.Length, cts.Token);
                                    }
                                }
                            }
                            catch
                            {
                            }
                            finally
                            {
                                Interlocked.Decrement(ref activeClients);
                            }
                        });
                    }
                }
                catch
                {
                }
            });

            using NWMitsubishiFX5UEthernet plc = new NWMitsubishiFX5UEthernet("127.0.0.1", port);
            plc.ReceiveTimeout = 200;
            Assert.True(plc.AutoReconnect);

            PlcResult conn = await plc.ConnectAsync();
            Assert.True(conn.IsSuccess);

            Task<PlcResult<short>>[] calls = new Task<PlcResult<short>>[5];
            calls[0] = Task.Run(() => plc.ReadInt16("D100"));
            calls[1] = plc.ReadInt16Async("D100");
            calls[2] = Task.Run(() => plc.ReadInt16("D100"));
            calls[3] = plc.ReadInt16Async("D100");
            calls[4] = Task.Run(() => plc.ReadInt16("D100"));
            PlcResult<short>[] results = await Task.WhenAll(calls);

            foreach (PlcResult<short> r in results)
            {
                Assert.True(r.IsSuccess);
                Assert.Equal((short)123, r.Data);
            }
            Assert.Equal(1, maxConcurrentClients);

            cts.Cancel();
            listener.Stop();
            await serverTask;
        }

        [Fact]
        public void ProtocolBuilders_BuildValidFrames_ForAllBrands()
        {
            // Omron FINS Read D100 (2 words)
            byte areaCode = OmronFinsProtocol.GetFinsAreaCode(OmronDeviceType.DM, isBit: false);
            Assert.Equal((byte)0x82, areaCode);
            byte[] finsRead = OmronFinsProtocol.BuildReadCommand(0x01, areaCode, 100, 0, 2, da1: 1, sa1: 10);
            Assert.Equal(18, finsRead.Length);
            Assert.Equal((byte)0x01, finsRead[10]);
            Assert.Equal((byte)0x01, finsRead[11]);

            // Schneider Address to Modbus Mapping (%MD5 -> FC 03, startAddr 10)
            SchneiderAddress schMd = SchneiderAddress.Parse("%MD5");
            byte schFc;
            ushort schStart;
            SchneiderModbusProtocol.MapAddressToModbus(schMd, out schFc, out schStart);
            Assert.Equal((byte)0x03, schFc);
            Assert.Equal((ushort)10, schStart);

            // Keyence Host Link Read Command
            KeyenceAddress kvAddr = KeyenceAddress.Parse("DM200");
            string kvCmd = KeyenceHostLinkProtocol.BuildReadCommand(kvAddr, 4, KeyenceDataFormat.WordUnsigned);
            Assert.Contains("RDS DM200.U 4", kvCmd);

            // Haiwell CRC16 Validation
            byte[] rtuSample = new byte[] { 0x01, 0x03, 0x00, 0x00, 0x00, 0x0A, 0xC5, 0xCD };
            Assert.True(HaiwellCrc16.CheckCrc(rtuSample, rtuSample.Length));
        }
    }
}
