using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NWPLC;

namespace NetToGXSim3.Core
{
    /// <summary>
    /// Mitsubishi GX Simulator 3 Engine Bridge implementing <see cref="IPlcClient"/>.
    /// Communicates directly with GX Simulator 3 (FX5U / FX5UJ / FX5S / iQ-R / L)
    /// to read and write live PLC devices (X, Y, M, L, D, R, W, TN, CN).
    /// </summary>
    public class GxSimulatorEngine : PlcClientBase
    {
        private dynamic? _comObject;
        private readonly BlockingCollection<Action> _staWorkQueue = new BlockingCollection<Action>();
        private readonly Thread _staThread;
        private readonly SemaphoreSlim _asyncLock = new SemaphoreSlim(1, 1);
        private bool _disposed;
        private bool _isConnected;

        public override bool IsConnected
        {
            get { return _isConnected; }
        }
        public int LogicalStationNumber { get; set; } = 1;
        public string LastError { get; private set; } = string.Empty;
        public string ConnectedEngineName { get; private set; } = string.Empty;

        public PlcMemoryMirror MemoryMirror { get; }
        public GxSimMemoryBridge MemoryBridge { get; }

        public event Action<string>? LogMessage;
        public event Action<bool>? ConnectionStateChanged;

        private static bool IsWindowsPlatform()
        {
#if NET6_0_OR_GREATER
            return OperatingSystem.IsWindows();
#else
            PlatformID platform = Environment.OSVersion.Platform;
            if (platform == PlatformID.Win32NT || platform == PlatformID.Win32Windows || platform == PlatformID.Win32S)
            {
                return true;
            }
            return false;
#endif
        }

        public GxSimulatorEngine(int logicalStationNumber = 1)
        {
            LogicalStationNumber = logicalStationNumber;
            ByteOrder = EndianFormat.ABCD;
            AutoReconnect = false;
            SlaveId = 0;

            MemoryMirror = new PlcMemoryMirror(this);
            MemoryMirror.LogMessage += (msg) => LogMessage?.Invoke(msg);

            MemoryBridge = new GxSimMemoryBridge();
            MemoryBridge.LogMessage += (msg) => LogMessage?.Invoke(msg);

            _staThread = new Thread(StaThreadLoop)
            {
                IsBackground = true,
                Name = "GxSimulator_STA_Thread"
            };
#if NET6_0_OR_GREATER
            if (OperatingSystem.IsWindows())
            {
                _staThread.SetApartmentState(ApartmentState.STA);
            }
#else
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                _staThread.SetApartmentState(ApartmentState.STA);
            }
#endif
            _staThread.Start();
        }

        private void StaThreadLoop()
        {
            foreach (var action in _staWorkQueue.GetConsumingEnumerable())
            {
                try { action(); } catch { }
            }
        }

        private T RunOnSta<T>(Func<T> func)
        {
            if (Thread.CurrentThread == _staThread)
            {
                return func();
            }

            var tcs = new TaskCompletionSource<T>();
            _staWorkQueue.Add(() =>
            {
                try
                {
                    T result = func();
                    tcs.SetResult(result);
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            });
            return tcs.Task.Result;
        }

        private void RunOnSta(Action action)
        {
            if (Thread.CurrentThread == _staThread)
            {
                action();
                return;
            }

            var tcs = new TaskCompletionSource<bool>();
            _staWorkQueue.Add(() =>
            {
                try
                {
                    action();
                    tcs.SetResult(true);
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            });
            tcs.Task.Wait();
        }

        public override PlcResult Connect()
        {
            if (!IsWindowsPlatform())
            {
                LastError = "NetToGXSim3.Core (Mitsubishi GX Simulator 3) is only supported on Windows.";
                return PlcResult.Fail(LastError, -100);
            }

            bool ok = Connect(LogicalStationNumber);
            if (ok)
            {
                return PlcResult.Ok("Connected to " + ConnectedEngineName + ".");
            }

            string err = LastError;
            if (string.IsNullOrEmpty(err))
            {
                err = "Could not connect to GX Simulator 3. Make sure GX Works 3 Simulation is running.";
            }
            return PlcResult.Fail(err, -101);
        }

        public override async Task<PlcResult> ConnectAsync()
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(() => Connect()).ConfigureAwait(false);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        public bool Connect(int stationNumber)
        {
            LogicalStationNumber = stationNumber;

            if (!IsWindowsPlatform())
            {
                _isConnected = false;
                LastError = "NetToGXSim3.Core (Mitsubishi GX Simulator 3) is only supported on Windows.";
                LogMessage?.Invoke("[WARNING] " + LastError);
                return false;
            }

            return RunOnSta(() =>
            {
                DisconnectInternal();
                try
                {
                    // Detect running GX Simulator 3 processes
                    string procName = "GX Simulator 3";
                    if (Process.GetProcessesByName("FSimRun3").Length > 0) procName = "FSimRun3 (FX5U)";
                    else if (Process.GetProcessesByName("RSimRun3").Length > 0) procName = "RSimRun3 (iQ-R)";
                    else if (Process.GetProcessesByName("LSimRun3").Length > 0) procName = "LSimRun3 (L)";
                    else if (Process.GetProcessesByName("FSim3Dlg").Length > 0) procName = "FSim3Dlg";

                    // 1. Direct GX Simulator 3 Native GXS-IO Engine (Zero latency, sub-microsecond direct shared memory MMF)
                    if (MemoryBridge.Attach(1, 1) || MemoryBridge.Attach(0, 1) || MemoryBridge.Attach(1, 0) || MemoryBridge.Attach(0, 0))
                    {
                        _isConnected = true;
                        ConnectedEngineName = $"{procName} (Direct Shared Memory MMF)";
                        LastError = string.Empty;
                        MemoryMirror?.Stop(); // Pure On-Demand: Direct memory access on every MC request without polling cache
                        LogMessage?.Invoke($"[GX SIM] Connected directly to {ConnectedEngineName} (Direct Shared Memory MMF - Sub-microsecond Zero Latency)");
                        ConnectionStateChanged?.Invoke(true);
                        return true;
                    }

                    // 2. Fallback COM (Only if direct memory could not be opened)
                    Type? utlType = Type.GetTypeFromProgID("ActUtlType.ActUtlType") ?? Type.GetTypeFromProgID("ActUtlType.ActUtlType.1");
                    if (utlType != null)
                    {
                        dynamic? utl = Activator.CreateInstance(utlType);
                        if (utl != null)
                        {
                            int[] stations = new int[] { LogicalStationNumber, 1, 2, 3, 4, 5 };
                            foreach (int st in stations)
                            {
                                try
                                {
                                    utl.ActLogicalStationNumber = st;
                                    int res = (int)utl.Open();
                                    if (res == 0)
                                    {
                                        _comObject = utl;
                                        LogicalStationNumber = st;
                                        _isConnected = true;
                                        ConnectedEngineName = $"{procName} [Station {st}]";
                                        LastError = string.Empty;
                                        LogMessage?.Invoke($"[GX SIM] Connected to GX Simulator 3 via Station {st} ({procName})");
                                        if (MemoryMirror != null && MemoryMirror.IsActive)
                                        {
                                            MemoryMirror.Start();
                                        }
                                        return true;
                                    }
                                }
                                catch { }
                            }
                            try { Marshal.ReleaseComObject(utl); } catch { }
                        }
                    }


                    _isConnected = false;
                    LastError = "Could not connect to GX Simulator 3. Make sure GX Works 3 Simulation is running.";
                    LogMessage?.Invoke($"[WARNING] {LastError}");
                    return false;
                }
                catch (Exception ex)
                {
                    _isConnected = false;
                    LastError = ex.Message;
                    LogMessage?.Invoke($"[ERROR] Connection exception: {ex.Message}");
                    return false;
                }
            });
        }

        public override void Disconnect()
        {
            RunOnSta(() => DisconnectInternal());
        }

        private void DisconnectInternal()
        {
            MemoryMirror?.Stop();
            MemoryBridge?.Detach();

            if (_comObject != null && _isConnected)
            {
                try
                {
                    _comObject.Close();
                }
                catch { }
            }

            if (_comObject != null)
            {
                try { Marshal.ReleaseComObject(_comObject); } catch { }
                _comObject = null;
            }

            _isConnected = false;
            ConnectedEngineName = string.Empty;
            ConnectionStateChanged?.Invoke(false);
        }

        public bool CheckConnectionAlive()
        {
            if (!_isConnected) return false;

            if (MemoryBridge.IsAttached)
            {
                bool isAlive = MemoryBridge.CheckIsAlive();
                if (!isAlive)
                {
                    _isConnected = false;
                    ConnectedEngineName = string.Empty;
                    LastError = "GX Simulator 3 process was terminated or stopped.";
                    LogMessage?.Invoke("[GX SIM] GX Simulator 3 has stopped (OFF). Waiting for simulation to restart...");
                    ConnectionStateChanged?.Invoke(false);
                    return false;
                }
                return true;
            }

            return _isConnected;
        }

        public bool HasComObject => _comObject != null;

        public int ReadDirectBlockWords(string deviceName, int count, out short[] data)
        {
            if (_comObject != null)
            {
                short[] outData = new short[count];
                int res = RunOnSta(() =>
                {
                    try
                    {
                        return (int)_comObject.ReadDeviceBlock2(deviceName, count, ref outData[0]);
                    }
                    catch (Exception ex)
                    {
                        LastError = ex.Message;
                        return -1;
                    }
                });
                data = outData;
                return res;
            }
            else if (MemoryBridge.IsAttached)
            {
                return MemoryBridge.ReadDeviceBlockWords(deviceName, count, out data);
            }

            data = new short[count];
            return -1;
        }

        public int ReadRawBlockWords(string deviceName, int count, out short[] data)
        {
            if (MemoryBridge.IsAttached)
            {
                return MemoryBridge.ReadDeviceBlockWords(deviceName, count, out data);
            }

            if (MemoryMirror != null && MemoryMirror.IsActive && MemoryMirror.TryReadWords(deviceName, count, out data))
            {
                return 0;
            }

            return ReadDirectBlockWords(deviceName, count, out data);
        }

        public int ReadDevice(string deviceName, out int value)
        {
            if (MemoryBridge.IsAttached)
            {
                return MemoryBridge.ReadDevice(deviceName, out value);
            }

            if (MemoryMirror != null && MemoryMirror.IsActive && MemoryMirror.TryReadSingle(deviceName, out value))
            {
                return 0;
            }

            int outVal = 0;
            int res = RunOnSta(() =>
            {
                if (!IsConnected) return -1;
                if (_comObject != null)
                {
                    try
                    {
                        int v = 0;
                        int r = (int)_comObject.GetDevice(deviceName, out v);
                        if (r == 0) outVal = v;
                        return r;
                    }
                    catch (Exception ex)
                    {
                        LastError = ex.Message;
                        return -1;
                    }
                }

                if (MemoryBridge.IsAttached)
                {
                    int r = MemoryBridge.ReadDevice(deviceName, out int v);
                    if (r == 0) outVal = v;
                    return r;
                }

                return -1;
            });
            value = outVal;
            return res;
        }

        public int WriteDevice(string deviceName, int value)
        {
            if (MemoryBridge.IsAttached)
            {
                int r = MemoryBridge.WriteDevice(deviceName, value);
                MemoryMirror?.NotifyWrite(deviceName, value);
                return r;
            }

            int res = RunOnSta(() =>
            {
                if (!IsConnected) return -1;
                if (_comObject != null)
                {
                    try
                    {
                        return (int)_comObject.SetDevice(deviceName, value);
                    }
                    catch (Exception ex)
                    {
                        LastError = ex.Message;
                        return -1;
                    }
                }

                if (MemoryBridge.IsAttached)
                {
                    return MemoryBridge.WriteDevice(deviceName, value);
                }

                return 0;
            });

            if (res == 0)
            {
                MemoryMirror?.NotifyWrite(deviceName, value);
            }
            return res;
        }

        public int ReadDeviceBlockWords(string deviceName, int count, out short[] data)
        {
            if (MemoryBridge.IsAttached)
            {
                return MemoryBridge.ReadDeviceBlockWords(deviceName, count, out data);
            }

            if (MemoryMirror != null && MemoryMirror.IsActive && MemoryMirror.TryReadWords(deviceName, count, out data))
            {
                return 0;
            }

            short[] outData = new short[count];
            int res = RunOnSta(() =>
            {
                if (!IsConnected || _comObject == null) return -1;
                try
                {
                    const int maxChunk = 256;
                    int offset = 0;
                    while (offset < count)
                    {
                        int chunkSize = Math.Min(maxChunk, count - offset);
                        string chunkDevice = StepDeviceName(deviceName, offset);

                        int r = (int)_comObject.ReadDeviceBlock2(chunkDevice, chunkSize, ref outData[offset]);
                        if (r != 0)
                        {
                            for (int k = 0; k < chunkSize; k++)
                            {
                                string dev = StepDeviceName(chunkDevice, k);
                                int err = ReadDevice(dev, out int v);
                                if (err == 0) outData[offset + k] = (short)v;
                            }
                        }
                        offset += chunkSize;
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    return -1;
                }
            });
            data = outData;
            return res;
        }

        public int WriteDeviceBlockWords(string deviceName, int count, short[] data)
        {
            if (MemoryBridge.IsAttached)
            {
                int r = MemoryBridge.WriteDeviceBlockWords(deviceName, count, data);
                MemoryMirror?.NotifyWriteWords(deviceName, count, data);
                return r;
            }

            int res = RunOnSta(() =>
            {
                if (!IsConnected) return -1;
                if (MemoryBridge.IsAttached)
                {
                    return MemoryBridge.WriteDeviceBlockWords(deviceName, count, data);
                }

                if (_comObject == null) return 0;
                try
                {
                    const int maxChunk = 256;
                    int offset = 0;
                    while (offset < count)
                    {
                        int chunkSize = Math.Min(maxChunk, count - offset);
                        string chunkDevice = StepDeviceName(deviceName, offset);

                        int r = (int)_comObject.WriteDeviceBlock2(chunkDevice, chunkSize, ref data[offset]);
                        if (r != 0)
                        {
                            for (int k = 0; k < chunkSize; k++)
                            {
                                string dev = StepDeviceName(chunkDevice, k);
                                WriteDevice(dev, data[offset + k]);
                            }
                        }
                        offset += chunkSize;
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    return -1;
                }
            });

            if (res == 0)
            {
                MemoryMirror?.NotifyWriteWords(deviceName, count, data);
            }
            return res;
        }

        public int ReadDeviceBlockBits(string deviceName, int count, out byte[] bitValues)
        {
            if (MemoryBridge.IsAttached)
            {
                return MemoryBridge.ReadDeviceBlockBits(deviceName, count, out bitValues);
            }

            if (MemoryMirror != null && MemoryMirror.IsActive && MemoryMirror.TryReadBits(deviceName, count, out bitValues))
            {
                return 0;
            }

            byte[] outBits = new byte[count];
            int res = RunOnSta(() =>
            {
                if (!IsConnected || _comObject == null) return -1;

                int totalWordCount = (count + 15) / 16;
                const int maxChunkWords = 256;

                int bitOffset = 0;
                int wordOffset = 0;

                while (wordOffset < totalWordCount)
                {
                    int chunkWords = Math.Min(maxChunkWords, totalWordCount - wordOffset);
                    int chunkBits = Math.Min(chunkWords * 16, count - bitOffset);
                    string chunkDevice = StepDeviceName(deviceName, bitOffset);

                    try
                    {
                        short[] wordBuffer = new short[chunkWords];
                        int r = (int)_comObject.ReadDeviceBlock2(chunkDevice, chunkWords, ref wordBuffer[0]);

                        if (r == 0)
                        {
                            for (int b = 0; b < chunkBits; b++)
                            {
                                int wIdx = b / 16;
                                int bPos = b % 16;
                                if (wIdx < wordBuffer.Length)
                                {
                                    int w = (ushort)wordBuffer[wIdx];
                                    outBits[bitOffset + b] = (byte)((w >> bPos) & 0x01);
                                }
                            }
                        }
                        else
                        {
                            for (int b = 0; b < chunkBits; b++)
                            {
                                string dev = StepDeviceName(chunkDevice, b);
                                if (ReadDevice(dev, out int v) == 0)
                                {
                                    outBits[bitOffset + b] = (byte)(v != 0 ? 1 : 0);
                                }
                            }
                        }
                    }
                    catch
                    {
                        for (int b = 0; b < chunkBits; b++)
                        {
                            string dev = StepDeviceName(chunkDevice, b);
                            if (ReadDevice(dev, out int v) == 0)
                            {
                                outBits[bitOffset + b] = (byte)(v != 0 ? 1 : 0);
                            }
                        }
                    }

                    wordOffset += chunkWords;
                    bitOffset += chunkBits;
                }

                return 0;
            });

            bitValues = outBits;
            return res;
        }

        public int WriteDeviceBlockBits(string deviceName, int count, byte[] bitValues)
        {
            if (MemoryBridge.IsAttached)
            {
                int r = MemoryBridge.WriteDeviceBlockBits(deviceName, count, bitValues);
                MemoryMirror?.NotifyWriteBits(deviceName, count, bitValues);
                return r;
            }

            int res = RunOnSta(() =>
            {
                if (!IsConnected) return -1;
                if (_comObject == null) return 0;

                int totalWordCount = (count + 15) / 16;
                const int maxChunkWords = 256;

                int bitOffset = 0;
                int wordOffset = 0;

                while (wordOffset < totalWordCount)
                {
                    int chunkWords = Math.Min(maxChunkWords, totalWordCount - wordOffset);
                    int chunkBits = Math.Min(chunkWords * 16, count - bitOffset);
                    string chunkDevice = StepDeviceName(deviceName, bitOffset);

                    short[] wordBuffer = new short[chunkWords];
                    for (int b = 0; b < chunkBits; b++)
                    {
                        if (bitValues[bitOffset + b] != 0)
                        {
                            int wIdx = b / 16;
                            int bPos = b % 16;
                            wordBuffer[wIdx] |= (short)(1 << bPos);
                        }
                    }

                    try
                    {
                        int r = (int)_comObject.WriteDeviceBlock2(chunkDevice, chunkWords, ref wordBuffer[0]);
                        if (r != 0)
                        {
                            for (int b = 0; b < chunkBits; b++)
                            {
                                string dev = StepDeviceName(chunkDevice, b);
                                WriteDevice(dev, bitValues[bitOffset + b] != 0 ? 1 : 0);
                            }
                        }
                    }
                    catch
                    {
                        for (int b = 0; b < chunkBits; b++)
                        {
                            string dev = StepDeviceName(chunkDevice, b);
                            WriteDevice(dev, bitValues[bitOffset + b] != 0 ? 1 : 0);
                        }
                    }

                    wordOffset += chunkWords;
                    bitOffset += chunkBits;
                }

                return 0;
            });

            if (res == 0)
            {
                MemoryMirror?.NotifyWriteBits(deviceName, count, bitValues);
            }
            return res;
        }

        public static string StepDeviceName(string baseDevice, int offset)
        {
            if (string.IsNullOrEmpty(baseDevice)) return baseDevice;
            string prefix = baseDevice.Substring(0, 1);

            if (baseDevice.Length > 2 && char.IsLetter(baseDevice[1]))
            {
                prefix = baseDevice.Substring(0, 2);
            }

            string numPartStr = baseDevice.Substring(prefix.Length);
            bool isOctal = prefix.Equals("X", StringComparison.OrdinalIgnoreCase) ||
                           prefix.Equals("Y", StringComparison.OrdinalIgnoreCase);

            int startNumber = 0;
            if (isOctal)
            {
                try { startNumber = Convert.ToInt32(numPartStr, 8); } catch { startNumber = 0; }
                int nextNumber = startNumber + offset;
                return prefix + Convert.ToString(nextNumber, 8);
            }
            else
            {
                int.TryParse(numPartStr, out startNumber);
                int nextNumber = startNumber + offset;
                return prefix + nextNumber.ToString();
            }
        }

        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                return PlcResult.Fail<bool[]>("Address cannot be empty.");
            }

            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.");
            }

            PlcResult ready = EnsureConnectedForOperation();
            if (!ready.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(ready.ErrorMessage ?? "Not connected.", ready.ErrorCode);
            }

            string clean = address.Trim().ToUpperInvariant();

            // Bit-in-word notation (e.g. D100.5)
            int dotIndex = clean.IndexOf('.');
            if (dotIndex > 0)
            {
                string wordAddr = clean.Substring(0, dotIndex);
                int bitIdx;
                if (!int.TryParse(clean.Substring(dotIndex + 1), out bitIdx) || bitIdx < 0 || bitIdx > 15)
                {
                    return PlcResult.Fail<bool[]>("Invalid bit index in address: " + address);
                }

                int totalBits = bitIdx + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = ReadWords(wordAddr, wordCount, slaveId);
                if (!wordRes.IsSuccess || wordRes.Data == null)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage ?? "Failed to read base word.", wordRes.ErrorCode);
                }

                bool[] bitResults = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = bitIdx + i;
                    int wIdx = linearBit / 16;
                    int bIdx = linearBit % 16;
                    bitResults[i] = ((wordRes.Data[wIdx] >> bIdx) & 1) != 0;
                }
                return PlcResult.Ok(bitResults);
            }

            byte[] rawBits;
            int code = ReadDeviceBlockBits(clean, quantity, out rawBits);
            if (code != 0)
            {
                return PlcResult.Fail<bool[]>("Failed to read bits at " + clean + " (code: " + code + ").", code);
            }

            bool[] values = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                if (i < rawBits.Length)
                {
                    values[i] = rawBits[i] != 0;
                }
                else
                {
                    values[i] = false;
                }
            }

            return PlcResult.Ok(values);
        }

        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(() => ReadBool(address, quantity, slaveId)).ConfigureAwait(false);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            return WriteBool(address, new bool[] { value }, slaveId);
        }

        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return await WriteBoolAsync(address, new bool[] { value }, slaveId).ConfigureAwait(false);
        }

        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                return PlcResult.Fail("Address cannot be empty.");
            }

            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            PlcResult ready = EnsureConnectedForOperation();
            if (!ready.IsSuccess)
            {
                return ready;
            }

            string clean = address.Trim().ToUpperInvariant();

            // Bit-in-word notation (e.g. D100.5)
            int dotIndex = clean.IndexOf('.');
            if (dotIndex > 0)
            {
                string wordAddr = clean.Substring(0, dotIndex);
                int bitIdx;
                if (!int.TryParse(clean.Substring(dotIndex + 1), out bitIdx) || bitIdx < 0 || bitIdx > 15)
                {
                    return PlcResult.Fail("Invalid bit index in address: " + address);
                }

                int totalBits = bitIdx + values.Length;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = ReadWords(wordAddr, wordCount, slaveId);
                if (!wordRes.IsSuccess || wordRes.Data == null)
                {
                    return PlcResult.Fail(wordRes.ErrorMessage ?? "Failed to read base word.", wordRes.ErrorCode);
                }

                ushort[] updated = wordRes.Data;
                for (int i = 0; i < values.Length; i++)
                {
                    int linearBit = bitIdx + i;
                    int wIdx = linearBit / 16;
                    int bIdx = linearBit % 16;
                    if (values[i])
                    {
                        updated[wIdx] = (ushort)(updated[wIdx] | (1 << bIdx));
                    }
                    else
                    {
                        updated[wIdx] = (ushort)(updated[wIdx] & ~(1 << bIdx));
                    }
                }

                return WriteWords(wordAddr, updated, slaveId);
            }

            byte[] rawBits = new byte[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                {
                    rawBits[i] = 1;
                }
                else
                {
                    rawBits[i] = 0;
                }
            }

            int code = WriteDeviceBlockBits(clean, rawBits.Length, rawBits);
            if (code != 0)
            {
                return PlcResult.Fail("Failed to write bits at " + clean + " (code: " + code + ").", code);
            }

            return PlcResult.Ok();
        }

        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(() => WriteBool(address, values, slaveId)).ConfigureAwait(false);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                return PlcResult.Fail<ushort[]>("Address cannot be empty.");
            }

            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.");
            }

            PlcResult ready = EnsureConnectedForOperation();
            if (!ready.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(ready.ErrorMessage ?? "Not connected.", ready.ErrorCode);
            }

            string clean = address.Trim().ToUpperInvariant();
            short[] rawWords;
            int code = ReadDeviceBlockWords(clean, quantity, out rawWords);
            if (code != 0)
            {
                return PlcResult.Fail<ushort[]>("Failed to read words at " + clean + " (code: " + code + ").", code);
            }

            ushort[] words = new ushort[quantity];
            for (int i = 0; i < quantity; i++)
            {
                if (i < rawWords.Length)
                {
                    words[i] = (ushort)rawWords[i];
                }
                else
                {
                    words[i] = 0;
                }
            }

            return PlcResult.Ok(words);
        }

        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(() => ReadWords(address, quantity, slaveId)).ConfigureAwait(false);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                return PlcResult.Fail("Address cannot be empty.");
            }

            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            PlcResult ready = EnsureConnectedForOperation();
            if (!ready.IsSuccess)
            {
                return ready;
            }

            string clean = address.Trim().ToUpperInvariant();
            short[] rawWords = new short[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                rawWords[i] = (short)values[i];
            }

            int code = WriteDeviceBlockWords(clean, rawWords.Length, rawWords);
            if (code != 0)
            {
                return PlcResult.Fail("Failed to write words at " + clean + " (code: " + code + ").", code);
            }

            return PlcResult.Ok();
        }

        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(() => WriteWords(address, values, slaveId)).ConfigureAwait(false);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        private PlcResult EnsureConnectedForOperation()
        {
            if (_isConnected)
            {
                return PlcResult.Ok();
            }

            if (AutoReconnect)
            {
                return Connect();
            }

            return PlcResult.Fail("Not connected to Mitsubishi GX Simulator 3. Call Connect() first.", -103);
        }

        public new void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Disconnect();
            _staWorkQueue.CompleteAdding();
            base.Dispose();
        }
    }
}
