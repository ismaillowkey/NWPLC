using System;
using System.Text.RegularExpressions;
using MemoryArea = NetToMachineExpertBasic.Core.MachineExpertSimulatorEngine.MemoryArea;

namespace NetToMachineExpertBasic.Core;

internal readonly struct PlcAddress
{
    internal MemoryArea Area { get; }
    internal int Index { get; }
    internal int Bit { get; }
    internal bool IsBit => Area != MemoryArea.MW || Bit >= 0;
    internal PlcAddress(MemoryArea area, int index, int bit) { Area = area; Index = index; Bit = bit; }
    private static readonly Regex Pattern = new Regex(@"^%?(?:(M)(\d+)|(MW)(\d+)(?::X(\d+))?|(I|Q)0\.(\d+))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    internal static bool TryParse(string value, out PlcAddress address)
    {
        address = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        Match match = Pattern.Match(value.Trim());
        if (!match.Success) return false;
        if (match.Groups[1].Success && int.TryParse(match.Groups[2].Value, out int m))
        {
            address = new PlcAddress(MemoryArea.M, m, -1); return m <= 65535;
        }
        if (match.Groups[3].Success && int.TryParse(match.Groups[4].Value, out int mw))
        {
            int bit = -1;
            if (match.Groups[5].Success && (!int.TryParse(match.Groups[5].Value, out bit) || bit > 15)) return false;
            address = new PlcAddress(MemoryArea.MW, mw, bit); return mw <= 65535;
        }
        if (int.TryParse(match.Groups[7].Value, out int io))
        {
            MemoryArea area = MemoryArea.I;
            if (match.Groups[6].Value.Equals("Q", StringComparison.OrdinalIgnoreCase)) area = MemoryArea.Q;
            address = new PlcAddress(area, io, -1); return io < 40;
        }
        return false;
    }
}
