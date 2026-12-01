using System;
using System.Collections.Generic;

namespace NWPLC.PlcLibServer.Mitsubishi
{
    /// <summary>
    /// In-memory device area of a simulated MELSEC PLC.
    /// Word devices (D, W, R, SD, ...) are stored as 16-bit words,
    /// bit devices (M, X, Y, B, SM, ...) are stored as single bits.
    /// One storage array is allocated per device code, sized to the device maximum.
    /// </summary>
    public sealed class MitsubishiMcDeviceMemory
    {
        private readonly Dictionary<byte, ushort[]> _wordAreas;
        private readonly Dictionary<byte, bool[]> _bitAreas;
        private readonly object _sync = new object();

        /// <summary>
        /// Creates a device memory image covering every device family in
        /// <see cref="MitsubishiMcDeviceCatalog"/>.
        /// </summary>
        public MitsubishiMcDeviceMemory()
        {
            _wordAreas = new Dictionary<byte, ushort[]>();
            _bitAreas = new Dictionary<byte, bool[]>();

            MitsubishiMcDeviceInfo[] devices = MitsubishiMcDeviceCatalog.All;

            for (int i = 0; i < devices.Length; i++)
            {
                MitsubishiMcDeviceInfo device = devices[i];
                int capacity = device.MaxIndex + 1;

                if (device.IsBitDevice)
                {
                    _bitAreas[device.Code] = new bool[capacity];
                }
                else
                {
                    _wordAreas[device.Code] = new ushort[capacity];
                }
            }
        }

        /// <summary>
        /// Reads <paramref name="count"/> words starting at <paramref name="startIndex"/>.
        /// Returns false when the device is unknown, is a bit device, or the range is out of bounds.
        /// </summary>
        public bool TryReadWords(byte deviceCode, int startIndex, int count, out ushort[] values)
        {
            values = new ushort[0];

            ushort[]? area;
            lock (_sync)
            {
                            if (!_wordAreas.TryGetValue(deviceCode, out area) || area == null)
                {
                    return false;
                }

                if (!IsRangeValid(area.Length, startIndex, count))
                {
                    return false;
                }

                ushort[] result = new ushort[count];
                Array.Copy(area, startIndex, result, 0, count);
                values = result;
                return true;
            }
        }

        /// <summary>
        /// Writes <paramref name="values"/> starting at <paramref name="startIndex"/>.
        /// Returns false when the device is unknown, is a bit device, or the range is out of bounds.
        /// </summary>
        public bool TryWriteWords(byte deviceCode, int startIndex, ushort[] values)
        {
            if (values == null)
            {
                return false;
            }

            ushort[]? area;
            lock (_sync)
            {
                            if (!_wordAreas.TryGetValue(deviceCode, out area) || area == null)
                {
                    return false;
                }

                if (!IsRangeValid(area.Length, startIndex, values.Length))
                {
                    return false;
                }

                Array.Copy(values, 0, area, startIndex, values.Length);
                return true;
            }
        }

        /// <summary>
        /// Reads <paramref name="count"/> bits starting at <paramref name="startIndex"/>.
        /// Returns false when the device is unknown, is a word device, or the range is out of bounds.
        /// </summary>
        public bool TryReadBits(byte deviceCode, int startIndex, int count, out bool[] values)
        {
            values = new bool[0];

            bool[]? area;
            lock (_sync)
            {
                            if (!_bitAreas.TryGetValue(deviceCode, out area) || area == null)
                {
                    return false;
                }

                if (!IsRangeValid(area.Length, startIndex, count))
                {
                    return false;
                }

                bool[] result = new bool[count];
                Array.Copy(area, startIndex, result, 0, count);
                values = result;
                return true;
            }
        }

        /// <summary>
        /// Writes <paramref name="values"/> starting at <paramref name="startIndex"/>.
        /// Returns false when the device is unknown, is a word device, or the range is out of bounds.
        /// </summary>
        public bool TryWriteBits(byte deviceCode, int startIndex, bool[] values)
        {
            if (values == null)
            {
                return false;
            }

            bool[]? area;
            lock (_sync)
            {
                            if (!_bitAreas.TryGetValue(deviceCode, out area) || area == null)
                {
                    return false;
                }

                if (!IsRangeValid(area.Length, startIndex, values.Length))
                {
                    return false;
                }

                Array.Copy(values, 0, area, startIndex, values.Length);
                return true;
            }
        }

        /// <summary>
        /// Fills every device area with zero (all words 0, all bits false).
        /// </summary>
        public void Clear()
        {
            lock (_sync)
            {
                foreach (KeyValuePair<byte, ushort[]> entry in _wordAreas)
                {
                    Array.Clear(entry.Value, 0, entry.Value.Length);
                }

                foreach (KeyValuePair<byte, bool[]> entry in _bitAreas)
                {
                    Array.Clear(entry.Value, 0, entry.Value.Length);
                }
            }
        }

        private static bool IsRangeValid(int areaLength, int startIndex, int count)
        {
            if (count < 0)
            {
                return false;
            }

            if (startIndex < 0)
            {
                return false;
            }

            // Use long arithmetic so a hostile start + count cannot overflow into a valid range.
            long end = (long)startIndex + count;

            if (end > areaLength)
            {
                return false;
            }

            return true;
        }
    }
}