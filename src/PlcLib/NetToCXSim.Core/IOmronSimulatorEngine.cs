using System;

namespace NetToCXSim.Core
{
    /// <summary>
    /// Interface for connecting to and accessing live memory of Omron CX-Simulator.
    /// </summary>
    public interface IOmronSimulatorEngine : IDisposable
    {
        bool IsConnected { get; }
        int ProcessId { get; }
        string ProcessPath { get; }
        string DetectedCpuType { get; }
        string MiscModuleName { get; }
        bool IsCs2Engine { get; }

        bool Attach();
        void Detach();

        bool? ReadBit(string address);
        bool? ReadBit(OmronSimulatorEngine.MemoryArea area, int word, int bit);
        bool WriteBit(string address, bool value);
        bool WriteBit(OmronSimulatorEngine.MemoryArea area, int word, int bit, bool value);

        ushort? ReadWord(string address);
        ushort? ReadWord(OmronSimulatorEngine.MemoryArea area, int word);
        bool WriteWord(string address, ushort value);
        bool WriteWord(OmronSimulatorEngine.MemoryArea area, int word, ushort value);

        byte[] ReadBytes(OmronSimulatorEngine.MemoryArea area, int wordOffset, int byteCount);
        bool WriteBytes(OmronSimulatorEngine.MemoryArea area, int wordOffset, byte[] data);

        int GetAreaOffset(OmronSimulatorEngine.MemoryArea area);
    }
}
