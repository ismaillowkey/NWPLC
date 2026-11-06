using System;
using System.Globalization;

namespace NWPLC.PlcLib.Haiwell
{
    /// <summary>
    /// Pengurai alamat (Address Parser) Haiwell PLC ke parameter protokol Modbus.
    /// Mendukung notasi native Haiwell (X, Y, M, T, C, S, SM, V, SV, AI, AQ, TCV, CCV),
    /// akses bit di dalam register (V100.5), pengalamatan Modbus langsung (0x, 1x, 3x, 4x, 40001),
    /// serta awalan Slave/Station ID ("2#V100" maupun "s=2;V100").
    /// </summary>
    public class HaiwellAddress
    {
        /// <summary>
        /// String alamat asli yang dimasukkan pengguna.
        /// </summary>
        public string OriginalAddress { get; }

        /// <summary>
        /// Jenis perangkat/memori Haiwell yang terdeteksi.
        /// </summary>
        public HaiwellDeviceType DeviceType { get; }

        /// <summary>
        /// Indeks perangkat (misal 100 untuk V100 atau M100).
        /// </summary>
        public int DeviceIndex { get; }

        /// <summary>
        /// Indeks bit di dalam word 16-bit (0-15), atau -1 jika bukan akses bit-dalam-word.
        /// </summary>
        public int BitIndex { get; }

        /// <summary>
        /// Alamat offset protokol Modbus berbasis 0.
        /// </summary>
        public ushort ModbusAddress { get; }

        /// <summary>
        /// Menunjukkan apakah alamat ini merupakan akses bit.
        /// </summary>
        public bool IsBit { get; }

        /// <summary>
        /// Function Code pembacaan Modbus (0x01, 0x02, 0x03, atau 0x04).
        /// </summary>
        public byte ReadFunctionCode { get; }

        /// <summary>
        /// Function Code penulisan 1 entitas (0x05 untuk coil, 0x06 untuk register).
        /// </summary>
        public byte WriteSingleFunctionCode { get; }

        /// <summary>
        /// Function Code penulisan banyak entitas (0x0F untuk coil, 0x10 untuk register).
        /// </summary>
        public byte WriteMultipleFunctionCode { get; }

        /// <summary>
        /// Station ID / Slave ID opsional yang diurai dari string alamat (contoh: "2#V100" atau "s=2;V100").
        /// </summary>
        public byte? StationIdOverride { get; }

        /// <summary>
        /// Membuat instance baru <see cref="HaiwellAddress"/>.
        /// </summary>
        public HaiwellAddress(
            string originalAddress,
            HaiwellDeviceType deviceType,
            int deviceIndex,
            int bitIndex,
            ushort modbusAddress,
            bool isBit,
            byte readFunctionCode,
            byte writeSingleFunctionCode,
            byte writeMultipleFunctionCode,
            byte? stationIdOverride = null)
        {
            OriginalAddress = originalAddress;
            DeviceType = deviceType;
            DeviceIndex = deviceIndex;
            BitIndex = bitIndex;
            ModbusAddress = modbusAddress;
            IsBit = isBit;
            ReadFunctionCode = readFunctionCode;
            WriteSingleFunctionCode = writeSingleFunctionCode;
            WriteMultipleFunctionCode = writeMultipleFunctionCode;
            StationIdOverride = stationIdOverride;
        }

        /// <summary>
        /// Mengurai string alamat Haiwell menjadi objek <see cref="HaiwellAddress"/>.
        /// </summary>
        public static HaiwellAddress Parse(string address, byte defaultStationId = 1)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Address cannot be null or empty.", nameof(address));
            }

            string workingAddress = address.Trim();
            byte? customStation = null;

            // 1. Cek awalan Station ID gaya "s=2;V100" atau "station=2;V100"
            if (workingAddress.StartsWith("s=", StringComparison.OrdinalIgnoreCase) ||
                workingAddress.StartsWith("station=", StringComparison.OrdinalIgnoreCase))
            {
                int semicolonIdx = workingAddress.IndexOf(';');
                if (semicolonIdx > 0)
                {
                    string stationPart = workingAddress.Substring(0, semicolonIdx);
                    int eqIdx = stationPart.IndexOf('=');
                    if (eqIdx >= 0)
                    {
                        string stationValStr = stationPart.Substring(eqIdx + 1).Trim();
                        byte parsedStn;
                        if (byte.TryParse(stationValStr, out parsedStn))
                        {
                            customStation = parsedStn;
                        }
                    }
                    workingAddress = workingAddress.Substring(semicolonIdx + 1).Trim();
                }
            }

            // 2. Cek awalan Station ID gaya Weintek "2#V100"
            int hashIdx = workingAddress.IndexOf('#');
            if (hashIdx >= 0)
            {
                string stationPart = workingAddress.Substring(0, hashIdx).Trim();
                byte parsedStn;
                if (byte.TryParse(stationPart, out parsedStn))
                {
                    customStation = parsedStn;
                    workingAddress = workingAddress.Substring(hashIdx + 1).Trim();
                }
                else
                {
                    throw new FormatException("Invalid station / slave ID before '#': " + stationPart);
                }
            }

            // Cek bit-within-word addressing (contoh: "V100.5" atau "SV0.12")
            int bitIndex = -1;
            int dotIdx = workingAddress.IndexOf('.');
            if (dotIdx > 0)
            {
                string bitStr = workingAddress.Substring(dotIdx + 1);
                int parsedBit;
                if (int.TryParse(bitStr, out parsedBit))
                {
                    if (parsedBit < 0 || parsedBit > 15)
                    {
                        throw new FormatException("Bit index out of range (0-15): " + bitStr);
                    }
                    bitIndex = parsedBit;
                }
                else
                {
                    throw new FormatException("Invalid bit index in address: " + address);
                }
                workingAddress = workingAddress.Substring(0, dotIdx).Trim();
            }

            string upper = workingAddress.ToUpperInvariant();

            if (upper.StartsWith("TCV"))
            {
                int index = ParseIndex(upper.Substring(3), address);
                ushort modbusAddr = (ushort)(14336 + index);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new HaiwellAddress(address, HaiwellDeviceType.TCV, index, bitIndex, modbusAddr, isBit, 0x03, 0x06, 0x10, customStation);
            }

            if (upper.StartsWith("CCV"))
            {
                int index = ParseIndex(upper.Substring(3), address);
                ushort modbusAddr = (ushort)(15360 + index);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new HaiwellAddress(address, HaiwellDeviceType.CCV, index, bitIndex, modbusAddr, isBit, 0x03, 0x06, 0x10, customStation);
            }

            if (upper.StartsWith("SV"))
            {
                int index = ParseIndex(upper.Substring(2), address);
                ushort modbusAddr = (ushort)(12288 + index);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new HaiwellAddress(address, HaiwellDeviceType.SV, index, bitIndex, modbusAddr, isBit, 0x03, 0x06, 0x10, customStation);
            }

            if (upper.StartsWith("SM"))
            {
                int index = ParseIndex(upper.Substring(2), address);
                ushort modbusAddr = (ushort)(20480 + index);
                return new HaiwellAddress(address, HaiwellDeviceType.SM, index, -1, modbusAddr, true, 0x01, 0x05, 0x0F, customStation);
            }

            if (upper.StartsWith("AI"))
            {
                int index = ParseIndex(upper.Substring(2), address);
                ushort modbusAddr = (ushort)(13312 + index);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new HaiwellAddress(address, HaiwellDeviceType.AI, index, bitIndex, modbusAddr, isBit, 0x03, 0x06, 0x10, customStation);
            }

            if (upper.StartsWith("AQ"))
            {
                int index = ParseIndex(upper.Substring(2), address);
                ushort modbusAddr = (ushort)(13568 + index);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new HaiwellAddress(address, HaiwellDeviceType.AQ, index, bitIndex, modbusAddr, isBit, 0x03, 0x06, 0x10, customStation);
            }

            if (upper.StartsWith("X"))
            {
                int index = ParseIndex(upper.Substring(1), address);
                ushort modbusAddr = (ushort)(0 + index);
                return new HaiwellAddress(address, HaiwellDeviceType.X, index, -1, modbusAddr, true, 0x02, 0x00, 0x00, customStation);
            }

            if (upper.StartsWith("Y"))
            {
                int index = ParseIndex(upper.Substring(1), address);
                ushort modbusAddr = (ushort)(1536 + index);
                return new HaiwellAddress(address, HaiwellDeviceType.Y, index, -1, modbusAddr, true, 0x01, 0x05, 0x0F, customStation);
            }

            if (upper.StartsWith("M"))
            {
                int index = ParseIndex(upper.Substring(1), address);
                ushort modbusAddr = (ushort)(3072 + index);
                return new HaiwellAddress(address, HaiwellDeviceType.M, index, -1, modbusAddr, true, 0x01, 0x05, 0x0F, customStation);
            }

            if (upper.StartsWith("T"))
            {
                int index = ParseIndex(upper.Substring(1), address);
                ushort modbusAddr = (ushort)(15360 + index);
                return new HaiwellAddress(address, HaiwellDeviceType.T, index, -1, modbusAddr, true, 0x01, 0x05, 0x0F, customStation);
            }

            if (upper.StartsWith("C"))
            {
                int index = ParseIndex(upper.Substring(1), address);
                ushort modbusAddr = (ushort)(16384 + index);
                return new HaiwellAddress(address, HaiwellDeviceType.C, index, -1, modbusAddr, true, 0x01, 0x05, 0x0F, customStation);
            }

            if (upper.StartsWith("S"))
            {
                int index = ParseIndex(upper.Substring(1), address);
                ushort modbusAddr = (ushort)(18432 + index);
                return new HaiwellAddress(address, HaiwellDeviceType.S, index, -1, modbusAddr, true, 0x01, 0x05, 0x0F, customStation);
            }

            if (upper.StartsWith("V"))
            {
                int index = ParseIndex(upper.Substring(1), address);
                ushort modbusAddr = (ushort)(0 + index);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new HaiwellAddress(address, HaiwellDeviceType.V, index, bitIndex, modbusAddr, isBit, 0x03, 0x06, 0x10, customStation);
            }

            // Direct Modbus notation
            if (upper.StartsWith("0X") || upper.StartsWith("0:"))
            {
                int index = ParseIndex(upper.Substring(2), address);
                return new HaiwellAddress(address, HaiwellDeviceType.DirectModbusCoil, index, -1, (ushort)index, true, 0x01, 0x05, 0x0F, customStation);
            }

            if (upper.StartsWith("1X") || upper.StartsWith("1:"))
            {
                int index = ParseIndex(upper.Substring(2), address);
                return new HaiwellAddress(address, HaiwellDeviceType.DirectModbusDiscreteInput, index, -1, (ushort)index, true, 0x02, 0x00, 0x00, customStation);
            }

            if (upper.StartsWith("3X") || upper.StartsWith("3:"))
            {
                int index = ParseIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new HaiwellAddress(address, HaiwellDeviceType.DirectModbusInputRegister, index, bitIndex, (ushort)index, isBit, 0x04, 0x00, 0x00, customStation);
            }

            if (upper.StartsWith("4X") || upper.StartsWith("4:"))
            {
                int index = ParseIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new HaiwellAddress(address, HaiwellDeviceType.DirectModbusHoldingRegister, index, bitIndex, (ushort)index, isBit, 0x03, 0x06, 0x10, customStation);
            }

            int numVal;
            if (int.TryParse(upper, NumberStyles.Integer, CultureInfo.InvariantCulture, out numVal))
            {
                if (numVal >= 1 && numVal <= 9999)
                {
                    ushort modbusAddr = (ushort)(numVal - 1);
                    return new HaiwellAddress(address, HaiwellDeviceType.DirectModbusCoil, modbusAddr, -1, modbusAddr, true, 0x01, 0x05, 0x0F, customStation);
                }
                else if (numVal >= 10001 && numVal <= 19999)
                {
                    ushort modbusAddr = (ushort)(numVal - 10001);
                    return new HaiwellAddress(address, HaiwellDeviceType.DirectModbusDiscreteInput, modbusAddr, -1, modbusAddr, true, 0x02, 0x00, 0x00, customStation);
                }
                else if (numVal >= 30001 && numVal <= 39999)
                {
                    ushort modbusAddr = (ushort)(numVal - 30001);
                    bool isBit = false;
                    if (bitIndex >= 0)
                    {
                        isBit = true;
                    }
                    return new HaiwellAddress(address, HaiwellDeviceType.DirectModbusInputRegister, modbusAddr, bitIndex, modbusAddr, isBit, 0x04, 0x00, 0x00, customStation);
                }
                else if (numVal >= 40001 && numVal <= 49999)
                {
                    ushort modbusAddr = (ushort)(numVal - 40001);
                    bool isBit = false;
                    if (bitIndex >= 0)
                    {
                        isBit = true;
                    }
                    return new HaiwellAddress(address, HaiwellDeviceType.DirectModbusHoldingRegister, modbusAddr, bitIndex, modbusAddr, isBit, 0x03, 0x06, 0x10, customStation);
                }
                else
                {
                    ushort modbusAddr = (ushort)numVal;
                    bool isBit = false;
                    if (bitIndex >= 0)
                    {
                        isBit = true;
                    }
                    return new HaiwellAddress(address, HaiwellDeviceType.DirectModbusHoldingRegister, modbusAddr, bitIndex, modbusAddr, isBit, 0x03, 0x06, 0x10, customStation);
                }
            }

            throw new FormatException(
                "Unrecognized Haiwell PLC address format: '" + address +
                "'. Examples: 'V100', 'M0', 'X0', 'Y1', 'SV10', 'AI0', 'AQ0', 'V100.5', '2#V100', '40001'.");
        }

        private static int ParseIndex(string indexStr, string fullAddress)
        {
            if (string.IsNullOrWhiteSpace(indexStr))
            {
                throw new FormatException("Missing numeric index in Haiwell address: " + fullAddress);
            }

            int index;
            if (int.TryParse(indexStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
            {
                if (index < 0)
                {
                    throw new FormatException("Address index cannot be negative in: " + fullAddress);
                }
                return index;
            }

            throw new FormatException("Invalid numeric index '" + indexStr + "' in Haiwell address: " + fullAddress);
        }

        /// <summary>
        /// Mengembalikan representasi string dari alamat Haiwell.
        /// </summary>
        public override string ToString()
        {
            if (BitIndex >= 0)
            {
                return DeviceType.ToString() + DeviceIndex.ToString() + "." + BitIndex.ToString() + " (Modbus Addr: 0x" + ModbusAddress.ToString("X4") + ")";
            }
            else
            {
                return DeviceType.ToString() + DeviceIndex.ToString() + " (Modbus Addr: 0x" + ModbusAddress.ToString("X4") + ")";
            }
        }
    }
}
