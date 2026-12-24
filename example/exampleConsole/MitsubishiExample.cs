using System;
using System.Text;
using System.Threading.Tasks;
using NWPLC;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Example of Mitsubishi MELSEC FX5U Ethernet communication using MC Protocol 3E frame (binary) over TCP (Port 5007).
    /// Device notation: M (internal relay), D (data register), X / Y (octal input / output), B / W (hexadecimal).
    /// </summary>
    public static class MitsubishiExample
    {
        public static async Task RunFx5UEthernetAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [13] MITSUBISHI FX5U ETHERNET (MC PROTOCOL 3E / NWMitsubishiFX5UEthernet)");
            Console.WriteLine("============================================================");

            using (NWMitsubishiFX5UEthernet plc = new NWMitsubishiFX5UEthernet(
                ipAddress: "192.168.0.10",
                port: 5007))
            {
                // AutoReconnect is a property, never a constructor argument.
                // Set it to false so a slave timeout does not drop the TCP connection.
                plc.AutoReconnect = false;

                plc.ConnectTimeout = 3000;
                plc.ReceiveTimeout = 3000;

                Console.WriteLine("Connecting to Mitsubishi FX5U (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Connection Failed] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Connected] Mitsubishi FX5U connected.");

                // Read bit device M0 (internal relay).
                // readBit.Data  = true / false
                // readBit.IsSuccess = false means readBit.ErrorMessage holds the reason.
                var readBit = await plc.ReadBoolAsync("M0");
                if (readBit.IsSuccess)
                {
                    Console.WriteLine("ReadBool M0 = " + readBit.Data);
                }
                else
                {
                    Console.WriteLine("[ReadBool M0 Failed] " + readBit.ErrorMessage);
                }

                // Write bit device M10.
                await plc.WriteBoolAsync("M10", true);

                // Write bit device X0 (X and Y are octal: X7 then X10, X11, ...).
                var readX = await plc.ReadBoolAsync("X0");
                if (readX.IsSuccess)
                {
                    Console.WriteLine("ReadBool X0 = " + readX.Data);
                }
                else
                {
                    Console.WriteLine("[ReadBool X0 Failed] " + readX.ErrorMessage);
                }

                // Read 16-bit word device D100 (D100.Data is a short).
                var readInt16 = await plc.ReadInt16Async("D100");
                if (readInt16.IsSuccess)
                {
                    Console.WriteLine("ReadInt16 D100 = " + readInt16.Data);
                }
                else
                {
                    Console.WriteLine("[ReadInt16 D100 Failed] " + readInt16.ErrorMessage);
                }

                // Write 16-bit word device D100.
                await plc.WriteInt16Async("D100", 1234);

                // Read bit 5 inside word device D100 (D100.5 = D100 bit 5).
                var readWordBit = await plc.ReadBoolAsync("D100.5");
                if (readWordBit.IsSuccess)
                {
                    Console.WriteLine("ReadBool D100.5 = " + readWordBit.Data);
                }
                else
                {
                    Console.WriteLine("[ReadBool D100.5 Failed] " + readWordBit.ErrorMessage);
                }

                // Write bit 5 inside word device D100.
                await plc.WriteBoolAsync("D100.5", true);

                // Read 32-bit float from D110 (spans D110 and D111, ByteOrder default ABCD).
                var readFloat = await plc.ReadFloatAsync("D110");
                if (readFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat D110 = " + readFloat.Data);
                }
                else
                {
                    Console.WriteLine("[ReadFloat D110 Failed] " + readFloat.ErrorMessage);
                }

                // Write 32-bit float to D110.
                await plc.WriteFloatAsync("D110", 3.14159f);

                // Read string: length = number of REGISTERS, and each register holds 1 character here,
                // so length: 10 reads 10 characters from D120..D129.
                var readString = await plc.ReadStringAsync("D120", length: 10, encoding: Encoding.ASCII);
                if (readString.IsSuccess)
                {
                    Console.WriteLine("ReadString D120 = '" + readString.Data + "'");
                }
                else
                {
                    Console.WriteLine("[ReadString D120 Failed] " + readString.ErrorMessage);
                }

                // Write string with an explicit character length.
                // characterLength: 10 means the PLC field is exactly 10 characters.
                // "HI" is padded with 8 zero bytes so no leftover garbage stays in D125..D129.
                // OneRegisterIs1Character => 1 register per character => needs 10 registers (D120..D129).
                await plc.WriteStringAsync(
                    "D120",
                    "HI",
                    characterLength: 10,
                    dataFormat: StringDataFormat.OneRegisterIs1Character,
                    encoding: Encoding.ASCII);

                await plc.DisconnectAsync();
            }
        }
    }
}