using System;
using System.Globalization;

namespace NWPLC.PlcLib.Delta
{
    /// <summary>
    /// Address parser for Delta DVP-Series PLC (DVPEN01-SL / Ethernet Modbus TCP).
    /// Supports native Delta DVP notations (X, Y, M, S, T, T_Bit, C, C_Bit, C_32Bit, D),
    /// bit-in-word access (D100.5), octal inputs/outputs (X0..X377, Y0..Y377),
    /// and station ID prefixes ("2#D100" or "s=2;D100").
    /// </summary>
    public class DeltaAddress
    {
        /// <summary>
        /// Original address string provided by the caller.
        /// </summary>
        public string OriginalAddress { get; }

        /// <summary>
        /// Parsed Delta DVP device type.
        /// </summary>
        public DeltaDeviceType DeviceType { get; }

        /// <summary>
        /// Zero-based linear device index (converted from octal to decimal for X and Y).
        /// </summary>
        public int DeviceIndex { get; }

        /// <summary>
        /// Bit index within a 16-bit word register (0..15), or -1 for whole-word/native-bit access.
        /// </summary>
        public int BitIndex { get; }

        /// <summary>
        /// Optional Station / Unit ID override extracted from address prefix, or null if not specified.
        /// </summary>
        public byte? StationIdOverride { get; }

        /// <summary>
        /// Initializes a new instance of <see cref="DeltaAddress"/>.
        /// </summary>
        public DeltaAddress(
            string originalAddress,
            DeltaDeviceType deviceType,
            int deviceIndex,
            int bitIndex = -1,
            byte? stationIdOverride = null)
        {
            OriginalAddress = originalAddress;
            DeviceType = deviceType;
            DeviceIndex = deviceIndex;
            BitIndex = bitIndex;
            StationIdOverride = stationIdOverride;
        }

        /// <summary>
        /// Indicates whether this address is inherently read-only (physical input X).
        /// </summary>
        public bool IsReadOnly
        {
            get
            {
                if (DeviceType == DeltaDeviceType.X)
                {
                    return true;
                }
                return false;
            }
        }

        /// <summary>
        /// Indicates whether this address targets a word-capable area (D, T, C, C_32Bit) without bit-in-word selection.
        /// </summary>
        public bool IsWordArea
        {
            get
            {
                if (BitIndex >= 0)
                {
                    return false;
                }

                if (DeviceType == DeltaDeviceType.D ||
                    DeviceType == DeltaDeviceType.T ||
                    DeviceType == DeltaDeviceType.C ||
                    DeviceType == DeltaDeviceType.C_32Bit)
                {
                    return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Returns the maximum valid linear index (inclusive) for the given device type.
        /// </summary>
        public static int GetMaxIndex(DeltaDeviceType deviceType)
        {
            if (deviceType == DeltaDeviceType.X || deviceType == DeltaDeviceType.Y)
            {
                // Octal 377 = 255 decimal
                return 255;
            }
            if (deviceType == DeltaDeviceType.M)
            {
                return 4095;
            }
            if (deviceType == DeltaDeviceType.S)
            {
                return 1023;
            }
            if (deviceType == DeltaDeviceType.T ||
                deviceType == DeltaDeviceType.T_Bit ||
                deviceType == DeltaDeviceType.C ||
                deviceType == DeltaDeviceType.C_Bit ||
                deviceType == DeltaDeviceType.C_32Bit)
            {
                return 255;
            }
            if (deviceType == DeltaDeviceType.D)
            {
                return 11999;
            }

            return 0;
        }

        /// <summary>
        /// Returns the Modbus read function code for a bit read on this address.
        /// </summary>
        public byte GetBitReadFunctionCode()
        {
            if (DeviceType == DeltaDeviceType.X)
            {
                return 0x02;
            }

            if (BitIndex >= 0)
            {
                return 0x03;
            }

            return 0x01;
        }

        /// <summary>
        /// Returns the Modbus 0-based protocol address for a specific linear index of the given device type.
        /// </summary>
        public static ushort GetModbusAddress(DeltaDeviceType deviceType, int index)
        {
            if (deviceType == DeltaDeviceType.X)
            {
                return (ushort)(0x0400 + index);
            }
            if (deviceType == DeltaDeviceType.Y)
            {
                return (ushort)(0x0500 + index);
            }
            if (deviceType == DeltaDeviceType.S)
            {
                return (ushort)(0x0000 + index);
            }
            if (deviceType == DeltaDeviceType.M)
            {
                // M0..M1535 map to 0x0800..0x0DFF; M1536..M4095 map to 0xB000..0xB9FF (0xAA00 + index)
                if (index <= 1535)
                {
                    return (ushort)(0x0800 + index);
                }
                else
                {
                    return (ushort)(0xAA00 + index);
                }
            }
            if (deviceType == DeltaDeviceType.T || deviceType == DeltaDeviceType.T_Bit)
            {
                return (ushort)(0x0600 + index);
            }
            if (deviceType == DeltaDeviceType.C || deviceType == DeltaDeviceType.C_Bit || deviceType == DeltaDeviceType.C_32Bit)
            {
                return (ushort)(0x0E00 + index);
            }
            if (deviceType == DeltaDeviceType.D)
            {
                // D0..D4095 map to 0x1000..0x1FFF; D4096..D11999 map to 0x9000..0xAEDF (0x8000 + index)
                if (index <= 4095)
                {
                    return (ushort)(0x1000 + index);
                }
                else
                {
                    return (ushort)(0x8000 + index);
                }
            }

            throw new ArgumentOutOfRangeException(nameof(deviceType), "Unsupported Delta DVP device type: " + deviceType);
        }

        /// <summary>
        /// Formats a device index back to canonical string notation (octal for X/Y, decimal for others).
        /// </summary>
        public static string FormatDeviceAddress(DeltaDeviceType deviceType, int index)
        {
            if (deviceType == DeltaDeviceType.X)
            {
                return "X" + Convert.ToString(index, 8);
            }
            if (deviceType == DeltaDeviceType.Y)
            {
                return "Y" + Convert.ToString(index, 8);
            }
            if (deviceType == DeltaDeviceType.T_Bit)
            {
                return "T_Bit" + index.ToString(CultureInfo.InvariantCulture);
            }
            if (deviceType == DeltaDeviceType.C_Bit)
            {
                return "C_Bit" + index.ToString(CultureInfo.InvariantCulture);
            }
            if (deviceType == DeltaDeviceType.C_32Bit)
            {
                return "C_32Bit" + index.ToString(CultureInfo.InvariantCulture);
            }

            return deviceType.ToString() + index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Parses a Delta DVP address string into a <see cref="DeltaAddress"/> instance.
        /// </summary>
        public static DeltaAddress Parse(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Address cannot be null or empty.", nameof(address));
            }

            string working = address.Trim();
            byte? customStation = null;

            // Check "s=2;D100" or "station=2;D100"
            if (working.StartsWith("s=", StringComparison.OrdinalIgnoreCase) ||
                working.StartsWith("station=", StringComparison.OrdinalIgnoreCase))
            {
                int semiIdx = working.IndexOf(';');
                if (semiIdx <= 0)
                {
                    throw new FormatException("Invalid station prefix syntax in address: " + address);
                }

                string prefixPart = working.Substring(0, semiIdx);
                int eqIdx = prefixPart.IndexOf('=');
                if (eqIdx >= 0)
                {
                    string stnStr = prefixPart.Substring(eqIdx + 1).Trim();
                    byte stn;
                    if (byte.TryParse(stnStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out stn))
                    {
                        customStation = stn;
                    }
                    else
                    {
                        throw new FormatException("Invalid station ID value: " + stnStr);
                    }
                }

                working = working.Substring(semiIdx + 1).Trim();
            }

            // Check "2#D100"
            int hashIdx = working.IndexOf('#');
            if (hashIdx >= 0)
            {
                string stnStr = working.Substring(0, hashIdx).Trim();
                byte stn;
                if (byte.TryParse(stnStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out stn))
                {
                    customStation = stn;
                    working = working.Substring(hashIdx + 1).Trim();
                }
                else
                {
                    throw new FormatException("Invalid station ID before '#': " + stnStr);
                }
            }

            if (string.IsNullOrWhiteSpace(working))
            {
                throw new FormatException("Missing device address after station prefix: " + address);
            }

            // Check optional bit-within-word suffix (e.g. "D100.5")
            int bitIndex = -1;
            int dotIdx = working.IndexOf('.');
            if (dotIdx >= 0)
            {
                string bitPart = working.Substring(dotIdx + 1).Trim();
                int parsedBit;
                if (!int.TryParse(bitPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedBit))
                {
                    throw new FormatException("Invalid bit index in address: " + address);
                }

                if (parsedBit < 0 || parsedBit > 15)
                {
                    throw new FormatException("Bit index out of range (0-15): " + bitPart);
                }

                bitIndex = parsedBit;
                working = working.Substring(0, dotIdx).Trim();
            }

            string upper = working.ToUpperInvariant();

            if (upper.StartsWith("C_32BIT"))
            {
                int idx = ParseDecimalIndex(upper.Substring(7), address);
                if (idx < 200 || idx > 255)
                {
                    throw new ArgumentOutOfRangeException(nameof(address), "Delta C_32Bit counter index must be between 200 and 255: " + address);
                }
                if (bitIndex >= 0)
                {
                    throw new FormatException("Bit-in-word suffix is not supported on C_32Bit: " + address);
                }
                return new DeltaAddress(address, DeltaDeviceType.C_32Bit, idx, -1, customStation);
            }

            if (upper.StartsWith("T_BIT"))
            {
                int idx = ParseDecimalIndex(upper.Substring(5), address);
                ValidateRange(DeltaDeviceType.T_Bit, idx, address);
                if (bitIndex >= 0)
                {
                    throw new FormatException("Bit-in-word suffix is not supported on bit device T_Bit: " + address);
                }
                return new DeltaAddress(address, DeltaDeviceType.T_Bit, idx, -1, customStation);
            }

            if (upper.StartsWith("C_BIT"))
            {
                int idx = ParseDecimalIndex(upper.Substring(5), address);
                ValidateRange(DeltaDeviceType.C_Bit, idx, address);
                if (bitIndex >= 0)
                {
                    throw new FormatException("Bit-in-word suffix is not supported on bit device C_Bit: " + address);
                }
                return new DeltaAddress(address, DeltaDeviceType.C_Bit, idx, -1, customStation);
            }

            char prefix = upper[0];
            string numStr = upper.Substring(1).Trim();

            if (prefix == 'X')
            {
                int idx = ParseOctalIndex(numStr, address);
                ValidateRange(DeltaDeviceType.X, idx, address);
                if (bitIndex >= 0)
                {
                    throw new FormatException("Bit-in-word suffix is not supported on bit device X: " + address);
                }
                return new DeltaAddress(address, DeltaDeviceType.X, idx, -1, customStation);
            }

            if (prefix == 'Y')
            {
                int idx = ParseOctalIndex(numStr, address);
                ValidateRange(DeltaDeviceType.Y, idx, address);
                if (bitIndex >= 0)
                {
                    throw new FormatException("Bit-in-word suffix is not supported on bit device Y: " + address);
                }
                return new DeltaAddress(address, DeltaDeviceType.Y, idx, -1, customStation);
            }

            if (prefix == 'M')
            {
                int idx = ParseDecimalIndex(numStr, address);
                ValidateRange(DeltaDeviceType.M, idx, address);
                if (bitIndex >= 0)
                {
                    throw new FormatException("Bit-in-word suffix is not supported on bit device M: " + address);
                }
                return new DeltaAddress(address, DeltaDeviceType.M, idx, -1, customStation);
            }

            if (prefix == 'S')
            {
                int idx = ParseDecimalIndex(numStr, address);
                ValidateRange(DeltaDeviceType.S, idx, address);
                if (bitIndex >= 0)
                {
                    throw new FormatException("Bit-in-word suffix is not supported on bit device S: " + address);
                }
                return new DeltaAddress(address, DeltaDeviceType.S, idx, -1, customStation);
            }

            if (prefix == 'T')
            {
                int idx = ParseDecimalIndex(numStr, address);
                ValidateRange(DeltaDeviceType.T, idx, address);
                return new DeltaAddress(address, DeltaDeviceType.T, idx, bitIndex, customStation);
            }

            if (prefix == 'C')
            {
                int idx = ParseDecimalIndex(numStr, address);
                ValidateRange(DeltaDeviceType.C, idx, address);
                if (bitIndex >= 0 && idx >= 200)
                {
                    throw new FormatException("Bit-in-word suffix is not supported on 32-bit counter C200..C255: " + address);
                }
                return new DeltaAddress(address, DeltaDeviceType.C, idx, bitIndex, customStation);
            }

            if (prefix == 'D')
            {
                int idx = ParseDecimalIndex(numStr, address);
                ValidateRange(DeltaDeviceType.D, idx, address);
                return new DeltaAddress(address, DeltaDeviceType.D, idx, bitIndex, customStation);
            }

            throw new FormatException("Unsupported Delta DVP device address: " + address);
        }

        private static int ParseDecimalIndex(string numStr, string originalAddress)
        {
            if (string.IsNullOrWhiteSpace(numStr))
            {
                throw new FormatException("Missing numeric index in Delta DVP address: " + originalAddress);
            }

            int result;
            if (!int.TryParse(numStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
            {
                throw new FormatException("Invalid decimal index '" + numStr + "' in Delta DVP address: " + originalAddress);
            }

            if (result < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(originalAddress), "Device index cannot be negative: " + originalAddress);
            }

            return result;
        }

        private static int ParseOctalIndex(string numStr, string originalAddress)
        {
            if (string.IsNullOrWhiteSpace(numStr))
            {
                throw new FormatException("Missing octal index in Delta DVP address: " + originalAddress);
            }

            for (int i = 0; i < numStr.Length; i++)
            {
                char ch = numStr[i];
                if (ch < '0' || ch > '7')
                {
                    throw new FormatException("Invalid octal digit '" + ch + "' in Delta DVP X/Y address: " + originalAddress);
                }
            }

            int result;
            try
            {
                result = Convert.ToInt32(numStr, 8);
            }
            catch (Exception)
            {
                throw new FormatException("Invalid octal index '" + numStr + "' in Delta DVP address: " + originalAddress);
            }

            if (result < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(originalAddress), "Device index cannot be negative: " + originalAddress);
            }

            return result;
        }

        private static void ValidateRange(DeltaDeviceType deviceType, int index, string originalAddress)
        {
            int maxIndex = GetMaxIndex(deviceType);
            if (index < 0 || index > maxIndex)
            {
                if (deviceType == DeltaDeviceType.X || deviceType == DeltaDeviceType.Y)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(originalAddress),
                        "Delta " + deviceType + " address out of range (0..377 octal): " + originalAddress);
                }

                throw new ArgumentOutOfRangeException(
                    nameof(originalAddress),
                    "Delta " + deviceType + " address out of range (0.." + maxIndex + "): " + originalAddress);
            }
        }
    }
}
