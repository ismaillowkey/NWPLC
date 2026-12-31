using System;
using System.Collections.Generic;
using System.Globalization;

namespace NWPLC.PlcLib.Mitsubishi
{
    /// <summary>
    /// Address parser for Mitsubishi MELSEC PLC (FX5U / iQ-R / iQ-L / Q / FX3U) using MC Protocol device notation.
    /// Supports device addresses such as <c>D100</c>, <c>M0</c>, <c>X10</c> (octal), <c>Y7</c> (octal), <c>B1F</c> (hex),
    /// <c>W1F0</c> (hex), <c>SM400</c>, <c>SD1000</c>, <c>R100</c>, <c>Z0</c>,
    /// bit-within-word access (<c>D100.5</c>), and station prefixes (<c>1#D100</c> or <c>s=1;D100</c>).
    /// </summary>
    public sealed class MitsubishiAddress
    {
        private readonly MitsubishiDeviceInfo _info;

        /// <summary>Original raw address string entered by the user.</summary>
        public string OriginalAddress { get; }

        /// <summary>Mitsubishi device family resolved from the address prefix.</summary>
        public MitsubishiDeviceType DeviceType
        {
            get { return _info.Type; }
        }

        /// <summary>Device number as written by the user (radix already applied).</summary>
        public int DeviceIndex { get; }

        internal int MaxDeviceIndex
        {
            get { return _info.MaxIndex; }
        }

                /// <summary>Device name prefix as written in MC Protocol notation (D, M, X, SM, ...).</summary>
                public string DeviceName
                {
                    get { return _info.Name; }
                }

                /// <summary>
                /// Word address text of this device using the correct radix (e.g. <c>D100</c>, <c>W1F0</c>, <c>X10</c> for octal).
                /// The station prefix is preserved when the caller supplied one (<c>2#D100</c>).
                /// </summary>
                public string WordAddressText
                {
                    get
                    {
                        string deviceText = _info.Name + FormatDeviceNumber(DeviceIndex, _info.Radix);

                        if (StationNumber.HasValue == true)
                        {
                            return StationNumber.Value.ToString(CultureInfo.InvariantCulture) + "#" + deviceText;
                        }

                        return deviceText;
                    }
                }

        /// <summary>True when the device itself is a bit device (M, X, Y, B, SM, ...).</summary>
        public bool IsBitDevice
        {
            get { return _info.IsBit; }
        }

        /// <summary>True when a word device is accessed bit-wise, e.g. <c>D100.5</c>.</summary>
        public bool IsBitInWord { get; }

        /// <summary>Bit index (0-15) inside the word device. Only valid when <see cref="IsBitInWord"/> is true.</summary>
        public int BitIndex { get; }

        /// <summary>MC Protocol device code sent on the wire (1 byte).</summary>
        public byte DeviceCode
        {
            get { return _info.Code; }
        }

        /// <summary>Address radix of the device (8 = octal, 10 = decimal, 16 = hexadecimal).</summary>
        public int Radix
        {
            get { return _info.Radix; }
        }

        /// <summary>Station number parsed from an <c>1#</c> or <c>s=1;</c> prefix, or null when absent.</summary>
        public byte? StationNumber { get; }

        /// <summary>True when the caller wants bit access (bit device or bit-in-word).</summary>
        public bool IsBitAccess
        {
            get
            {
                if (IsBitDevice)
                {
                    return true;
                }
                return IsBitInWord;
            }
        }

        private MitsubishiAddress(
            string originalAddress,
            MitsubishiDeviceInfo info,
            int deviceIndex,
            byte? stationNumber,
            bool isBitInWord,
            int bitIndex)
        {
            OriginalAddress = originalAddress;
            _info = info;
            DeviceIndex = deviceIndex;
            StationNumber = stationNumber;
            IsBitInWord = isBitInWord;
            BitIndex = bitIndex;
        }

        /// <summary>
        /// Parses a Mitsubishi device address into a <see cref="MitsubishiAddress"/> instance.
        /// Throws <see cref="FormatException"/> when the address is unknown or out of range.
        /// </summary>
        public static MitsubishiAddress Parse(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Address cannot be null or empty.", nameof(address));
            }

            string working = address.Trim();
            byte? stationNumber = null;

            // Station prefix "s=1;D100" / "station=1;D100"
            if (working.StartsWith("s=", StringComparison.OrdinalIgnoreCase) ||
                working.StartsWith("station=", StringComparison.OrdinalIgnoreCase))
            {
                int semiIdx = working.IndexOf(';');
                if (semiIdx > 0)
                {
                    string prefixPart = working.Substring(0, semiIdx);
                    int eqIdx = prefixPart.IndexOf('=');
                    if (eqIdx >= 0)
                    {
                        string numberPart = prefixPart.Substring(eqIdx + 1).Trim();
                        stationNumber = ParseStation(numberPart, address);
                        working = working.Substring(semiIdx + 1).Trim();
                    }
                }
            }

            // Station prefix "1#D100"
            int hashIdx = working.IndexOf('#');
            if (hashIdx > 0)
            {
                string stationPart = working.Substring(0, hashIdx).Trim();
                stationNumber = ParseStation(stationPart, address);
                working = working.Substring(hashIdx + 1).Trim();
            }

            // Bit-in-word suffix "D100.5"
            int bitInWord = -1;
            int dotIdx = working.IndexOf('.');
            if (dotIdx > 0)
            {
                string suffix = working.Substring(dotIdx + 1).Trim();
                working = working.Substring(0, dotIdx).Trim();

                int parsedBit;
                if (!int.TryParse(suffix, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedBit))
                {
                    throw new FormatException("Invalid bit index in address '" + address + "'.");
                }
                if (parsedBit < 0 || parsedBit > 15)
                {
                    throw new FormatException("Bit index out of range (0-15) in address '" + address + "'.");
                }
                bitInWord = parsedBit;
            }

            string upper = working.ToUpperInvariant();

            MitsubishiDeviceInfo? info = null;
            string numberText = string.Empty;

            // Longest device name wins (LCS before L, SM before S, SD before S, ...).
            foreach (MitsubishiDeviceInfo candidate in DeviceList)
            {
                if (upper.StartsWith(candidate.Name, StringComparison.Ordinal))
                {
                    info = candidate;
                    numberText = upper.Substring(candidate.Name.Length);
                    break;
                }
            }

            if (info == null)
            {
                throw new FormatException("Unrecognized Mitsubishi device name in address '" + address + "'.");
            }

            int deviceIndex = ParseDeviceNumber(numberText, info.Radix, address);

            if (deviceIndex < 0 || deviceIndex > info.MaxIndex)
            {
                throw new FormatException(
                    "Device " + info.Name + " index " + deviceIndex + " is out of range (0-" + info.MaxIndex + ") in address '" + address + "'.");
            }

            if (bitInWord >= 0)
            {
                if (info.IsBit)
                {
                    throw new FormatException(
                        "Device " + info.Name + " is already a bit device; bit-in-word suffix is not allowed in address '" + address + "'.");
                }
                if (!info.SupportsBitAccess)
                {
                    throw new FormatException(
                        "Device " + info.Name + " does not support bit-in-word access in address '" + address + "'.");
                }
            }

            return new MitsubishiAddress(address, info, deviceIndex, stationNumber, bitInWord >= 0, bitInWord);
        }

        /// <summary>
        /// Returns a short human readable description of the parsed address (used in log and error messages).
        /// </summary>
        public override string ToString()
        {
            if (IsBitInWord)
            {
                return _info.Name + DeviceIndex.ToString(CultureInfo.InvariantCulture) +
                       "." + BitIndex.ToString(CultureInfo.InvariantCulture);
            }
            return _info.Name + DeviceIndex.ToString(CultureInfo.InvariantCulture);
        }

        private static byte ParseStation(string text, string originalAddress)
        {
            byte station;
            if (!byte.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out station))
            {
                throw new FormatException("Invalid station number '" + text + "' in address '" + originalAddress + "'.");
            }
            return station;
        }

        private static int ParseDeviceNumber(string text, int radix, string originalAddress)
        {
            if (string.IsNullOrEmpty(text))
            {
                // Device name without number is treated as device index 0 (e.g. "D" == "D0").
                return 0;
            }

            try
            {
                if (radix == 16)
                {
                    return int.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                }
                if (radix == 8)
                {
                    // Octal devices (X, Y) are written with digits 0-7 only.
                    return Convert.ToInt32(text, 8);
                }
                return int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                throw new FormatException(
                    "Invalid " + RadixName(radix) + " device number '" + text + "' in address '" + originalAddress + "'.");
            }
        }

        private static string RadixName(int radix)
        {
            if (radix == 8)
            {
                return "octal";
            }
            if (radix == 16)
            {
                return "hexadecimal";
            }
            return "decimal";
        }

                /// <summary>
                /// Formats a device number using the radix of its device family
                /// (octal for X/Y, upper-case hexadecimal for B/W/SB/SW, decimal for everything else).
                /// </summary>
                public static string FormatDeviceNumber(int deviceNumber, int radix)
                {
                    if (radix == 16)
                    {
                        return deviceNumber.ToString("X", CultureInfo.InvariantCulture);
                    }
                    if (radix == 8)
                    {
                        string digits = Convert.ToString(deviceNumber, 8);
                        return digits;
                    }
                    return deviceNumber.ToString(CultureInfo.InvariantCulture);
                }

        /// <summary>
        /// Device table aligned with the C++ driver specification (33 records).
        /// Ordered by descending name length so longest prefixes match first.
        /// </summary>
        private static readonly MitsubishiDeviceInfo[] DeviceList = new MitsubishiDeviceInfo[]
        {
            // Name, Type, Code, Radix, MaxIndex, IsBit, SupportsBitAccess
            new MitsubishiDeviceInfo("LCS", MitsubishiDeviceType.LCS, 0x55, 10, 1023, true, false),
            new MitsubishiDeviceInfo("LCC", MitsubishiDeviceType.LCC, 0x54, 10, 1023, true, false),
            new MitsubishiDeviceInfo("LCN", MitsubishiDeviceType.LCN, 0x56, 10, 1023, false, false),
            new MitsubishiDeviceInfo("LZ",  MitsubishiDeviceType.LZ,  0x62, 10, 1,    false, false),
            new MitsubishiDeviceInfo("SM",  MitsubishiDeviceType.SM,  0x91, 10, 9999, true, false),
            new MitsubishiDeviceInfo("SD",  MitsubishiDeviceType.SD,  0xA9, 10, 11999, false, true),
            new MitsubishiDeviceInfo("SB",  MitsubishiDeviceType.SB,  0xA1, 16, 32767, true, false),
            new MitsubishiDeviceInfo("SW",  MitsubishiDeviceType.SW,  0xB5, 16, 32767, false, true),
            new MitsubishiDeviceInfo("SS",  MitsubishiDeviceType.SS,  0xC7, 10, 1023, true, false),
            new MitsubishiDeviceInfo("SC",  MitsubishiDeviceType.SC,  0xC6, 10, 1023, true, false),
            new MitsubishiDeviceInfo("SN",  MitsubishiDeviceType.SN,  0xC8, 10, 1023, false, false),
            new MitsubishiDeviceInfo("CS",  MitsubishiDeviceType.CS,  0xC4, 10, 1023, true, false),
            new MitsubishiDeviceInfo("CC",  MitsubishiDeviceType.CC,  0xC3, 10, 1023, true, false),
            new MitsubishiDeviceInfo("CN",  MitsubishiDeviceType.CN,  0xC5, 10, 1023, false, false),
            new MitsubishiDeviceInfo("TS",  MitsubishiDeviceType.TS,  0xC1, 10, 1023, true, false),
            new MitsubishiDeviceInfo("TC",  MitsubishiDeviceType.TC,  0xC0, 10, 1023, true, false),
            new MitsubishiDeviceInfo("TN",  MitsubishiDeviceType.TN,  0xC2, 10, 1023, false, false),
            new MitsubishiDeviceInfo("X",   MitsubishiDeviceType.X,   0x9C, 8,  1023, true, false),
            new MitsubishiDeviceInfo("Y",   MitsubishiDeviceType.Y,   0x9D, 8,  1023, true, false),
            new MitsubishiDeviceInfo("M",   MitsubishiDeviceType.M,   0x90, 10, 32767, true, false),
            new MitsubishiDeviceInfo("L",   MitsubishiDeviceType.L,   0x92, 10, 32767, true, false),
            new MitsubishiDeviceInfo("F",   MitsubishiDeviceType.F,   0x93, 10, 32767, true, false),
            new MitsubishiDeviceInfo("B",   MitsubishiDeviceType.B,   0xA0, 16, 32767, true, false),
            new MitsubishiDeviceInfo("D",   MitsubishiDeviceType.D,   0xA8, 10, 7999, false, true),
            new MitsubishiDeviceInfo("R",   MitsubishiDeviceType.R,   0xAF, 10, 32767, false, true),
            new MitsubishiDeviceInfo("W",   MitsubishiDeviceType.W,   0xB4, 16, 32767, false, true),
            new MitsubishiDeviceInfo("S",   MitsubishiDeviceType.S,   0x98, 10, 4095, true, false),
            new MitsubishiDeviceInfo("Z",   MitsubishiDeviceType.Z,   0xCC, 10, 19, false, false)
        };
    }

    /// <summary>
    /// Descriptor of one Mitsubishi device family (name, MC Protocol code, radix, and address limit).
    /// </summary>
    internal sealed class MitsubishiDeviceInfo
    {
        public string Name { get; }
        public MitsubishiDeviceType Type { get; }
        public byte Code { get; }
        public int Radix { get; }
        public int MaxIndex { get; }
        public bool IsBit { get; }
        public bool SupportsBitAccess { get; }

        public MitsubishiDeviceInfo(string name, MitsubishiDeviceType type, byte code, int radix, int maxIndex, bool isBit, bool supportsBitAccess)
        {
            Name = name;
            Type = type;
            Code = code;
            Radix = radix;
            MaxIndex = maxIndex;
            IsBit = isBit;
            SupportsBitAccess = supportsBitAccess;
        }
    }
}