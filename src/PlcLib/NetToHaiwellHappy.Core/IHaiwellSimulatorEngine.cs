using System;

namespace NetToHaiwellHappy.Core
{
    /// <summary>
    /// Interface for connecting to and accessing live memory of the HaiwellHappy PLC simulator.
    /// </summary>
    public interface IHaiwellSimulatorEngine : IDisposable
    {
        bool IsConnected { get; }
        int ProcessId { get; }
        string ProcessPath { get; }
        string DetectedCpuType { get; }
        int MaxAddressLimit { get; }

        bool Attach();
        void Detach();

        bool? ReadBit(string address);
        bool? ReadBit(HaiwellSimulatorEngine.MemoryArea area, int index, int bitInWord = -1);
        bool WriteBit(string address, bool value);
        bool WriteBit(HaiwellSimulatorEngine.MemoryArea area, int index, bool value, int bitInWord = -1);

        ushort? ReadWord(string address);
        ushort? ReadWord(HaiwellSimulatorEngine.MemoryArea area, int index);
        bool WriteWord(string address, ushort value);
        bool WriteWord(HaiwellSimulatorEngine.MemoryArea area, int index, ushort value);

        bool? ReadRawBit(int haiwellAddress);
        bool WriteRawBit(int haiwellAddress, bool value);
        ushort? ReadRawWord(int haiwellAddress);
        bool WriteRawWord(int haiwellAddress, ushort value);

        ushort[]? ReadRawWords(int startHaiwellAddress, int count);
        bool WriteRawWords(int startHaiwellAddress, ushort[] values);
    }
}
