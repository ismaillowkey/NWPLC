using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NWPLC;

namespace NetToGXSim2.Core
{
    /// <summary>
    /// Mitsubishi GX Simulator 2 Engine Coordinator implementing <see cref="IPlcClient"/>.
    /// Bridges requests directly to GX Simulator 2 (FXSimRun2 / QSimRun2 / SimManager)
    /// via GxSim2MemoryBridge with zero COM dependencies (Windows-only).
    /// </summary>
    public class GxSimulatorEngine : PlcClientBase
    {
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
        public GxSim2MemoryBridge MemoryBridge { get; }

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
            MemoryMirror.LogMessage += (msg) => { if (LogMessage != null) LogMessage(msg); };

            MemoryBridge = new GxSim2MemoryBridge();
            MemoryBridge.LogMessage += (msg) => { if (LogMessage != null) LogMessage(msg); };

            _staThread = new Thread(StaThreadLoop)
            {
                IsBackground = true,
                Name = "GxSimulator2_STA_Thread"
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
                LastError = "NetToGXSim2.Core (Mitsubishi GX Simulator 2) is only supported on Windows.";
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
                err = "Could not connect to GX Simulator 2. Make sure simulation is running in GX Works 2 (Debug -> Start/Stop Simulation).";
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
                LastError = "NetToGXSim2.Core (Mitsubishi GX Simulator 2) is only supported on Windows.";
                if (LogMessage != null) LogMessage("[WARNING] " + LastError);
                return false;
            }

            return RunOnSta(() =>
            {
                DisconnectInternal();
                try
                {
                    if (MemoryBridge.Attach())
                    {
                        _isConnected = true;
                        LastError = string.Empty;
                        ConnectedEngineName = MemoryBridge.TargetProcessName;
                        if (LogMessage != null) LogMessage("[GX SIM 2] Connected directly to " + ConnectedEngineName + " (Direct Native Engine)");
                        if (ConnectionStateChanged != null) ConnectionStateChanged(true);

                        if (MemoryMirror != null && MemoryMirror.IsActive)
                        {
                            MemoryMirror.Start();
                        }
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                }

                _isConnected = false;
                ConnectedEngineName = string.Empty;
                LastError = "Could not connect to GX Simulator 2. Make sure simulation is running in GX Works 2 (Debug -> Start/Stop Simulation).";
                if (LogMessage != null) LogMessage("[WARNING] " + LastError);
                if (ConnectionStateChanged != null) ConnectionStateChanged(false);
                return false;
            });
        }

        public override void Disconnect()
        {
            RunOnSta(() => DisconnectInternal());
        }

        private void DisconnectInternal()
        {
            if (_isConnected)
            {
                _isConnected = false;
                ConnectedEngineName = string.Empty;
                MemoryBridge.Detach();
                if (LogMessage != null) LogMessage("[GX SIM 2] Disconnected from GX Simulator 2");
                if (ConnectionStateChanged != null) ConnectionStateChanged(false);
            }
        }

        public bool CheckConnectionAlive()
        {
            if (!_isConnected) return false;
            if (MemoryBridge.IsAttached)
            {
                bool alive = MemoryBridge.CheckIsAlive();
                if (!alive)
                {
                    DisconnectInternal();
                    return false;
                }
                return true;
            }
            return _isConnected;
        }

        #region Device Read / Write Methods (Engine Interface)

        public int ReadDevice(string deviceName, out int value)
        {
            if (!_isConnected && !Connect(LogicalStationNumber)) { value = 0; return -1; }
            return MemoryBridge.ReadDevice(deviceName, out value);
        }

        public int WriteDevice(string deviceName, int value)
        {
            if (!_isConnected && !Connect(LogicalStationNumber)) return -1;
            return MemoryBridge.WriteDevice(deviceName, value);
        }

        public int ReadDeviceBlockWords(string deviceName, int count, out short[] data)
        {
            if (!_isConnected && !Connect(LogicalStationNumber)) { data = new short[count]; return -1; }
            return MemoryBridge.ReadDeviceBlockWords(deviceName, count, out data);
        }

        public int ReadRawBlockWords(string deviceName, int count, out short[] data)
        {
            return ReadDeviceBlockWords(deviceName, count, out data);
        }

        public int WriteDeviceBlockWords(string deviceName, int count, short[] data)
        {
            if (!_isConnected && !Connect(LogicalStationNumber)) return -1;
            return MemoryBridge.WriteDeviceBlockWords(deviceName, count, data);
        }

        public int ReadDeviceBlockBits(string deviceName, int count, out byte[] data)
        {
            if (!_isConnected && !Connect(LogicalStationNumber)) { data = new byte[count]; return -1; }
            return MemoryBridge.ReadDeviceBlockBits(deviceName, count, out data);
        }

        public int WriteDeviceBlockBits(string deviceName, int count, byte[] data)
        {
            if (!_isConnected && !Connect(LogicalStationNumber)) return -1;
            return MemoryBridge.WriteDeviceBlockBits(deviceName, count, data);
        }

        public static string StepDeviceName(string baseDevice, int offset)
        {
            string s = baseDevice.Trim().ToUpper();
            int numIdx = 0;
            while (numIdx < s.Length && !char.IsDigit(s[numIdx])) numIdx++;

            if (numIdx > 0 && numIdx < s.Length)
            {
                string dev = s.Substring(0, numIdx);
                string rest = s.Substring(numIdx);

                if (dev == "X" || dev == "Y")
                {
                    try
                    {
                        int dec = Convert.ToInt32(rest, 8) + offset;
                        return dev + Convert.ToString(dec, 8);
                    }
                    catch
                    {
                        int.TryParse(rest, out int a);
                        return dev + (a + offset);
                    }
                }
                else if (dev == "W" || dev == "B")
                {
                    try
                    {
                        int hex = Convert.ToInt32(rest, 16) + offset;
                        return dev + Convert.ToString(hex, 16).ToUpper();
                    }
                    catch
                    {
                        int.TryParse(rest, out int a);
                        return dev + (a + offset);
                    }
                }
                else
                {
                    int.TryParse(rest, out int addr);
                    return dev + (addr + offset);
                }
            }
            return baseDevice;
        }

        #endregion

        #region IPlcClient / PlcClientBase Overrides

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

            return PlcResult.Fail("Not connected to Mitsubishi GX Simulator 2. Call Connect() first.", -103);
        }

        #endregion

        public new void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                Disconnect();
                MemoryBridge.Dispose();
                _staWorkQueue.CompleteAdding();
                base.Dispose();
            }
        }
    }
}
