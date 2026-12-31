using System;
using System.IO.Ports;
using System.Text;
using System.Threading.Tasks;
using NWPLC;
using NWPLC.PlcLib.Omron;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Comprehensive example of Omron PLC protocols:
    /// 1. <see cref="NWOmronFinsTcp"/> (FINS over TCP - Port 9600)
    /// 2. <see cref="NWOmronFinsUdp"/> (FINS over UDP - Port 9600)
    /// 3. <see cref="NWOmronSerial"/> (HostLink / C-Mode Serial RS-232 / RS-485)
    /// 4. <see cref="NWOmronUsb"/> (Direct USB FINS Pipe for CP1H / CP1L / CP1E / CJ2M)
    /// </summary>
    public static class OmronExample
    {
        public static async Task RunFinsTcpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [3A] OMRON FINS TCP PROTOCOL EXAMPLE (NWOmronFinsTcp)");
            Console.WriteLine("============================================================");

            // destinationNode = 0 is automatically negotiated during FINS/TCP Handshake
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

                Console.WriteLine("Connecting to Omron FINS TCP (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Connection Failed] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Connected] Omron FINS TCP connected.");

                // 1. Read & Write Bit on CIO / Work Area (W) / Data Memory Bit (D100.5)
                await plc.WriteBoolAsync("W0.00", true);
                var readW0 = await plc.ReadBoolAsync("W0.00");
                if (readW0.IsSuccess)
                {
                    Console.WriteLine("ReadBool W0.00 = " + readW0.Data);
                }

                // 2. Read & Write Data Memory Word (D0), Float (D10), and String (D20)
                await plc.WriteInt16Async("D0", 2026);
                var readD0 = await plc.ReadInt16Async("D0");
                if (readD0.IsSuccess)
                {
                    Console.WriteLine("ReadInt16 D0 = " + readD0.Data);
                }

                await plc.WriteFloatAsync("D10", 98.6f);
                var readFloat = await plc.ReadFloatAsync("D10");
                if (readFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat D10 = " + readFloat.Data);
                }

                await plc.WriteStringAsync("D20", "OMRON-FINS", characterLength: 10,
                    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding: Encoding.ASCII);
                var readStr = await plc.ReadStringAsync("D20", length: 10, encoding: Encoding.ASCII);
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
            Console.WriteLine(" [3B] OMRON FINS UDP PROTOCOL EXAMPLE (NWOmronFinsUdp)");
            Console.WriteLine("============================================================");

            // On FINS UDP, destinationNode = 0 is automatically taken from the last octet of PLC IP
            // and sourceNode = 0 is automatically taken from the last octet of PC local IP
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
                    Console.WriteLine("[FINS UDP Init Failed] " + connectResult.ErrorMessage);
                    return;
                }

                var readD0 = await plc.ReadInt16Async("D0");
                if (readD0.IsSuccess)
                {
                    Console.WriteLine("Omron FINS UDP ReadInt16 D0 = " + readD0.Data);
                }
                else
                {
                    Console.WriteLine("Omron FINS UDP read failed: " + readD0.ErrorMessage);
                }

                await plc.DisconnectAsync();
            }
        }

        public static async Task RunHostLinkSerialAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [3C] OMRON HOSTLINK SERIAL PROTOCOL EXAMPLE (NWOmronSerial)");
            Console.WriteLine("============================================================");

            // Omron HostLink standards: 9600 bps, Parity.Even, 7 DataBits, StopBits.Two, Unit No = 0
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
                    Console.WriteLine("[Open Omron Serial Port Failed] " + connectResult.ErrorMessage);
                    return;
                }

                var readD0 = await plc.ReadInt16Async("D0");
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
            Console.WriteLine(" [3D] OMRON CP DIRECT USB PROTOCOL EXAMPLE (NWOmronUsb)");
            Console.WriteLine("============================================================");

            // Automatically performs autodiscovery of Omron PLC USB GUID if symbolic path is not found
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
                    Console.WriteLine("[Omron USB Connection Failed] " + connectResult.ErrorMessage);
                    return;
                }

                var readD0 = await plc.ReadInt16Async("D0");
                if (readD0.IsSuccess)
                {
                    Console.WriteLine("Omron USB ReadInt16 D0 = " + readD0.Data);
                }

                await plc.DisconnectAsync();
            }
        }
    }
}
