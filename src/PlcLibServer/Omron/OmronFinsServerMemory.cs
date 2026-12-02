using System;

namespace NWPLC.PlcLibServer.Omron
{
    /// <summary>
    /// Memory areas exposed by <see cref="NWPLC.NWOmronFinsTcpServer"/>.
    /// </summary>
    public enum OmronFinsServerArea
    {
        /// <summary>Data Memory (D0..D32767). FINS codes: 0x82 word, 0x02 bit.</summary>
        DM,
        /// <summary>Core I/O Area (CIO0..CIO6143). FINS codes: 0xB0 word, 0x30 bit.</summary>
        CIO,
        /// <summary>Work Area (W0..W511). FINS codes: 0xB1 word, 0x31 bit.</summary>
        WR,
        /// <summary>Holding Relay Area (H0..H511). FINS codes: 0xB2 word, 0x32 bit.</summary>
        HR,
        /// <summary>Auxiliary Relay Area (A0..A959). FINS codes: 0xB3 word, 0x33 bit.</summary>
        AR,
        /// <summary>Timer PV &amp; Completion Flag (T0..T4095). FINS codes: 0x89 word, 0x09 bit.</summary>
        TIM,
        /// <summary>Counter PV &amp; Completion Flag (C0..C4095). FINS codes: 0x89 word (0x8000+), 0x09 bit (0x8000+).</summary>
        CNT
    }

    /// <summary>
    /// Thread-safe in-memory PLC device image for <see cref="NWPLC.NWOmronFinsTcpServer"/>.
    /// Word and bit accesses on DM/CIO/WR/HR/AR share the exact same underlying 16-bit word array.
    /// </summary>
    public sealed class OmronFinsServerMemory
    {
        private readonly object _lock = new object();

        private readonly ushort[] _dm = new ushort[32768];
        private readonly ushort[] _cio = new ushort[6144];
        private readonly ushort[] _wr = new ushort[512];
        private readonly ushort[] _hr = new ushort[512];
        private readonly ushort[] _ar = new ushort[960];
        private readonly ushort[] _timWords = new ushort[4096];
        private readonly bool[] _timFlags = new bool[4096];
        private readonly ushort[] _cntWords = new ushort[4096];
        private readonly bool[] _cntFlags = new bool[4096];

        public bool TryReadWords(OmronFinsServerArea area, int startIndex, int count, out ushort[] values)
        {
            values = Array.Empty<ushort>();
            if (startIndex < 0 || count <= 0)
            {
                return false;
            }

            lock (_lock)
            {
                ushort[]? backing = GetWordArray(area);
                if (backing == null || startIndex + count > backing.Length)
                {
                    return false;
                }

                values = new ushort[count];
                Array.Copy(backing, startIndex, values, 0, count);
                return true;
            }
        }

        public bool TryWriteWords(OmronFinsServerArea area, int startIndex, ushort[] values)
        {
            if (startIndex < 0 || values == null || values.Length == 0)
            {
                return false;
            }

            lock (_lock)
            {
                ushort[]? backing = GetWordArray(area);
                if (backing == null || startIndex + values.Length > backing.Length)
                {
                    return false;
                }

                Array.Copy(values, 0, backing, startIndex, values.Length);
                return true;
            }
        }

        public bool TryReadBits(OmronFinsServerArea area, int wordAddress, int bitIndex, int count, out bool[] values)
        {
            values = Array.Empty<bool>();
            if (wordAddress < 0 || bitIndex < 0 || bitIndex > 15 || count <= 0)
            {
                return false;
            }

            lock (_lock)
            {
                if (area == OmronFinsServerArea.TIM)
                {
                    if (wordAddress + count > _timFlags.Length) return false;
                    values = new bool[count];
                    Array.Copy(_timFlags, wordAddress, values, 0, count);
                    return true;
                }
                if (area == OmronFinsServerArea.CNT)
                {
                    if (wordAddress + count > _cntFlags.Length) return false;
                    values = new bool[count];
                    Array.Copy(_cntFlags, wordAddress, values, 0, count);
                    return true;
                }

                ushort[]? backing = GetWordArray(area);
                if (backing == null)
                {
                    return false;
                }

                int totalLinearBits = (wordAddress * 16) + bitIndex + count;
                if (totalLinearBits > backing.Length * 16)
                {
                    return false;
                }

                values = new bool[count];
                for (int i = 0; i < count; i++)
                {
                    int linear = (wordAddress * 16) + bitIndex + i;
                    int wIdx = linear / 16;
                    int bIdx = linear % 16;
                    values[i] = ((backing[wIdx] >> bIdx) & 1) != 0;
                }
                return true;
            }
        }

        public bool TryWriteBits(OmronFinsServerArea area, int wordAddress, int bitIndex, bool[] values)
        {
            if (wordAddress < 0 || bitIndex < 0 || bitIndex > 15 || values == null || values.Length == 0)
            {
                return false;
            }

            lock (_lock)
            {
                if (area == OmronFinsServerArea.TIM)
                {
                    if (wordAddress + values.Length > _timFlags.Length) return false;
                    Array.Copy(values, 0, _timFlags, wordAddress, values.Length);
                    return true;
                }
                if (area == OmronFinsServerArea.CNT)
                {
                    if (wordAddress + values.Length > _cntFlags.Length) return false;
                    Array.Copy(values, 0, _cntFlags, wordAddress, values.Length);
                    return true;
                }

                ushort[]? backing = GetWordArray(area);
                if (backing == null)
                {
                    return false;
                }

                int totalLinearBits = (wordAddress * 16) + bitIndex + values.Length;
                if (totalLinearBits > backing.Length * 16)
                {
                    return false;
                }

                for (int i = 0; i < values.Length; i++)
                {
                    int linear = (wordAddress * 16) + bitIndex + i;
                    int wIdx = linear / 16;
                    int bIdx = linear % 16;
                    if (values[i])
                    {
                        backing[wIdx] = (ushort)(backing[wIdx] | (1 << bIdx));
                    }
                    else
                    {
                        backing[wIdx] = (ushort)(backing[wIdx] & ~(1 << bIdx));
                    }
                }
                return true;
            }
        }

        public void ResetAll()
        {
            lock (_lock)
            {
                Array.Clear(_dm, 0, _dm.Length);
                Array.Clear(_cio, 0, _cio.Length);
                Array.Clear(_wr, 0, _wr.Length);
                Array.Clear(_hr, 0, _hr.Length);
                Array.Clear(_ar, 0, _ar.Length);
                Array.Clear(_timWords, 0, _timWords.Length);
                Array.Clear(_timFlags, 0, _timFlags.Length);
                Array.Clear(_cntWords, 0, _cntWords.Length);
                Array.Clear(_cntFlags, 0, _cntFlags.Length);
            }
        }

        private ushort[]? GetWordArray(OmronFinsServerArea area)
        {
            switch (area)
            {
                case OmronFinsServerArea.DM: return _dm;
                case OmronFinsServerArea.CIO: return _cio;
                case OmronFinsServerArea.WR: return _wr;
                case OmronFinsServerArea.HR: return _hr;
                case OmronFinsServerArea.AR: return _ar;
                case OmronFinsServerArea.TIM: return _timWords;
                case OmronFinsServerArea.CNT: return _cntWords;
                default: return null;
            }
        }
    }
}
