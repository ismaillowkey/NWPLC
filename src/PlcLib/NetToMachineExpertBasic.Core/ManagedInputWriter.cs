#nullable enable
using System;
using System.IO;
using System.Linq;
using Microsoft.Diagnostics.Runtime;

namespace NetToMachineExpertBasic.Core;

internal static class ManagedInputWriter
{
    internal static void Write(int processId, string modulePath, int bit, bool value, NativeProcessMemory memory)
    {
        Mutate(processId, modulePath, bit, 1, value ? 1u : 0u, memory);
    }
    internal static void WriteWord(int processId, string modulePath, int word, ushort value, NativeProcessMemory memory)
    {
        Mutate(processId, modulePath, checked(word * 16), 16, value, memory);
    }
    private static void Mutate(int processId, string modulePath, int firstBit, int requestedCount, uint value, NativeProcessMemory memory)
    {
        // Resolve and write while suspended, so GC cannot move this managed input buffer.
        // Disposing DataTarget resumes the simulator; no remote thread or code patch is used.
        using DataTarget target = DataTarget.AttachToProcess(processId, suspend: true);
        if (target.ClrVersions.Length != 1) throw new InvalidOperationException("Could not identify the simulator CLR runtime.");
        using ClrRuntime runtime = target.ClrVersions[0].CreateRuntime();
        ClrModule? module = runtime.EnumerateModules().FirstOrDefault(m => string.Equals(m.Name, modulePath, StringComparison.OrdinalIgnoreCase));
        ClrStaticField? singleton = module?.GetTypeByName("DiscreteInput")?.GetStaticFieldByName("instance");
        if (singleton == null) throw new InvalidOperationException("Simulator input object is not available.");
        foreach (ClrAppDomain domain in runtime.AppDomains)
        {
            ClrObject instance = singleton.ReadObject(domain);
            if (instance.IsNull || !instance.IsValid) continue;
            ClrObject cpu = instance.ReadObjectField("cpu");
            if (cpu.IsNull || !cpu.IsValid || cpu.Type?.Name != "System.Collections.BitArray") continue;
            int length = cpu.ReadField<int>("m_length");
            if (firstBit < 0 || firstBit >= length) throw new ArgumentOutOfRangeException(nameof(firstBit), "Input is outside the configured CPU input count.");
            int count = Math.Min(requestedCount, length - firstBit);
            ClrObject storage = cpu.ReadObjectField("m_array");
            if (storage.Type?.Name != "System.Int32[]") throw new InvalidDataException("Unexpected input buffer type.");
            ClrArray array = storage.AsArray();
            int index = firstBit / 32;
            int shift = firstBit % 32;
            if (index >= array.Length || shift + count > 32) throw new InvalidDataException("Input buffer range is invalid.");
            ulong address = storage.Type.GetArrayElementAddress(storage.Address, index);
            uint current = BitConverter.ToUInt32(memory.Read(address, 4), 0);
            uint mask = ((1u << count) - 1u) << shift;
            current = (current & ~mask) | ((value << shift) & mask);
            memory.Write(address, BitConverter.GetBytes(current));
            return;
        }
        throw new InvalidOperationException("Simulator input buffer has not been initialized.");
    }
}
