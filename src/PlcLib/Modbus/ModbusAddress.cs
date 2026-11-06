using System;
using System.Text.RegularExpressions;

namespace NWPLC.PlcLib.Modbus
{
    /// <summary>
    /// Pengurai alamat (Address Parser) dan pengonversi offset protokol untuk Modbus TCP/RTU.
    /// Mendukung 0x, 1x, 3x, 4x, 6x, bit-in-register, awalan multi-slave ("2#4x1" atau "s=2;4x1"),
    /// serta konfigurasi Zero-Based Addressing.
    /// </summary>
    public class ModbusAddress
    {
        /// <summary>
        /// Jenis area memori perangkat Modbus target.
        /// </summary>
        public ModbusDeviceType DeviceType { get; set; }

        /// <summary>
        /// Nomor alamat awal register atau coil sesuai input pengguna.
        /// </summary>
        public int AddressNumber { get; set; }

        /// <summary>
        /// Nomor Station / Slave ID / Unit ID jika disertakan di dalam string alamat
        /// (contoh: "2#4x1" atau "s=2;4x1"). Bernilai null jika tidak disertakan.
        /// </summary>
        public byte? StationNumber { get; set; }

        /// <summary>
        /// Indeks bit (0 sampai 15) saat mengakses bit di dalam register (3x_Bit, 4x_Bit, 6x_Bit).
        /// </summary>
        public int BitIndex { get; set; } = 0;

        /// <summary>
        /// String alamat mentah asli sesuai input pengguna.
        /// </summary>
        public string RawAddress { get; set; } = string.Empty;

        /// <summary>
        /// Menghitung offset protokol 16-bit yang dikirim pada frame Modbus
        /// berdasarkan opsi <paramref name="zeroBasedAddressing"/>.
        /// </summary>
        public ushort ToProtocolAddress(bool zeroBasedAddressing)
        {
            if (zeroBasedAddressing == false)
            {
                if (AddressNumber < 1 || AddressNumber > 65536)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(AddressNumber),
                        "Address number (" + AddressNumber + ") is out of range for 1-based addressing (Valid range: 1 to 65536).");
                }

                int calculatedOffset = AddressNumber - 1;
                return (ushort)calculatedOffset;
            }
            else
            {
                if (AddressNumber < 0 || AddressNumber > 65535)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(AddressNumber),
                        "Address number (" + AddressNumber + ") is out of range for 0-based addressing (Valid range: 0 to 65535).");
                }

                return (ushort)AddressNumber;
            }
        }

        /// <summary>
        /// Mengurai string alamat Modbus menjadi objek <see cref="ModbusAddress"/>.
        /// Mendukung awalan Slave ID seperti "2#4x1" maupun "s=2;4x1".
        /// </summary>
        public static ModbusAddress Parse(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Modbus address cannot be null or empty.", nameof(address));
            }

            string clean = address.Trim().ToUpperInvariant();
            clean = clean.Replace(" ", "");

            byte? parsedStation = null;

            // 1. Cek awalan gaya HslCommunication: "S=2;4X1"
            if (clean.StartsWith("S="))
            {
                int semiIndex = clean.IndexOf(';');
                if (semiIndex > 2)
                {
                    string stationPart = clean.Substring(2, semiIndex - 2);
                    clean = clean.Substring(semiIndex + 1);

                    byte stationId;
                    if (byte.TryParse(stationPart, out stationId))
                    {
                        parsedStation = stationId;
                    }
                    else
                    {
                        throw new FormatException("Invalid station / slave ID number in 's=' prefix: '" + stationPart + "'.");
                    }
                }
            }

            // 2. Cek awalan gaya Weintek: "2#4X1"
            int hashIndex = clean.IndexOf('#');
            if (hashIndex >= 0)
            {
                string stationPart = clean.Substring(0, hashIndex);
                clean = clean.Substring(hashIndex + 1);

                byte stationId;
                if (byte.TryParse(stationPart, out stationId))
                {
                    parsedStation = stationId;
                }
                else
                {
                    throw new FormatException("Invalid station / slave ID number before '#': '" + stationPart + "'. Valid range: 0 to 255.");
                }
            }

            ModbusAddress result = new ModbusAddress();
            result.RawAddress = address;
            result.StationNumber = parsedStation;

            // =========================================================================
            // 1. Bit di dalam Register (contoh: 4x_Bit 100.5, 4x_Bit-100.5, 4x100.5, 3x_Bit 1.0, 40001.5)
            // =========================================================================
            Match matchBitInReg = Regex.Match(clean, @"^(?:([0-9])X(?:_BIT)?|([0-9])X)?[-_:]?(\d+)(?:\.|\:X|\:)(\d+)$");
            if (matchBitInReg.Success)
            {
                string typePrefix = string.Empty;
                if (!string.IsNullOrEmpty(matchBitInReg.Groups[1].Value))
                {
                    typePrefix = matchBitInReg.Groups[1].Value;
                }
                else if (!string.IsNullOrEmpty(matchBitInReg.Groups[2].Value))
                {
                    typePrefix = matchBitInReg.Groups[2].Value;
                }

                string regText = matchBitInReg.Groups[3].Value;
                int regNum = int.Parse(regText);
                int bitNum = int.Parse(matchBitInReg.Groups[4].Value);

                if (bitNum < 0 || bitNum > 15)
                {
                    throw new ArgumentOutOfRangeException(nameof(address), "Bit index must be between 0 and 15.");
                }

                if (string.IsNullOrEmpty(typePrefix) && regText.Length >= 5)
                {
                    typePrefix = regText.Substring(0, 1);
                    regNum = int.Parse(regText.Substring(1));
                }

                result.AddressNumber = regNum;
                result.BitIndex = bitNum;

                if (typePrefix == "3")
                {
                    result.DeviceType = ModbusDeviceType.InputRegisterBit;
                    return result;
                }
                else if (typePrefix == "6")
                {
                    result.DeviceType = ModbusDeviceType.ExtendedRegisterBit;
                    return result;
                }
                else
                {
                    result.DeviceType = ModbusDeviceType.HoldingRegisterBit;
                    return result;
                }
            }

            // =========================================================================
            // 2. 0x (Coil): 0x1, 0x-1, 0x 1, 0x_single_bit1, 0x_multi_coils1
            // =========================================================================
            Match match0x = Regex.Match(clean, @"^0X(?:_SINGLE_BIT|_MULTI_COILS|_8BITS_WRITE)?[-_:]?(\d+)$");
            if (match0x.Success)
            {
                result.DeviceType = ModbusDeviceType.Coil;
                result.AddressNumber = int.Parse(match0x.Groups[1].Value);
                return result;
            }

            // =========================================================================
            // 3. 1x (Discrete Input): 1x1, 1x-1, 1x 1, 1x_single_bit1
            // =========================================================================
            Match match1x = Regex.Match(clean, @"^1X(?:_SINGLE_BIT)?[-_:]?(\d+)$");
            if (match1x.Success)
            {
                result.DeviceType = ModbusDeviceType.DiscreteInput;
                result.AddressNumber = int.Parse(match1x.Groups[1].Value);
                return result;
            }

            // =========================================================================
            // 4. 3x (Input Register): 3x1, 3x-1, 3x 1, 3x_Double 1
            // =========================================================================
            Match match3x = Regex.Match(clean, @"^3X(?:_DOUBLE|_QWORD)?[-_:]?(\d+)$");
            if (match3x.Success)
            {
                result.DeviceType = ModbusDeviceType.InputRegister;
                result.AddressNumber = int.Parse(match3x.Groups[1].Value);
                return result;
            }

            // =========================================================================
            // 5. 4x (Holding Register): 4x1, 4x-1, 4x 1, 4x_Double 1
            // =========================================================================
            Match match4x = Regex.Match(clean, @"^4X(?:_DOUBLE|_QWORD|_STRING.*)?[-_:]?(\d+)$");
            if (match4x.Success)
            {
                result.DeviceType = ModbusDeviceType.HoldingRegister;
                result.AddressNumber = int.Parse(match4x.Groups[1].Value);
                return result;
            }

            // =========================================================================
            // 6. 6x (Extended Register): 6x1, 6x-1, 6x 1
            // =========================================================================
            Match match6x = Regex.Match(clean, @"^6X[-_:]?(\d+)$");
            if (match6x.Success)
            {
                result.DeviceType = ModbusDeviceType.ExtendedRegister;
                result.AddressNumber = int.Parse(match6x.Groups[1].Value);
                return result;
            }

            // =========================================================================
            // 7. Konvensi 5-digit / 6-digit Modicon (contoh: 00001, 10001, 30001, 40001)
            // =========================================================================
            int pureNumber;
            if (int.TryParse(clean, out pureNumber))
            {
                if (clean.Length >= 5 && clean.StartsWith("0"))
                {
                    result.DeviceType = ModbusDeviceType.Coil;
                    result.AddressNumber = pureNumber;
                    return result;
                }
                else if (clean.Length >= 5 && clean.StartsWith("1"))
                {
                    result.DeviceType = ModbusDeviceType.DiscreteInput;
                    result.AddressNumber = int.Parse(clean.Substring(1));
                    return result;
                }
                else if (clean.Length >= 5 && clean.StartsWith("3"))
                {
                    result.DeviceType = ModbusDeviceType.InputRegister;
                    result.AddressNumber = int.Parse(clean.Substring(1));
                    return result;
                }
                else if (clean.Length >= 5 && clean.StartsWith("4"))
                {
                    result.DeviceType = ModbusDeviceType.HoldingRegister;
                    result.AddressNumber = int.Parse(clean.Substring(1));
                    return result;
                }
                else
                {
                    result.DeviceType = ModbusDeviceType.HoldingRegister;
                    result.AddressNumber = pureNumber;
                    return result;
                }
            }

            throw new FormatException(
                "Unrecognized Modbus address format: '" + address +
                "'. Supported formats: 0x1, 1x1, 3x1, 4x1, 6x1, 3x_Bit 1.0, 4x_Bit 1.0, 2#4x1, 40001.");
        }
    }
}
