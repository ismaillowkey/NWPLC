using System;
using System.Text;
using System.Threading.Tasks;
using NWPLC;

namespace NWPLC.ExampleConsole
{
    /// <summary>
    /// Contoh lengkap penggunaan protokol Modbus TCP (<see cref="NWModbusTcp"/>).
    /// Mencakup koneksi, baca/tulis Bit (Coil/Discrete Input), Word (Holding/Input Register),
    /// Bit-in-Word, 32-bit/64-bit, Float/Double, String, serta Multi-Slave Gateway.
    /// </summary>
    public static class ModbusExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine(" [1] CONTOH PROTOKOL MODBUS TCP (NWModbusTcp)");
            Console.WriteLine("============================================================");

            // Inisialisasi klien Modbus TCP
            // Default: port = 502, slaveId = 1, zeroBasedAddressing = false (1-based), autoReconnect = false
            using (NWModbusTcp plc = new NWModbusTcp(
                ipAddress: "127.0.0.1",
                port: 502,
                slaveId: 1,
                zeroBasedAddressing: false,
                autoReconnect: false))
            {
                // Konfigurasi timeout dan urutan word (ByteOrder)
                plc.ConnectTimeout = 3000;
                plc.ReceiveTimeout = 3000;
                plc.ByteOrder = EndianFormat.CDAB;

                Console.WriteLine("Mencoba koneksi ke Modbus TCP (" + plc.IpAddress + ":" + plc.Port + ")...");
                PlcResult connectResult = await plc.ConnectAsync();

                if (!connectResult.IsSuccess)
                {
                    Console.WriteLine("[Gagal Konek] " + connectResult.ErrorMessage);
                    return;
                }

                Console.WriteLine("[Berhasil Konek] Status IsConnected: " + plc.IsConnected);

                // ------------------------------------------------------------
                // A. BACA & TULIS COIL / BIT (0x / 1x / Bit-in-Word 4x1.5)
                // ------------------------------------------------------------
                PlcResult writeCoil = await plc.WriteBoolAsync("0x1", true);
                if (writeCoil.IsSuccess)
                {
                    Console.WriteLine("WriteBool 0x1 = true berhasil.");
                }
                else
                {
                    Console.WriteLine("WriteBool 0x1 gagal: " + writeCoil.ErrorMessage);
                }

                PlcResult<bool> readCoil = await plc.ReadBoolAsync("0x1");
                if (readCoil.IsSuccess)
                {
                    Console.WriteLine("ReadBool 0x1 = " + readCoil.Data);
                }

                // Akses Bit di dalam Holding Register (Bit-in-Word: bit ke-5 pada register 4x1)
                await plc.WriteBoolAsync("4x1.5", true);
                PlcResult<bool> readBitInWord = await plc.ReadBoolAsync("4x1.5");
                if (readBitInWord.IsSuccess)
                {
                    Console.WriteLine("ReadBool Bit-in-Word 4x1.5 = " + readBitInWord.Data);
                }

                // ------------------------------------------------------------
                // B. BACA & TULIS REGISTER 16-BIT, 32-BIT, FLOAT, & STRING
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
                    Console.WriteLine("ReadInt16 Batch 4x20 (4 word) = " + string.Join(", ", rBatch.Data));
                }

                // 32-bit Float (2 Register: 4x30 dan 4x31)
                await plc.WriteFloatAsync("4x30", 123.45f);
                PlcResult<float> rFloat = await plc.ReadFloatAsync("4x30");
                if (rFloat.IsSuccess)
                {
                    Console.WriteLine("ReadFloat 4x30 = " + rFloat.Data);
                }

                // String ASCII
                await plc.WriteStringAsync("4x50", "NWPLC-MODBUS", encoding: Encoding.ASCII);
                PlcResult<string> rStr = await plc.ReadStringAsync("4x50", length: 12, encoding: Encoding.ASCII);
                if (rStr.IsSuccess)
                {
                    Console.WriteLine("ReadString 4x50 = " + rStr.Data);
                }

                // ------------------------------------------------------------
                // C. MULTI-SLAVE GATEWAY (Satu Koneksi TCP ke Banyak Slave ID)
                // ------------------------------------------------------------
                // Cara 1: Melalui parameter opsional slaveId
                PlcResult<short> slave2Val = await plc.ReadInt16Async("4x1", slaveId: 2);
                if (slave2Val.IsSuccess)
                {
                    Console.WriteLine("Slave 2 (via parameter) 4x1 = " + slave2Val.Data);
                }

                // Cara 2: Melalui prefix alamat "2#4x1" atau "s=3;4x1"
                PlcResult<short> slave3Val = await plc.ReadInt16Async("s=3;4x1");
                if (slave3Val.IsSuccess)
                {
                    Console.WriteLine("Slave 3 (via prefix s=3;) 4x1 = " + slave3Val.Data);
                }

                await plc.DisconnectAsync();
                Console.WriteLine("Koneksi Modbus TCP ditutup.");
            }
        }
    }
}
