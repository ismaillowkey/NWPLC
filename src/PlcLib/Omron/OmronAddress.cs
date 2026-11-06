using System;
using System.Text.RegularExpressions;

namespace NWPLC.PlcLib.Omron
{
    /// <summary>
    /// Address parser for Omron PLC memory areas (CIO, W, H, A, D, T, C).
    /// Supports word notation (D100, W0, CIO10), bit notation (D100.5, W0.01, CIO0.00),
    /// and optional station/node prefixes ("2#D100" or "s=2;D100").
    /// </summary>
    public class OmronAddress
    {
        /// <summary>
        /// Gets or sets the target memory device type.
        /// </summary>
        public OmronDeviceType DeviceType { get; set; }

        /// <summary>
        /// Gets or sets the word address number.
        /// </summary>
        public int AddressNumber { get; set; }

        /// <summary>
        /// Gets or sets the bit index (0 to 15) when addressing individual bits.
        /// </summary>
        public int BitIndex { get; set; } = 0;

        /// <summary>
        /// Gets or sets whether this address represents a single bit or a word.
        /// </summary>
        public bool IsBitAddress { get; set; } = false;

        /// <summary>
        /// Gets or sets the optional node / unit override parsed from the address prefix.
        /// </summary>
        public byte? StationOverride { get; set; }

        /// <summary>
        /// Gets or sets the original raw address string input.
        /// </summary>
        public string RawAddress { get; set; } = string.Empty;

        /// <summary>
        /// Parses an Omron address string into an <see cref="OmronAddress"/> instance.
        /// </summary>
        public static OmronAddress Parse(string address, OmronPlcModel model = OmronPlcModel.CPSeries)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Omron address cannot be empty.", nameof(address));
            }

            string clean = address.Trim();
            OmronAddress result = new OmronAddress();
            result.RawAddress = address;

            // Optional HslCommunication style prefix: "s=2;D100"
            if (clean.StartsWith("s=", StringComparison.OrdinalIgnoreCase))
            {
                int semiIdx = clean.IndexOf(';');
                if (semiIdx > 2)
                {
                    string stStr = clean.Substring(2, semiIdx - 2).Trim();
                    byte stVal;
                    if (byte.TryParse(stStr, out stVal))
                    {
                        result.StationOverride = stVal;
                    }
                    clean = clean.Substring(semiIdx + 1).Trim();
                }
            }

            // Optional Weintek style prefix: "2#D100"
            int hashIdx = clean.IndexOf('#');
            if (hashIdx > 0)
            {
                string stStr = clean.Substring(0, hashIdx).Trim();
                byte stVal;
                if (byte.TryParse(stStr, out stVal))
                {
                    result.StationOverride = stVal;
                }
                clean = clean.Substring(hashIdx + 1).Trim();
            }

            clean = clean.ToUpperInvariant();

            // 1. Bit in Data Memory (D100.5 or D100:5 or D_Bit100.5)
            Match matchDbit = Regex.Match(clean, @"^(?:D_BIT|DM|D)(\d+)(?:\.|\:)(\d+)$");
            if (matchDbit.Success)
            {
                result.DeviceType = OmronDeviceType.DMBit;
                result.AddressNumber = int.Parse(matchDbit.Groups[1].Value);
                result.BitIndex = int.Parse(matchDbit.Groups[2].Value);
                result.IsBitAddress = true;
                ValidateBitIndex(result.BitIndex, address);
                return result;
            }

            // 2. Data Memory Word (D100 or DM100)
            Match matchD = Regex.Match(clean, @"^(?:DM|D)(\d+)$");
            if (matchD.Success)
            {
                result.DeviceType = OmronDeviceType.DM;
                result.AddressNumber = int.Parse(matchD.Groups[1].Value);
                result.IsBitAddress = false;
                return result;
            }

            // 3. Bit in Work Area (W0.01 or W_Bit0.1)
            Match matchWbit = Regex.Match(clean, @"^(?:W_BIT|WR|W)(\d+)(?:\.|\:)(\d+)$");
            if (matchWbit.Success)
            {
                result.DeviceType = OmronDeviceType.WRBit;
                result.AddressNumber = int.Parse(matchWbit.Groups[1].Value);
                result.BitIndex = int.Parse(matchWbit.Groups[2].Value);
                result.IsBitAddress = true;
                ValidateBitIndex(result.BitIndex, address);
                return result;
            }

            // 4. Work Area Word (W0 or WR0)
            Match matchW = Regex.Match(clean, @"^(?:WR|W)(\d+)$");
            if (matchW.Success)
            {
                result.DeviceType = OmronDeviceType.WR;
                result.AddressNumber = int.Parse(matchW.Groups[1].Value);
                result.IsBitAddress = false;
                return result;
            }

            // 5. Bit in Holding Area (H0.00 or H_Bit0.0)
            Match matchHbit = Regex.Match(clean, @"^(?:H_BIT|HR|H)(\d+)(?:\.|\:)(\d+)$");
            if (matchHbit.Success)
            {
                result.DeviceType = OmronDeviceType.HRBit;
                result.AddressNumber = int.Parse(matchHbit.Groups[1].Value);
                result.BitIndex = int.Parse(matchHbit.Groups[2].Value);
                result.IsBitAddress = true;
                ValidateBitIndex(result.BitIndex, address);
                return result;
            }

            // 6. Holding Area Word (H0 or HR0)
            Match matchH = Regex.Match(clean, @"^(?:HR|H)(\d+)$");
            if (matchH.Success)
            {
                result.DeviceType = OmronDeviceType.HR;
                result.AddressNumber = int.Parse(matchH.Groups[1].Value);
                result.IsBitAddress = false;
                return result;
            }

            // 7. Bit in Auxiliary Area (A0.00 or A_Bit0.0)
            Match matchAbit = Regex.Match(clean, @"^(?:A_BIT|AR|A)(\d+)(?:\.|\:)(\d+)$");
            if (matchAbit.Success)
            {
                result.DeviceType = OmronDeviceType.ARBit;
                result.AddressNumber = int.Parse(matchAbit.Groups[1].Value);
                result.BitIndex = int.Parse(matchAbit.Groups[2].Value);
                result.IsBitAddress = true;
                ValidateBitIndex(result.BitIndex, address);
                return result;
            }

            // 8. Auxiliary Area Word (A0 or AR0)
            Match matchA = Regex.Match(clean, @"^(?:AR|A)(\d+)$");
            if (matchA.Success)
            {
                result.DeviceType = OmronDeviceType.AR;
                result.AddressNumber = int.Parse(matchA.Groups[1].Value);
                result.IsBitAddress = false;
                return result;
            }

            // 9. Timer Bit or Value (T0 or TIM0 or T_Bit0)
            Match matchTbit = Regex.Match(clean, @"^(?:T_BIT|TIM_BIT)(\d+)$");
            if (matchTbit.Success)
            {
                result.DeviceType = OmronDeviceType.TIM;
                result.AddressNumber = int.Parse(matchTbit.Groups[1].Value);
                result.IsBitAddress = true;
                return result;
            }

            Match matchT = Regex.Match(clean, @"^(?:TIM|T)(\d+)$");
            if (matchT.Success)
            {
                result.DeviceType = OmronDeviceType.TIM;
                result.AddressNumber = int.Parse(matchT.Groups[1].Value);
                result.IsBitAddress = false;
                return result;
            }

            // 10. Counter Bit or Value (C0 or CNT0 or C_Bit0)
            Match matchCbit = Regex.Match(clean, @"^(?:C_BIT|CNT_BIT)(\d+)$");
            if (matchCbit.Success)
            {
                result.DeviceType = OmronDeviceType.CNT;
                result.AddressNumber = int.Parse(matchCbit.Groups[1].Value);
                result.IsBitAddress = true;
                return result;
            }

            Match matchC = Regex.Match(clean, @"^(?:CNT|C)(\d+)$");
            if (matchC.Success)
            {
                result.DeviceType = OmronDeviceType.CNT;
                result.AddressNumber = int.Parse(matchC.Groups[1].Value);
                result.IsBitAddress = false;
                return result;
            }

            // 11. CIO Bit (CIO0.00 or 0.05 or CIO_Bit0.5)
            Match matchCioBit = Regex.Match(clean, @"^(?:CIO_BIT|CIO)?(\d+)(?:\.|\:)(\d+)$");
            if (matchCioBit.Success)
            {
                result.DeviceType = OmronDeviceType.CIOBit;
                result.AddressNumber = int.Parse(matchCioBit.Groups[1].Value);
                result.BitIndex = int.Parse(matchCioBit.Groups[2].Value);
                result.IsBitAddress = true;
                ValidateBitIndex(result.BitIndex, address);
                return result;
            }

            // 12. CIO Word (CIO0 or 0)
            Match matchCio = Regex.Match(clean, @"^(?:CIO)?(\d+)$");
            if (matchCio.Success)
            {
                result.DeviceType = OmronDeviceType.CIO;
                result.AddressNumber = int.Parse(matchCio.Groups[1].Value);
                result.IsBitAddress = false;
                return result;
            }

            throw new FormatException("Unrecognized Omron PLC address format: '" + address + "'. Examples: D0, D100.5, W0, W0.01, H0, CIO0.00, A0, T0, C0.");
        }

        private static void ValidateBitIndex(int bitIndex, string address)
        {
            if (bitIndex < 0 || bitIndex > 15)
            {
                throw new ArgumentOutOfRangeException(nameof(address), "Bit index must be between 0 and 15 in address '" + address + "'.");
            }
        }
    }
}
