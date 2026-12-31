using System;
using System.Globalization;

namespace NWPLC.PlcLib.Keyence
{
    /// <summary>
    /// Address Parser for Keyence KV-Series PLC.
    /// Supports DM, EM, FM, ZF, W, TM, CM, VM, R, B, MR, LR, CR, VB, TS, TC, CS, CC, CTH, CTC,
    /// bit-within-word access (DM100.5), and type suffixes (.U, .S, .D, .L, .F, .DF, .H).
    /// </summary>
    public class KeyenceAddress
    {
        /// <summary>Original raw address string entered by the user.</summary>
        public string OriginalAddress { get; }

        /// <summary>Keyence device memory family.</summary>
        public KeyenceDeviceType DeviceType { get; }

        /// <summary>Device numeric index.</summary>
        public int DeviceIndex { get; }

        /// <summary>Formatted device code for Keyence Host Link commands.</summary>
        public string DeviceCode { get; }

        /// <summary>Indicates whether this address is a bit type.</summary>
        public bool IsBit { get; }

        /// <summary>Bit index within a 16-bit word (0-15), or -1 if not bit-in-word access.</summary>
        public int BitIndex { get; }

        /// <summary>Keyence data format suffix (.U, .S, .D, etc.).</summary>
        public KeyenceDataFormat DataFormat { get; }

        /// <summary>
        /// Initializes a new instance of <see cref="KeyenceAddress"/>.
        /// </summary>
        public KeyenceAddress(
            string originalAddress,
            KeyenceDeviceType deviceType,
            int deviceIndex,
            string deviceCode,
            bool isBit,
            int bitIndex = -1,
            KeyenceDataFormat dataFormat = KeyenceDataFormat.None)
        {
            OriginalAddress = originalAddress;
            DeviceType = deviceType;
            DeviceIndex = deviceIndex;
            DeviceCode = deviceCode;
            IsBit = isBit;
            BitIndex = bitIndex;
            DataFormat = dataFormat;
        }

        /// <summary>
        /// Parses a Keyence address string into a <see cref="KeyenceAddress"/> object.
        /// </summary>
        public static KeyenceAddress Parse(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Address cannot be null or empty.", nameof(address));
            }

            string workingAddress = address.Trim();

            // Ignore station prefix if included (e.g. "1#DM100" or "s=1;DM100")
            if (workingAddress.StartsWith("s=", StringComparison.OrdinalIgnoreCase))
            {
                int semiIdx = workingAddress.IndexOf(';');
                if (semiIdx > 0)
                {
                    workingAddress = workingAddress.Substring(semiIdx + 1).Trim();
                }
            }
            int hashIdx = workingAddress.IndexOf('#');
            if (hashIdx >= 0)
            {
                workingAddress = workingAddress.Substring(hashIdx + 1).Trim();
            }

            int bitIndex = -1;
            KeyenceDataFormat format = KeyenceDataFormat.None;

            int dotIdx = workingAddress.IndexOf('.');
            if (dotIdx > 0)
            {
                string suffix = workingAddress.Substring(dotIdx + 1).Trim().ToUpperInvariant();
                workingAddress = workingAddress.Substring(0, dotIdx).Trim();

                if (suffix == "U")
                {
                    format = KeyenceDataFormat.WordUnsigned;
                }
                else if (suffix == "S")
                {
                    format = KeyenceDataFormat.WordSigned;
                }
                else if (suffix == "D")
                {
                    format = KeyenceDataFormat.DWordSigned;
                }
                else if (suffix == "L")
                {
                    format = KeyenceDataFormat.DWordUnsigned;
                }
                else if (suffix == "F")
                {
                    format = KeyenceDataFormat.Float;
                }
                else if (suffix == "DF")
                {
                    format = KeyenceDataFormat.Double;
                }
                else if (suffix == "H")
                {
                    format = KeyenceDataFormat.Hex;
                }
                else
                {
                    int parsedBit;
                    if (int.TryParse(suffix, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedBit))
                    {
                        if (parsedBit < 0 || parsedBit > 15)
                        {
                            throw new FormatException("Bit index out of range (0-15): " + suffix);
                        }
                        bitIndex = parsedBit;
                    }
                    else
                    {
                        throw new FormatException("Unrecognized format or bit specifier in address: ." + suffix);
                    }
                }
            }

            string upper = workingAddress.ToUpperInvariant();

            if (upper.StartsWith("CTH"))
            {
                int index = ParseDecimalIndex(upper.Substring(3), address);
                return new KeyenceAddress(address, KeyenceDeviceType.CTH, index, "CTH" + index.ToString(), true, -1, format);
            }

            if (upper.StartsWith("CTC"))
            {
                int index = ParseDecimalIndex(upper.Substring(3), address);
                return new KeyenceAddress(address, KeyenceDeviceType.CTC, index, "CTC" + index.ToString(), true, -1, format);
            }

            if (upper.StartsWith("DM"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.DM, index, "DM" + index.ToString(), isBit, bitIndex, format);
            }

            if (upper.StartsWith("EM"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.EM, index, "EM" + index.ToString(), isBit, bitIndex, format);
            }

            if (upper.StartsWith("FM"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.FM, index, "FM" + index.ToString(), isBit, bitIndex, format);
            }

            if (upper.StartsWith("ZF"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.ZF, index, "ZF" + index.ToString(), isBit, bitIndex, format);
            }

            if (upper.StartsWith("TM"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.TM, index, "TM" + index.ToString(), isBit, bitIndex, format);
            }

            if (upper.StartsWith("CM"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.CM, index, "CM" + index.ToString(), isBit, bitIndex, format);
            }

            if (upper.StartsWith("VM"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.VM, index, "VM" + index.ToString(), isBit, bitIndex, format);
            }

            if (upper.StartsWith("MR"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                return new KeyenceAddress(address, KeyenceDeviceType.MR, index, "MR" + index.ToString(), true, -1, format);
            }

            if (upper.StartsWith("LR"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                return new KeyenceAddress(address, KeyenceDeviceType.LR, index, "LR" + index.ToString(), true, -1, format);
            }

            if (upper.StartsWith("CR"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                return new KeyenceAddress(address, KeyenceDeviceType.CR, index, "CR" + index.ToString(), true, -1, format);
            }

            if (upper.StartsWith("VB"))
            {
                int index = ParseHexIndex(upper.Substring(2), address);
                return new KeyenceAddress(address, KeyenceDeviceType.VB, index, "VB" + index.ToString("X"), true, -1, format);
            }

            if (upper.StartsWith("TS"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.TS, index, "TS" + index.ToString("D4", CultureInfo.InvariantCulture), isBit, bitIndex, format);
            }

            if (upper.StartsWith("TC"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.TC, index, "TC" + index.ToString("D4", CultureInfo.InvariantCulture), isBit, bitIndex, format);
            }

            if (upper.StartsWith("CS"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.CS, index, "CS" + index.ToString("D4", CultureInfo.InvariantCulture), isBit, bitIndex, format);
            }

            if (upper.StartsWith("CC"))
            {
                int index = ParseDecimalIndex(upper.Substring(2), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.CC, index, "CC" + index.ToString("D4", CultureInfo.InvariantCulture), isBit, bitIndex, format);
            }

            if (upper.StartsWith("W"))
            {
                int index = ParseHexIndex(upper.Substring(1), address);
                bool isBit = false;
                if (bitIndex >= 0)
                {
                    isBit = true;
                }
                return new KeyenceAddress(address, KeyenceDeviceType.W, index, "W" + index.ToString("X"), isBit, bitIndex, format);
            }

            if (upper.StartsWith("B"))
            {
                int index = ParseHexIndex(upper.Substring(1), address);
                return new KeyenceAddress(address, KeyenceDeviceType.B, index, "B" + index.ToString("X"), true, -1, format);
            }

            if (upper.StartsWith("R"))
            {
                int index = ParseDecimalIndex(upper.Substring(1), address);
                return new KeyenceAddress(address, KeyenceDeviceType.R, index, "R" + index.ToString(), true, -1, format);
            }

            if (upper.StartsWith("T"))
            {
                int index = ParseDecimalIndex(upper.Substring(1), address);
                return new KeyenceAddress(address, KeyenceDeviceType.T, index, "T" + index.ToString(CultureInfo.InvariantCulture), true, -1, format);
            }

            if (upper.StartsWith("C"))
            {
                int index = ParseDecimalIndex(upper.Substring(1), address);
                return new KeyenceAddress(address, KeyenceDeviceType.C, index, "C" + index.ToString(CultureInfo.InvariantCulture), true, -1, format);
            }

            throw new FormatException(
                "Unrecognized Keyence PLC address format: '" + address +
                "'. Examples: 'DM100', 'MR0', 'R0', 'B1A', 'W100', 'DM100.5', 'DM100.U'.");
        }

        private static int ParseDecimalIndex(string indexStr, string fullAddress)
        {
            if (string.IsNullOrWhiteSpace(indexStr))
            {
                throw new FormatException("Missing numeric index in Keyence address: " + fullAddress);
            }

            int index;
            if (int.TryParse(indexStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
            {
                if (index < 0)
                {
                    throw new FormatException("Device index cannot be negative in: " + fullAddress);
                }
                return index;
            }

            throw new FormatException("Invalid numeric index '" + indexStr + "' in Keyence address: " + fullAddress);
        }

        private static int ParseHexIndex(string indexStr, string fullAddress)
        {
            if (string.IsNullOrWhiteSpace(indexStr))
            {
                throw new FormatException("Missing hexadecimal index in Keyence address: " + fullAddress);
            }

            int index;
            if (int.TryParse(indexStr, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out index))
            {
                if (index < 0)
                {
                    throw new FormatException("Device index cannot be negative in: " + fullAddress);
                }
                return index;
            }

            throw new FormatException("Invalid hexadecimal index '" + indexStr + "' in Keyence address: " + fullAddress);
        }

        /// <summary>
        /// Returns a string representation of the Keyence address.
        /// </summary>
        public override string ToString()
        {
            if (BitIndex >= 0)
            {
                return DeviceCode + "." + BitIndex.ToString();
            }
            if (DataFormat != KeyenceDataFormat.None)
            {
                return DeviceCode + "." + DataFormat.ToString();
            }
            return DeviceCode;
        }
    }
}
