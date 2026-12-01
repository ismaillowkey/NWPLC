using System;
using System.Collections.Generic;
using NWPLC.PlcLib.Idec;

namespace NWPLC.PlcLibServer.Idec
{
    /// <summary>
    /// Memory area handled by the IDEC server (slave side).
    /// </summary>
    /// <remarks>
    /// The IDEC wire protocol only carries a single device letter, so the server cannot tell
    /// <c>TP</c> from <c>TC</c> and cannot tell <c>CP</c> from <c>CC</c>. Both collapse into one
    /// area: <see cref="TimerWordT"/> and <see cref="CounterWordC"/>. The bit device of a timer
    /// and a counter is kept separately in <see cref="TimerContactT"/> and
    /// <see cref="CounterContactC"/>.
    /// </remarks>
    public enum IdecServerArea
    {
        /// <summary>Input relay (I / X), bit, octal numbering on the client side.</summary>
        InputX = 0,

        /// <summary>Output relay (Q / Y), bit, octal numbering on the client side.</summary>
        OutputY = 1,

        /// <summary>Internal relay (M), bit.</summary>
        InternalRelayM = 2,

        /// <summary>Shift register relay (R), bit.</summary>
        ShiftRegisterR = 3,

        /// <summary>Timer contact (T), bit.</summary>
        TimerContactT = 4,

        /// <summary>Timer preset / current value (TP / TC), 16-bit word.</summary>
        TimerWordT = 5,

        /// <summary>Counter contact (C), bit.</summary>
        CounterContactC = 6,

        /// <summary>Counter preset / current value (CP / CC), 16-bit word.</summary>
        CounterWordC = 7,

        /// <summary>Data register (D), 16-bit word.</summary>
        DataRegisterD = 8
    }

    /// <summary>
    /// Descriptor of one IDEC device family as seen by the server:
    /// device letter, whether the area stores bits or words, and the highest legal index
    /// for each supported PLC model.
    /// </summary>
    public sealed class IdecServerDeviceInfo
    {
        /// <summary>Memory area this device family is stored in.</summary>
        public IdecServerArea Area { get; }

        /// <summary>Human readable device name shown in logs ("D", "M", "T (bit)", ...).</summary>
        public string Name { get; }

        /// <summary>Device letter carried on the wire ("D", "M", "X", "Y", "T", "C").</summary>
        public string ProtocolCode { get; }

        /// <summary>True when the area stores single bits, false when it stores 16-bit words.</summary>
        public bool IsBitArea { get; }

        /// <summary>Highest legal index on an IDEC MicroSmart FC6A.</summary>
        public int MaxIndexFc6A { get; }

        /// <summary>Highest legal index on an IDEC MicroSmart (FC4A / FC5A).</summary>
        public int MaxIndexMicroSmart { get; }

        /// <summary>Highest legal index on an IDEC Micro legacy series.</summary>
        public int MaxIndexMicro { get; }

        internal IdecServerDeviceInfo(
            string name,
            IdecServerArea area,
            string protocolCode,
            bool isBitArea,
            int maxIndexFc6A,
            int maxIndexMicroSmart,
            int maxIndexMicro)
        {
            Name = name;
            Area = area;
            ProtocolCode = protocolCode;
            IsBitArea = isBitArea;
            MaxIndexFc6A = maxIndexFc6A;
            MaxIndexMicroSmart = maxIndexMicroSmart;
            MaxIndexMicro = maxIndexMicro;
        }

        /// <summary>
        /// Returns the highest legal index of this device for <paramref name="model"/>.
        /// </summary>
        public int GetMaxIndex(IdecPlcModel model)
        {
            if (model == IdecPlcModel.MicroSmart)
            {
                return MaxIndexMicroSmart;
            }

            if (model == IdecPlcModel.Micro)
            {
                return MaxIndexMicro;
            }

            return MaxIndexFc6A;
        }

        /// <inheritdoc/>
        public override string ToString()
        {
            if (IsBitArea)
            {
                return Name + " (bit)";
            }

            return Name + " (word)";
        }
    }

    /// <summary>
    /// Device table used by the IDEC server to resolve an incoming device letter into a
    /// memory area. The index limits mirror <c>IdecAddress.ValidateAddressRange</c> so the
    /// server rejects exactly the addresses the client refuses to build.
    /// </summary>
    /// <remarks>
    /// <c>X</c>, <c>Y</c> and <c>R</c> are not range-checked by the client, so the server
    /// caps them at 8191 points instead of the FC6A I/O point count.
    /// </remarks>
    public static class IdecServerDeviceCatalog
    {
        private static readonly IdecServerDeviceInfo[] DeviceList = new IdecServerDeviceInfo[]
        {
            // Name, Area, Code, IsBitArea, FC6A, MicroSmart, Micro
            new IdecServerDeviceInfo("X", IdecServerArea.InputX, "X", true, 8191, 8191, 8191),
            new IdecServerDeviceInfo("Y", IdecServerArea.OutputY, "Y", true, 8191, 8191, 8191),
            new IdecServerDeviceInfo("M", IdecServerArea.InternalRelayM, "M", true, 8000, 2047, 999),
            new IdecServerDeviceInfo("R", IdecServerArea.ShiftRegisterR, "R", true, 8191, 8191, 8191),
            new IdecServerDeviceInfo("T (contact)", IdecServerArea.TimerContactT, "T", true, 1023, 255, 99),
            new IdecServerDeviceInfo("T (value)", IdecServerArea.TimerWordT, "T", false, 1023, 255, 99),
            new IdecServerDeviceInfo("C (contact)", IdecServerArea.CounterContactC, "C", true, 511, 255, 99),
            new IdecServerDeviceInfo("C (value)", IdecServerArea.CounterWordC, "C", false, 511, 255, 99),
            new IdecServerDeviceInfo("D", IdecServerArea.DataRegisterD, "D", false, 55999, 8199, 999)
        };

        private static readonly Dictionary<IdecServerArea, IdecServerDeviceInfo> DeviceByArea;
        private static readonly Dictionary<string, IdecServerDeviceInfo[]> DeviceByCode;

        static IdecServerDeviceCatalog()
        {
            DeviceByArea = new Dictionary<IdecServerArea, IdecServerDeviceInfo>();
            DeviceByCode = new Dictionary<string, IdecServerDeviceInfo[]>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < DeviceList.Length; i++)
            {
                IdecServerDeviceInfo device = DeviceList[i];
                DeviceByArea[device.Area] = device;

                IdecServerDeviceInfo[]? existing;
                if (DeviceByCode.TryGetValue(device.ProtocolCode, out existing) && existing != null)
                {
                    IdecServerDeviceInfo[] grown = new IdecServerDeviceInfo[existing.Length + 1];
                    Array.Copy(existing, grown, existing.Length);
                    grown[existing.Length] = device;
                    DeviceByCode[device.ProtocolCode] = grown;
                }
                else
                {
                    DeviceByCode[device.ProtocolCode] = new IdecServerDeviceInfo[] { device };
                }
            }
        }

        /// <summary>
        /// Every device family known to the server, ordered bit and word areas interleaved
        /// so that the bit area of a timer or counter always precedes its word area.
        /// </summary>
        public static IdecServerDeviceInfo[] All
        {
            get
            {
                IdecServerDeviceInfo[] copy = new IdecServerDeviceInfo[DeviceList.Length];
                Array.Copy(DeviceList, copy, DeviceList.Length);
                return copy;
            }
        }

        /// <summary>
        /// Looks up the device family that owns <paramref name="area"/>.
        /// </summary>
        public static bool TryGetByArea(IdecServerArea area, out IdecServerDeviceInfo info)
        {
            return DeviceByArea.TryGetValue(area, out info!);
        }

        /// <summary>
        /// Returns every device family that uses <paramref name="protocolCode"/>.
        /// <c>D</c>, <c>M</c>, <c>X</c>, <c>Y</c> and <c>R</c> yield one entry;
        /// <c>T</c> and <c>C</c> yield two (bit area first, word area second).
        /// </summary>
        public static IdecServerDeviceInfo[] GetByProtocolCode(string protocolCode)
        {
            if (protocolCode == null)
            {
                return new IdecServerDeviceInfo[0];
            }

            IdecServerDeviceInfo[]? found;
            if (!DeviceByCode.TryGetValue(protocolCode, out found) || found == null)
            {
                return new IdecServerDeviceInfo[0];
            }

            IdecServerDeviceInfo[] copy = new IdecServerDeviceInfo[found.Length];
            Array.Copy(found, copy, found.Length);
            return copy;
        }

        /// <summary>
        /// Returns true when <paramref name="area"/> stores bits, false when it stores words.
        /// </summary>
        public static bool IsBitArea(IdecServerArea area)
        {
            IdecServerDeviceInfo info;
            if (!TryGetByArea(area, out info))
            {
                return false;
            }

            return info.IsBitArea;
        }

        /// <summary>
        /// Highest legal index of <paramref name="area"/> for <paramref name="model"/>,
        /// or -1 when the area is unknown.
        /// </summary>
        public static int GetMaxIndex(IdecServerArea area, IdecPlcModel model)
        {
            IdecServerDeviceInfo info;
            if (!TryGetByArea(area, out info))
            {
                return -1;
            }

            return info.GetMaxIndex(model);
        }
    }
}