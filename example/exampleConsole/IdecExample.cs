using System;
using System.Text;
using System.Threading.Tasks;
using NWPLC;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Comprehensive example of IDEC PLC protocols:
    /// 1. <see cref="NWIdecFC6ATcp"/> (IDEC MicroSmart FC6A TCP - Port 502 Modbus TCP &amp; Port 2101 Maintenance ASCII)
    /// 2. <see cref="NWIdecMicroSmartTcp"/> (IDEC MicroSmart Pentra / 5A TCP)
    /// 3. <see cref="NWIdecMicroTcp"/> (IDEC Micro3 / SmartAxis TCP)
    /// </summary>
    public static class IdecExample
    {
        public static async Task RunFC6ATcpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [5] IDEC FC6A TCP PROTOCOL EXAMPLE (NWIdecFC6ATcp)");
            Console.WriteLine("============================================================");

            // Notes:
            // - If port = 502 (default), automatically uses IDEC Modbus TCP protocol
            // - If port = 2101, automatically uses IDEC Maintenance Communication ASCII protocol
            using (NWIdecFC6ATcp plc = new NWIdecFC6ATcp(
                ipAddress: "192.168.0.1",
                port: 502,
                stationId: 1,
                autoReconnect: false))
            {
                plc.ConnectTimeout = 3000;
                plc.ReceiveTimeout = 3000;

                Console.WriteLine("Connecting to IDEC FC6A TCP (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Connection Failed] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Connected] IDEC FC6A TCP connected.");

                // 1. Read & Write Internal Relay (M0) and Output (Q0 - octal notation Q0..Q7, Q10..Q17)
                await plc.WriteBoolAsync("M0", true);
                var readM0 = await plc.ReadBoolAsync("M0");
                if (readM0.IsSuccess)
                {
                    Console.WriteLine("ReadBool M0 = " + readM0.Data);
                }

                // 2. Read & Write Data Register (D100), Bit-in-Word (D100.5), Float (D110), and String (D120)
                await plc.WriteInt16Async("D100", 3210);
                var readD100 = await plc.ReadInt16Async("D100");
                if (readD100.IsSuccess)
                {
                    Console.WriteLine("ReadInt16 D100 = " + readD100.Data);
                }

                await plc.WriteBoolAsync("D100.5", true);
                var readDBit = await plc.ReadBoolAsync("D100.5");
                if (readDBit.IsSuccess)
                {
                    Console.WriteLine("ReadBool D100.5 = " + readDBit.Data);
                }

                await plc.WriteFloatAsync("D110", 75.25f);
                var readFloat = await plc.ReadFloatAsync("D110");
                if (readFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat D110 = " + readFloat.Data);
                }

                await plc.WriteStringAsync("D120", "IDEC-FC6A", characterLength: 9,
                    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding: Encoding.ASCII);
                var readStr = await plc.ReadStringAsync("D120", length: 9, encoding: Encoding.ASCII);
                if (readStr.IsSuccess)
                {
                    Console.WriteLine("ReadString D120 = " + readStr.Data);
                }

                await plc.DisconnectAsync();
            }
        }
    }
}
