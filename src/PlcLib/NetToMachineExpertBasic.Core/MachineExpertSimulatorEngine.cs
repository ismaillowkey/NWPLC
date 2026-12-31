#nullable enable
using System;
using System.IO;
using System.Diagnostics;

namespace NetToMachineExpertBasic.Core;

public sealed class MachineExpertSimulatorEngine : IMachineExpertSimulatorEngine
{
    public enum MemoryArea { M, MW, I, Q }
    public string DetectedCpuType => "M221 Simulator";
    private readonly object _gate = new();
    private NativeProcessMemory? _memory;
    private Process? _process;
    private SimulatorProfile? _profile;
    private ulong _moduleBase;
    private string _modulePath = "";
    public string LastError { get; private set; } = "Simulator is not connected.";
    public int ProcessId => _process?.Id ?? 0;
    public string SimulatorVersion => _profile?.Version ?? "";
    public string ProcessPath => _modulePath;
    public int MemoryBitCount { get; private set; }
    public int MemoryWordCount { get; private set; }

    public bool IsConnected
    {
        get { lock (_gate) { return _memory != null && _process != null && !_process.HasExited; } }
    }

    public bool Attach()
    {
        lock (_gate)
        {
            try
            {
                if (IsConnected) { RefreshLayout(); return true; }
                Detach();
                Process[] candidates = Process.GetProcessesByName("M2xxBasicSIM");
                if (candidates.Length != 1)
                {
                    foreach (Process item in candidates) item.Dispose();
                    throw new InvalidOperationException("Start exactly one M221 simulator from Machine Expert - Basic, then connect again.");
                }
                _process = candidates[0];
                ProcessModule module = _process.MainModule ?? throw new InvalidOperationException("Cannot inspect simulator module.");
                _modulePath = module.FileName;
                _profile = SimulatorProfile.Load(_modulePath);
                _moduleBase = unchecked((uint)module.BaseAddress.ToInt32());
                _memory = new NativeProcessMemory(_process.Id);
                RefreshLayout();
                LastError = "";
                return true;
            }
            catch (Exception error) { Detach(); LastError = error.Message; return false; }
        }
    }

    internal MachineExpertSimulatorEngine(int processId, ulong moduleBase, SimulatorProfile profile)
    {
        _process = Process.GetProcessById(processId);
        _moduleBase = moduleBase;
        _profile = profile;
        _memory = new NativeProcessMemory(processId);
        RefreshLayout();
    }

    public MachineExpertSimulatorEngine() { }

    private ulong InternalBase => _moduleBase + _profile!.InternalRva;
    private ulong ExternalBase => _moduleBase + _profile!.ExternalRva;
    private uint Read32(ulong address) => BitConverter.ToUInt32(_memory!.Read(address, 4), 0);
    private ushort Read16(ulong address) => BitConverter.ToUInt16(_memory!.Read(address, 2), 0);

    private bool IsDataRange(ulong address, int length)
    {
        if (length <= 0) return false;
        ulong end = address + (uint)length;
        return (address >= InternalBase && end <= InternalBase + SimulatorProfile.InternalSize)
            || (address >= ExternalBase && end <= ExternalBase + SimulatorProfile.ExternalSize);
    }

    private void ValidateRange(ulong address, int length)
    {
        if (!IsDataRange(address, length)) throw new InvalidDataException("Simulator data pointer is outside the validated memory regions.");
    }

    private (ulong M, ulong MW) RefreshLayout()
    {
        if (!IsConnected) throw new InvalidOperationException("Simulator is not connected.");
        byte[] descriptor = _memory!.Read(InternalBase + SimulatorProfile.MPointerOffset, 12);
        uint m = BitConverter.ToUInt32(descriptor, 0);
        MemoryBitCount = BitConverter.ToUInt16(descriptor, 4);
        MemoryWordCount = BitConverter.ToUInt16(descriptor, 6);
        uint mw = BitConverter.ToUInt32(descriptor, 8);
        if (MemoryBitCount == 0 && MemoryWordCount == 0)
        {
            // A valid input/output-only project may allocate no M or MW objects.
            uint ioTable = Read32(InternalBase + SimulatorProfile.IoTablePointerOffset);
            if (!IsDataRange(ioTable, 40)) throw new InvalidOperationException("Simulator project memory is not initialized.");
        }
        if (MemoryBitCount > 0) ValidateRange(m, (MemoryBitCount + 7) / 8);
        if (MemoryWordCount > 0) ValidateRange(mw, MemoryWordCount * 2);
        return (m, mw);
    }

    private (ulong Address, byte Mask) ResolveBit(PlcAddress address)
    {
        var layout = RefreshLayout();
        if (address.Area == MemoryArea.M)
        {
            if (address.Index >= MemoryBitCount) throw new ArgumentOutOfRangeException(nameof(address), "%M address is outside the configured allocation.");
            return (layout.M + (uint)(address.Index / 8), (byte)(1 << (address.Index % 8)));
        }
        if (address.Area == MemoryArea.MW && address.Bit >= 0)
        {
            if (address.Index >= MemoryWordCount) throw new ArgumentOutOfRangeException(nameof(address), "%MW address is outside the configured allocation.");
            return (layout.MW + (uint)(address.Index * 2 + address.Bit / 8), (byte)(1 << (address.Bit % 8)));
        }
        if (address.Area != MemoryArea.I && address.Area != MemoryArea.Q) throw new ArgumentException("A bit address is required.");
        uint table = Read32(InternalBase + SimulatorProfile.IoTablePointerOffset);
        ValidateRange(table, 40);
        int configurationOffset = 8;
        int runtimeOffset = 12;
        int countOffset = 8;
        if (address.Area == MemoryArea.Q) { configurationOffset = 32; runtimeOffset = 36; countOffset = 2; }
        uint configuration = Read32(table + (uint)configurationOffset);
        ValidateRange(configuration, countOffset + 1);
        int count = _memory!.Read(configuration + (uint)countOffset, 1)[0];
        if (address.Index >= count) throw new ArgumentOutOfRangeException(nameof(address), "I/O address is outside the configured CPU allocation.");
        uint runtime = Read32(table + (uint)runtimeOffset);
        int byteOffset = address.Index / 8;
        // Runtime structures have a gap between CPU base I/O and the extra I/O on 40-point CPUs.
        if (address.Area == MemoryArea.I && address.Index >= 24) byteOffset = 18 + (address.Index - 24) / 8;
        if (address.Area == MemoryArea.Q && address.Index >= 16) byteOffset = 8 + (address.Index - 16) / 8;
        ValidateRange(runtime, byteOffset + 1);
        return (runtime + (uint)byteOffset, (byte)(1 << (address.Index % 8)));
    }

    private static string BitAddress(MemoryArea area, int word, int bit)
    {
        if (word < 0 || bit < 0 || bit > 15) throw new ArgumentOutOfRangeException(nameof(bit));
        int index = checked(word * 16 + bit);
        if (area == MemoryArea.I) return "%I0." + index;
        if (area == MemoryArea.Q) return "%Q0." + index;
        if (area == MemoryArea.M) return "%M" + index;
        return "%MW" + word + ":X" + bit;
    }
    public bool? ReadBit(MemoryArea area, int word, int bit)
    {
        try { return ReadBit(BitAddress(area, word, bit)); }
        catch (Exception error) { LastError = error.Message; return null; }
    }
    public bool WriteBit(MemoryArea area, int word, int bit, bool value)
    {
        try { return WriteBit(BitAddress(area, word, bit), value); }
        catch (Exception error) { LastError = error.Message; return false; }
    }
    private int CpuIoCount(MemoryArea area)
    {
        RefreshLayout();
        uint table = Read32(InternalBase + SimulatorProfile.IoTablePointerOffset);
        ValidateRange(table, 40);
        int pointerOffset = 8;
        int countOffset = 8;
        if (area == MemoryArea.Q) { pointerOffset = 32; countOffset = 2; }
        uint configuration = Read32(table + (uint)pointerOffset);
        ValidateRange(configuration, countOffset + 1);
        int count = _memory!.Read(configuration + (uint)countOffset, 1)[0];
        if (count > 40) throw new InvalidDataException("Unexpected CPU I/O count.");
        return count;
    }
    private ushort? ReadDigitalWord(MemoryArea area, int word)
    {
        lock (_gate)
        {
            try
            {
                int count;
                if (area == MemoryArea.M) { RefreshLayout(); count = MemoryBitCount; }
                else count = CpuIoCount(area);
                int start = checked(word * 16);
                if (word < 0 || start >= count) throw new ArgumentOutOfRangeException(nameof(word));
                int available = Math.Min(16, count - start);
                ushort value = 0;
                for (int bit = 0; bit < available; bit++)
                {
                    var location = ResolveBit(new PlcAddress(area, start + bit, -1));
                    if ((_memory!.Read(location.Address, 1)[0] & location.Mask) != 0) value |= (ushort)(1 << bit);
                }
                LastError = ""; return value;
            }
            catch (Exception error) { LastError = error.Message; return null; }
        }
    }
    private bool WriteDigitalWord(MemoryArea area, int word, ushort value)
    {
        lock (_gate)
        {
            try
            {
                int count;
                if (area == MemoryArea.M) { RefreshLayout(); count = MemoryBitCount; }
                else count = CpuIoCount(area);
                int start = checked(word * 16);
                if (word < 0 || start >= count) throw new ArgumentOutOfRangeException(nameof(word));
                int available = Math.Min(16, count - start);
                if (area == MemoryArea.I) ManagedInputWriter.WriteWord(ProcessId, _modulePath, word, value, _memory!);
                else
                {
                    for (int bit = 0; bit < available; bit++)
                        if (!WriteBit(area, word, bit, (value & (1 << bit)) != 0)) return false;
                }
                LastError = ""; return true;
            }
            catch (Exception error) { LastError = error.Message; return false; }
        }
    }

    public bool? ReadBit(string address)
    {
        lock (_gate)
        {
            try
            {
                if (!PlcAddress.TryParse(address, out var parsed) || !parsed.IsBit) throw new ArgumentException("Invalid bit address.");
                var bit = ResolveBit(parsed);
                bool result = (_memory!.Read(bit.Address, 1)[0] & bit.Mask) != 0;
                LastError = "";
                return result;
            }
            catch (Exception error) { LastError = error.Message; return null; }
        }
    }

    public bool WriteBit(string address, bool value)
    {
        lock (_gate)
        {
            try
            {
                if (!PlcAddress.TryParse(address, out var parsed) || !parsed.IsBit) throw new ArgumentException("Invalid bit address.");
                var bit = ResolveBit(parsed);
                if (parsed.Area == MemoryArea.I)
                {
                    ManagedInputWriter.Write(ProcessId, _modulePath, parsed.Index, value, _memory!);
                }
                else
                {
                    byte current = _memory!.Read(bit.Address, 1)[0];
                    if (value) current |= bit.Mask;
                    else current &= (byte)~bit.Mask;
                    _memory.Write(bit.Address, new[] { current });
                }
                LastError = "";
                return true;
            }
            catch (Exception error) { LastError = error.Message; return false; }
        }
    }


    public bool[]? ReadBits(int index, int count)
    {
        lock (_gate)
        {
            try
            {
                var layout = RefreshLayout();
                if (index < 0 || count <= 0 || (long)index + count > MemoryBitCount)
                    throw new ArgumentOutOfRangeException(nameof(index), "Bit range is outside the configured allocation.");
                int firstByte = index / 8;
                int bitOffset = index % 8;
                byte[] bytes = _memory!.Read(layout.M + (uint)firstByte, (bitOffset + count + 7) / 8);
                bool[] values = new bool[count];
                for (int i = 0; i < count; i++) values[i] = (bytes[(bitOffset + i) / 8] & (1 << ((bitOffset + i) % 8))) != 0;
                LastError = "";
                return values;
            }
            catch (Exception error) { LastError = error.Message; return null; }
        }
    }

    public bool WriteBits(int index, bool[] values)
    {
        lock (_gate)
        {
            try
            {
                var layout = RefreshLayout();
                if (index < 0 || values.Length == 0 || (long)index + values.Length > MemoryBitCount)
                    throw new ArgumentOutOfRangeException(nameof(index), "Bit range is outside the configured allocation.");
                int firstByte = index / 8;
                int bitOffset = index % 8;
                byte[] bytes = _memory!.Read(layout.M + (uint)firstByte, (bitOffset + values.Length + 7) / 8);
                for (int i = 0; i < values.Length; i++)
                {
                    int offset = bitOffset + i;
                    byte mask = (byte)(1 << (offset % 8));
                    if (values[i]) bytes[offset / 8] |= mask;
                    else bytes[offset / 8] &= (byte)~mask;
                }
                _memory.Write(layout.M + (uint)firstByte, bytes);
                LastError = "";
                return true;
            }
            catch (Exception error) { LastError = error.Message; return false; }
        }
    }

    public byte[]? ReadBytes(MemoryArea area, int index, int byteCount)
    {
        lock (_gate)
        {
            try
            {
                var layout = RefreshLayout();
                if (area != MemoryArea.MW || index < 0 || byteCount <= 0 || (long)index * 2 + byteCount > MemoryWordCount * 2L)
                    throw new ArgumentOutOfRangeException(nameof(index), "Word range is outside the configured allocation.");
                byte[] data = _memory!.Read(layout.MW + (uint)(index * 2), byteCount);
                LastError = "";
                return data;
            }
            catch (Exception error) { LastError = error.Message; return null; }
        }
    }

    public bool WriteBytes(MemoryArea area, int index, byte[] data)
    {
        lock (_gate)
        {
            try
            {
                var layout = RefreshLayout();
                if (area != MemoryArea.MW || index < 0 || data.Length == 0 || (long)index * 2 + data.Length > MemoryWordCount * 2L)
                    throw new ArgumentOutOfRangeException(nameof(index), "Word range is outside the configured allocation.");
                _memory!.Write(layout.MW + (uint)(index * 2), data);
                LastError = "";
                return true;
            }
            catch (Exception error) { LastError = error.Message; return false; }
        }
    }

    public ushort? ReadWord(string address)
    {
        if (!PlcAddress.TryParse(address, out var parsed) || parsed.IsBit) return null;
        return ReadWord(parsed.Area, parsed.Index);
    }
    public ushort? ReadWord(MemoryArea area, int index)
    {
        if (area != MemoryArea.MW) return ReadDigitalWord(area, index);
        byte[]? data = ReadBytes(area, index, 2);
        if (data == null) return null;
        return BitConverter.ToUInt16(data, 0);
    }
    public bool WriteWord(string address, ushort value)
    {
        if (!PlcAddress.TryParse(address, out var parsed) || parsed.IsBit) return false;
        return WriteWord(parsed.Area, parsed.Index, value);
    }
    public bool WriteWord(MemoryArea area, int index, ushort value)
    {
        if (area != MemoryArea.MW) return WriteDigitalWord(area, index, value);
        return WriteBytes(area, index, BitConverter.GetBytes(value));
    }
    public static bool IsBitAddress(string address) => PlcAddress.TryParse(address, out var parsed) && parsed.IsBit;
    public static bool TryParseAddress(string value, out MemoryArea area, out int index, out int bit)
    {
        bool valid = PlcAddress.TryParse(value, out var parsed);
        area = parsed.Area; index = parsed.Index; bit = parsed.Bit;
        if (valid && parsed.Area != MemoryArea.MW) { index = parsed.Index / 16; bit = parsed.Index % 16; }
        return valid;
    }
    public void Detach()
    {
        lock (_gate)
        {
            _memory?.Dispose(); _memory = null;
            _process?.Dispose(); _process = null;
            _profile = null; _moduleBase = 0; _modulePath = "";
            MemoryBitCount = 0; MemoryWordCount = 0;
        }
    }
    public void Dispose() => Detach();
}
