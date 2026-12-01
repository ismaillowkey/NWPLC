using System;
using System.Collections.Generic;

namespace NWPLC.PlcLibServer.Mitsubishi
{
    /// <summary>
    /// Descriptor of one Mitsubishi device family as seen by the MC Protocol server:
    /// MC device code, whether the device is a bit device, and the highest legal device number.
    /// </summary>
    public sealed class MitsubishiMcDeviceInfo
    {
        /// <summary>Device name prefix as written in MC Protocol notation (D, M, X, ...).</summary>
        public string Name { get; }

        /// <summary>MC Protocol device code sent on the wire (1 byte).</summary>
        public byte Code { get; }

        /// <summary>True when the device itself is a bit device (M, X, Y, B, SM, ...).</summary>
        public bool IsBitDevice { get; }

        /// <summary>Highest legal device number for this device family.</summary>
        public int MaxIndex { get; }

        internal MitsubishiMcDeviceInfo(string name, byte code, bool isBitDevice, int maxIndex)
        {
            Name = name;
            Code = code;
            IsBitDevice = isBitDevice;
            MaxIndex = maxIndex;
        }

        /// <inheritdoc/>
        public override string ToString()
        {
            return Name + " (0x" + Code.ToString("X2") + ")";
        }
    }

    /// <summary>
    /// Device code table used by the MC Protocol server to validate incoming requests.
    /// The 28 records mirror the device table of the MC Protocol 3E device specification.
    /// </summary>
    public static class MitsubishiMcDeviceCatalog
    {
        private static readonly MitsubishiMcDeviceInfo[] DeviceList = new MitsubishiMcDeviceInfo[]
        {
            // Name, Code, IsBitDevice, MaxIndex
            new MitsubishiMcDeviceInfo("LCS", 0x55, true, 1023),
            new MitsubishiMcDeviceInfo("LCC", 0x54, true, 1023),
            new MitsubishiMcDeviceInfo("LCN", 0x56, false, 1023),
            new MitsubishiMcDeviceInfo("LZ", 0x62, false, 1),
            new MitsubishiMcDeviceInfo("SM", 0x91, true, 9999),
            new MitsubishiMcDeviceInfo("SD", 0xA9, false, 11999),
            new MitsubishiMcDeviceInfo("SB", 0xA1, true, 32767),
            new MitsubishiMcDeviceInfo("SW", 0xB5, false, 32767),
            new MitsubishiMcDeviceInfo("SS", 0xC7, true, 1023),
            new MitsubishiMcDeviceInfo("SC", 0xC6, true, 1023),
            new MitsubishiMcDeviceInfo("SN", 0xC8, false, 1023),
            new MitsubishiMcDeviceInfo("CS", 0xC4, true, 1023),
            new MitsubishiMcDeviceInfo("CC", 0xC3, true, 1023),
            new MitsubishiMcDeviceInfo("CN", 0xC5, false, 1023),
            new MitsubishiMcDeviceInfo("TS", 0xC1, true, 1023),
            new MitsubishiMcDeviceInfo("TC", 0xC0, true, 1023),
            new MitsubishiMcDeviceInfo("TN", 0xC2, false, 1023),
            new MitsubishiMcDeviceInfo("X", 0x9C, true, 1023),
            new MitsubishiMcDeviceInfo("Y", 0x9D, true, 1023),
            new MitsubishiMcDeviceInfo("M", 0x90, true, 32767),
            new MitsubishiMcDeviceInfo("L", 0x92, true, 32767),
            new MitsubishiMcDeviceInfo("F", 0x93, true, 32767),
            new MitsubishiMcDeviceInfo("B", 0xA0, true, 32767),
            new MitsubishiMcDeviceInfo("D", 0xA8, false, 7999),
            new MitsubishiMcDeviceInfo("R", 0xAF, false, 32767),
            new MitsubishiMcDeviceInfo("W", 0xB4, false, 32767),
            new MitsubishiMcDeviceInfo("S", 0x98, true, 4095),
            new MitsubishiMcDeviceInfo("Z", 0xCC, false, 19)
        };

        private static readonly Dictionary<byte, MitsubishiMcDeviceInfo> DeviceByCode;
        private static readonly Dictionary<string, MitsubishiMcDeviceInfo> DeviceByName;

        static MitsubishiMcDeviceCatalog()
        {
            DeviceByCode = new Dictionary<byte, MitsubishiMcDeviceInfo>(DeviceList.Length);
            DeviceByName = new Dictionary<string, MitsubishiMcDeviceInfo>(DeviceList.Length, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < DeviceList.Length; i++)
            {
                DeviceByCode[DeviceList[i].Code] = DeviceList[i];
                DeviceByName[DeviceList[i].Name] = DeviceList[i];
            }
        }

        /// <summary>
        /// All device families known to the server.
        /// </summary>
        public static MitsubishiMcDeviceInfo[] All
        {
            get
            {
                MitsubishiMcDeviceInfo[] copy = new MitsubishiMcDeviceInfo[DeviceList.Length];
                Array.Copy(DeviceList, copy, DeviceList.Length);
                return copy;
            }
        }

        /// <summary>
        /// Resolves a device code received on the wire into its descriptor.
        /// Returns false when the code is not a known Mitsubishi device.
        /// </summary>
        public static bool TryGet(byte deviceCode, out MitsubishiMcDeviceInfo? info)
        {
            return DeviceByCode.TryGetValue(deviceCode, out info);
        }

        /// <summary>
        /// Resolves a device name prefix ("D", "M", "SM", ...) into its descriptor.
        /// Returns false when the name is not a known Mitsubishi device.
        /// </summary>
        public static bool TryGetByName(string deviceName, out MitsubishiMcDeviceInfo? info)
        {
            if (deviceName == null)
            {
                info = null;
                return false;
            }

            return DeviceByName.TryGetValue(deviceName, out info);
        }
    }
}