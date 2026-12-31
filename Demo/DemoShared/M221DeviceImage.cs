using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NWPLC.DemoShared
{
    internal sealed class M221DeviceImage
    {
        public const string ProtocolKey = "Schneider M221 TCP Server";
        public static readonly string[] Devices = { "I", "Q", "M", "MW" };
        public string Device { get; }
        public int Index { get; }
        private readonly string _prefix;
        private readonly int _limit;

        private M221DeviceImage(string device, int module, int index)
        {
            Device = device;
            Index = index;
            _prefix = device;
            _limit = 65536;
            if (device == "I" || device == "Q")
            {
                _prefix += module + ".";
                _limit = 256;
            }
        }

        public static bool TryParse(string device, string? text, out M221DeviceImage point)
        {
            point = null!;
            var match = Regex.Match((text ?? "").Trim(), @"^%?(MW|M|I|Q)?(?:(\d{1,3})\.)?(\d{1,6})$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success)
            {
                return false;
            }
            if (match.Groups[1].Success)
            {
                device = match.Groups[1].Value.ToUpperInvariant();
            }

            int index = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            int module = 0;
            if (device == "I" || device == "Q")
            {
                if (match.Groups[2].Success)
                {
                    module = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                }
                else
                {
                    module = index / 1000;
                    index %= 1000;
                }
                if (module > 255 || index > 255)
                {
                    return false;
                }
            }
            else if (match.Groups[2].Success || index > 65535 || (device != "M" && device != "MW"))
            {
                return false;
            }
            point = new M221DeviceImage(device, module, index);
            return true;
        }

        public string IndexText => _prefix.Substring(Device.Length) + Index;

        public static void ReplaySeeds(NWSchneiderM221ServerTcp server,
            Dictionary<string, bool> bits, Dictionary<string, ushort> words)
        {
            foreach (var entry in bits)
            {
                server.WriteBool(entry.Key, entry.Value);
            }
            foreach (var entry in words)
            {
                server.WriteWords(entry.Key, new[] { entry.Value });
            }
        }

        public PlcResult Set(NWSchneiderM221ServerTcp server, string text,
            Dictionary<string, bool> bits, Dictionary<string, ushort> words)
        {
            string address = _prefix + Index;
            text = text.Trim();
            if (Device == "MW")
            {
                var style = NumberStyles.Integer;
                if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    style = NumberStyles.HexNumber;
                    text = text.Substring(2);
                }
                if (!ushort.TryParse(text, style, CultureInfo.InvariantCulture, out ushort word))
                {
                    return PlcResult.Fail("Enter a word from 0 to 65535.");
                }
                var saved = server.WriteWords(address, new[] { word });
                if (saved.IsSuccess)
                {
                    words[address] = word;
                }
                return saved;
            }

            bool bit;
            if (text == "1")
            {
                bit = true;
            }
            else if (text == "0")
            {
                bit = false;
            }
            else if (!bool.TryParse(text, out bit))
            {
                return PlcResult.Fail("Enter 0 or 1 for a bit.");
            }
            var written = server.WriteBool(address, bit);
            if (written.IsSuccess)
            {
                bits[address] = bit;
            }
            return written;
        }

        public string Dump(NWSchneiderM221ServerTcp server, out string first)
        {
            first = string.Empty;
            ushort count = (ushort)Math.Min(64, _limit - Index);
            string address = _prefix + Index;
            var output = new StringBuilder();
            if (Device == "MW")
            {
                var words = server.ReadWords(address, quantity: count);
                if (!words.IsSuccess) return words.ErrorMessage;
                first = words.Data![0].ToString(CultureInfo.InvariantCulture);
                for (int i = 0; i < count; i++)
                {
                    output.Append(_prefix).Append(Index + i).Append('=').Append(words.Data[i].ToString("D5")).Append("  ");
                    if ((i + 1) % 4 == 0) output.AppendLine();
                }
            }
            else
            {
                var bits = server.ReadBool(address, quantity: count);
                if (!bits.IsSuccess) return bits.ErrorMessage;
                first = Convert.ToInt32(bits.Data![0]).ToString(CultureInfo.InvariantCulture);
                for (int i = 0; i < count; i++)
                {
                    output.Append(_prefix).Append(Index + i).Append('=').Append(Convert.ToInt32(bits.Data[i])).Append("  ");
                    if ((i + 1) % 8 == 0) output.AppendLine();
                }
            }
            return output.ToString();
        }
    }
}
