using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace NetToHaiwellHappy.Core
{
    /// <summary>
    /// Direct memory scanner for HaiwellHappy.exe (VB6 x86 process without ASLR).
    /// Resolves VB6 1D SAFEARRAY descriptors in mdlMain (.data) to read/write live PLC memory
    /// across X, Y, M, T, C, SM, S, LM, AI, AQ, V, TV, CV, SV, and LV areas.
    /// </summary>
    public partial class HaiwellSimulatorEngine : NWPLC.PlcClientBase, IHaiwellSimulatorEngine
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(int dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, [Out] byte[] lpBuffer, int dwSize, out IntPtr lpNumberOfBytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int dwSize, out IntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private const int PROCESS_VM_READ = 0x0010;
        private const int PROCESS_VM_WRITE = 0x0020;
        private const int PROCESS_VM_OPERATION = 0x0008;

        // Static VB6 .data addresses in HaiwellHappy.exe (ImageBase 0x00400000, no ASLR)
        private const uint ADDR_SIM_X_SA = 0x00A03910;      // 1D Long() SAFEARRAY: simulator X input table (1 = ON, 0 = OFF)
        private const uint ADDR_BASE_TABLE_SA = 0x00A03D18; // 1D Long() SAFEARRAY: area base addresses
        private const uint ADDR_MAX_LIMIT = 0x00A03DBC;     // Int32: max Haiwell address range
        private const uint ADDR_MEM_BUFFER_SA = 0x00A03DC4; // 1D Byte() SAFEARRAY: 2 bytes per Haiwell address (addr * 2)

        // Default Haiwell internal base addresses (verified from Modlue_EN.lst and decoder 0x005461C0)
        private const int DEFAULT_BASE_X = 0;
        private const int DEFAULT_BASE_Y = 1536;
        private const int DEFAULT_BASE_M = 3072;
        private const int DEFAULT_BASE_T = 15360;
        private const int DEFAULT_BASE_C = 16384;
        private const int DEFAULT_BASE_SM = 16896;
        private const int DEFAULT_BASE_S = 28672;
        private const int DEFAULT_BASE_LM = 30720;
        private const int DEFAULT_BASE_AI = 32768;
        private const int DEFAULT_BASE_AQ = 33024;
        private const int DEFAULT_BASE_V = 33280;
        private const int DEFAULT_BASE_TV = 48128;
        private const int DEFAULT_BASE_CV = 49152;
        private const int DEFAULT_BASE_SV = 50176;
        private const int DEFAULT_BASE_LV = 63232;

        private readonly object _ioLock = new object();
        private readonly Dictionary<MemoryArea, int> _areaBaseOverrides = new Dictionary<MemoryArea, int>();

        private IntPtr _hProcess = IntPtr.Zero;
        private int _processId = 0;
        private string _processPath = "";
        private string _detectedCpuType = "";
        private int _maxAddressLimit = 65535;
        private uint _memBufferPvData = 0;
        private uint _memBufferLength = 0;

        public enum MemoryArea
        {
            X,
            Y,
            M,
            T,
            C,
            SM,
            S,
            LM,
            AI,
            AQ,
            V,
            TV,
            CV,
            SV,
            LV,
            Raw
        }

        public override bool IsConnected
        {
            get
            {
                return _hProcess != IntPtr.Zero && _memBufferPvData != 0 && _memBufferLength > 0;
            }
        }

        public int ProcessId => _processId;
        public string ProcessPath => _processPath;
        public string DetectedCpuType => _detectedCpuType;
        public int MaxAddressLimit => _maxAddressLimit;

        public bool Attach()
        {
            lock (_ioLock)
            {
                try
                {
                    if (_hProcess != IntPtr.Zero)
                    {
                        try
                        {
                            Process existing = Process.GetProcessById(_processId);
                            if (existing != null && !existing.HasExited)
                            {
                                // Refresh SAFEARRAY data pointer in case project/simulator was restarted
                                if (RefreshSimulatorPointers())
                                {
                                    return true;
                                }
                            }
                        }
                        catch
                        {
                            // Process has exited or handle is stale
                        }

                        DetachInternal();
                    }

                    Process[] procs = Process.GetProcessesByName("HaiwellHappy");
                    if (procs.Length == 0)
                    {
                        return false;
                    }

                    Process target = procs[0];
                    int access = PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_VM_OPERATION;
                    IntPtr hProc = OpenProcess(access, false, target.Id);
                    if (hProc == IntPtr.Zero)
                    {
                        return false;
                    }

                    _hProcess = hProc;
                    _processId = target.Id;

                    try
                    {
                        string? moduleName = target.MainModule?.ModuleName;
                        if (moduleName != null && moduleName.Length > 0)
                        {
                            _processPath = moduleName;
                        }
                        else
                        {
                            _processPath = "HaiwellHappy.exe";
                        }
                    }
                    catch
                    {
                        _processPath = "HaiwellHappy.exe";
                    }

                    if (!RefreshSimulatorPointers())
                    {
                        DetachInternal();
                        return false;
                    }

                    _detectedCpuType = "Haiwell PLC Simulator";
                    return true;
                }
                catch
                {
                    DetachInternal();
                    return false;
                }
            }
        }

        public void Detach()
        {
            lock (_ioLock)
            {
                DetachInternal();
            }
        }

        private void DetachInternal()
        {
            if (_hProcess != IntPtr.Zero)
            {
                CloseHandle(_hProcess);
                _hProcess = IntPtr.Zero;
            }
            _processId = 0;
            _processPath = "";
            _detectedCpuType = "";
            _memBufferPvData = 0;
            _memBufferLength = 0;
            _areaBaseOverrides.Clear();
        }

        /// <summary>
        /// Reads VB6 SAFEARRAY descriptors from HaiwellHappy.exe static .data addresses.
        /// Returns true if the simulator memory buffer (0x00A03DC4) is allocated and valid.
        /// </summary>
        private bool RefreshSimulatorPointers()
        {
            uint pvData;
            uint byteCount;
            if (!TryReadSafeArray1D(ADDR_MEM_BUFFER_SA, out pvData, out byteCount))
            {
                _memBufferPvData = 0;
                _memBufferLength = 0;
                return false;
            }

            // Require at least minimal allocated Haiwell memory space
            if (pvData == 0 || byteCount < 4096)
            {
                _memBufferPvData = 0;
                _memBufferLength = 0;
                return false;
            }

            _memBufferPvData = pvData;
            _memBufferLength = byteCount;

            // Read max address limit (0x00A03DBC)
            uint rawLimit;
            if (TryReadUInt32(ADDR_MAX_LIMIT, out rawLimit))
            {
                if (rawLimit >= 1024 && rawLimit <= 65536)
                {
                    _maxAddressLimit = (int)rawLimit;
                }
            }

            // Optionally read live base address table (0x00A03D18) populated from Modlue_*.lst
            TryLoadDynamicAreaBaseTable();
            return true;
        }

        private void TryLoadDynamicAreaBaseTable()
        {
            uint tablePvData;
            uint tableCount;
            if (!TryReadSafeArray1D(ADDR_BASE_TABLE_SA, out tablePvData, out tableCount))
            {
                return;
            }

            // Area IDs 1..15 from decoder 0x005461C0
            if (tableCount < 16 || tablePvData == 0)
            {
                return;
            }

            byte[] buf = new byte[16 * 4];
            if (!ReadProcessMemory(_hProcess, new IntPtr(tablePvData), buf, buf.Length, out IntPtr read) || read.ToInt32() != buf.Length)
            {
                return;
            }

            int[] ids = new int[16];
            for (int i = 0; i < 16; i++)
            {
                ids[i] = BitConverter.ToInt32(buf, i * 4);
            }

            // Sanity-check before applying dynamic overrides (Y=1536, M=3072, V=33280)
            if (ids[2] == DEFAULT_BASE_Y && ids[5] == DEFAULT_BASE_M && ids[10] == DEFAULT_BASE_V)
            {
                _areaBaseOverrides[MemoryArea.X] = ids[1];
                _areaBaseOverrides[MemoryArea.Y] = ids[2];
                _areaBaseOverrides[MemoryArea.T] = ids[3];
                _areaBaseOverrides[MemoryArea.C] = ids[4];
                _areaBaseOverrides[MemoryArea.M] = ids[5];
                _areaBaseOverrides[MemoryArea.SM] = ids[6];
                _areaBaseOverrides[MemoryArea.AI] = ids[7];
                _areaBaseOverrides[MemoryArea.AQ] = ids[8];
                _areaBaseOverrides[MemoryArea.SV] = ids[9];
                _areaBaseOverrides[MemoryArea.V] = ids[10];
                _areaBaseOverrides[MemoryArea.TV] = ids[11];
                _areaBaseOverrides[MemoryArea.CV] = ids[12];
                _areaBaseOverrides[MemoryArea.LM] = ids[13];
                _areaBaseOverrides[MemoryArea.S] = ids[14];
                _areaBaseOverrides[MemoryArea.LV] = ids[15];
            }
        }

        private bool TryReadSafeArray1D(uint staticPtrAddr, out uint pvData, out uint elementCount)
        {
            pvData = 0;
            elementCount = 0;

            uint saPtr;
            if (!TryReadUInt32(staticPtrAddr, out saPtr) || saPtr == 0)
            {
                return false;
            }

            // VB6 SAFEARRAY struct is 24 bytes (1D)
            byte[] saBytes = new byte[24];
            if (!ReadProcessMemory(_hProcess, new IntPtr(saPtr), saBytes, saBytes.Length, out IntPtr bytesRead) || bytesRead.ToInt32() != saBytes.Length)
            {
                return false;
            }

            ushort cDims = BitConverter.ToUInt16(saBytes, 0);
            if (cDims != 1)
            {
                return false;
            }

            pvData = BitConverter.ToUInt32(saBytes, 0x0C);
            elementCount = BitConverter.ToUInt32(saBytes, 0x10);
            return pvData != 0 && elementCount > 0;
        }

        private bool TryReadUInt32(uint address, out uint value)
        {
            value = 0;
            byte[] buf = new byte[4];
            if (!ReadProcessMemory(_hProcess, new IntPtr(address), buf, 4, out IntPtr bytesRead) || bytesRead.ToInt32() != 4)
            {
                return false;
            }
            value = BitConverter.ToUInt32(buf, 0);
            return true;
        }

        public int GetAreaBaseAddress(MemoryArea area)
        {
            if (_areaBaseOverrides.TryGetValue(area, out int dynamicBase))
            {
                return dynamicBase;
            }

            switch (area)
            {
                case MemoryArea.X: return DEFAULT_BASE_X;
                case MemoryArea.Y: return DEFAULT_BASE_Y;
                case MemoryArea.M: return DEFAULT_BASE_M;
                case MemoryArea.T: return DEFAULT_BASE_T;
                case MemoryArea.C: return DEFAULT_BASE_C;
                case MemoryArea.SM: return DEFAULT_BASE_SM;
                case MemoryArea.S: return DEFAULT_BASE_S;
                case MemoryArea.LM: return DEFAULT_BASE_LM;
                case MemoryArea.AI: return DEFAULT_BASE_AI;
                case MemoryArea.AQ: return DEFAULT_BASE_AQ;
                case MemoryArea.V: return DEFAULT_BASE_V;
                case MemoryArea.TV: return DEFAULT_BASE_TV;
                case MemoryArea.CV: return DEFAULT_BASE_CV;
                case MemoryArea.SV: return DEFAULT_BASE_SV;
                case MemoryArea.LV: return DEFAULT_BASE_LV;
                case MemoryArea.Raw: return 0;
                default: return 0;
            }
        }

        public static bool IsBitArea(MemoryArea area)
        {
            switch (area)
            {
                case MemoryArea.X:
                case MemoryArea.Y:
                case MemoryArea.M:
                case MemoryArea.T:
                case MemoryArea.C:
                case MemoryArea.SM:
                case MemoryArea.S:
                case MemoryArea.LM:
                    return true;
                default:
                    return false;
            }
        }

        public int ResolveHaiwellAddress(MemoryArea area, int index)
        {
            if (index < 0)
            {
                return -1;
            }

            int baseAddr = GetAreaBaseAddress(area);
            int haiwellAddr = baseAddr + index;
            if (haiwellAddr < 0 || haiwellAddr > 65535)
            {
                return -1;
            }
            return haiwellAddr;
        }

        /// <summary>
        /// Parses Haiwell PLC addresses such as X0, Y7, M100, T0, C0, SM0, S0, LM0, AI0, AQ0, V10, TV0, CV0, SV9, LV0,
        /// bit-in-word notation like V10.0, or raw numeric Haiwell Modbus addresses like 33280.
        /// </summary>
        public static bool TryParseAddress(string address, out MemoryArea area, out int index, out int bitInWord)
        {
            area = MemoryArea.V;
            index = 0;
            bitInWord = -1;

            if (string.IsNullOrWhiteSpace(address))
            {
                return false;
            }

            string clean = address.Trim().ToUpperInvariant();

            // Check optional bit suffix (e.g., V10.0 or V10.15)
            string mainPart = clean;
            int dotIdx = clean.IndexOf('.');
            if (dotIdx > 0)
            {
                mainPart = clean.Substring(0, dotIdx);
                string bitStr = clean.Substring(dotIdx + 1);
                if (!int.TryParse(bitStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out bitInWord) || bitInWord < 0 || bitInWord > 15)
                {
                    return false;
                }
            }

            // Pure numeric address -> Raw Haiwell address (0..65535)
            if (int.TryParse(mainPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rawAddr))
            {
                if (rawAddr >= 0 && rawAddr <= 65535)
                {
                    area = MemoryArea.Raw;
                    index = rawAddr;
                    return true;
                }
                return false;
            }

            // Match 2-letter prefixes first so SM/LM/AI/AQ/TV/CV/SV/LV don't collide with S/T/C/V
            if (mainPart.StartsWith("SM"))
            {
                area = MemoryArea.SM;
                return TryParseIndex(mainPart.Substring(2), out index);
            }
            if (mainPart.StartsWith("LM"))
            {
                area = MemoryArea.LM;
                return TryParseIndex(mainPart.Substring(2), out index);
            }
            if (mainPart.StartsWith("AI"))
            {
                area = MemoryArea.AI;
                return TryParseIndex(mainPart.Substring(2), out index);
            }
            if (mainPart.StartsWith("AQ"))
            {
                area = MemoryArea.AQ;
                return TryParseIndex(mainPart.Substring(2), out index);
            }
            if (mainPart.StartsWith("TV"))
            {
                area = MemoryArea.TV;
                return TryParseIndex(mainPart.Substring(2), out index);
            }
            if (mainPart.StartsWith("CV"))
            {
                area = MemoryArea.CV;
                return TryParseIndex(mainPart.Substring(2), out index);
            }
            if (mainPart.StartsWith("SV"))
            {
                area = MemoryArea.SV;
                return TryParseIndex(mainPart.Substring(2), out index);
            }
            if (mainPart.StartsWith("LV"))
            {
                area = MemoryArea.LV;
                return TryParseIndex(mainPart.Substring(2), out index);
            }

            // Match 1-letter prefixes
            char prefix = mainPart[0];
            string numPart = mainPart.Substring(1);
            switch (prefix)
            {
                case 'X':
                    area = MemoryArea.X;
                    return TryParseIndex(numPart, out index);
                case 'Y':
                    area = MemoryArea.Y;
                    return TryParseIndex(numPart, out index);
                case 'M':
                    area = MemoryArea.M;
                    return TryParseIndex(numPart, out index);
                case 'T':
                    area = MemoryArea.T;
                    return TryParseIndex(numPart, out index);
                case 'C':
                    area = MemoryArea.C;
                    return TryParseIndex(numPart, out index);
                case 'S':
                    area = MemoryArea.S;
                    return TryParseIndex(numPart, out index);
                case 'V':
                    area = MemoryArea.V;
                    return TryParseIndex(numPart, out index);
                default:
                    return false;
            }
        }

        private static bool TryParseIndex(string s, out int index)
        {
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
            {
                return index >= 0 && index <= 65535;
            }
            return false;
        }

        public bool? ReadBit(string address)
        {
            if (!TryParseAddress(address, out MemoryArea area, out int index, out int bitInWord))
            {
                return null;
            }
            return ReadBit(area, index, bitInWord);
        }

        public bool? ReadBit(MemoryArea area, int index, int bitInWord = -1)
        {
            int haiwellAddr = ResolveHaiwellAddress(area, index);
            if (haiwellAddr < 0)
            {
                return null;
            }

            // If bit-in-word is specified on a word area (e.g. V10.3), extract that bit from the 16-bit word
            if (bitInWord >= 0 && !IsBitArea(area))
            {
                ushort? wordVal = ReadRawWord(haiwellAddr);
                if (!wordVal.HasValue)
                {
                    return null;
                }
                return ((wordVal.Value >> bitInWord) & 1) != 0;
            }

            return ReadRawBit(haiwellAddr);
        }

        public bool WriteBit(string address, bool value)
        {
            if (!TryParseAddress(address, out MemoryArea area, out int index, out int bitInWord))
            {
                return false;
            }
            return WriteBit(area, index, value, bitInWord);
        }

        public bool WriteBit(MemoryArea area, int index, bool value, int bitInWord = -1)
        {
            int haiwellAddr = ResolveHaiwellAddress(area, index);
            if (haiwellAddr < 0)
            {
                return false;
            }

            if (bitInWord >= 0 && !IsBitArea(area))
            {
                lock (_ioLock)
                {
                    ushort? cur = ReadRawWordInternal(haiwellAddr);
                    if (!cur.HasValue)
                    {
                        return false;
                    }

                    ushort next;
                    if (value)
                    {
                        next = (ushort)(cur.Value | (1 << bitInWord));
                    }
                    else
                    {
                        next = (ushort)(cur.Value & ~(1 << bitInWord));
                    }
                    return WriteRawWordInternal(haiwellAddr, next);
                }
            }

            return WriteRawBit(haiwellAddr, value);
        }

        public ushort? ReadWord(string address)
        {
            if (!TryParseAddress(address, out MemoryArea area, out int index, out _))
            {
                return null;
            }
            return ReadWord(area, index);
        }

        public ushort? ReadWord(MemoryArea area, int index)
        {
            int haiwellAddr = ResolveHaiwellAddress(area, index);
            if (haiwellAddr < 0)
            {
                return null;
            }
            return ReadRawWord(haiwellAddr);
        }

        public bool WriteWord(string address, ushort value)
        {
            if (!TryParseAddress(address, out MemoryArea area, out int index, out _))
            {
                return false;
            }
            return WriteWord(area, index, value);
        }

        public bool WriteWord(MemoryArea area, int index, ushort value)
        {
            int haiwellAddr = ResolveHaiwellAddress(area, index);
            if (haiwellAddr < 0)
            {
                return false;
            }
            return WriteRawWord(haiwellAddr, value);
        }

        public bool? ReadRawBit(int haiwellAddress)
        {
            lock (_ioLock)
            {
                ushort? raw = ReadRawWordInternal(haiwellAddress);
                if (!raw.HasValue)
                {
                    return null;
                }
                return (raw.Value & 0x00FF) != 0;
            }
        }

        public bool WriteRawBit(int haiwellAddress, bool value)
        {
            lock (_ioLock)
            {
                if (!IsConnected)
                {
                    return false;
                }

                long byteOffset = (long)haiwellAddress * 2L;
                if (byteOffset < 0 || byteOffset + 2 > _memBufferLength)
                {
                    return false;
                }

                byte[] payload = new byte[2];
                if (value)
                {
                    // HaiwellHappy evaluates ON bits as 0xFF (VB6 Boolean True low byte)
                    payload[0] = 0xFF;
                    payload[1] = 0x00;
                }
                else
                {
                    payload[0] = 0x00;
                    payload[1] = 0x00;
                }

                // Update HaiwellHappy's simulator X input source array (0x00A03910) so the PLC scan does not overwrite X back
                WriteSimulatorInputX(haiwellAddress, value);

                IntPtr targetAddr = new IntPtr(_memBufferPvData + (uint)byteOffset);
                return WriteProcessMemory(_hProcess, targetAddr, payload, 2, out IntPtr written) && written.ToInt32() == 2;
            }
        }

        public ushort? ReadRawWord(int haiwellAddress)
        {
            lock (_ioLock)
            {
                return ReadRawWordInternal(haiwellAddress);
            }
        }

        public bool WriteRawWord(int haiwellAddress, ushort value)
        {
            lock (_ioLock)
            {
                return WriteRawWordInternal(haiwellAddress, value);
            }
        }

        public ushort[]? ReadRawWords(int startHaiwellAddress, int count)
        {
            lock (_ioLock)
            {
                if (!IsConnected || count <= 0 || startHaiwellAddress < 0)
                {
                    return null;
                }

                long byteOffset = (long)startHaiwellAddress * 2L;
                int byteLen = count * 2;
                if (byteOffset + byteLen > _memBufferLength)
                {
                    return null;
                }

                byte[] rawBytes = new byte[byteLen];
                IntPtr targetAddr = new IntPtr(_memBufferPvData + (uint)byteOffset);
                if (!ReadProcessMemory(_hProcess, targetAddr, rawBytes, byteLen, out IntPtr read) || read.ToInt32() != byteLen)
                {
                    return null;
                }

                ushort[] result = new ushort[count];
                for (int i = 0; i < count; i++)
                {
                    result[i] = BitConverter.ToUInt16(rawBytes, i * 2);
                }
                return result;
            }
        }

        public bool WriteRawWords(int startHaiwellAddress, ushort[] values)
        {
            lock (_ioLock)
            {
                if (!IsConnected || values == null || values.Length == 0 || startHaiwellAddress < 0)
                {
                    return false;
                }

                long byteOffset = (long)startHaiwellAddress * 2L;
                int byteLen = values.Length * 2;
                if (byteOffset + byteLen > _memBufferLength)
                {
                    return false;
                }

                byte[] rawBytes = new byte[byteLen];
                for (int i = 0; i < values.Length; i++)
                {
                    rawBytes[i * 2] = (byte)(values[i] & 0xFF);
                    rawBytes[i * 2 + 1] = (byte)((values[i] >> 8) & 0xFF);
                }

                // Propagate X input writes into HaiwellHappy's simulator X source table (0x00A03910)
                int xBase = GetAreaBaseAddress(MemoryArea.X);
                int rangeEnd = startHaiwellAddress + values.Length - 1;
                if (startHaiwellAddress <= xBase + 1023 && rangeEnd >= xBase)
                {
                    for (int i = 0; i < values.Length; i++)
                    {
                        int addr = startHaiwellAddress + i;
                        if (addr >= xBase && addr < xBase + 1024)
                        {
                            bool bitState = (values[i] & 0x00FF) != 0;
                            WriteSimulatorInputX(addr, bitState);
                        }
                    }
                }

                IntPtr targetAddr = new IntPtr(_memBufferPvData + (uint)byteOffset);
                return WriteProcessMemory(_hProcess, targetAddr, rawBytes, byteLen, out IntPtr written) && written.ToInt32() == byteLen;
            }
        }

        /// <summary>
        /// Writes a digital input state (1 = ON, 0 = OFF) into HaiwellHappy's live simulator X source table (0x00A03910).
        /// Resolves the VB6 1D Long() SAFEARRAY descriptor dynamically so ReDim/restarts never target a stale pointer.
        /// </summary>
        private void WriteSimulatorInputX(int haiwellAddress, bool value)
        {
            int xBase = GetAreaBaseAddress(MemoryArea.X);
            if (haiwellAddress < xBase || haiwellAddress >= xBase + 1024)
            {
                return;
            }

            uint saPtr;
            if (!TryReadUInt32(ADDR_SIM_X_SA, out saPtr) || saPtr == 0)
            {
                return;
            }

            byte[] saBytes = new byte[24];
            if (!ReadProcessMemory(_hProcess, new IntPtr(saPtr), saBytes, saBytes.Length, out IntPtr read) || read.ToInt32() != saBytes.Length)
            {
                return;
            }

            ushort cDims = BitConverter.ToUInt16(saBytes, 0);
            uint cbElem = BitConverter.ToUInt32(saBytes, 4);
            uint pvData = BitConverter.ToUInt32(saBytes, 12);
            uint cElem = BitConverter.ToUInt32(saBytes, 16);
            int lBound = BitConverter.ToInt32(saBytes, 20);

            if (cDims != 1 || cbElem != 4 || pvData == 0 || cElem == 0)
            {
                return;
            }

            int xIndex = haiwellAddress - xBase;
            int arrayOffset = xIndex - lBound;
            if (arrayOffset < 0 || (uint)arrayOffset >= cElem)
            {
                return;
            }

            int rawState;
            if (value)
            {
                rawState = 1;
            }
            else
            {
                rawState = 0;
            }

            byte[] stateBytes = BitConverter.GetBytes(rawState);
            IntPtr elemAddr = new IntPtr(pvData + (uint)(arrayOffset * 4));
            WriteProcessMemory(_hProcess, elemAddr, stateBytes, 4, out _);
        }

        private ushort? ReadRawWordInternal(int haiwellAddress)
        {
            if (!IsConnected || haiwellAddress < 0)
            {
                return null;
            }

            long byteOffset = (long)haiwellAddress * 2L;
            if (byteOffset + 2 > _memBufferLength)
            {
                return null;
            }

            byte[] buf = new byte[2];
            IntPtr targetAddr = new IntPtr(_memBufferPvData + (uint)byteOffset);
            if (!ReadProcessMemory(_hProcess, targetAddr, buf, 2, out IntPtr read) || read.ToInt32() != 2)
            {
                return null;
            }

            return BitConverter.ToUInt16(buf, 0);
        }

        private bool WriteRawWordInternal(int haiwellAddress, ushort value)
        {
            if (!IsConnected || haiwellAddress < 0)
            {
                return false;
            }

            long byteOffset = (long)haiwellAddress * 2L;
            if (byteOffset + 2 > _memBufferLength)
            {
                return false;
            }

            byte[] buf = new byte[2];
            buf[0] = (byte)(value & 0xFF);
            buf[1] = (byte)((value >> 8) & 0xFF);

            IntPtr targetAddr = new IntPtr(_memBufferPvData + (uint)byteOffset);
            return WriteProcessMemory(_hProcess, targetAddr, buf, 2, out IntPtr written) && written.ToInt32() == 2;
        }

        public override void Dispose()
        {
            Detach();
        }
    }
}
