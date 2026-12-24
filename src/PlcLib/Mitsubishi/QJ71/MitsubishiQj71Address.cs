using System;
using System.Collections.Generic;
using System.Globalization;

namespace NWPLC.PlcLib.Mitsubishi
{
    /// <summary>
    /// Device types supported by Mitsubishi MELSEC-Q QJ71E71 Ethernet module (MC Protocol 3E binary frame).
    /// Note: On Q-series PLCs, X, Y, DX, DY, B, W, SB, and SW use hexadecimal numbering.
    /// </summary>
    public enum MitsubishiQj71DeviceType
    {
        SM, SD, X, Y, M, L, F, V, B, D, W,
        TS, TC, TN, SS, SC, SN, CS, CC, CN,
        SB, SW, S, DX, DY, Z, R, ZR, MotionRegister
    }

    internal sealed class MitsubishiQj71DeviceInfo
    {
        public MitsubishiQj71DeviceType Type { get; }
        public string Name { get; }
        public byte DeviceCode { get; }
        public bool IsBit { get; }
        public int Radix { get; }
        public int MinAddress { get; }
        public int MaxAddress { get; }

        public MitsubishiQj71DeviceInfo(
            MitsubishiQj71DeviceType type,
            string name,
            byte deviceCode,
            bool isBit,
            int radix,
            int minAddress,
            int maxAddress)
        {
            Type = type;
            Name = name;
            DeviceCode = deviceCode;
            IsBit = isBit;
            Radix = radix;
            MinAddress = minAddress;
            MaxAddress = maxAddress;
        }
    }

    /// <summary>
    /// Address parser for Mitsubishi MELSEC-Q QJ71E71 Ethernet (MC Protocol 3E binary).
    /// Supports hex devices (X, Y, DX, DY, B, W, SB, SW), decimal devices (M, L, F, V, S, SM, SD, D, R, ZR,
    /// TS/TC/TN, SS/SC/SN, CS/CC/CN, Z), bit-in-word (D100.5, ZR100.0), and optional station prefix (1#D100).
    /// </summary>
    public sealed class MitsubishiQj71Address
    {
        private static readonly Dictionary<string, MitsubishiQj71DeviceInfo> DeviceMap = CreateDeviceMap();

        public MitsubishiQj71DeviceType DeviceType { get; }
        public string DeviceName { get; }
        public int DeviceIndex { get; }
        public byte DeviceCode { get; }
        public bool IsBitDevice { get; }
        public bool IsBitInWord { get; }
        public int BitIndex { get; }
        public int Radix { get; }
        public byte? StationNumber { get; }
        public string OriginalAddress { get; }

        private MitsubishiQj71Address(
            string originalAddress,
            MitsubishiQj71DeviceInfo info,
            int deviceIndex,
            byte? stationNumber,
            bool isBitInWord,
            int bitIndex)
        {
            OriginalAddress = originalAddress;
            DeviceType = info.Type;
            DeviceName = info.Name;
            DeviceIndex = deviceIndex;
            DeviceCode = info.DeviceCode;
            IsBitDevice = info.IsBit;
            Radix = info.Radix;
            StationNumber = stationNumber;
            IsBitInWord = isBitInWord;
            BitIndex = bitIndex;
        }

        private static Dictionary<string, MitsubishiQj71DeviceInfo> CreateDeviceMap()
        {
            Dictionary<string, MitsubishiQj71DeviceInfo> map =
                new Dictionary<string, MitsubishiQj71DeviceInfo>(StringComparer.OrdinalIgnoreCase);

            map["SM"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.SM, "SM", 0x91, true, 10, 0, 2047);
            map["SD"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.SD, "SD", 0xA9, false, 10, 0, 2047);
            map["X"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.X,  "X",  0x9C, true, 16, 0, 8191);
            map["Y"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.Y,  "Y",  0x9D, true, 16, 0, 8191);
            map["M"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.M,  "M",  0x90, true, 10, 0, 61439);
            map["L"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.L,  "L",  0x92, true, 10, 0, 32767);
            map["F"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.F,  "F",  0x93, true, 10, 0, 32767);
            map["V"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.V,  "V",  0x94, true, 10, 0, 32767);
            map["B"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.B,  "B",  0xA0, true, 16, 0, 8191);
            map["D"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.D,  "D",  0xA8, false, 10, 0, 4212735);
            map["W"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.W,  "W",  0xB4, false, 16, 0, 8191);
            map["TS"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.TS, "TS", 0xC1, true, 10, 0, 2047);
            map["TC"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.TC, "TC", 0xC0, true, 10, 0, 2047);
            map["TN"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.TN, "TN", 0xC2, false, 10, 0, 2047);
            map["SS"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.SS, "SS", 0xC7, true, 10, 0, 25471);
            map["SC"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.SC, "SC", 0xC6, true, 10, 0, 25471);
            map["SN"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.SN, "SN", 0xC8, false, 10, 0, 2047);
            map["CS"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.CS, "CS", 0xC4, true, 10, 0, 25471);
            map["CC"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.CC, "CC", 0xC3, true, 10, 0, 25471);
            map["CN"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.CN, "CN", 0xC5, false, 10, 0, 1023);
            map["SB"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.SB, "SB", 0xA1, true, 16, 0, 2047);
            map["SW"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.SW, "SW", 0xB5, false, 16, 0, 2047);
            map["S"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.S,  "S",  0x98, true, 10, 0, 8191);
            map["DX"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.DX, "DX", 0xA2, true, 16, 0, 8191);
            map["DY"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.DY, "DY", 0xA3, true, 16, 0, 8191);
            map["Z"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.Z,  "Z",  0xCC, false, 10, 0, 15);
            map["R"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.R,  "R",  0xAF, false, 10, 0, 3132767);
            map["ZR"] = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.ZR, "ZR", 0xB0, false, 10, 0, 1042431);
            map["#"]  = new MitsubishiQj71DeviceInfo(MitsubishiQj71DeviceType.MotionRegister, "#", 0xE0, false, 10, 0, 65535);

            return map;
        }

        /// <summary>
        /// Parses a Mitsubishi Q-series QJ71E71 address string.
        /// </summary>
        public static MitsubishiQj71Address Parse(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Address cannot be null or empty.", nameof(address));
            }

            string work = address.Trim();
            byte? stationNumber = null;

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

            bool isBitInWord = false;
            int bitIndex = 0;
            int dotIdx = work.IndexOf('.');
            if (dotIdx > 0)
            {
                string bitStr = work.Substring(dotIdx + 1).Trim();
                if (!int.TryParse(bitStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out bitIndex) || bitIndex < 0 || bitIndex > 15)
                {
                    throw new FormatException("Invalid bit index in QJ71E71 address '" + address + "'. Expected 0..15.");
                }
                isBitInWord = true;
                work = work.Substring(0, dotIdx).Trim();
            }

            string upper = work.ToUpperInvariant();
            string matchedPrefix = string.Empty;
            string numberPart = string.Empty;

            // Match 2-char prefix first (SM, SD, TS, TC, TN, SS, SC, SN, CS, CC, CN, SB, SW, DX, DY, ZR)
            if (upper.Length >= 2 && char.IsLetter(upper[0]) && char.IsLetter(upper[1]))
            {
                string two = upper.Substring(0, 2);
                if (DeviceMap.ContainsKey(two))
                {
                    matchedPrefix = two;
                    numberPart = upper.Substring(2);
                }
            }

            if (string.IsNullOrEmpty(matchedPrefix) && upper.Length >= 1)
            {
                if (upper[0] == '#' || char.IsLetter(upper[0]))
                {
                    string one = upper.Substring(0, 1);
                    if (DeviceMap.ContainsKey(one))
                    {
                        matchedPrefix = one;
                        numberPart = upper.Substring(1);
                    }
                }
            }

            if (string.IsNullOrEmpty(matchedPrefix) || string.IsNullOrEmpty(numberPart))
            {
                throw new FormatException("Unsupported or malformed Mitsubishi QJ71E71 address: '" + address + "'.");
            }

            MitsubishiQj71DeviceInfo info = DeviceMap[matchedPrefix];

            int parsedIndex;
            if (info.Radix == 16)
            {
                if (!int.TryParse(numberPart, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedIndex))
                {
                    throw new FormatException("Invalid hexadecimal number in QJ71E71 address: '" + address + "'.");
                }
            }
            else
            {
                // Allow "0x..." hex override on ZR if desired
                if (info.Type == MitsubishiQj71DeviceType.ZR && numberPart.StartsWith("0X", StringComparison.Ordinal))
                {
                    if (!int.TryParse(numberPart.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedIndex))
                    {
                        throw new FormatException("Invalid hexadecimal ZR address: '" + address + "'.");
                    }
                }
                else
                {
                    if (!int.TryParse(numberPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedIndex))
                    {
                        throw new FormatException("Invalid decimal number in QJ71E71 address: '" + address + "'.");
                    }
                }
            }

            if (parsedIndex < info.MinAddress || parsedIndex > info.MaxAddress)
            {
                throw new FormatException(
                    "QJ71E71 address '" + address + "' is out of range for device " + info.Name +
                    " (" + info.MinAddress + ".." + info.MaxAddress + ").");
            }

            if (isBitInWord && info.IsBit)
            {
                throw new FormatException("Bit-in-word notation is only valid on word devices, not '" + address + "'.");
            }

            return new MitsubishiQj71Address(address, info, parsedIndex, stationNumber, isBitInWord, bitIndex);
        }
    }

    /// <summary>
    /// MC Protocol 3E binary frame builder/parser for Mitsubishi QJ71E71 Ethernet.
    /// </summary>
    internal static class MitsubishiQj71Protocol
    {
        public const ushort CommandBatchRead = 0x0401;
        public const ushort CommandBatchWrite = 0x1401;
        public const ushort SubCommandWord = 0x0000;
        public const ushort SubCommandBit = 0x0001;
        public const int MaxWordPoints = 960;
        public const int MaxBitPoints = 3584;

        public static byte[] BuildReadRequest(
            byte networkNumber,
            byte pcNumber,
            ushort destModuleIo,
            byte destStation,
            ushort monitoringTimer,
            bool bitUnits,
            byte deviceCode,
            int headDeviceNumber,
            ushort pointCount)
        {
            byte[] frame = new byte[21];
            WriteHeader(frame, networkNumber, pcNumber, destModuleIo, destStation, 12, monitoringTimer);

            ushort subCmd = SubCommandWord;
            if (bitUnits)
            {
                subCmd = SubCommandBit;
            }

            frame[11] = (byte)(CommandBatchRead & 0xFF);
            frame[12] = (byte)((CommandBatchRead >> 8) & 0xFF);
            frame[13] = (byte)(subCmd & 0xFF);
            frame[14] = (byte)((subCmd >> 8) & 0xFF);

            frame[15] = (byte)(headDeviceNumber & 0xFF);
            frame[16] = (byte)((headDeviceNumber >> 8) & 0xFF);
            frame[17] = (byte)((headDeviceNumber >> 16) & 0xFF);
            frame[18] = deviceCode;

            frame[19] = (byte)(pointCount & 0xFF);
            frame[20] = (byte)((pointCount >> 8) & 0xFF);
            return frame;
        }

        public static byte[] BuildWriteWordsRequest(
            byte networkNumber,
            byte pcNumber,
            ushort destModuleIo,
            byte destStation,
            ushort monitoringTimer,
            byte deviceCode,
            int headDeviceNumber,
            ushort[] values,
            int offset,
            int count)
        {
            int dataBytes = count * 2;
            byte[] frame = new byte[21 + dataBytes];
            WriteHeader(frame, networkNumber, pcNumber, destModuleIo, destStation, (ushort)(12 + dataBytes), monitoringTimer);

            frame[11] = (byte)(CommandBatchWrite & 0xFF);
            frame[12] = (byte)((CommandBatchWrite >> 8) & 0xFF);
            frame[13] = (byte)(SubCommandWord & 0xFF);
            frame[14] = (byte)((SubCommandWord >> 8) & 0xFF);

            frame[15] = (byte)(headDeviceNumber & 0xFF);
            frame[16] = (byte)((headDeviceNumber >> 8) & 0xFF);
            frame[17] = (byte)((headDeviceNumber >> 16) & 0xFF);
            frame[18] = deviceCode;

            frame[19] = (byte)(count & 0xFF);
            frame[20] = (byte)((count >> 8) & 0xFF);

            for (int i = 0; i < count; i++)
            {
                ushort val = values[offset + i];
                frame[21 + (i * 2)] = (byte)(val & 0xFF);
                frame[21 + (i * 2) + 1] = (byte)((val >> 8) & 0xFF);
            }

            return frame;
        }

        public static byte[] BuildWriteBitsRequest(
            byte networkNumber,
            byte pcNumber,
            ushort destModuleIo,
            byte destStation,
            ushort monitoringTimer,
            byte deviceCode,
            int headDeviceNumber,
            bool[] values,
            int offset,
            int count)
        {
            int dataBytes = (count + 1) / 2;
            byte[] frame = new byte[21 + dataBytes];
            WriteHeader(frame, networkNumber, pcNumber, destModuleIo, destStation, (ushort)(12 + dataBytes), monitoringTimer);

            frame[11] = (byte)(CommandBatchWrite & 0xFF);
            frame[12] = (byte)((CommandBatchWrite >> 8) & 0xFF);
            frame[13] = (byte)(SubCommandBit & 0xFF);
            frame[14] = (byte)((SubCommandBit >> 8) & 0xFF);

            frame[15] = (byte)(headDeviceNumber & 0xFF);
            frame[16] = (byte)((headDeviceNumber >> 8) & 0xFF);
            frame[17] = (byte)((headDeviceNumber >> 16) & 0xFF);
            frame[18] = deviceCode;

            frame[19] = (byte)(count & 0xFF);
            frame[20] = (byte)((count >> 8) & 0xFF);

            for (int i = 0; i < count; i++)
            {
                if (values[offset + i])
                {
                    int bytePos = 21 + (i / 2);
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

        private static void WriteHeader(
            byte[] frame,
            byte networkNumber,
            byte pcNumber,
            ushort destModuleIo,
            byte destStation,
            ushort requestDataLength,
            ushort monitoringTimer)
        {
            frame[0] = 0x50;
            frame[1] = 0x00;
            frame[2] = networkNumber;
            frame[3] = pcNumber;
            frame[4] = (byte)(destModuleIo & 0xFF);
            frame[5] = (byte)((destModuleIo >> 8) & 0xFF);
            frame[6] = destStation;
            frame[7] = (byte)(requestDataLength & 0xFF);
            frame[8] = (byte)((requestDataLength >> 8) & 0xFF);
            frame[9] = (byte)(monitoringTimer & 0xFF);
            frame[10] = (byte)((monitoringTimer >> 8) & 0xFF);
        }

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
