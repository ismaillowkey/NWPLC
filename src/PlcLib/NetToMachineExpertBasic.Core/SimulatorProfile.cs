#nullable enable
using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace NetToMachineExpertBasic.Core;

public sealed class SimulatorProfile
{
    public uint InternalRva { get; }
    public uint ExternalRva { get; }
    public uint StateRva { get; }
    public uint ImageSize { get; }
    public string Version { get; }
    public SimulatorProfile(uint internalRva, uint externalRva, uint stateRva, uint imageSize, string version)
    {
        InternalRva = internalRva; ExternalRva = externalRva; StateRva = stateRva; ImageSize = imageSize; Version = version;
    }
    public const string SupportedSha256 = "E219336F7BF3B148452F73379F6D4942F17BB672E0C956868CAF8243F1DFA47A";
    public const int InternalSize = 131072;
    public const int ExternalSize = 524288;
    public const int MPointerOffset = 130912;
    public const int MCountOffset = 130916;
    public const int MWCountOffset = 130918;
    public const int MWPointerOffset = 130920;
    public const int IoTablePointerOffset = 130976;

    public static SimulatorProfile Load(string path)
    {
        using FileStream file = File.OpenRead(path);
        string hash;
        using (SHA256 sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        if (!hash.Equals(SupportedSha256, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("This simulator build has no validated memory profile. Expected M221 Simulator 1.14.1.00. Memory access has been refused.");
        file.Position = 0;
        using PEReader pe = new(file);
        if (pe.PEHeaders.CoffHeader.Machine != Machine.I386 || !pe.HasMetadata)
            throw new NotSupportedException("Expected the x86 M221 simulator with CLR metadata.");
        MetadataReader metadata = pe.GetMetadataReader();
        Dictionary<string, uint> fields = new(StringComparer.Ordinal);
        foreach (FieldDefinitionHandle handle in metadata.FieldDefinitions)
        {
            FieldDefinition field = metadata.GetFieldDefinition(handle);
            int rva = field.GetRelativeVirtualAddress();
            if (rva != 0) fields[metadata.GetString(field.Name)] = checked((uint)rva);
        }
        uint imageSize = checked((uint)pe.PEHeaders.PEHeader!.SizeOfImage);
        uint internalRva = fields["internMemVirtual"];
        uint externalRva = fields["externMemVirtual"];
        if ((ulong)internalRva + InternalSize > imageSize || (ulong)externalRva + ExternalSize > imageSize)
            throw new InvalidDataException("Simulator memory fields are outside the loaded image.");
        return new SimulatorProfile(internalRva, externalRva, fields["simulatorState"], imageSize, "1.14.1.00");
    }
}
