using System;
using System.Threading.Tasks;
using NWPLC;

namespace NWPLC.ExampleConsole
{
    internal class Program
    {
        private static async Task Main(string[] args)
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" NWPLC - Unified Industrial PLC & Modbus Console Examples");
            Console.WriteLine("============================================================");
            Console.WriteLine(" Daftar Contoh Protokol PLC:");
            Console.WriteLine("  1. Modbus TCP           (ModbusExample.cs)");
            Console.WriteLine("  2. Haiwell TCP          (HaiwellExample.cs)");
            Console.WriteLine("  3. Haiwell UDP          (HaiwellExample.cs)");
            Console.WriteLine("  4. Haiwell Serial RTU   (HaiwellExample.cs)");
            Console.WriteLine("  5. Omron FINS TCP       (OmronExample.cs)");
            Console.WriteLine("  6. Omron FINS UDP       (OmronExample.cs)");
            Console.WriteLine("  7. Omron HostLink Serial(OmronExample.cs)");
            Console.WriteLine("  8. Omron CP USB Direct  (OmronExample.cs)");
            Console.WriteLine("  9. Keyence KV TCP       (KeyenceExample.cs)");
            Console.WriteLine(" 10. Keyence KV UDP       (KeyenceExample.cs)");
            Console.WriteLine(" 11. IDEC FC6A TCP        (IdecExample.cs)");
            Console.WriteLine(" 12. Schneider M221 TCP   (SchneiderExample.cs)");
            Console.WriteLine(" 13. Mitsubishi FX5U TCP  (MitsubishiExample.cs)");
            Console.WriteLine("  0. Keluar");
            Console.WriteLine("============================================================");
            Console.Write("Pilih nomor contoh protokol (0-13): ");

            string? input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input))
            {
                return;
            }

            string choice = input.Trim();
            Console.WriteLine();

            if (choice == "1")
            {
                await ModbusExample.RunAsync();
            }
            else if (choice == "2")
            {
                await HaiwellExample.RunTcpAsync();
            }
            else if (choice == "3")
            {
                await HaiwellExample.RunUdpAsync();
            }
            else if (choice == "4")
            {
                await HaiwellExample.RunSerialRtuAsync();
            }
            else if (choice == "5")
            {
                await OmronExample.RunFinsTcpAsync();
            }
            else if (choice == "6")
            {
                await OmronExample.RunFinsUdpAsync();
            }
            else if (choice == "7")
            {
                await OmronExample.RunHostLinkSerialAsync();
            }
            else if (choice == "8")
            {
                await OmronExample.RunUsbDirectAsync();
            }
            else if (choice == "9")
            {
                await KeyenceExample.RunTcpAsync();
            }
            else if (choice == "10")
            {
                await KeyenceExample.RunUdpAsync();
            }
            else if (choice == "11")
            {
                await IdecExample.RunFC6ATcpAsync();
            }
            else if (choice == "12")
            {
                await SchneiderExample.RunM221TcpAsync();
            }
            else if (choice == "13")
            {
                await MitsubishiExample.RunFx5UEthernetAsync();
            }
            else
            {
                Console.WriteLine("Keluar dari program contoh.");
            }
        }
    }
}
