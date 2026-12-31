using System;

namespace NetToIDECWindldr.Core
{
    /// <summary>
    /// Interface for connecting to and accessing live memory of the IDEC WindLDR PLC simulator.
    /// </summary>
    public interface IIdecSimulatorEngine : IDisposable
    {
        bool IsConnected { get; }
        bool IsSimulationActive { get; }
        int ProcessId { get; }
        string ProcessPath { get; }
        string DetectedCpuType { get; }
        string ActiveSendPipeName { get; }
        string ActiveReceivePipeName { get; }
        int OperandSize { get; }

        bool Attach();
        void Detach();

        bool? ReadBit(string address);
        bool? ReadBit(WindLdrSimulatorEngine.MemoryArea area, int index, int bitInWord = -1);
        bool WriteBit(string address, bool value);
        bool WriteBit(WindLdrSimulatorEngine.MemoryArea area, int index, bool value, int bitInWord = -1);

        ushort? ReadWord(string address);
        ushort? ReadWord(WindLdrSimulatorEngine.MemoryArea area, int index);
        bool WriteWord(string address, ushort value);
        bool WriteWord(WindLdrSimulatorEngine.MemoryArea area, int index, ushort value);

        bool[]? ReadBits(WindLdrSimulatorEngine.MemoryArea area, int startIndex, int count);
        ushort[]? ReadWords(WindLdrSimulatorEngine.MemoryArea area, int startIndex, int count);
        bool WriteWords(WindLdrSimulatorEngine.MemoryArea area, int startIndex, ushort[] values);
    }
}
