using System;
using System.Text;
using System.Threading.Tasks;
using NWPLC;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Contoh lengkap penggunaan protokol Keyence KV Host Link (Upper Link ASCII):
    /// 1. <see cref="NWKeyenceTcp"/> (Host Link TCP - Port 8501)
    /// 2. <see cref="NWKeyenceUdp"/> (Host Link UDP - Port 8501)
    /// Mendukung KV-8000, KV-7000, KV-5000, KV-3000, KV-1000, dan KV-Nano.
    /// </summary>
    public static class KeyenceExample
    {
        public static async Task RunTcpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [4A] CONTOH PROTOKOL KEYENCE KV TCP (NWKeyenceTcp)");
            Console.WriteLine("============================================================");

            // Keyence Upper Link tidak memerlukan Station ID (Point-to-Point Ethernet Port 8501)
            using (NWKeyenceTcp plc = new NWKeyenceTcp(
                ipAddress: "192.168.0.10",
                port: 8501,
                autoReconnect: false))
            {
                plc.ConnectTimeout = 3000;
                plc.ReceiveTimeout = 3000;

                Console.WriteLine("Mencoba koneksi ke Keyence KV TCP (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Konek] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Berhasil Konek] Keyence KV TCP terhubung.");

                // 1. Baca & Tulis Internal Relay (MR0) dan Relay I/O (R0)
                await plc.WriteBoolAsync("MR0", true);
                PlcResult<bool> readMr0 = await plc.ReadBoolAsync("MR0");
                if (readMr0.IsSuccess)
                {
                    Console.WriteLine("ReadBool MR0 = " + readMr0.Data);
                }

                // 2. Baca & Tulis Data Memory (DM100), Bit-in-Word (DM100.5), Float (DM110), dan String (DM120)
                await plc.WriteInt16Async("DM100", 4500);
                PlcResult<short> readDm100 = await plc.ReadInt16Async("DM100");
                if (readDm100.IsSuccess)
                {
                    Console.WriteLine("ReadInt16 DM100 = " + readDm100.Data);
                }

                await plc.WriteBoolAsync("DM100.5", true);
                PlcResult<bool> readDmBit = await plc.ReadBoolAsync("DM100.5");
                if (readDmBit.IsSuccess)
                {
                    Console.WriteLine("ReadBool DM100.5 = " + readDmBit.Data);
                }

                await plc.WriteFloatAsync("DM110", 3.14159f);
                PlcResult<float> readFloat = await plc.ReadFloatAsync("DM110");
                if (readFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat DM110 = " + readFloat.Data);
                }

                await plc.WriteStringAsync("DM120", "KEYENCE-KV", encoding: Encoding.ASCII);
                PlcResult<string> readStr = await plc.ReadStringAsync("DM120", length: 10, encoding: Encoding.ASCII);
                if (readStr.IsSuccess)
                {
                    Console.WriteLine("ReadString DM120 = " + readStr.Data);
                }

                await plc.DisconnectAsync();
            }
        }

        public static async Task RunUdpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [4B] CONTOH PROTOKOL KEYENCE KV UDP (NWKeyenceUdp)");
            Console.WriteLine("============================================================");

            using (NWKeyenceUdp plc = new NWKeyenceUdp(
                ipAddress: "192.168.0.10",
                port: 8501,
                autoReconnect: false))
            {
                plc.ReceiveTimeout = 3000;

                PlcResult connectResult = await plc.ConnectAsync();
                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Inisialisasi Keyence UDP] " + connectResult.ErrorMessage);
                    return;
                }

                PlcResult<short> readDm100 = await plc.ReadInt16Async("DM100");
                if (readDm100.IsSuccess)
                {
                    Console.WriteLine("Keyence UDP ReadInt16 DM100 = " + readDm100.Data);
                }
                else
                {
                    Console.WriteLine("Keyence UDP gagal baca: " + readDm100.ErrorMessage);
                }

                await plc.DisconnectAsync();
            }
        }
    }
}
