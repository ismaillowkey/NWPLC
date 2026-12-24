using System;
using System.Text;
using System.Threading.Tasks;
using NWPLC;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Comprehensive example of Keyence KV Host Link (Upper Link ASCII) protocol:
    /// 1. <see cref="NWKeyenceTcp"/> (Host Link TCP - Port 8501)
    /// 2. <see cref="NWKeyenceUdp"/> (Host Link UDP - Port 8501)
    /// Supports KV-8000, KV-7000, KV-5000, KV-3000, KV-1000, and KV-Nano.
    /// </summary>
    public static class KeyenceExample
    {
        public static async Task RunTcpAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [4A] KEYENCE KV TCP PROTOCOL EXAMPLE (NWKeyenceTcp)");
            Console.WriteLine("============================================================");

            // Keyence Upper Link does not require Station ID (Point-to-Point Ethernet Port 8501)
            using (NWKeyenceTcp plc = new NWKeyenceTcp(
                ipAddress: "192.168.0.10",
                port: 8501,
                autoReconnect: false))
            {
                plc.ConnectTimeout = 3000;
                plc.ReceiveTimeout = 3000;

                Console.WriteLine("Connecting to Keyence KV TCP (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Connection Failed] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Connected] Keyence KV TCP connected.");

                // 1. Read & Write Internal Relay (MR0) and I/O Relay (R0)
                await plc.WriteBoolAsync("MR0", true);
                var readMr0 = await plc.ReadBoolAsync("MR0");
                if (readMr0.IsSuccess)
                {
                    Console.WriteLine("ReadBool MR0 = " + readMr0.Data);
                }

                // 2. Read & Write Data Memory (DM100), Bit-in-Word (DM100.5), Float (DM110), and String (DM120)
                await plc.WriteInt16Async("DM100", 4500);
                var readDm100 = await plc.ReadInt16Async("DM100");
                if (readDm100.IsSuccess)
                {
                    Console.WriteLine("ReadInt16 DM100 = " + readDm100.Data);
                }

                await plc.WriteBoolAsync("DM100.5", true);
                var readDmBit = await plc.ReadBoolAsync("DM100.5");
                if (readDmBit.IsSuccess)
                {
                    Console.WriteLine("ReadBool DM100.5 = " + readDmBit.Data);
                }

                await plc.WriteFloatAsync("DM110", 3.14159f);
                var readFloat = await plc.ReadFloatAsync("DM110");
                if (readFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat DM110 = " + readFloat.Data);
                }

                await plc.WriteStringAsync("DM120", "KEYENCE-KV", characterLength: 10,
                    dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding: Encoding.ASCII);
                var readStr = await plc.ReadStringAsync("DM120", length: 10, encoding: Encoding.ASCII);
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
            Console.WriteLine(" [4B] KEYENCE KV UDP PROTOCOL EXAMPLE (NWKeyenceUdp)");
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
                    Console.WriteLine("[Keyence UDP Init Failed] " + connectResult.ErrorMessage);
                    return;
                }

                var readDm100 = await plc.ReadInt16Async("DM100");
                if (readDm100.IsSuccess)
                {
                    Console.WriteLine("Keyence UDP ReadInt16 DM100 = " + readDm100.Data);
                }
                else
                {
                    Console.WriteLine("Keyence UDP read failed: " + readDm100.ErrorMessage);
                }

                await plc.DisconnectAsync();
            }
        }
    }
}
