using System;
using System.IO.Ports;
using System.Text;
using System.Threading.Tasks;
using NWPLC;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Contoh lengkap penggunaan protokol Haiwell PLC:
    /// 1. <see cref="NWHaiwellTcp"/> (Modbus TCP Ethernet - Port 502)
    /// 2. <see cref="NWHaiwellUdp"/> (Modbus UDP Ethernet - Port 502)
    /// 3. <see cref="NWHaiwellSerial"/> (Modbus RTU Serial RS-232 / RS-485)
    /// </summary>
    public static class HaiwellExample
    {
        public static async Task RunTcpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [2A] CONTOH PROTOKOL HAIWELL TCP (NWHaiwellTcp)");
            Console.WriteLine("============================================================");

            // Default IP pabrik Haiwell PLC: 192.168.1.111, Port: 502, Station ID: 1
            // Default ByteOrder mengikuti standar Weintek: EndianFormat.CDAB
            using (NWHaiwellTcp plc = new NWHaiwellTcp(
                ipAddress: "192.168.1.111",
                port: 502,
                stationId: 1,
                autoReconnect: false))
            {
                plc.ConnectTimeout = 3000;
                plc.ReceiveTimeout = 3000;

                Console.WriteLine("Mencoba koneksi ke Haiwell TCP (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Konek] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Berhasil Konek] Haiwell TCP terhubung.");

                // 1. Baca & Tulis Internal Relay Bit (M0) dan Digital Output (Y0)
                await plc.WriteBoolAsync("M0", true);
                PlcResult<bool> readM0 = await plc.ReadBoolAsync("M0");
                if (readM0.IsSuccess)
                {
                    Console.WriteLine("ReadBool M0 = " + readM0.Data);
                }

                // 2. Baca Digital Input (X0 - Read Only)
                PlcResult<bool> readX0 = await plc.ReadBoolAsync("X0");
                if (readX0.IsSuccess)
                {
                    Console.WriteLine("ReadBool X0 = " + readX0.Data);
                }

                // 3. Baca & Tulis Data Register V (16-bit, 32-bit Int, Float, String)
                await plc.WriteInt16Async("V0", 2500);
                PlcResult<short> readV0 = await plc.ReadInt16Async("V0");
                if (readV0.IsSuccess)
                {
                    Console.WriteLine("ReadInt16 V0 = " + readV0.Data);
                }

                // Akses Bit di dalam Word Register V (contoh: V100.5)
                await plc.WriteBoolAsync("V100.5", true);
                PlcResult<bool> readVBit = await plc.ReadBoolAsync("V100.5");
                if (readVBit.IsSuccess)
                {
                    Console.WriteLine("ReadBool V100.5 = " + readVBit.Data);
                }

                // Float 32-bit pada V10 (menempati V10 & V11)
                await plc.WriteFloatAsync("V10", 50.75f);
                PlcResult<float> readFloat = await plc.ReadFloatAsync("V10");
                if (readFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat V10 = " + readFloat.Data);
                }

                // String ASCII pada V20
                await plc.WriteStringAsync("V20", "HAIWELL-OK", encoding: Encoding.ASCII);
                PlcResult<string> readStr = await plc.ReadStringAsync("V20", length: 10, encoding: Encoding.ASCII);
                if (readStr.IsSuccess)
                {
                    Console.WriteLine("ReadString V20 = " + readStr.Data);
                }

                await plc.DisconnectAsync();
            }
        }

        public static async Task RunUdpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [2B] CONTOH PROTOKOL HAIWELL UDP (NWHaiwellUdp)");
            Console.WriteLine("============================================================");

            using (NWHaiwellUdp plc = new NWHaiwellUdp(
                ipAddress: "192.168.1.111",
                port: 502,
                stationId: 1,
                autoReconnect: false))
            {
                plc.ReceiveTimeout = 3000;

                PlcResult connectResult = await plc.ConnectAsync();
                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Inisialisasi UDP] " + connectResult.ErrorMessage);
                    return;
                }

                PlcResult<short> readV0 = await plc.ReadInt16Async("V0");
                if (readV0.IsSuccess)
                {
                    Console.WriteLine("Haiwell UDP ReadInt16 V0 = " + readV0.Data);
                }
                else
                {
                    Console.WriteLine("Haiwell UDP gagal baca: " + readV0.ErrorMessage);
                }

                await plc.DisconnectAsync();
            }
        }

        public static async Task RunSerialRtuAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [2C] CONTOH PROTOKOL HAIWELL SERIAL RTU (NWHaiwellSerial)");
            Console.WriteLine("============================================================");

            // Default Serial Haiwell: 19200 bps, 8 DataBits, Parity.None, StopBits.Two
            using (NWHaiwellSerial plc = new NWHaiwellSerial(
                portName: "COM1",
                baudRate: 19200,
                stationId: 1,
                parity: Parity.None,
                dataBits: 8,
                stopBits: StopBits.Two,
                autoReconnect: false))
            {
                plc.ReceiveTimeout = 3000;

                PlcResult connectResult = await plc.ConnectAsync();
                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Buka Port Serial] " + connectResult.ErrorMessage);
                    return;
                }

                // Mendukung Multi-Slave RS-485 melalui parameter slaveId atau prefix "2#V0"
                PlcResult<short> readSlave1 = await plc.ReadInt16Async("V0", slaveId: 1);
                if (readSlave1.IsSuccess)
                {
                    Console.WriteLine("Slave 1 V0 = " + readSlave1.Data);
                }

                PlcResult<short> readSlave2 = await plc.ReadInt16Async("2#V0");
                if (readSlave2.IsSuccess)
                {
                    Console.WriteLine("Slave 2 V0 = " + readSlave2.Data);
                }

                await plc.DisconnectAsync();
            }
        }
    }
}
