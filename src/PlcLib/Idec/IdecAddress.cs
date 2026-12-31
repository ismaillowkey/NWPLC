using System;
using System.Globalization;

namespace NWPLC.PlcLib.Idec
{
    /// <summary>
    /// Representation of a parsed and validated IDEC PLC memory address.
    /// Supports Slave/Station ID prefixes such as "2#D100" or "s=2;D100".
    /// </summary>
    public class IdecAddress
    {
        /// <summary>
        /// Original address string entered by the user (e.g. "D100", "I0", "D100.5").
        /// </summary>
        public string RawAddress { get; set; } = string.Empty;

        /// <summary>
        /// IDEC memory area or device type (D, M, I, Q, T, C, etc.).
        /// </summary>
        public IdecDeviceType DeviceType { get; set; }

        /// <summary>
        /// Address index number in decimal form.
        /// </summary>
        public int AddressNumber { get; set; }

        /// <summary>
        /// Specific bit index for D_Bit (e.g. D100.5 has BitIndex = 5).
        /// Value is -1 if not a bit-within-word address.
        /// </summary>
        public int BitIndex { get; set; } = -1;

        /// <summary>
        /// Indicates whether this address is a bit type (I, Q, M, R, T, C, D_Bit).
        /// </summary>
        public bool IsBit { get; set; }

        /// <summary>
        /// IDEC Maintenance protocol character code (e.g. 'D', 'M', 'X', 'Y', etc.).
        /// </summary>
        public string ProtocolCode { get; set; } = string.Empty;

        /// <summary>
        /// Optional Station / Slave ID override if included in address string (e.g., "2#D100").
        /// </summary>
        public byte? StationIdOverride { get; set; }

        /// <summary>
        /// Parses an IDEC PLC address string according to the active PLC model.
        /// </summary>
        public static IdecAddress Parse(string addressString, IdecPlcModel model = IdecPlcModel.FC6A)
        {
            if (string.IsNullOrWhiteSpace(addressString))
            {
                throw new ArgumentException("The IDEC PLC address must not be empty or null.", nameof(addressString));
            }

            string raw = addressString.Trim().ToUpperInvariant();
            byte? customStation = null;

            // 1. Check prefix "S=2;D100"
            if (raw.StartsWith("S="))
            {
                int semiIdx = raw.IndexOf(';');
                if (semiIdx > 2)
                {
                    string stnPart = raw.Substring(2, semiIdx - 2).Trim();
                    byte stn;
                    if (byte.TryParse(stnPart, out stn))
                    {
                        customStation = stn;
                        raw = raw.Substring(semiIdx + 1).Trim();
                    }
                }
            }

            // 2. Check prefix "2#D100"
            int hashIdx = raw.IndexOf('#');
            if (hashIdx >= 0)
            {
                string stnPart = raw.Substring(0, hashIdx).Trim();
                byte stn;
                if (byte.TryParse(stnPart, out stn))
                {
                    customStation = stn;
                    raw = raw.Substring(hashIdx + 1).Trim();
                }
                else
                {
                    throw new FormatException("Invalid station ID before '#': " + stnPart);
                }
            }

            IdecAddress address = new IdecAddress();
            address.RawAddress = raw;
            address.StationIdOverride = customStation;

            // 1. Check whether address is a bit-within-word register, e.g. D100.5
            if (raw.StartsWith("D") && raw.Contains("."))
            {
                string[] parts = raw.Split('.');
                if (parts.Length != 2)
                {
                    throw new FormatException("Invalid register bit format: " + raw + ". Use D{number}.{bit}, for example D100.5");
                }

                string regNumberStr = parts[0].Substring(1);
                int regNumber;
                if (!int.TryParse(regNumberStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out regNumber))
                {
                    throw new FormatException("Invalid register number in address: " + raw);
                }

                int bitIndex;
                if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out bitIndex))
                {
                    throw new FormatException("Invalid bit number in address: " + raw);
                }

                if (bitIndex < 0 || bitIndex > 15)
                {
                    throw new ArgumentOutOfRangeException(nameof(addressString), "The register bit index must be between 0 and 15. Received: " + bitIndex);
                }

                address.DeviceType = IdecDeviceType.DataRegisterBit;
                address.AddressNumber = regNumber;
                address.BitIndex = bitIndex;
                address.IsBit = true;
                address.ProtocolCode = "D";

                ValidateAddressRange(address, model);
                return address;
            }

            // 2. Check Timer Preset (TP) and Timer Current (TC)
            if (raw.StartsWith("TP"))
            {
                address.DeviceType = IdecDeviceType.TimerPreset;
                address.AddressNumber = ParseInt(raw.Substring(2), raw);
                address.IsBit = false;
                address.ProtocolCode = "T";
                ValidateAddressRange(address, model);
                return address;
            }

            if (raw.StartsWith("TC"))
            {
                address.DeviceType = IdecDeviceType.TimerCurrent;
                address.AddressNumber = ParseInt(raw.Substring(2), raw);
                address.IsBit = false;
                address.ProtocolCode = "T";
                ValidateAddressRange(address, model);
                return address;
            }

            // 3. Check Counter Preset (CP) and Counter Current (CC)
            if (raw.StartsWith("CP"))
            {
                address.DeviceType = IdecDeviceType.CounterPreset;
                address.AddressNumber = ParseInt(raw.Substring(2), raw);
                address.IsBit = false;
                address.ProtocolCode = "C";
                ValidateAddressRange(address, model);
                return address;
            }

            if (raw.StartsWith("CC"))
            {
                address.DeviceType = IdecDeviceType.CounterCurrent;
                address.AddressNumber = ParseInt(raw.Substring(2), raw);
                address.IsBit = false;
                address.ProtocolCode = "C";
                ValidateAddressRange(address, model);
                return address;
            }

            // 4. Check Input Relay (I or X) - Byte/group + bit 0..7 notation or Dot-Notation (I0.0)
            if (raw.StartsWith("I") || raw.StartsWith("X"))
            {
                address.DeviceType = IdecDeviceType.Input;
                address.IsBit = true;
                address.ProtocolCode = "X";

                string numberPart = raw.Substring(1);
                if (numberPart.Contains("."))
                {
                    address.AddressNumber = ParseDotByteBit(numberPart, raw, "input relay", "I0.0");
                }
                else
                {
                    address.AddressNumber = ParseGroupBit(numberPart, raw);
                }

                ValidateAddressRange(address, model);
                return address;
            }

            // 5. Check Output Relay (Q or Y) - Byte/group + bit 0..7 notation or Dot-Notation (Q0.0)
            if (raw.StartsWith("Q") || raw.StartsWith("Y"))
            {
                address.DeviceType = IdecDeviceType.Output;
                address.IsBit = true;
                address.ProtocolCode = "Y";

                string numberPart = raw.Substring(1);
                if (numberPart.Contains("."))
                {
                    address.AddressNumber = ParseDotByteBit(numberPart, raw, "output relay", "Q0.0");
                }
                else
                {
                    address.AddressNumber = ParseGroupBit(numberPart, raw);
                }

                ValidateAddressRange(address, model);
                return address;
            }

            // 6. Check Internal Relay (M) - Byte/group + bit 0..7 notation or Dot-Notation (M0.0)
            if (raw.StartsWith("M"))
            {
                address.DeviceType = IdecDeviceType.InternalRelay;
                address.IsBit = true;
                address.ProtocolCode = "M";

                string numberPart = raw.Substring(1);
                if (numberPart.Contains("."))
                {
                    address.AddressNumber = ParseDotByteBit(numberPart, raw, "internal relay", "M0.0");
                }
                else
                {
                    address.AddressNumber = ParseGroupBit(numberPart, raw);
                }

                ValidateAddressRange(address, model);
                return address;
            }

            // 7. Cek Shift Register (R)
            if (raw.StartsWith("R"))
            {
                address.DeviceType = IdecDeviceType.ShiftRegister;
                address.AddressNumber = ParseInt(raw.Substring(1), raw);
                address.IsBit = true;
                address.ProtocolCode = "R";
                ValidateAddressRange(address, model);
                return address;
            }

            // 8. Cek Kontak Timer (T)
            if (raw.StartsWith("T"))
            {
                address.DeviceType = IdecDeviceType.TimerContact;
                address.AddressNumber = ParseInt(raw.Substring(1), raw);
                address.IsBit = true;
                address.ProtocolCode = "T";
                ValidateAddressRange(address, model);
                return address;
            }

            // 9. Cek Kontak Counter (C)
            if (raw.StartsWith("C"))
            {
                address.DeviceType = IdecDeviceType.CounterContact;
                address.AddressNumber = ParseInt(raw.Substring(1), raw);
                address.IsBit = true;
                address.ProtocolCode = "C";
                ValidateAddressRange(address, model);
                return address;
            }

            // 10. Cek Data Register (D)
            if (raw.StartsWith("D"))
            {
                address.DeviceType = IdecDeviceType.DataRegister;
                address.AddressNumber = ParseInt(raw.Substring(1), raw);
                address.IsBit = false;
                address.ProtocolCode = "D";
                ValidateAddressRange(address, model);
                return address;
            }

            throw new FormatException("Unrecognized IDEC address format: " + raw + ". Supported symbols: I, Q, M, R, T, TP, TC, C, CP, CC, D.");
        }

        private static void ValidateAddressRange(IdecAddress addr, IdecPlcModel model)
        {
            if (model == IdecPlcModel.FC6A)
            {
                if (addr.DeviceType == IdecDeviceType.DataRegister || addr.DeviceType == IdecDeviceType.DataRegisterBit)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 55999)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "D register address on FC6A must be in the range D0 - D55999. Received: " + addr.AddressNumber);
                    }
                }
                else if (addr.DeviceType == IdecDeviceType.InternalRelay)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 8000)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "M relay address on FC6A must be in the range M0 - M8000. Received: " + addr.AddressNumber);
                    }
                }
                else if (addr.DeviceType == IdecDeviceType.TimerContact || addr.DeviceType == IdecDeviceType.TimerCurrent || addr.DeviceType == IdecDeviceType.TimerPreset)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 1023)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "Timer address on FC6A must be in the range 0 - 1023. Received: " + addr.AddressNumber);
                    }
                }
                else if (addr.DeviceType == IdecDeviceType.CounterContact || addr.DeviceType == IdecDeviceType.CounterCurrent || addr.DeviceType == IdecDeviceType.CounterPreset)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 511)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "Counter address on FC6A must be in the range 0 - 511. Received: " + addr.AddressNumber);
                    }
                }
            }
            else if (model == IdecPlcModel.MicroSmart)
            {
                if (addr.DeviceType == IdecDeviceType.DataRegister || addr.DeviceType == IdecDeviceType.DataRegisterBit)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 8199)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "D register address on MicroSmart must be in the range D0 - D8199. Received: " + addr.AddressNumber);
                    }
                }
                else if (addr.DeviceType == IdecDeviceType.InternalRelay)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 2047)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "M relay address on MicroSmart must be in the range M0 - M2047. Received: " + addr.AddressNumber);
                    }
                }
                else if (addr.DeviceType == IdecDeviceType.TimerContact || addr.DeviceType == IdecDeviceType.TimerCurrent || addr.DeviceType == IdecDeviceType.TimerPreset)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 255)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "Timer address on MicroSmart must be in the range 0 - 255. Received: " + addr.AddressNumber);
                    }
                }
                else if (addr.DeviceType == IdecDeviceType.CounterContact || addr.DeviceType == IdecDeviceType.CounterCurrent || addr.DeviceType == IdecDeviceType.CounterPreset)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 255)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "Counter address on MicroSmart must be in the range 0 - 255. Received: " + addr.AddressNumber);
                    }
                }
            }
            else if (model == IdecPlcModel.Micro)
            {
                if (addr.DeviceType == IdecDeviceType.DataRegister || addr.DeviceType == IdecDeviceType.DataRegisterBit)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 999)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "D register address on Micro must be in the range D0 - D999. Received: " + addr.AddressNumber);
                    }
                }
                else if (addr.DeviceType == IdecDeviceType.InternalRelay)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 999)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "M relay address on Micro must be in the range M0 - M999. Received: " + addr.AddressNumber);
                    }
                }
                else if (addr.DeviceType == IdecDeviceType.TimerContact || addr.DeviceType == IdecDeviceType.TimerCurrent || addr.DeviceType == IdecDeviceType.TimerPreset)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 99)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "Timer address on Micro must be in the range 0 - 99. Received: " + addr.AddressNumber);
                    }
                }
                else if (addr.DeviceType == IdecDeviceType.CounterContact || addr.DeviceType == IdecDeviceType.CounterCurrent || addr.DeviceType == IdecDeviceType.CounterPreset)
                {
                    if (addr.AddressNumber < 0 || addr.AddressNumber > 99)
                    {
                        throw new ArgumentOutOfRangeException(nameof(addr.AddressNumber), "Counter address on Micro must be in the range 0 - 99. Received: " + addr.AddressNumber);
                    }
                }
            }
        }

        private static int ParseInt(string str, string raw)
        {
            int val;
            if (!int.TryParse(str, NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
            {
                throw new FormatException("Invalid decimal address number in: " + raw);
            }
            return val;
        }

        private static int ParseDotByteBit(string numberPart, string raw, string deviceLabel, string example)
        {
            string[] parts = numberPart.Split('.');
            if (parts.Length != 2)
            {
                throw new FormatException("Invalid " + deviceLabel + " format: " + raw + ". Use {device}{byte}.{bit}, for example " + example);
            }

            int byteIndex = ParseInt(parts[0], raw);
            int bitIndex = ParseInt(parts[1], raw);
            if (byteIndex < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(numberPart), "The " + deviceLabel + " byte index cannot be negative. Received: " + byteIndex);
            }

            if (bitIndex < 0 || bitIndex > 7)
            {
                throw new ArgumentOutOfRangeException(nameof(numberPart), "The " + deviceLabel + " bit index must be between 0 and 7. Received: " + bitIndex);
            }

            return (byteIndex * 8) + bitIndex;
        }

        /// <summary>
        /// Parses an IDEC I/Q/M bit address where higher digits are a decimal byte/group index
        /// and the last digit is the bit position (0..7 only; digits 8 and 9 do not exist).
        /// Returns the linear 0-based bit index.
        /// </summary>
        private static int ParseGroupBit(string numberPart, string raw)
        {
            if (string.IsNullOrEmpty(numberPart))
            {
                throw new FormatException("Invalid IDEC bit address: " + raw + ".");
            }

            for (int i = 0; i < numberPart.Length; i++)
            {
                char ch = numberPart[i];
                if (ch < '0' || ch > '9')
                {
                    throw new FormatException("Invalid IDEC bit address: " + raw + ". Expected digits only with the last digit between 0 and 7.");
                }
            }

            char lastChar = numberPart[numberPart.Length - 1];
            int bitIndex = lastChar - '0';
            if (bitIndex < 0 || bitIndex > 7)
            {
                throw new FormatException("Invalid IDEC bit address: " + raw + ". Bit digit (last digit) must be between 0 and 7.");
            }

            int groupIndex = 0;
            if (numberPart.Length > 1)
            {
                string groupText = numberPart.Substring(0, numberPart.Length - 1);
                if (!int.TryParse(groupText, NumberStyles.Integer, CultureInfo.InvariantCulture, out groupIndex) || groupIndex < 0)
                {
                    throw new FormatException("Invalid IDEC bit group index in: " + raw + ".");
                }
            }

            return (groupIndex * 8) + bitIndex;
        }

        /// <summary>
        /// Returns the string representation of the IDEC address.
        /// </summary>
        public override string ToString()
        {
            return RawAddress;
        }
    }
}
