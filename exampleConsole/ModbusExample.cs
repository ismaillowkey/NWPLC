using System;
using System.Text;
using System.Threading.Tasks;
using NWPLC;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Comprehensive example of Modbus TCP protocol (<see cref="NWModbusTcp"/>).
    /// Covers connection, reading/writing Bit (Coil/Discrete Input), Word (Holding/Input Register),
    /// Bit-in-Word, 32-bit/64-bit, Float/Double, String, and Multi-Slave Gateway.
    /// </summary>
    public static class ModbusExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [1] MODBUS TCP PROTOCOL EXAMPLE (NWModbusTcp)");
            Console.WriteLine("============================================================");

            // Initialize Modbus TCP client
            // Default: port = 502, slaveId = 1, zeroBasedAddressing = false (1-based), autoReconnect = false
            using (NWModbusTcp plc = new NWModbusTcp(
                ipAddress: "127.0.0.1",
                port: 502,
                slaveId: 1,
                zeroBasedAddressing: false,
                autoReconnect: false))
            {
                // Configure timeout and word order (ByteOrder)
                plc.ConnectTimeout = 3000;
                plc.ReceiveTimeout = 3000;
                plc.ByteOrder = EndianFormat.CDAB;

                Console.WriteLine("Connecting to Modbus TCP (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Connection Failed] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Connected] IsConnected status: " + plc.IsConnected);

                // ------------------------------------------------------------
                // A. READ & WRITE COIL / BIT (0x / 1x / Bit-in-Word 4x1.5)
                // ------------------------------------------------------------
                PlcResult writeCoil = await plc.WriteBoolAsync("0x1", true);
                if (writeCoil.IsSuccess)
                {
                    Console.WriteLine("WriteBool 0x1 = true succeeded.");
                }
                else
                {
                    Console.WriteLine("WriteBool 0x1 failed: " + writeCoil.ErrorMessage);
                }

                PlcResult<bool> readCoil = await plc.ReadBoolAsync("0x1");
                if (readCoil.IsSuccess)
                {
                    Console.WriteLine("ReadBool 0x1 = " + readCoil.Data);
                }

                // Bit access within Holding Register (Bit-in-Word: 5th bit on register 4x1)
                await plc.WriteBoolAsync("4x1.5", true);
                PlcResult<bool> readBitInWord = await plc.ReadBoolAsync("4x1.5");
                if (readBitInWord.IsSuccess)
                {
                    Console.WriteLine("ReadBool Bit-in-Word 4x1.5 = " + readBitInWord.Data);
                }

                // ------------------------------------------------------------
                // B. READ & WRITE 16-BIT, 32-BIT REGISTER, FLOAT, & STRING
                // ------------------------------------------------------------
                // 16-bit Signed Short (Int16)
                await plc.WriteInt16Async("4x10", 1234);
                PlcResult<short> rShort = await plc.ReadInt16Async("4x10");
                if (rShort.IsSuccess)
                {
                    Console.WriteLine("ReadInt16 4x10 = " + rShort.Data);
                }

                // Batch / Multiple 16-bit Registers
                short[] batchValues = new short[] { 100, 200, 300, 400 };
                await plc.WriteInt16Async("4x20", batchValues);
                PlcResult<short[]> rBatch = await plc.ReadInt16Async("4x20", quantity: 4);
                if (rBatch.IsSuccess && rBatch.Data != null)
                {
                    Console.WriteLine("ReadInt16 Batch 4x20 (4 words) = " + string.Join(", ", rBatch.Data));
                }

                // 32-bit Float (2 Registers: 4x30 and 4x31)
                await plc.WriteFloatAsync("4x30", 123.45f);
                PlcResult<float> rFloat = await plc.ReadFloatAsync("4x30");
                if (rFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat 4x30 = " + rFloat.Data);
                }

                // ASCII String
                await plc.WriteStringAsync("4x50", "NWPLC-MODBUS", encoding: Encoding.ASCII);
                PlcResult<string> rStr = await plc.ReadStringAsync("4x50", length: 12, encoding: Encoding.ASCII);
                if (rStr.IsSuccess)
                {
                    Console.WriteLine("ReadString 4x50 = " + rStr.Data);
                }

                // ------------------------------------------------------------
                // C. MULTI-SLAVE GATEWAY (Single TCP Connection to Multiple Slave IDs)
                // ------------------------------------------------------------
                // Method 1: Via optional slaveId parameter
                PlcResult<short> slave2Val = await plc.ReadInt16Async("4x1", slaveId: 2);
                if (slave2Val.IsSuccess)
                {
                    Console.WriteLine("Slave 2 (via parameter) 4x1 = " + slave2Val.Data);
                }

                // Method 2: Via address prefix "2#4x1" or "s=3;4x1"
                PlcResult<short> slave3Val = await plc.ReadInt16Async("s=3;4x1");
                if (slave3Val.IsSuccess)
                {
                    Console.WriteLine("Slave 3 (via prefix s=3;) 4x1 = " + slave3Val.Data);
                }

                await plc.DisconnectAsync();
                Console.WriteLine("Modbus TCP connection closed.");
            }
        }
    }
}
