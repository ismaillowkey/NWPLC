using System;
using System.Text;
using System.Threading.Tasks;
using NWPLC;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Contoh lengkap penggunaan protokol Schneider Modicon (IEC 61131-3 over Modbus TCP):
    /// 1. <see cref="NWSchneiderM221Tcp"/> (Modicon M221 Ethernet Port 502)
    /// 2. <see cref="NWSchneiderM241Tcp"/> (Modicon M241 Ethernet Port 502)
    /// 3. <see cref="NWSchneiderM251Tcp"/> (Modicon M251 Ethernet Port 502)
    /// </summary>
    public static class SchneiderExample
    {
        public static async Task RunM221TcpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [6] CONTOH PROTOKOL SCHNEIDER MODICON M221 (NWSchneiderM221Tcp)");
            Console.WriteLine("============================================================");

            using (NWSchneiderM221Tcp plc = new NWSchneiderM221Tcp(
                ipAddress: "192.168.0.10",
                port: 502,
                unitId: 1,
                autoReconnect: false))
            {
                plc.ConnectTimeout = 3000;
                plc.ReceiveTimeout = 3000;

                Console.WriteLine("Mencoba koneksi ke Schneider M221 TCP (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Konek] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Berhasil Konek] Schneider M221 TCP terhubung.");

                // 1. Baca & Tulis Memory Bit (%M0) dan Digital Output (%Q0.0)
                await plc.WriteBoolAsync("%M0", true);
                PlcResult<bool> readM0 = await plc.ReadBoolAsync("%M0");
                if (readM0.IsSuccess)
                {
                    Console.WriteLine("ReadBool %M0 = " + readM0.Data);
                }

                // 2. Baca & Tulis Memory Word (%MW0), Bit-in-Word (%MW10.5), Memory Double (%MD0 / Float), & String
                await plc.WriteInt16Async("%MW0", 1500);
                PlcResult<short> readMw0 = await plc.ReadInt16Async("%MW0");
                if (readMw0.IsSuccess)
                {
                    Console.WriteLine("ReadInt16 %MW0 = " + readMw0.Data);
                }

                await plc.WriteBoolAsync("%MW10.5", true);
                PlcResult<bool> readMwBit = await plc.ReadBoolAsync("%MW10.5");
                if (readMwBit.IsSuccess)
                {
                    Console.WriteLine("ReadBool %MW10.5 = " + readMwBit.Data);
                }

                // Float 32-bit pada %MW20 (atau menggunakan %MD10 yang otomatis dipetakan ke %MW20)
                await plc.WriteFloatAsync("%MW20", 60.0f);
                PlcResult<float> readFloat = await plc.ReadFloatAsync("%MW20");
                if (readFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat %MW20 = " + readFloat.Data);
                }

                await plc.WriteStringAsync("%MW30", "MODICON-M221", encoding: Encoding.ASCII);
                PlcResult<string> readStr = await plc.ReadStringAsync("%MW30", length: 12, encoding: Encoding.ASCII);
                if (readStr.IsSuccess)
                {
                    Console.WriteLine("ReadString %MW30 = " + readStr.Data);
                }

                await plc.DisconnectAsync();
            }
        }
    }
}
