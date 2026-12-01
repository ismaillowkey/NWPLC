using System;
using System.Collections.Generic;
using NWPLC.PlcLib.Idec;

namespace NWPLC.PlcLibServer.Idec
{
    /// <summary>
    /// In-memory device image of a simulated IDEC PLC.
    /// Bit areas (X, Y, M, R, T contact, C contact) are stored as single bits,
    /// word areas (D, TP/TC, CP/CC) are stored as 16-bit words.
    /// Each area is allocated once, sized to the largest index any supported model allows,
    /// so switching <see cref="Model"/> never requires a reallocation.
    /// </summary>
    public sealed class IdecServerDeviceMemory
    {
        private readonly Dictionary<IdecServerArea, bool[]> _bitAreas;
        private readonly Dictionary<IdecServerArea, ushort[]> _wordAreas;
        private readonly object _sync = new object();

        private IdecPlcModel _model;

        /// <summary>
        /// Creates a device image covering every area in
        /// <see cref="IdecServerDeviceCatalog"/>, with the FC6A range active.
        /// </summary>
        public IdecServerDeviceMemory()
        {
            _bitAreas = new Dictionary<IdecServerArea, bool[]>();
            _wordAreas = new Dictionary<IdecServerArea, ushort[]>();
            _model = IdecPlcModel.FC6A;

            IdecServerDeviceInfo[] devices = IdecServerDeviceCatalog.All;

            for (int i = 0; i < devices.Length; i++)
            {
                IdecServerDeviceInfo device = devices[i];

                // Allocate for the most permissive model so a later model change is free.
                int capacity = device.MaxIndexFc6A + 1;

                if (device.MaxIndexMicroSmart + 1 > capacity)
                {
                    capacity = device.MaxIndexMicroSmart + 1;
                }

                if (device.MaxIndexMicro + 1 > capacity)
                {
                    capacity = device.MaxIndexMicro + 1;
                }

                if (device.IsBitArea)
                {
                    _bitAreas[device.Area] = new bool[capacity];
                }
                else
                {
                    _wordAreas[device.Area] = new ushort[capacity];
                }
            }
        }

        /// <summary>
        /// PLC model whose address limits are enforced by every read and write.
        /// Default <see cref="IdecPlcModel.FC6A"/>.
        /// </summary>
        public IdecPlcModel Model
        {
            get
            {
                lock (_sync)
                {
                    return _model;
                }
            }
            set
            {
                lock (_sync)
                {
                    _model = value;
                }
            }
        }

        /// <summary>
        /// Reads <paramref name="count"/> words from <paramref name="area"/> starting at
        /// <paramref name="startIndex"/>. Returns false when the area is unknown, holds bits,
        /// or the requested range exceeds the active model limits.
        /// </summary>
        public bool TryReadWords(IdecServerArea area, int startIndex, int count, out ushort[] values)
        {
            values = new ushort[0];

            lock (_sync)
            {
                ushort[]? areaValues;
                if (!_wordAreas.TryGetValue(area, out areaValues) || areaValues == null)
                {
                    return false;
                }

                if (!IsRangeValid(area, startIndex, count, areaValues.Length, _model))
                {
                    return false;
                }

                ushort[] result = new ushort[count];
                Array.Copy(areaValues, startIndex, result, 0, count);
                values = result;
                return true;
            }
        }

        /// <summary>
        /// Writes <paramref name="values"/> into <paramref name="area"/> starting at
        /// <paramref name="startIndex"/>. Returns false when the area is unknown, holds bits,
        /// or the requested range exceeds the active model limits.
        /// </summary>
        public bool TryWriteWords(IdecServerArea area, int startIndex, ushort[] values)
        {
            if (values == null)
            {
                return false;
            }

            lock (_sync)
            {
                ushort[]? areaValues;
                if (!_wordAreas.TryGetValue(area, out areaValues) || areaValues == null)
                {
                    return false;
                }

                if (!IsRangeValid(area, startIndex, values.Length, areaValues.Length, _model))
                {
                    return false;
                }

                Array.Copy(values, 0, areaValues, startIndex, values.Length);
                return true;
            }
        }

        /// <summary>
        /// Reads <paramref name="count"/> bits from <paramref name="area"/> starting at
        /// <paramref name="startIndex"/>. Returns false when the area is unknown, holds words,
        /// or the requested range exceeds the active model limits.
        /// </summary>
        public bool TryReadBits(IdecServerArea area, int startIndex, int count, out bool[] values)
        {
            values = new bool[0];

            lock (_sync)
            {
                bool[]? areaValues;
                if (!_bitAreas.TryGetValue(area, out areaValues) || areaValues == null)
                {
                    return false;
                }

                if (!IsRangeValid(area, startIndex, count, areaValues.Length, _model))
                {
                    return false;
                }

                bool[] result = new bool[count];
                Array.Copy(areaValues, startIndex, result, 0, count);
                values = result;
                return true;
            }
        }

        /// <summary>
        /// Writes <paramref name="values"/> into <paramref name="area"/> starting at
        /// <paramref name="startIndex"/>. Returns false when the area is unknown, holds words,
        /// or the requested range exceeds the active model limits.
        /// </summary>
        public bool TryWriteBits(IdecServerArea area, int startIndex, bool[] values)
        {
            if (values == null)
            {
                return false;
            }

            lock (_sync)
            {
                bool[]? areaValues;
                if (!_bitAreas.TryGetValue(area, out areaValues) || areaValues == null)
                {
                    return false;
                }

                if (!IsRangeValid(area, startIndex, values.Length, areaValues.Length, _model))
                {
                    return false;
                }

                Array.Copy(values, 0, areaValues, startIndex, values.Length);
                return true;
            }
        }

        /// <summary>
        /// Reads one bit from a word area, e.g. <c>D100.5</c>.
        /// </summary>
        public bool TryReadWordBit(IdecServerArea area, int wordIndex, int bitIndex, out bool value)
        {
            value = false;

            if (bitIndex < 0 || bitIndex > 15)
            {
                return false;
            }

            lock (_sync)
            {
                ushort[]? areaValues;
                if (!_wordAreas.TryGetValue(area, out areaValues) || areaValues == null)
                {
                    return false;
                }

                if (!IsRangeValid(area, wordIndex, 1, areaValues.Length, _model))
                {
                    return false;
                }

                int mask = 1 << bitIndex;
                value = (areaValues[wordIndex] & mask) != 0;
                return true;
            }
        }

        /// <summary>
        /// Writes one bit of a word area, e.g. <c>D100.5</c>, leaving the other 15 bits untouched.
        /// </summary>
        public bool TryWriteWordBit(IdecServerArea area, int wordIndex, int bitIndex, bool value)
        {
            if (bitIndex < 0 || bitIndex > 15)
            {
                return false;
            }

            lock (_sync)
            {
                ushort[]? areaValues;
                if (!_wordAreas.TryGetValue(area, out areaValues) || areaValues == null)
                {
                    return false;
                }

                if (!IsRangeValid(area, wordIndex, 1, areaValues.Length, _model))
                {
                    return false;
                }

                int mask = 1 << bitIndex;

                if (value)
                {
                    areaValues[wordIndex] = (ushort)(areaValues[wordIndex] | mask);
                }
                else
                {
                    areaValues[wordIndex] = (ushort)(areaValues[wordIndex] & ~mask);
                }

                return true;
            }
        }

        /// <summary>
        /// Convenience accessor: reads a single word, or returns false when out of range.
        /// </summary>
        public bool TryGetWord(IdecServerArea area, int index, out ushort value)
        {
            ushort[] values;
            if (!TryReadWords(area, index, 1, out values))
            {
                value = 0;
                return false;
            }

            value = values[0];
            return true;
        }

        /// <summary>
        /// Convenience accessor: writes a single word, or returns false when out of range.
        /// </summary>
        public bool TrySetWord(IdecServerArea area, int index, ushort value)
        {
            return TryWriteWords(area, index, new ushort[] { value });
        }

        /// <summary>
        /// Convenience accessor: reads a single bit, or returns false when out of range.
        /// </summary>
        public bool TryGetBit(IdecServerArea area, int index, out bool value)
        {
            bool[] values;
            if (!TryReadBits(area, index, 1, out values))
            {
                value = false;
                return false;
            }

            value = values[0];
            return true;
        }

        /// <summary>
        /// Convenience accessor: writes a single bit, or returns false when out of range.
        /// </summary>
        public bool TrySetBit(IdecServerArea area, int index, bool value)
        {
            return TryWriteBits(area, index, new bool[] { value });
        }

        /// <summary>
        /// Fills every area with zero (all words 0, all bits false).
        /// </summary>
        public void Clear()
        {
            lock (_sync)
            {
                foreach (KeyValuePair<IdecServerArea, ushort[]> entry in _wordAreas)
                {
                    Array.Clear(entry.Value, 0, entry.Value.Length);
                }

                foreach (KeyValuePair<IdecServerArea, bool[]> entry in _bitAreas)
                {
                    Array.Clear(entry.Value, 0, entry.Value.Length);
                }
            }
        }

        private static bool IsRangeValid(
            IdecServerArea area,
            int startIndex,
            int count,
            int areaLength,
            IdecPlcModel model)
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

            if (count == 0)
            {
                return true;
            }

            int modelMaxIndex = IdecServerDeviceCatalog.GetMaxIndex(area, model);
            if (modelMaxIndex < 0)
            {
                return false;
            }

            return end - 1 <= modelMaxIndex;
        }
    }
}