using System;

namespace NetToMachineExpertBasic.Core
{
    public interface IMachineExpertSimulatorEngine : IDisposable
    {
        bool IsConnected { get; }
        int ProcessId { get; }
        string ProcessPath { get; }
        string DetectedCpuType { get; }
        string LastError { get; }
        bool Attach();
        void Detach();
        bool? ReadBit(string address);
        bool? ReadBit(MachineExpertSimulatorEngine.MemoryArea area, int word, int bit);
        bool WriteBit(string address, bool value);
        bool WriteBit(MachineExpertSimulatorEngine.MemoryArea area, int word, int bit, bool value);
        ushort? ReadWord(string address);
        ushort? ReadWord(MachineExpertSimulatorEngine.MemoryArea area, int word);
        bool WriteWord(string address, ushort value);
        bool WriteWord(MachineExpertSimulatorEngine.MemoryArea area, int word, ushort value);
        byte[] ReadBytes(MachineExpertSimulatorEngine.MemoryArea area, int wordOffset, int byteCount);
        bool WriteBytes(MachineExpertSimulatorEngine.MemoryArea area, int wordOffset, byte[] data);
        bool[] ReadBits(int index, int count);
        bool WriteBits(int index, bool[] values);
    }
}
