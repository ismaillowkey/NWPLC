using System;
using System.IO.Ports;
using System.Text;
using System.Threading.Tasks;
using NWPLC;
using NWPLC.PlcLib.Omron;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Contoh lengkap penggunaan protokol Omron PLC:
    /// 1. <see cref="NWOmronFinsTcp"/> (FINS over TCP - Port 9600)
    /// 2. <see cref="NWOmronFinsUdp"/> (FINS over UDP - Port 9600)
    /// 3. <see cref="NWOmronSerial"/> (HostLink / C-Mode Serial RS-232 / RS-485)
    /// 4. <see cref="NWOmronUsb"/> (Direct USB FINS Pipe untuk CP1H / CP1L / CP1E / CJ2M)
    /// </summary>
    public static class OmronExample
    {
        public static async Task RunFinsTcpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [3A] CONTOH PROTOKOL OMRON FINS TCP (NWOmronFinsTcp)");
            Console.WriteLine("============================================================");

            // destinationNode = 0 otomatis dinegosiasikan saat FINS/TCP Handshake
            using (NWOmronFinsTcp plc = new NWOmronFinsTcp(
                ipAddress: "192.168.250.1",
                port: 9600,
                destinationNode: 0,
                sourceNode: 1,
                autoReconnect: false,
                model: OmronPlcModel.CPSeries))
            {
                plc.ConnectTimeout = 3000;
                plc.ReceiveTimeout = 3000;

                Console.WriteLine("Mencoba koneksi ke Omron FINS TCP (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Konek] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Berhasil Konek] Omron FINS TCP terhubung.");

                // 1. Baca & Tulis Bit pada CIO / Work Area (W) / Data Memory Bit (D100.5)
                await plc.WriteBoolAsync("W0.00", true);
                PlcResult<bool> readW0 = await plc.ReadBoolAsync("W0.00");
                if (readW0.IsSuccess)
                {
                    Console.WriteLine("ReadBool W0.00 = " + readW0.Data);
                }

                // 2. Baca & Tulis Data Memory Word (D0), Float (D10), dan String (D20)
                await plc.WriteInt16Async("D0", 2026);
                PlcResult<short> readD0 = await plc.ReadInt16Async("D0");
                if (readD0.IsSuccess)
                {
                    Console.WriteLine("ReadInt16 D0 = " + readD0.Data);
                }

                await plc.WriteFloatAsync("D10", 98.6f);
                PlcResult<float> readFloat = await plc.ReadFloatAsync("D10");
                if (readFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat D10 = " + readFloat.Data);
                }

                await plc.WriteStringAsync("D20", "OMRON-FINS", encoding: Encoding.ASCII);
                PlcResult<string> readStr = await plc.ReadStringAsync("D20", length: 10, encoding: Encoding.ASCII);
                if (readStr.IsSuccess)
                {
                    Console.WriteLine("ReadString D20 = " + readStr.Data);
                }

                await plc.DisconnectAsync();
            }
        }

        public static async Task RunFinsUdpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [3B] CONTOH PROTOKOL OMRON FINS UDP (NWOmronFinsUdp)");
            Console.WriteLine("============================================================");

            // Pada FINS UDP, destinationNode = 0 otomatis diambil dari oktet terakhir IP PLC
            // dan sourceNode = 0 otomatis diambil dari oktet terakhir IP lokal PC
            using (NWOmronFinsUdp plc = new NWOmronFinsUdp(
                ipAddress: "192.168.2.32",
                port: 9600,
                destinationNode: 1,
                sourceNode: 0,
                autoReconnect: false,
                model: OmronPlcModel.CPSeries))
            {
                plc.ReceiveTimeout = 3000;

                PlcResult connectResult = await plc.ConnectAsync();
                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Inisialisasi FINS UDP] " + connectResult.ErrorMessage);
                    return;
                }

                PlcResult<short> readD0 = await plc.ReadInt16Async("D0");
                if (readD0.IsSuccess)
                {
                    Console.WriteLine("Omron FINS UDP ReadInt16 D0 = " + readD0.Data);
                }
                else
                {
                    Console.WriteLine("Omron FINS UDP gagal baca: " + readD0.ErrorMessage);
                }

                await plc.DisconnectAsync();
            }
        }

        public static async Task RunHostLinkSerialAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [3C] CONTOH PROTOKOL OMRON HOSTLINK SERIAL (NWOmronSerial)");
            Console.WriteLine("============================================================");

            // Standar Omron HostLink: 9600 bps, Parity.Even, 7 DataBits, StopBits.Two, Unit No = 0
            using (NWOmronSerial plc = new NWOmronSerial(
                portName: "COM1",
                baudRate: 9600,
                parity: Parity.Even,
                dataBits: 7,
                stopBits: StopBits.Two,
                unitNumber: 0,
                autoReconnect: false,
                model: OmronPlcModel.CPSeries))
            {
                plc.ReceiveTimeout = 3000;

                PlcResult connectResult = await plc.ConnectAsync();
                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Buka Port Serial Omron] " + connectResult.ErrorMessage);
                    return;
                }

                PlcResult<short> readD0 = await plc.ReadInt16Async("D0");
                if (readD0.IsSuccess)
                {
                    Console.WriteLine("Omron HostLink ReadInt16 D0 = " + readD0.Data);
                }

                await plc.DisconnectAsync();
            }
        }

        public static async Task RunUsbDirectAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [3D] CONTOH PROTOKOL OMRON CP DIRECT USB (NWOmronUsb)");
            Console.WriteLine("============================================================");

            // Otomatis melakukan autodiscovery GUID USB Omron PLC jika path simbolik tidak ditemukan
            using (NWOmronUsb plc = new NWOmronUsb(
                @"\\.\OmronUsb0",
                destinationNode: 0,
                sourceNode: 1,
                autoReconnect: false))
            {
                plc.ReceiveTimeout = 3000;

                PlcResult connectResult = await plc.ConnectAsync();
                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Konek USB Omron] " + connectResult.ErrorMessage);
                    return;
                }

                PlcResult<short> readD0 = await plc.ReadInt16Async("D0");
                if (readD0.IsSuccess)
                {
                    Console.WriteLine("Omron USB ReadInt16 D0 = " + readD0.Data);
                }

                await plc.DisconnectAsync();
            }
        }
    }
}
