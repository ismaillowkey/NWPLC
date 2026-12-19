using System;
using System.Collections.Generic;
using NWPLC.PlcLib.Keyence;

namespace NWPLC.PlcLibServer.Keyence
{
    /// <summary>In-memory image for the device families accepted by the KV TCP client.</summary>
    public sealed class KeyenceKvServerMemory
    {
        private readonly object _sync = new object();
        private readonly Dictionary<KeyenceDeviceType, bool[]> _bits = new Dictionary<KeyenceDeviceType, bool[]>();
        private readonly Dictionary<KeyenceDeviceType, ushort[]> _words = new Dictionary<KeyenceDeviceType, ushort[]>();

        public KeyenceKvServerMemory()
        {
            _bits.Add(KeyenceDeviceType.R, new bool[16000]);
            _bits.Add(KeyenceDeviceType.B, new bool[0x4000]);
            _bits.Add(KeyenceDeviceType.MR, new bool[16000]);
            _bits.Add(KeyenceDeviceType.LR, new bool[16000]);
            _bits.Add(KeyenceDeviceType.CR, new bool[1280]);
            _bits.Add(KeyenceDeviceType.VB, new bool[0x4000]);
            _bits.Add(KeyenceDeviceType.TS, new bool[4000]);
            _bits.Add(KeyenceDeviceType.CS, new bool[4000]);
            _bits.Add(KeyenceDeviceType.CTH, new bool[2]);
            _bits.Add(KeyenceDeviceType.CTC, new bool[4]);

            _words.Add(KeyenceDeviceType.DM, new ushort[65536]);
            _words.Add(KeyenceDeviceType.EM, new ushort[65536]);
            _words.Add(KeyenceDeviceType.FM, new ushort[32768]);
            _words.Add(KeyenceDeviceType.ZF, new ushort[131072]);
            _words.Add(KeyenceDeviceType.W, new ushort[0x4000]);
            _words.Add(KeyenceDeviceType.TM, new ushort[512]);
            _words.Add(KeyenceDeviceType.CM, new ushort[12000]);
            _words.Add(KeyenceDeviceType.VM, new ushort[60000]);
            _words.Add(KeyenceDeviceType.TC, new ushort[4000]);
            _words.Add(KeyenceDeviceType.CC, new ushort[4000]);
        }

        public static bool IsBitDevice(KeyenceDeviceType device)
        {
            switch (device)
            {
                case KeyenceDeviceType.R:
                case KeyenceDeviceType.B:
                case KeyenceDeviceType.MR:
                case KeyenceDeviceType.LR:
                case KeyenceDeviceType.CR:
                case KeyenceDeviceType.VB:
                case KeyenceDeviceType.TS:
                case KeyenceDeviceType.CS:
                case KeyenceDeviceType.CTH:
                case KeyenceDeviceType.CTC:
                    return true;
                default:
                    return false;
            }
        }

        public static bool TryGetBitOffset(KeyenceDeviceType device, int deviceIndex, out int offset)
        {
            offset = -1;
            if (deviceIndex < 0)
            {
                return false;
            }

            // R/MR/LR/CR address digits use channel.bit notation: 15 is followed by 100.
            if (device == KeyenceDeviceType.R || device == KeyenceDeviceType.MR ||
                device == KeyenceDeviceType.LR || device == KeyenceDeviceType.CR)
            {
                int bit = deviceIndex % 100;
                if (bit > 15)
                {
                    return false;
                }
                offset = (deviceIndex / 100) * 16 + bit;
                return true;
            }

            offset = deviceIndex;
            return true;
        }

        public static int GetBitDeviceIndex(KeyenceDeviceType device, int offset)
        {
            if (device == KeyenceDeviceType.R || device == KeyenceDeviceType.MR ||
                device == KeyenceDeviceType.LR || device == KeyenceDeviceType.CR)
            {
                return (offset / 16) * 100 + offset % 16;
            }
            return offset;
        }

        public bool TryReadBits(KeyenceDeviceType device, int startIndex, int count, out bool[] values)
        {
            values = Array.Empty<bool>();
            if (!TryGetBitOffset(device, startIndex, out int offset) || count <= 0)
            {
                return false;
            }
            lock (_sync)
            {
                if (!_bits.TryGetValue(device, out bool[]? image) || (long)offset + count > image.Length)
                {
                    return false;
                }
                values = new bool[count];
                Array.Copy(image, offset, values, 0, count);
                return true;
            }
        }

        public bool TryWriteBits(KeyenceDeviceType device, int startIndex, bool[] values)
        {
            if (values == null || values.Length == 0 || !TryGetBitOffset(device, startIndex, out int offset))
            {
                return false;
            }
            lock (_sync)
            {
                if (!_bits.TryGetValue(device, out bool[]? image) || (long)offset + values.Length > image.Length)
                {
                    return false;
                }
                Array.Copy(values, 0, image, offset, values.Length);
                return true;
            }
        }

        public bool TryReadWords(KeyenceDeviceType device, int startIndex, int count, out ushort[] values)
        {
            values = Array.Empty<ushort>();
            if (startIndex < 0 || count <= 0)
            {
                return false;
            }
            lock (_sync)
            {
                if (!_words.TryGetValue(device, out ushort[]? image) || (long)startIndex + count > image.Length)
                {
                    return false;
                }
                values = new ushort[count];
                Array.Copy(image, startIndex, values, 0, count);
                return true;
            }
        }

        public bool TryWriteWords(KeyenceDeviceType device, int startIndex, ushort[] values)
        {
            if (values == null || values.Length == 0 || startIndex < 0)
            {
                return false;
            }
            lock (_sync)
            {
                if (!_words.TryGetValue(device, out ushort[]? image) || (long)startIndex + values.Length > image.Length)
                {
                    return false;
                }
                Array.Copy(values, 0, image, startIndex, values.Length);
                return true;
            }
        }

        public void Clear()
        {
            lock (_sync)
            {
                foreach (bool[] image in _bits.Values)
                {
                    Array.Clear(image, 0, image.Length);
                }
                foreach (ushort[] image in _words.Values)
                {
                    Array.Clear(image, 0, image.Length);
                }
            }
        }
    }
}
