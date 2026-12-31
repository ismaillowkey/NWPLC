using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Runtime;

namespace NetToIDECWindldr.Core
{
    /// <summary>
    /// Connects directly to the running IDEC WindLDR PLC Simulator (<c>WINDLDR.exe</c>, .NET x86)
    /// by resolving <c>SimPLC.instance.m_DeviceMemory</c> via ClrMD (no modification to WindLDR files)
    /// and performing fast direct <c>ReadProcessMemory</c> / <c>WriteProcessMemory</c> access
    /// against each device's live <c>List&lt;byte&gt;</c> backing array.
    /// Works seamlessly during normal standalone WindLDR Simulation mode.
    /// </summary>
    public class WindLdrSimulatorEngine : IIdecSimulatorEngine
    {
        public enum MemoryArea
        {
            I,   // External Input Relay (X/I, bit)
            Q,   // External Output Relay (Y/Q, bit)
            M,   // Internal Relay (M, bit)
            R,   // Shift Register (R, bit)
            T,   // Timer contact (bit)
            C,   // Counter contact (bit)
            L,   // Link Relay (bit)
            D,   // Data Register (word)
            TP,  // Timer Preset (word)
            TC,  // Timer Current (word)
            CP,  // Counter Preset (word)
            CC   // Counter Current (word)
        }

        private sealed class DeviceBufferInfo
        {
            public string FieldName = string.Empty;
            public ulong DeviceObjectAddr;
            public ulong ListObjectAddr;
            public ulong ArrayObjectAddr;
            public ulong DataStartAddr;
            public int ArrayCapacity;
            public int ByteLength;
            public int NumberOfPoints;
            public int DeviceType; // 0=OctalBit, 1=DecimalBit, 2=Word, 3=Byte4
            public int EndianType; // 0=Little, 1=Big, 2=LinkRegister
            public int ElementSize; // 4 on x86 (Array header: MT(4) + Len(4) => data at +8)
        }

        private const int PROCESS_VM_READ = 0x0010;
        private const int PROCESS_VM_WRITE = 0x0020;
        private const int PROCESS_VM_OPERATION = 0x0008;
        private const int PROCESS_QUERY_INFORMATION = 0x0400;
        private const uint STILL_ACTIVE = 259;
        private const int RESOLVE_RETRY_INTERVAL_MS = 2000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(int dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int dwSize, out IntPtr lpNumberOfBytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int dwSize, out IntPtr lpNumberOfBytesWritten);

        private readonly object _ioLock = new object();
        private readonly Dictionary<MemoryArea, DeviceBufferInfo> _buffers = new Dictionary<MemoryArea, DeviceBufferInfo>();
        private DeviceBufferInfo? _realInputBuffer;
        private DeviceBufferInfo? _realOutputBuffer;
        private DeviceBufferInfo? _inputForceStatusBuffer;
        private DeviceBufferInfo? _inputForceSettingBuffer;

        private IntPtr _hProcess = IntPtr.Zero;
        private bool _isConnected;
        private bool _isSimulationActive;
        private int _processId;
        private string _processPath = string.Empty;
        private string _detectedCpuType = "IDEC WindLDR Simulator";
        private int _operandSize = 5;
        private ulong _lastDeviceMemoryAddr;
        private DateTime _lastResolveAttemptUtc = DateTime.MinValue;
        private bool _disposed;

        public bool IsConnected
        {
            get { return _isConnected && _isSimulationActive && _hProcess != IntPtr.Zero; }
        }

        public bool IsSimulationActive
        {
            get { return _isSimulationActive; }
        }

        public int ProcessId
        {
            get { return _processId; }
        }

        public string ProcessPath
        {
            get { return _processPath; }
        }

        public string DetectedCpuType
        {
            get { return _detectedCpuType; }
        }

        public string ActiveSendPipeName
        {
            get { return "Direct CLR RAM (SimPLC.m_DeviceMemory)"; }
        }

        public string ActiveReceivePipeName
        {
            get { return _processId > 0 ? $"WINDLDR.exe (PID {_processId})" : string.Empty; }
        }

        public int OperandSize
        {
            get { return _operandSize; }
        }

        /// <summary>
        /// Attaches to the running <c>WINDLDR.exe</c> process and resolves all live <c>DeviceMemory</c>
        /// backing arrays via ClrMD. Supports standalone Simulation mode without WindOI-NV4.
        /// </summary>
        public bool Attach()
        {
            lock (_ioLock)
            {
                if (_disposed)
                {
                    return false;
                }

                // Fast path: if already attached and the target process + cached arrays are still alive,
                // return immediately without touching ClrMD (prevents 20Hz DAC runtime memory leaks on x86).
                if (_isConnected && _isSimulationActive && _hProcess != IntPtr.Zero)
                {
                    if (IsTargetProcessAlive() && AreCoreBuffersAlive())
                    {
                        return true;
                    }

                    // Target exited or simulation arrays were relocated -> fall through to full re-attach.
                    _isSimulationActive = false;
                    _isConnected = false;
                }

                // Throttle expensive ClrMD resolution retries to avoid CPU/RAM spikes while waiting for Simulation.
                double msSinceLastResolve = (DateTime.UtcNow - _lastResolveAttemptUtc).TotalMilliseconds;
                if (_lastResolveAttemptUtc != DateTime.MinValue && msSinceLastResolve < RESOLVE_RETRY_INTERVAL_MS)
                {
                    return false;
                }

                // 1. Find WINDLDR.exe process
                Process[] procs = Process.GetProcessesByName("WINDLDR");
                if (procs == null || procs.Length == 0)
                {
                    DetachInternal();
                    return false;
                }

                Process target = procs[0];
                int pid = target.Id;
                string procPath = string.Empty;
                try
                {
                    if (target.MainModule != null)
                    {
                        procPath = target.MainModule.FileName ?? string.Empty;
                    }
                }
                catch
                {
                    procPath = string.Empty;
                }

                for (int i = 1; i < procs.Length; i++)
                {
                    try { procs[i].Dispose(); } catch { }
                }
                try { target.Dispose(); } catch { }

                // 2. Open native process handle for ReadProcessMemory / WriteProcessMemory
                if (_processId != pid || _hProcess == IntPtr.Zero)
                {
                    CloseProcessHandle();
                    _hProcess = OpenProcess(PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_VM_OPERATION | PROCESS_QUERY_INFORMATION, false, pid);
                    if (_hProcess == IntPtr.Zero)
                    {
                        DetachInternal();
                        _detectedCpuType = "Cannot open WINDLDR.exe (run as Admin?)";
                        return false;
                    }
                    _processId = pid;
                    _processPath = procPath;
                }

                // 3. Resolve SimPLC.instance.m_DeviceMemory via ClrMD (throttled & disposed)
                bool resolved = ResolveDeviceMemory(pid);
                if (!resolved)
                {
                    _isSimulationActive = false;
                    _isConnected = false;
                    return false;
                }

                _isSimulationActive = true;
                _isConnected = true;
                return true;
            }
        }

        private bool IsTargetProcessAlive()
        {
            if (_hProcess == IntPtr.Zero)
            {
                return false;
            }

            uint exitCode;
            if (!GetExitCodeProcess(_hProcess, out exitCode))
            {
                return false;
            }

            if (exitCode == STILL_ACTIVE)
            {
                return true;
            }

            return false;
        }

        private bool AreCoreBuffersAlive()
        {
            if (_buffers.TryGetValue(MemoryArea.I, out var iBuf))
            {
                if (!VerifyBufferAlive(iBuf))
                {
                    return false;
                }
            }
            else if (_realInputBuffer != null)
            {
                if (!VerifyBufferAlive(_realInputBuffer))
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            if (_buffers.TryGetValue(MemoryArea.D, out var dBuf))
            {
                if (!VerifyBufferAlive(dBuf))
                {
                    return false;
                }
            }

            return true;
        }

        private bool ResolveDeviceMemory(int pid)
        {
            _lastResolveAttemptUtc = DateTime.UtcNow;

            try
            {
                using (DataTarget dt = DataTarget.AttachToProcess(pid, suspend: false))
                {
                    if (dt.ClrVersions == null || dt.ClrVersions.Length == 0)
                    {
                        _detectedCpuType = "WINDLDR.exe CLR not found";
                        return false;
                    }

                    using (ClrRuntime runtime = dt.ClrVersions[0].CreateRuntime())
                    {
                        ClrObject simPlcObj = FindSimPlcInstance(runtime);

                        if (simPlcObj.IsNull)
                        {
                            _detectedCpuType = "WINDLDR.exe Running (Start Simulation)";
                            return false;
                        }

                        ClrObject devMemObj = simPlcObj.ReadObjectField("m_DeviceMemory");
                        if (devMemObj.IsNull)
                        {
                            _detectedCpuType = "WINDLDR.exe Running (Simulation Initializing)";
                            return false;
                        }

                        // Populate buffer map from live DeviceMemory fields
                        Dictionary<MemoryArea, DeviceBufferInfo> newBuffers = new Dictionary<MemoryArea, DeviceBufferInfo>();
                        int pointerSize = dt.DataReader.PointerSize;

                        TryAddBuffer(newBuffers, MemoryArea.I, devMemObj, "m_Input", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.Q, devMemObj, "m_Output", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.M, devMemObj, "m_InternalRelay", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.R, devMemObj, "m_ShiftRegister", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.T, devMemObj, "m_Timer", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.C, devMemObj, "m_Counter", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.L, devMemObj, "m_LinkRegister", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.D, devMemObj, "m_DataRegister", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.TP, devMemObj, "m_TimerPreset", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.TC, devMemObj, "m_TimerCurrent", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.CP, devMemObj, "m_CounterPreset", pointerSize);
                        TryAddBuffer(newBuffers, MemoryArea.CC, devMemObj, "m_CounterCurrent", pointerSize);

                        var realIn = ReadDeviceBuffer(devMemObj, "m_RealInput", pointerSize);
                        var realOut = ReadDeviceBuffer(devMemObj, "m_RealOutput", pointerSize);
                        var inStatus = ReadDeviceBuffer(devMemObj, "inputStatus", pointerSize);
                        var inSetting = ReadDeviceBuffer(devMemObj, "inputSetting", pointerSize);

                        if (!newBuffers.ContainsKey(MemoryArea.I) && realIn == null)
                        {
                            _detectedCpuType = "WINDLDR.exe Simulation Memory Not Ready";
                            return false;
                        }

                        // Commit resolved pointers
                        _buffers.Clear();
                        foreach (KeyValuePair<MemoryArea, DeviceBufferInfo> kv in newBuffers)
                        {
                            _buffers[kv.Key] = kv.Value;
                        }
                        _realInputBuffer = realIn;
                        _realOutputBuffer = realOut;
                        _inputForceStatusBuffer = inStatus;
                        _inputForceSettingBuffer = inSetting;
                        _lastDeviceMemoryAddr = devMemObj.Address;

                        // Detect operand width / CPU label from data register word capacity
                        int dWords = 0;
                        if (newBuffers.TryGetValue(MemoryArea.D, out var dBuf))
                        {
                            dWords = dBuf.ByteLength / 2;
                        }

                        if (dWords >= 10000)
                        {
                            _operandSize = 5;
                            _detectedCpuType = "IDEC FC6A Simulator";
                        }
                        else
                        {
                            _operandSize = 4;
                            _detectedCpuType = "IDEC WindLDR Simulator";
                        }

                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                _detectedCpuType = "Attach error: " + ex.Message;
                return false;
            }
        }

        private static ClrObject FindSimPlcInstance(ClrRuntime runtime)
        {
            bool foundStaticField = false;

            // Fast path: inspect MonitorSimulationManager.dll module directly
            foreach (ClrModule mod in runtime.EnumerateModules())
            {
                var moduleName = mod.Name;
                if (string.IsNullOrEmpty(moduleName))
                {
                    continue;
                }

                if (moduleName!.IndexOf("MonitorSimulationManager", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var simPlcType = mod.GetTypeByName("WindLDR.MonitorSimulationManager.Simulation.SimPLC");
                    if (simPlcType != null)
                    {
                        var instField = simPlcType.GetStaticFieldByName("instance");
                        if (instField != null)
                        {
                            foundStaticField = true;
                            foreach (ClrAppDomain domain in runtime.AppDomains)
                            {
                                ClrObject obj = instField.ReadObject(domain);
                                if (!obj.IsNull)
                                {
                                    return obj;
                                }
                            }
                        }
                    }
                }
            }

            // Skip expensive full heap walk when the static field exists and is simply null (simulation stopped).
            if (foundStaticField)
            {
                return default(ClrObject);
            }

            // Fallback: scan live heap for SimPLC object with non-null m_DeviceMemory
            if (runtime.Heap.CanWalkHeap)
            {
                foreach (ClrObject obj in runtime.Heap.EnumerateObjects())
                {
                    if (obj.Type != null && obj.Type.Name == "WindLDR.MonitorSimulationManager.Simulation.SimPLC")
                    {
                        ClrObject devMem = obj.ReadObjectField("m_DeviceMemory");
                        if (!devMem.IsNull)
                        {
                            return obj;
                        }
                    }
                }
            }

            return default(ClrObject);
        }

        private static void TryAddBuffer(Dictionary<MemoryArea, DeviceBufferInfo> map, MemoryArea area, ClrObject devMemObj, string fieldName, int pointerSize)
        {
            var info = ReadDeviceBuffer(devMemObj, fieldName, pointerSize);
            if (info != null)
            {
                map[area] = info;
            }
        }

        private static DeviceBufferInfo? ReadDeviceBuffer(ClrObject devMemObj, string fieldName, int pointerSize)
        {
            ClrObject devObj = devMemObj.ReadObjectField(fieldName);
            if (devObj.IsNull)
            {
                return null;
            }

            ClrObject listObj = devObj.ReadObjectField("m_lstData");
            if (listObj.IsNull)
            {
                return null;
            }

            ClrObject arrayObj = listObj.ReadObjectField("_items");
            if (arrayObj.IsNull || !arrayObj.IsArray)
            {
                return null;
            }

            ClrArray arr = arrayObj.AsArray();
            if (arr.Length <= 0)
            {
                return null;
            }

            int listSize = 0;
            try
            {
                listSize = listObj.ReadField<int>("_size");
            }
            catch
            {
                listSize = arr.Length;
            }

            int numPoints = 0;
            try
            {
                numPoints = devObj.ReadField<int>("m_iNumberOfPoints");
            }
            catch
            {
                numPoints = listSize;
            }

            int devType = 1;
            try
            {
                devType = devObj.ReadField<int>("m_eDeviceType");
            }
            catch
            {
                devType = 1;
            }

            int endianType = 0;
            try
            {
                endianType = devObj.ReadField<int>("m_eEndianType");
            }
            catch
            {
                endianType = 0;
            }

            // On .NET x86/x64, byte[] data starts immediately after MethodTable + Length (2 * pointerSize)
            ulong dataStart = arrayObj.Address + (ulong)(pointerSize * 2);

            return new DeviceBufferInfo
            {
                FieldName = fieldName,
                DeviceObjectAddr = devObj.Address,
                ListObjectAddr = listObj.Address,
                ArrayObjectAddr = arrayObj.Address,
                DataStartAddr = dataStart,
                ArrayCapacity = arr.Length,
                ByteLength = listSize > 0 ? Math.Min(listSize, arr.Length) : arr.Length,
                NumberOfPoints = numPoints,
                DeviceType = devType,
                EndianType = endianType,
                ElementSize = pointerSize
            };
        }

        private bool VerifyBufferAlive(DeviceBufferInfo info)
        {
            if (info == null || _hProcess == IntPtr.Zero || info.ArrayObjectAddr == 0)
            {
                return false;
            }

            // Array Length sits at ArrayObjectAddr + pointerSize
            byte[] lenBytes = new byte[4];
            IntPtr lenAddr = new IntPtr((long)(info.ArrayObjectAddr + (ulong)info.ElementSize));
            if (!ReadProcessMemory(_hProcess, lenAddr, lenBytes, 4, out IntPtr read) || read.ToInt32() != 4)
            {
                return false;
            }

            int currentLen = BitConverter.ToInt32(lenBytes, 0);
            if (currentLen == info.ArrayCapacity)
            {
                return true;
            }

            return false;
        }

        private bool EnsureValidBuffer(MemoryArea area, out DeviceBufferInfo info)
        {
            info = null!;
            if (!IsConnected)
            {
                return false;
            }

            if (_buffers.TryGetValue(area, out info!) && VerifyBufferAlive(info))
            {
                return true;
            }

            // GC compacted or WindLDR restarted simulation -> re-resolve (throttled)
            double msSinceLastResolve = (DateTime.UtcNow - _lastResolveAttemptUtc).TotalMilliseconds;
            if (_lastResolveAttemptUtc != DateTime.MinValue && msSinceLastResolve < RESOLVE_RETRY_INTERVAL_MS)
            {
                return false;
            }

            if (ResolveDeviceMemory(_processId) && _buffers.TryGetValue(area, out info!) && VerifyBufferAlive(info))
            {
                return true;
            }

            return false;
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
            CloseProcessHandle();
            _buffers.Clear();
            _realInputBuffer = null;
            _realOutputBuffer = null;
            _inputForceStatusBuffer = null;
            _inputForceSettingBuffer = null;
            _isConnected = false;
            _isSimulationActive = false;
            _processId = 0;
            _processPath = string.Empty;
            _lastDeviceMemoryAddr = 0;
            _detectedCpuType = "IDEC WindLDR Simulator";
        }

        private void CloseProcessHandle()
        {
            if (_hProcess != IntPtr.Zero)
            {
                try { CloseHandle(_hProcess); } catch { }
                _hProcess = IntPtr.Zero;
            }
        }

        #region Public Address API

        public bool? ReadBit(string address)
        {
            MemoryArea area;
            int index;
            int bitInWord;
            if (!TryParseAddress(address, out area, out index, out bitInWord))
            {
                return null;
            }
            return ReadBit(area, index, bitInWord);
        }

        public bool? ReadBit(MemoryArea area, int index, int bitInWord = -1)
        {
            lock (_ioLock)
            {
                if (!IsConnected || index < 0)
                {
                    return null;
                }

                // Bit-within-word access (e.g. D100.5)
                if (bitInWord >= 0 && bitInWord <= 15)
                {
                    ushort? word = ReadWordInternal(area, index);
                    if (!word.HasValue)
                    {
                        return null;
                    }
                    return ((word.Value >> bitInWord) & 1) == 1;
                }

                DeviceBufferInfo buf;
                if (!EnsureValidBuffer(area, out buf))
                {
                    return null;
                }

                return ReadBitFromBuffer(buf, index);
            }
        }

        private bool? ReadBitFromBuffer(DeviceBufferInfo buf, int bitIndex)
        {
            int byteOffset = bitIndex / 8;
            int bitMask = 1 << (bitIndex % 8);
            if (byteOffset < 0 || byteOffset >= buf.ByteLength)
            {
                return null;
            }

            byte[] b = new byte[1];
            IntPtr addr = new IntPtr((long)(buf.DataStartAddr + (ulong)byteOffset));
            if (!ReadProcessMemory(_hProcess, addr, b, 1, out IntPtr read) || read.ToInt32() != 1)
            {
                return null;
            }

            return (b[0] & bitMask) != 0;
        }

        private bool WriteBitToBuffer(DeviceBufferInfo buf, int bitIndex, bool value)
        {
            if (buf == null)
            {
                return false;
            }

            int byteOffset = bitIndex / 8;
            int bitMask = 1 << (bitIndex % 8);
            if (byteOffset < 0 || byteOffset >= buf.ByteLength)
            {
                return false;
            }

            IntPtr addr = new IntPtr((long)(buf.DataStartAddr + (ulong)byteOffset));
            byte[] b = new byte[1];
            if (!ReadProcessMemory(_hProcess, addr, b, 1, out IntPtr read) || read.ToInt32() != 1)
            {
                return false;
            }

            if (value)
            {
                b[0] = (byte)(b[0] | bitMask);
            }
            else
            {
                b[0] = (byte)(b[0] & ~bitMask);
            }

            return WriteProcessMemory(_hProcess, addr, b, 1, out IntPtr written) && written.ToInt32() == 1;
        }

        public bool WriteBit(string address, bool value)
        {
            MemoryArea area;
            int index;
            int bitInWord;
            if (!TryParseAddress(address, out area, out index, out bitInWord))
            {
                return false;
            }
            return WriteBit(area, index, value, bitInWord);
        }

        public bool WriteBit(MemoryArea area, int index, bool value, int bitInWord = -1)
        {
            lock (_ioLock)
            {
                if (!IsConnected || index < 0)
                {
                    return false;
                }

                // Bit-within-word access (e.g. D100.5)
                if (bitInWord >= 0 && bitInWord <= 15)
                {
                    ushort? current = ReadWordInternal(area, index);
                    if (!current.HasValue)
                    {
                        return false;
                    }

                    ushort updated = current.Value;
                    if (value)
                    {
                        updated = (ushort)(updated | (1 << bitInWord));
                    }
                    else
                    {
                        updated = (ushort)(updated & ~(1 << bitInWord));
                    }
                    return WriteWordInternal(area, index, updated);
                }

                DeviceBufferInfo buf;
                if (!EnsureValidBuffer(area, out buf))
                {
                    return false;
                }

                bool ok = WriteBitToBuffer(buf, index, value);

                // For External Inputs (I / X): update m_RealInput so InputRefresh() keeps our value
                // without permanently locking WindLDR's own Forced I/O flag.
                if (area == MemoryArea.I)
                {
                    if (_realInputBuffer != null && VerifyBufferAlive(_realInputBuffer))
                    {
                        WriteBitToBuffer(_realInputBuffer, index, value);
                    }
                }
                else if (area == MemoryArea.Q)
                {
                    if (_realOutputBuffer != null && VerifyBufferAlive(_realOutputBuffer))
                    {
                        WriteBitToBuffer(_realOutputBuffer, index, value);
                    }
                }

                return ok;
            }
        }

        public ushort? ReadWord(string address)
        {
            MemoryArea area;
            int index;
            int bitInWord;
            if (!TryParseAddress(address, out area, out index, out bitInWord))
            {
                return null;
            }
            return ReadWord(area, index);
        }

        public ushort? ReadWord(MemoryArea area, int index)
        {
            lock (_ioLock)
            {
                return ReadWordInternal(area, index);
            }
        }

        private ushort? ReadWordInternal(MemoryArea area, int index)
        {
            var words = ReadWordsInternal(area, index, 1);
            if (words != null && words.Length >= 1)
            {
                return words[0];
            }
            return null;
        }

        public bool WriteWord(string address, ushort value)
        {
            MemoryArea area;
            int index;
            int bitInWord;
            if (!TryParseAddress(address, out area, out index, out bitInWord))
            {
                return false;
            }
            return WriteWord(area, index, value);
        }

        public bool WriteWord(MemoryArea area, int index, ushort value)
        {
            lock (_ioLock)
            {
                return WriteWordInternal(area, index, value);
            }
        }

        private bool WriteWordInternal(MemoryArea area, int index, ushort value)
        {
            return WriteWordsInternal(area, index, new ushort[] { value });
        }

        public bool[]? ReadBits(MemoryArea area, int startIndex, int count)
        {
            lock (_ioLock)
            {
                if (!IsConnected || startIndex < 0 || count <= 0)
                {
                    return null;
                }

                DeviceBufferInfo buf;
                if (!EnsureValidBuffer(area, out buf))
                {
                    return null;
                }

                int firstByte = startIndex / 8;
                int lastByte = (startIndex + count - 1) / 8;
                int byteCount = (lastByte - firstByte) + 1;
                if (firstByte < 0 || firstByte + byteCount > buf.ByteLength)
                {
                    return null;
                }

                byte[] raw = new byte[byteCount];
                IntPtr addr = new IntPtr((long)(buf.DataStartAddr + (ulong)firstByte));
                if (!ReadProcessMemory(_hProcess, addr, raw, byteCount, out IntPtr read) || read.ToInt32() != byteCount)
                {
                    return null;
                }

                bool[] result = new bool[count];
                for (int i = 0; i < count; i++)
                {
                    int bitPos = startIndex + i;
                    int relByte = (bitPos / 8) - firstByte;
                    int mask = 1 << (bitPos % 8);
                    result[i] = (raw[relByte] & mask) != 0;
                }

                return result;
            }
        }

        public ushort[]? ReadWords(MemoryArea area, int startIndex, int count)
        {
            lock (_ioLock)
            {
                return ReadWordsInternal(area, startIndex, count);
            }
        }

        private ushort[]? ReadWordsInternal(MemoryArea area, int startIndex, int count)
        {
            if (!IsConnected || startIndex < 0 || count <= 0)
            {
                return null;
            }

            DeviceBufferInfo buf;
            if (!EnsureValidBuffer(area, out buf))
            {
                return null;
            }

            int byteOffset = startIndex * 2;
            int byteCount = count * 2;
            if (byteOffset < 0 || byteOffset + byteCount > buf.ByteLength)
            {
                return null;
            }

            byte[] raw = new byte[byteCount];
            IntPtr addr = new IntPtr((long)(buf.DataStartAddr + (ulong)byteOffset));
            if (!ReadProcessMemory(_hProcess, addr, raw, byteCount, out IntPtr read) || read.ToInt32() != byteCount)
            {
                return null;
            }

            ushort[] result = new ushort[count];
            bool isBigEndian = buf.EndianType == 1;
            for (int i = 0; i < count; i++)
            {
                int pos = i * 2;
                if (isBigEndian)
                {
                    result[i] = (ushort)((raw[pos] << 8) | raw[pos + 1]);
                }
                else
                {
                    result[i] = (ushort)(raw[pos] | (raw[pos + 1] << 8));
                }
            }

            return result;
        }

        public bool WriteWords(MemoryArea area, int startIndex, ushort[] values)
        {
            lock (_ioLock)
            {
                return WriteWordsInternal(area, startIndex, values);
            }
        }

        private bool WriteWordsInternal(MemoryArea area, int startIndex, ushort[] values)
        {
            if (!IsConnected || startIndex < 0 || values == null || values.Length == 0)
            {
                return false;
            }

            DeviceBufferInfo buf;
            if (!EnsureValidBuffer(area, out buf))
            {
                return false;
            }

            int byteOffset = startIndex * 2;
            int byteCount = values.Length * 2;
            if (byteOffset < 0 || byteOffset + byteCount > buf.ByteLength)
            {
                return false;
            }

            byte[] raw = new byte[byteCount];
            bool isBigEndian = buf.EndianType == 1;
            for (int i = 0; i < values.Length; i++)
            {
                int pos = i * 2;
                if (isBigEndian)
                {
                    raw[pos] = (byte)((values[i] >> 8) & 0xFF);
                    raw[pos + 1] = (byte)(values[i] & 0xFF);
                }
                else
                {
                    raw[pos] = (byte)(values[i] & 0xFF);
                    raw[pos + 1] = (byte)((values[i] >> 8) & 0xFF);
                }
            }

            IntPtr addr = new IntPtr((long)(buf.DataStartAddr + (ulong)byteOffset));
            return WriteProcessMemory(_hProcess, addr, raw, byteCount, out IntPtr written) && written.ToInt32() == byteCount;
        }

        #endregion

        #region Address Parsing

        public static bool IsBitArea(MemoryArea area)
        {
            switch (area)
            {
                case MemoryArea.I:
                case MemoryArea.Q:
                case MemoryArea.M:
                case MemoryArea.R:
                case MemoryArea.T:
                case MemoryArea.C:
                case MemoryArea.L:
                    return true;
                default:
                    return false;
            }
        }

        public static bool TryParseAddress(string raw, out MemoryArea area, out int index, out int bitInWord)
        {
            area = MemoryArea.M;
            index = 0;
            bitInWord = -1;

            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string text = raw.Trim().ToUpperInvariant();

            // Check bit-within-word suffix (e.g. D100.5)
            int dotIdx = text.IndexOf('.');
            if (dotIdx > 0)
            {
                string bitStr = text.Substring(dotIdx + 1);
                int parsedBit;
                if (!int.TryParse(bitStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedBit))
                {
                    return false;
                }
                if (parsedBit < 0 || parsedBit > 15)
                {
                    return false;
                }
                bitInWord = parsedBit;
                text = text.Substring(0, dotIdx);
            }

            if (text.StartsWith("TP"))
            {
                area = MemoryArea.TP;
                return TryParseIndex(text.Substring(2), out index);
            }
            if (text.StartsWith("TC"))
            {
                area = MemoryArea.TC;
                return TryParseIndex(text.Substring(2), out index);
            }
            if (text.StartsWith("CP"))
            {
                area = MemoryArea.CP;
                return TryParseIndex(text.Substring(2), out index);
            }
            if (text.StartsWith("CC"))
            {
                area = MemoryArea.CC;
                return TryParseIndex(text.Substring(2), out index);
            }
            if (text.StartsWith("I") || text.StartsWith("X"))
            {
                area = MemoryArea.I;
                return TryParseIndex(text.Substring(1), out index);
            }
            if (text.StartsWith("Q") || text.StartsWith("Y"))
            {
                area = MemoryArea.Q;
                return TryParseIndex(text.Substring(1), out index);
            }
            if (text.StartsWith("M"))
            {
                area = MemoryArea.M;
                return TryParseIndex(text.Substring(1), out index);
            }
            if (text.StartsWith("R"))
            {
                area = MemoryArea.R;
                return TryParseIndex(text.Substring(1), out index);
            }
            if (text.StartsWith("T"))
            {
                area = MemoryArea.T;
                return TryParseIndex(text.Substring(1), out index);
            }
            if (text.StartsWith("C"))
            {
                area = MemoryArea.C;
                return TryParseIndex(text.Substring(1), out index);
            }
            if (text.StartsWith("L"))
            {
                area = MemoryArea.L;
                return TryParseIndex(text.Substring(1), out index);
            }
            if (text.StartsWith("D"))
            {
                area = MemoryArea.D;
                return TryParseIndex(text.Substring(1), out index);
            }

            return false;
        }

        private static bool TryParseIndex(string s, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(s))
            {
                return false;
            }
            int parsed;
            if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                return false;
            }
            if (parsed < 0)
            {
                return false;
            }
            value = parsed;
            return true;
        }

        #endregion

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            Detach();
        }
    }
}
