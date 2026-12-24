using System;
using System.Collections.Generic;
using System.Globalization;

namespace NWPLC.PlcLib.Mitsubishi
{
    /// <summary>
    /// Device types supported by Mitsubishi MELSEC FX3U Ethernet (MC Protocol 1E binary frame).
    /// </summary>
    public enum MitsubishiFx3uDeviceType
    {
        /// <summary>Input Relay (Bit, octal 0..377). 1E code: 0x5820 ('X ').</summary>
        X,
        /// <summary>Output Relay (Bit, octal 0..377). 1E code: 0x5920 ('Y ').</summary>
        Y,
        /// <summary>Internal Relay (Bit, decimal 0..7999). 1E code: 0x4D20 ('M ').</summary>
        M,
        /// <summary>Special Relay (Bit, decimal 8000..8511). 1E code: 0x4D20 ('M ').</summary>
        SM,
        /// <summary>State Relay (Bit, decimal 0..4095). 1E code: 0x5320 ('S ').</summary>
        S,
        /// <summary>Timer Contact (Bit, decimal 0..511). 1E code: 0x5453 ('TS').</summary>
        T,
        /// <summary>Counter Contact (Bit, decimal 0..255). 1E code: 0x4353 ('CS').</summary>
        C,
        /// <summary>Timer Current Value (Word, decimal 0..511). 1E code: 0x544E ('TN').</summary>
        TV,
        /// <summary>Counter Current Value 16-bit (Word, decimal 0..199). 1E code: 0x434E ('CN').</summary>
        CV,
        /// <summary>Counter Current Value 32-bit (Word, decimal 200..255). 1E code: 0x434E ('CN').</summary>
        CV2,
        /// <summary>Data Register (Word, decimal 0..7999). 1E code: 0x4420 ('D ').</summary>
        D,
        /// <summary>Special Data Register (Word, decimal 8000..8511). 1E code: 0x4420 ('D ').</summary>
        SD,
        /// <summary>Extension Register (Word, decimal 0..32767). 1E code: 0x5220 ('R ').</summary>
        R
    }

    internal sealed class MitsubishiFx3uDeviceInfo
    {
        public MitsubishiFx3uDeviceType Type { get; }
        public string Name { get; }
        public ushort DeviceCode1E { get; }
        public bool IsBit { get; }
        public int Radix { get; }
        public int MinAddress { get; }
        public int MaxAddress { get; }

        public MitsubishiFx3uDeviceInfo(
            MitsubishiFx3uDeviceType type,
            string name,
            ushort deviceCode1E,
            bool isBit,
            int radix,
            int minAddress,
            int maxAddress)
        {
            Type = type;
            Name = name;
            DeviceCode1E = deviceCode1E;
            IsBit = isBit;
            Radix = radix;
            MinAddress = minAddress;
            MaxAddress = maxAddress;
        }
    }

    /// <summary>
    /// Address parser for Mitsubishi MELSEC FX3U Ethernet (MC Protocol 1E frame).
    /// Supports X/Y (octal), M, SM, S, T/TS, C/CS, TV/TN, CV/CN, CV2, D, SD, R,
    /// bit-in-word notation (e.g. D100.5, SD8000.0), and optional station prefix (e.g. 1#D100).
    /// </summary>
    public sealed class MitsubishiFx3uAddress
    {
        private static readonly Dictionary<string, MitsubishiFx3uDeviceInfo> DeviceMap = CreateDeviceMap();

        public MitsubishiFx3uDeviceType DeviceType { get; }
        public string DeviceName { get; }
        public int DeviceIndex { get; }
        public ushort DeviceCode1E { get; }
        public bool IsBitDevice { get; }
        public bool IsBitInWord { get; }
        public int BitIndex { get; }
        public int Radix { get; }
        public int MinAddress { get; }
        public int MaxAddress { get; }
        public byte? StationNumber { get; }
        public string OriginalAddress { get; }

        private MitsubishiFx3uAddress(
            string originalAddress,
            MitsubishiFx3uDeviceInfo info,
            int deviceIndex,
            byte? stationNumber,
            bool isBitInWord,
            int bitIndex)
        {
            OriginalAddress = originalAddress;
            DeviceType = info.Type;
            DeviceName = info.Name;
            DeviceIndex = deviceIndex;
            DeviceCode1E = info.DeviceCode1E;
            IsBitDevice = info.IsBit;
            Radix = info.Radix;
            MinAddress = info.MinAddress;
            MaxAddress = info.MaxAddress;
            StationNumber = stationNumber;
            IsBitInWord = isBitInWord;
            BitIndex = bitIndex;
        }

        private static Dictionary<string, MitsubishiFx3uDeviceInfo> CreateDeviceMap()
        {
            Dictionary<string, MitsubishiFx3uDeviceInfo> map =
                new Dictionary<string, MitsubishiFx3uDeviceInfo>(StringComparer.OrdinalIgnoreCase);

            MitsubishiFx3uDeviceInfo x = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.X, "X", 0x5820, true, 8, 0, 255);
            MitsubishiFx3uDeviceInfo y = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.Y, "Y", 0x5920, true, 8, 0, 255);
            MitsubishiFx3uDeviceInfo m = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.M, "M", 0x4D20, true, 10, 0, 7999);
            MitsubishiFx3uDeviceInfo sm = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.SM, "SM", 0x4D20, true, 10, 8000, 8511);
            MitsubishiFx3uDeviceInfo s = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.S, "S", 0x5320, true, 10, 0, 4095);
            MitsubishiFx3uDeviceInfo t = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.T, "T", 0x5453, true, 10, 0, 511);
            MitsubishiFx3uDeviceInfo c = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.C, "C", 0x4353, true, 10, 0, 255);
            MitsubishiFx3uDeviceInfo tv = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.TV, "TV", 0x544E, false, 10, 0, 511);
            MitsubishiFx3uDeviceInfo cv = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.CV, "CV", 0x434E, false, 10, 0, 199);
            MitsubishiFx3uDeviceInfo cv2 = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.CV2, "CV2", 0x434E, false, 10, 200, 255);
            MitsubishiFx3uDeviceInfo d = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.D, "D", 0x4420, false, 10, 0, 7999);
            MitsubishiFx3uDeviceInfo sd = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.SD, "SD", 0x4420, false, 10, 8000, 8511);
            MitsubishiFx3uDeviceInfo r = new MitsubishiFx3uDeviceInfo(MitsubishiFx3uDeviceType.R, "R", 0x5220, false, 10, 0, 32767);

            map["X"] = x;
            map["Y"] = y;
            map["M"] = m;
            map["SM"] = sm;
            map["S"] = s;
            map["T"] = t;
            map["TS"] = t;
            map["C"] = c;
            map["CS"] = c;
            map["TV"] = tv;
            map["TN"] = tv;
            map["CV"] = cv;
            map["CN"] = cv;
            map["CV2"] = cv2;
            map["D"] = d;
            map["SD"] = sd;
            map["R"] = r;

            return map;
        }

        /// <summary>
        /// Parses a Mitsubishi FX3U address string.
        /// </summary>
        public static MitsubishiFx3uAddress Parse(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Address cannot be null or empty.", nameof(address));
            }

            string work = address.Trim();
            byte? stationNumber = null;

            // Optional station prefix: "2#D100" or "s=2;D100"
            int hashIdx = work.IndexOf('#');
            if (hashIdx > 0)
            {
                string stText = work.Substring(0, hashIdx).Trim();
                byte parsedSt;
                if (byte.TryParse(stText, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedSt))
                {
                    stationNumber = parsedSt;
                    work = work.Substring(hashIdx + 1).Trim();
                }
            }
            else if (work.StartsWith("s=", StringComparison.OrdinalIgnoreCase))
            {
                int semiIdx = work.IndexOf(';');
                if (semiIdx > 2)
                {
                    string stText = work.Substring(2, semiIdx - 2).Trim();
                    byte parsedSt;
                    if (byte.TryParse(stText, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedSt))
                    {
                        stationNumber = parsedSt;
                        work = work.Substring(semiIdx + 1).Trim();
                    }
                }
            }

            // Optional bit-in-word suffix: "D100.5"
            bool isBitInWord = false;
            int bitIndex = 0;
            int dotIdx = work.IndexOf('.');
            if (dotIdx > 0)
            {
                string bitStr = work.Substring(dotIdx + 1).Trim();
                if (!int.TryParse(bitStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out bitIndex) || bitIndex < 0 || bitIndex > 15)
                {
                    throw new FormatException("Invalid bit index in FX3U address '" + address + "'. Expected 0..15.");
                }
                isBitInWord = true;
                work = work.Substring(0, dotIdx).Trim();
            }

            string upper = work.ToUpperInvariant();

            // Match longest device prefix first (CV2, SM, SD, TV, TN, CV, CN, TS, CS, then 1-char prefixes)
            string matchedPrefix = string.Empty;
            string numberPart = string.Empty;

            if (upper.StartsWith("CV2", StringComparison.Ordinal))
            {
                matchedPrefix = "CV2";
                numberPart = upper.Substring(3);
            }
            else if (upper.Length >= 2 && char.IsLetter(upper[0]) && char.IsLetter(upper[1]))
            {
                string two = upper.Substring(0, 2);
                if (DeviceMap.ContainsKey(two))
                {
                    matchedPrefix = two;
                    numberPart = upper.Substring(2);
                }
            }

            if (string.IsNullOrEmpty(matchedPrefix) && upper.Length >= 1 && char.IsLetter(upper[0]))
            {
                string one = upper.Substring(0, 1);
                if (DeviceMap.ContainsKey(one))
                {
                    matchedPrefix = one;
                    numberPart = upper.Substring(1);
                }
            }

            if (string.IsNullOrEmpty(matchedPrefix) || string.IsNullOrEmpty(numberPart))
            {
                throw new FormatException("Unsupported or malformed Mitsubishi FX3U address: '" + address + "'.");
            }

            MitsubishiFx3uDeviceInfo info = DeviceMap[matchedPrefix];

            int parsedIndex;
            if (info.Radix == 8)
            {
                try
                {
                    parsedIndex = Convert.ToInt32(numberPart, 8);
                }
                catch
                {
                    throw new FormatException("Invalid octal number in FX3U address: '" + address + "'.");
                }
            }
            else
            {
                if (!int.TryParse(numberPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedIndex))
                {
                    throw new FormatException("Invalid decimal number in FX3U address: '" + address + "'.");
                }
            }

            // Auto-promote D8000..8511 -> SD, M8000..8511 -> SM, CV200..255 -> CV2
            if (info.Type == MitsubishiFx3uDeviceType.D && parsedIndex >= 8000 && parsedIndex <= 8511)
            {
                info = DeviceMap["SD"];
            }
            else if (info.Type == MitsubishiFx3uDeviceType.M && parsedIndex >= 8000 && parsedIndex <= 8511)
            {
                info = DeviceMap["SM"];
            }
            else if (info.Type == MitsubishiFx3uDeviceType.CV && parsedIndex >= 200 && parsedIndex <= 255)
            {
                info = DeviceMap["CV2"];
            }

            if (parsedIndex < info.MinAddress || parsedIndex > info.MaxAddress)
            {
                throw new FormatException(
                    "FX3U address '" + address + "' is out of range for device " + info.Name +
                    " (" + info.MinAddress + ".." + info.MaxAddress + ").");
            }

            if (isBitInWord && info.IsBit)
            {
                throw new FormatException("Bit-in-word notation is only valid on word devices, not '" + address + "'.");
            }

            return new MitsubishiFx3uAddress(address, info, parsedIndex, stationNumber, isBitInWord, bitIndex);
        }
    }

    /// <summary>
    /// Mitsubishi MC Protocol 1E binary frame builder and response parser for FX3U Ethernet.
    /// </summary>
    internal static class MitsubishiFx3uProtocol
    {
        public const byte SubheaderReadBits = 0x00;
        public const byte SubheaderReadWords = 0x01;
        public const byte SubheaderWriteBits = 0x02;
        public const byte SubheaderWriteWords = 0x03;

        /// <summary>
        /// Maximum word points per single MC 1E binary request on FX3U-ENET.
        /// </summary>
        public const int MaxWordsPerRequest = 64;

        /// <summary>
        /// Maximum bit points per single MC 1E binary request on FX3U-ENET.
        /// </summary>
        public const int MaxBitsPerRequest = 160;

        /// <summary>
        /// Builds a 12-byte MC 1E binary Batch Read request frame (bit or word).
        /// </summary>
        public static byte[] BuildReadRequest(
            byte subheader,
            byte pcNumber,
            ushort monitoringTimer,
            ushort deviceCode1E,
            int headDeviceNumber,
            int pointCount)
        {
            byte[] frame = new byte[12];
            frame[0] = subheader;
            frame[1] = pcNumber;
            frame[2] = (byte)(monitoringTimer & 0xFF);
            frame[3] = (byte)((monitoringTimer >> 8) & 0xFF);

            uint head = (uint)headDeviceNumber;
            frame[4] = (byte)(head & 0xFF);
            frame[5] = (byte)((head >> 8) & 0xFF);
            frame[6] = (byte)((head >> 16) & 0xFF);
            frame[7] = (byte)((head >> 24) & 0xFF);

            // 1E 2-byte device code is transmitted little-endian (low byte first, high byte second)
            frame[8] = (byte)(deviceCode1E & 0xFF);
            frame[9] = (byte)((deviceCode1E >> 8) & 0xFF);

            // In MC 1E, count == 256 is encoded as 0x00
            if (pointCount == 256)
            {
                frame[10] = 0x00;
            }
            else
            {
                frame[10] = (byte)(pointCount & 0xFF);
            }

            frame[11] = 0x00;
            return frame;
        }

        /// <summary>
        /// Builds an MC 1E binary Batch Write Words request frame.
        /// </summary>
        public static byte[] BuildWriteWordsRequest(
            byte pcNumber,
            ushort monitoringTimer,
            ushort deviceCode1E,
            int headDeviceNumber,
            ushort[] values,
            int offset,
            int count)
        {
            byte[] frame = new byte[12 + (count * 2)];
            byte[] header = BuildReadRequest(SubheaderWriteWords, pcNumber, monitoringTimer, deviceCode1E, headDeviceNumber, count);
            Buffer.BlockCopy(header, 0, frame, 0, 12);

            for (int i = 0; i < count; i++)
            {
                ushort val = values[offset + i];
                frame[12 + (i * 2)] = (byte)(val & 0xFF);
                frame[12 + (i * 2) + 1] = (byte)((val >> 8) & 0xFF);
            }

            return frame;
        }

        /// <summary>
        /// Builds an MC 1E binary Batch Write Bits request frame (2 bits per byte, high nibble first).
        /// </summary>
        public static byte[] BuildWriteBitsRequest(
            byte pcNumber,
            ushort monitoringTimer,
            ushort deviceCode1E,
            int headDeviceNumber,
            bool[] values,
            int offset,
            int count)
        {
            int dataBytes = (count + 1) / 2;
            byte[] frame = new byte[12 + dataBytes];
            byte[] header = BuildReadRequest(SubheaderWriteBits, pcNumber, monitoringTimer, deviceCode1E, headDeviceNumber, count);
            Buffer.BlockCopy(header, 0, frame, 0, 12);

            for (int i = 0; i < count; i++)
            {
                if (values[offset + i])
                {
                    int bytePos = 12 + (i / 2);
                    if ((i % 2) == 0)
                    {
                        frame[bytePos] = (byte)(frame[bytePos] | 0x10);
                    }
                    else
                    {
                        frame[bytePos] = (byte)(frame[bytePos] | 0x01);
                    }
                }
            }

            return frame;
        }

        /// <summary>
        /// Parses word payload bytes from a 1E Batch Read Words response.
        /// </summary>
        public static ushort[] ParseWordsPayload(byte[] payload, int count)
        {
            ushort[] result = new ushort[count];
            for (int i = 0; i < count; i++)
            {
                int pos = i * 2;
                result[i] = (ushort)(payload[pos] | (payload[pos + 1] << 8));
            }
            return result;
        }

        /// <summary>
        /// Parses bit payload bytes from a 1E Batch Read Bits response (high nibble = even bit, low nibble = odd bit).
        /// </summary>
        public static bool[] ParseBitsPayload(byte[] payload, int count)
        {
            bool[] result = new bool[count];
            for (int i = 0; i < count; i++)
            {
                byte packed = payload[i / 2];
                if ((i % 2) == 0)
                {
                    result[i] = ((packed >> 4) & 0x01) != 0;
                }
                else
                {
                    result[i] = (packed & 0x01) != 0;
                }
            }
            return result;
        }
    }
}
