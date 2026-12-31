using System;
using System.Text.RegularExpressions;

namespace NWPLC.PlcLib.Schneider
{
    /// <summary>
    /// Address parser for Schneider Modicon M221 / M241 / M251 PLC memory objects.
    /// Supports IEC 61131-3 notation (%MW, %MD, %M, %MX, %I, %IX, %Q, %QX, %IW, %QW, %S, %SW, %KW, %X, %TM),
    /// standard Modbus 0x, 1x, 3x, 4x prefixes, and optional station prefixes ("2#%MW100" or "s=2;%MW100").
    /// </summary>
    public class SchneiderAddress
    {
        /// <summary>
        /// Gets or sets the target device memory type.
        /// </summary>
        public SchneiderDeviceType DeviceType { get; set; }

        /// <summary>
        /// Gets or sets the starting register or bit address number.
        /// </summary>
        public int AddressNumber { get; set; }

        /// <summary>
        /// Gets or sets the bit offset index (0 to 15) when addressing individual bits.
        /// </summary>
        public int BitIndex { get; set; } = 0;

        /// <summary>
        /// Gets or sets the optional station / unit ID override parsed from the address string.
        /// </summary>
        public byte? StationOverride { get; set; }

        /// <summary>
        /// Gets or sets the original raw address string input.
        /// </summary>
        public string RawAddress { get; set; } = string.Empty;

        /// <summary>
        /// Parses a Schneider address string into a structured <see cref="SchneiderAddress"/> instance.
        /// </summary>
        public static SchneiderAddress Parse(string address, SchneiderPlcModel model = SchneiderPlcModel.M221)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Schneider PLC address cannot be empty.", nameof(address));
            }

            string clean = address.Trim();
            SchneiderAddress result = new SchneiderAddress();
            result.RawAddress = address;

            // Optional HslCommunication style prefix: "s=2;%MW100"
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

            // Optional Weintek style prefix: "2#%MW100"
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

            // 1. Bit within Memory Word (%MW100.5 or %MW100:X5 or MW100.5)
            Match matchMwBit = Regex.Match(clean, @"^%?MW(\d+)(?:\.|\:X|\:)(\d+)$");
            if (matchMwBit.Success)
            {
                int regNum = int.Parse(matchMwBit.Groups[1].Value);
                int bitNum = int.Parse(matchMwBit.Groups[2].Value);
                if (bitNum < 0 || bitNum > 15)
                {
                    throw new ArgumentOutOfRangeException(nameof(address), "Memory word bit index (%MW_Bit) must be between 0 and 15.");
                }
                result.DeviceType = SchneiderDeviceType.MemoryWordBit;
                result.AddressNumber = regNum;
                result.BitIndex = bitNum;
                return result;
            }

            // 2. Double Word (%MD10 or MD10)
            Match matchMd = Regex.Match(clean, @"^%?MD(\d+)$");
            if (matchMd.Success)
            {
                result.DeviceType = SchneiderDeviceType.MemoryDouble;
                result.AddressNumber = int.Parse(matchMd.Groups[1].Value);
                return result;
            }

            // 3. Memory Word (%MW100 or MW100)
            Match matchMw = Regex.Match(clean, @"^%?MW(\d+)$");
            if (matchMw.Success)
            {
                result.DeviceType = SchneiderDeviceType.MemoryWord;
                result.AddressNumber = int.Parse(matchMw.Groups[1].Value);
                return result;
            }

            // 4. Memory Bit (%M100 or %MX100 or M100 or MX100)
            Match matchM = Regex.Match(clean, @"^%?M(?:X)?(\d+)$");
            if (matchM.Success)
            {
                result.DeviceType = SchneiderDeviceType.MemoryBit;
                result.AddressNumber = int.Parse(matchM.Groups[1].Value);
                return result;
            }

            // 5. System Word (%SW10 or SW10)
            Match matchSw = Regex.Match(clean, @"^%?SW(\d+)$");
            if (matchSw.Success)
            {
                result.DeviceType = SchneiderDeviceType.SystemWord;
                result.AddressNumber = int.Parse(matchSw.Groups[1].Value);
                return result;
            }

            // 6. System Bit (%S10 or S10)
            Match matchS = Regex.Match(clean, @"^%?S(\d+)$");
            if (matchS.Success)
            {
                result.DeviceType = SchneiderDeviceType.SystemBit;
                result.AddressNumber = int.Parse(matchS.Groups[1].Value);
                return result;
            }

            // 7. Constant Word (%KW10 or KW10)
            Match matchKw = Regex.Match(clean, @"^%?KW(\d+)$");
            if (matchKw.Success)
            {
                result.DeviceType = SchneiderDeviceType.ConstantWord;
                result.AddressNumber = int.Parse(matchKw.Groups[1].Value);
                return result;
            }

            // 8. Grafcet Step Activity Bit (%X10 or X10)
            Match matchX = Regex.Match(clean, @"^%?X(\d+)$");
            if (matchX.Success)
            {
                result.DeviceType = SchneiderDeviceType.GrafcetStep;
                result.AddressNumber = int.Parse(matchX.Groups[1].Value);
                return result;
            }

            // 9. Input Word (%IW0.0 or %IW10 or %IWS10)
            Match matchIw = Regex.Match(clean, @"^%?IWS?(\d+)(?:\.(\d+))?$");
            if (matchIw.Success)
            {
                result.DeviceType = SchneiderDeviceType.InputWord;
                if (!string.IsNullOrEmpty(matchIw.Groups[2].Value))
                {
                    int bay = int.Parse(matchIw.Groups[1].Value);
                    int channel = int.Parse(matchIw.Groups[2].Value);
                    result.AddressNumber = (bay * 10) + channel;
                }
                else
                {
                    result.AddressNumber = int.Parse(matchIw.Groups[1].Value);
                }
                return result;
            }

            // 10. Output Word (%QW0.0 or %QW10 or %QWS10)
            Match matchQw = Regex.Match(clean, @"^%?QWS?(\d+)(?:\.(\d+))?$");
            if (matchQw.Success)
            {
                result.DeviceType = SchneiderDeviceType.OutputWord;
                if (!string.IsNullOrEmpty(matchQw.Groups[2].Value))
                {
                    int bay = int.Parse(matchQw.Groups[1].Value);
                    int channel = int.Parse(matchQw.Groups[2].Value);
                    result.AddressNumber = (bay * 10) + channel;
                }
                else
                {
                    result.AddressNumber = int.Parse(matchQw.Groups[1].Value);
                }
                return result;
            }

            // M221 Modbus exposes internal bits, not the physical I/O image.
            if (model == SchneiderPlcModel.M221 && Regex.IsMatch(clean, @"^%?[IQ]X?\d+(?:\.\d+)?$"))
            {
                throw new FormatException("M221 Modbus cannot access physical inputs or outputs directly. Use a mapped %M bit.");
            }

            // 11. Discrete Input (%I0.0 or %IX0.0 or %I10)
            Match matchI = Regex.Match(clean, @"^%?I(?:X)?(\d+)(?:\.(\d+))?$");
            if (matchI.Success)
            {
                result.DeviceType = SchneiderDeviceType.DiscreteInput;
                if (!string.IsNullOrEmpty(matchI.Groups[2].Value))
                {
                    int byteIdx = int.Parse(matchI.Groups[1].Value);
                    int bitIdx = int.Parse(matchI.Groups[2].Value);
                    result.AddressNumber = (byteIdx * 8) + bitIdx;
                    result.BitIndex = bitIdx;
                }
                else
                {
                    result.AddressNumber = int.Parse(matchI.Groups[1].Value);
                }
                return result;
            }

            // 12. Discrete Output (%Q0.0 or %QX0.0 or %Q10)
            Match matchQ = Regex.Match(clean, @"^%?Q(?:X)?(\d+)(?:\.(\d+))?$");
            if (matchQ.Success)
            {
                result.DeviceType = SchneiderDeviceType.DiscreteOutput;
                if (!string.IsNullOrEmpty(matchQ.Groups[2].Value))
                {
                    int byteIdx = int.Parse(matchQ.Groups[1].Value);
                    int bitIdx = int.Parse(matchQ.Groups[2].Value);
                    result.AddressNumber = (byteIdx * 8) + bitIdx;
                    result.BitIndex = bitIdx;
                }
                else
                {
                    result.AddressNumber = int.Parse(matchQ.Groups[1].Value);
                }
                return result;
            }

            // 13. Timer Current / Preset / Output (%TM0.V, %TM0.P, %TM0.Q or %TM_V0, etc.)
            Match matchTmV = Regex.Match(clean, @"^(?:%?TM(\d+)\.V|%?TM_V(\d+))$");
            if (matchTmV.Success)
            {
                string numStr;
                if (!string.IsNullOrEmpty(matchTmV.Groups[1].Value))
                {
                    numStr = matchTmV.Groups[1].Value;
                }
                else
                {
                    numStr = matchTmV.Groups[2].Value;
                }
                result.DeviceType = SchneiderDeviceType.TimerCurrent;
                result.AddressNumber = int.Parse(numStr);
                return result;
            }

            Match matchTmP = Regex.Match(clean, @"^(?:%?TM(\d+)\.P|%?TM_P(\d+))$");
            if (matchTmP.Success)
            {
                string numStr;
                if (!string.IsNullOrEmpty(matchTmP.Groups[1].Value))
                {
                    numStr = matchTmP.Groups[1].Value;
                }
                else
                {
                    numStr = matchTmP.Groups[2].Value;
                }
                result.DeviceType = SchneiderDeviceType.TimerPreset;
                result.AddressNumber = int.Parse(numStr);
                return result;
            }

            Match matchTmQ = Regex.Match(clean, @"^(?:%?TM(\d+)\.Q|%?TM_Q(\d+))$");
            if (matchTmQ.Success)
            {
                string numStr;
                if (!string.IsNullOrEmpty(matchTmQ.Groups[1].Value))
                {
                    numStr = matchTmQ.Groups[1].Value;
                }
                else
                {
                    numStr = matchTmQ.Groups[2].Value;
                }
                result.DeviceType = SchneiderDeviceType.TimerOutput;
                result.AddressNumber = int.Parse(numStr);
                return result;
            }

            // 14. Standard Modbus 0x (Coil), 1x (Discrete Input), 3x (Input Register), 4x (Holding Register)
            if (clean.StartsWith("0X") || clean.StartsWith("0_"))
            {
                result.DeviceType = SchneiderDeviceType.ModbusCoil;
                result.AddressNumber = int.Parse(clean.Substring(2));
                return result;
            }
            if (clean.StartsWith("1X") || clean.StartsWith("1_"))
            {
                result.DeviceType = SchneiderDeviceType.ModbusDiscreteInput;
                result.AddressNumber = int.Parse(clean.Substring(2));
                return result;
            }
            if (clean.StartsWith("3X") || clean.StartsWith("3_"))
            {
                result.DeviceType = SchneiderDeviceType.ModbusInputRegister;
                result.AddressNumber = int.Parse(clean.Substring(2));
                return result;
            }
            if (clean.StartsWith("4X") || clean.StartsWith("4_"))
            {
                result.DeviceType = SchneiderDeviceType.ModbusHoldingRegister;
                result.AddressNumber = int.Parse(clean.Substring(2));
                return result;
            }

            // Default fallback if pure number: treated as Holding Register (%MW)
            int pureNumber;
            if (int.TryParse(clean, out pureNumber))
            {
                result.DeviceType = SchneiderDeviceType.MemoryWord;
                result.AddressNumber = pureNumber;
                return result;
            }

            throw new FormatException("Unrecognized Schneider Modicon PLC address format: '" + address + "'. Examples: %MW0, %M0, %I0.0, %Q0.0, %SW0, %KW0, %TM0.V.");
        }
    }
}
