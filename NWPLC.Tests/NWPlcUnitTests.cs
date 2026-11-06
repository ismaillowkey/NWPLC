using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC;
using NWPLC.PlcLib.Haiwell;
using NWPLC.PlcLib.Idec;
using NWPLC.PlcLib.Keyence;
using NWPLC.PlcLib.Modbus;
using NWPLC.PlcLib.Omron;
using NWPLC.PlcLib.Schneider;
using Xunit;

namespace NWPLC.Tests
{
    public class NWPlcUnitTests
    {
        [Fact]
        public void AllPlcClients_ImplementIPlcClient_AndDefaultAutoReconnectIsFalse()
        {
            IPlcClient[] clients = new IPlcClient[]
            {
                new NWModbusTcp("127.0.0.1", 502),
                new NWHaiwellTcp("127.0.0.1", 502),
                new NWHaiwellUdp("127.0.0.1", 502),
                new NWHaiwellSerial("COM1", 9600),
                new NWIdecFC6ATcp("127.0.0.1", 502),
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
                new NWModbus("127.0.0.1", 502),
                new NWOmron("127.0.0.1", 9600),
                new NWHaiwell("127.0.0.1", 502),
                new NWIdec("127.0.0.1", 502),
                new NWKeyence("127.0.0.1", 8501),
                new NWSchneider("127.0.0.1", 502)
            };

            foreach (IPlcClient client in clients)
            {
                Assert.False(client.AutoReconnect);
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
            Assert.False(plc.AutoReconnect);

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
