using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Modbus;
using NWPLC.PlcLibServer.Modbus;

namespace NWPLC
{
    /// <summary>
    /// Pure C# multi-slave Modbus TCP <b>server</b> (slave/gateway side) that emulates up to 247
    /// independent virtual Modbus slaves (Unit ID 1..247) on a single TCP port.
    /// Inherits <see cref="PlcClientBase"/> (<see cref="IPlcClient"/>) so callers can read/write
    /// typed values (<c>WriteFloat</c>, <c>WriteInt32</c>, <c>WriteString</c>, <c>ReadFloat</c>, etc.)
    /// directly into the local server memory using the exact same API as Modbus clients.
    /// </summary>
    [Obsolete("Use NWModbusTCPServer instead.", false)]
    public sealed class ModbusTCPServer : PlcClientBase
    {
        private readonly object _syncLock = new object();
        private readonly Dictionary<byte, ModbusSlaveDataStore> _slaves = new Dictionary<byte, ModbusSlaveDataStore>();
        private readonly List<TcpClient> _clients = new List<TcpClient>();

        private TcpListener? _listener;
        private Thread? _acceptThread;
        private volatile bool _running;
        private bool _disposed;

        /// <summary>Local IP address to bind (Default: "0.0.0.0" = all interfaces).</summary>
        public string IpAddress { get; }

        /// <summary>TCP port to listen on (Default: 502).</summary>
        public int Port { get; }

        /// <summary>
        /// When true, addresses passed to <see cref="IPlcClient"/> Read/Write methods are 0-based (4x0 = offset 0).
        /// When false (default), addresses are 1-based (4x1 = offset 0), matching <see cref="NWModbusTcp"/>.
        /// </summary>
        public bool ZeroBasedAddressing { get; set; }

        /// <summary>True while the server is actively listening.</summary>
        public bool IsRunning
        {
            get { return _running; }
        }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get { return _running; }
        }

        /// <summary>Timestamp when the server started, or null when stopped.</summary>
        public DateTime? StartTime { get; private set; }

        /// <summary>Number of configured virtual slaves.</summary>
        public int SlaveCount
        {
            get
            {
                lock (_syncLock)
                {
                    return _slaves.Count;
                }
            }
        }

        /// <summary>Raised when server running state changes.</summary>
        public event Action<bool>? ServerStateChanged;

        /// <summary>Raised when a Modbus TCP master connects.</summary>
        public event EventHandler<ModbusTcpClientInfo>? ClientConnected;

        /// <summary>Raised when a Modbus TCP master disconnects.</summary>
        public event EventHandler<ModbusTcpClientInfo>? ClientDisconnected;

        /// <summary>Raised for every Modbus TCP request processed.</summary>
        public event EventHandler<ModbusTcpServerRequest>? RequestReceived;

        /// <summary>Raised when any coil or register value is written (slaveId, pointType, address, value).</summary>
        public event Action<byte, ModbusPointType, ushort, ushort>? PointChanged;

        /// <summary>
        /// Initializes a new multi-slave <see cref="ModbusTCPServer"/>.
        /// </summary>
        /// <param name="ipAddress">Local bind IP ("0.0.0.0" for all interfaces, or "127.0.0.1").</param>
        /// <param name="port">TCP port to listen on (Default: 502).</param>
        /// <param name="slaveCount">Initial number of virtual slaves to create (1..247, Default: 1).</param>
        public ModbusTCPServer(string ipAddress = "0.0.0.0", int port = 502, int slaveCount = 1)
        {
            if (ipAddress == null)
            {
                throw new ArgumentNullException(nameof(ipAddress));
            }
            if (port <= 0 || port > 65535)
            {
                throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
            }
            if (slaveCount < 1 || slaveCount > 247)
            {
                throw new ArgumentOutOfRangeException(nameof(slaveCount), "Slave count must be between 1 and 247.");
            }

            IpAddress = ipAddress;
            Port = port;
            ByteOrder = EndianFormat.CDAB;
            SlaveId = 1;
            ZeroBasedAddressing = false;

            for (int i = 1; i <= slaveCount; i++)
            {
                byte id = (byte)i;
                _slaves[id] = new ModbusSlaveDataStore(id);
            }
        }

        #region Slave Management & Data Access

        /// <summary>Adds (or returns existing) virtual slave for the given Unit ID (1..247).</summary>
        public ModbusSlaveDataStore AddSlave(byte slaveId, string? name = null)
        {
            if (slaveId < 1 || slaveId > 247)
            {
                throw new ArgumentOutOfRangeException(nameof(slaveId), "Slave ID must be between 1 and 247.");
            }

            lock (_syncLock)
            {
                ModbusSlaveDataStore? existing;
                if (_slaves.TryGetValue(slaveId, out existing) && existing != null)
                {
                    return existing;
                }

                ModbusSlaveDataStore created = new ModbusSlaveDataStore(slaveId, name);
                _slaves[slaveId] = created;
                return created;
            }
        }

        /// <summary>Removes a virtual slave by Unit ID.</summary>
        public bool RemoveSlave(byte slaveId)
        {
            lock (_syncLock)
            {
                return _slaves.Remove(slaveId);
            }
        }

        /// <summary>Gets the data store for a specific Slave ID, or null if not registered.</summary>
        public ModbusSlaveDataStore? GetSlave(byte slaveId)
        {
            lock (_syncLock)
            {
                ModbusSlaveDataStore? store;
                if (_slaves.TryGetValue(slaveId, out store))
                {
                    return store;
                }
                return null;
            }
        }

        /// <summary>Returns a snapshot of all registered virtual slaves ordered by Slave ID.</summary>
        public ModbusSlaveDataStore[] GetAllSlaves()
        {
            lock (_syncLock)
            {
                List<ModbusSlaveDataStore> list = new List<ModbusSlaveDataStore>(_slaves.Values);
                list.Sort((a, b) => a.SlaveId.CompareTo(b.SlaveId));
                return list.ToArray();
            }
        }

        /// <summary>Sets a virtual slave online (true) or offline (false) to simulate device disconnect.</summary>
        public bool SetSlaveActive(byte slaveId, bool active)
        {
            ModbusSlaveDataStore? store = GetSlave(slaveId);
            if (store == null)
            {
                return false;
            }
            store.IsActive = active;
            return true;
        }

        public bool WriteHoldingRegister(byte slaveId, ushort address, ushort value)
        {
            ModbusSlaveDataStore? store = GetSlave(slaveId);
            if (store == null)
            {
                return false;
            }
            bool ok = store.TryWriteHoldingRegisters(address, new ushort[] { value });
            if (ok)
            {
                PointChanged?.Invoke(slaveId, ModbusPointType.HoldingRegister, address, value);
            }
            return ok;
        }

        public bool WriteInputRegister(byte slaveId, ushort address, ushort value)
        {
            ModbusSlaveDataStore? store = GetSlave(slaveId);
            if (store == null)
            {
                return false;
            }
            bool ok = store.TryWriteInputRegisters(address, new ushort[] { value });
            if (ok)
            {
                PointChanged?.Invoke(slaveId, ModbusPointType.InputRegister, address, value);
            }
            return ok;
        }

        public bool WriteCoil(byte slaveId, ushort address, bool value)
        {
            ModbusSlaveDataStore? store = GetSlave(slaveId);
            if (store == null)
            {
                return false;
            }
            bool ok = store.TryWriteCoils(address, new bool[] { value });
            if (ok)
            {
                ushort numVal = 0;
                if (value)
                {
                    numVal = 1;
                }
                PointChanged?.Invoke(slaveId, ModbusPointType.Coil, address, numVal);
            }
            return ok;
        }

        public bool WriteDiscreteInput(byte slaveId, ushort address, bool value)
        {
            ModbusSlaveDataStore? store = GetSlave(slaveId);
            if (store == null)
            {
                return false;
            }
            bool ok = store.TryWriteDiscreteInputs(address, new bool[] { value });
            if (ok)
            {
                ushort numVal = 0;
                if (value)
                {
                    numVal = 1;
                }
                PointChanged?.Invoke(slaveId, ModbusPointType.DiscreteInput, address, numVal);
            }
            return ok;
        }

        public ushort? ReadHoldingRegister(byte slaveId, ushort address)
        {
            ModbusSlaveDataStore? store = GetSlave(slaveId);
            if (store == null) return null;
            ushort[] vals;
            if (store.TryReadHoldingRegisters(address, 1, out vals) && vals.Length > 0)
            {
                return vals[0];
            }
            return null;
        }

        public ushort? ReadInputRegister(byte slaveId, ushort address)
        {
            ModbusSlaveDataStore? store = GetSlave(slaveId);
            if (store == null) return null;
            ushort[] vals;
            if (store.TryReadInputRegisters(address, 1, out vals) && vals.Length > 0)
            {
                return vals[0];
            }
            return null;
        }

        public bool? ReadCoil(byte slaveId, ushort address)
        {
            ModbusSlaveDataStore? store = GetSlave(slaveId);
            if (store == null) return null;
            bool[] vals;
            if (store.TryReadCoils(address, 1, out vals) && vals.Length > 0)
            {
                return vals[0];
            }
            return null;
        }

        public bool? ReadDiscreteInput(byte slaveId, ushort address)
        {
            ModbusSlaveDataStore? store = GetSlave(slaveId);
            if (store == null) return null;
            bool[] vals;
            if (store.TryReadDiscreteInputs(address, 1, out vals) && vals.Length > 0)
            {
                return vals[0];
            }
            return null;
        }

        #endregion

        #region Start / Stop

        /// <summary>Starts listening for incoming Modbus TCP master connections.</summary>
        public PlcResult Start()
        {
            lock (_syncLock)
            {
                if (_disposed)
                {
                    return PlcResult.Fail("ModbusTCPServer has already been disposed.", -221);
                }

                if (_running)
                {
                    return PlcResult.Ok();
                }

                try
                {
                    IPAddress bindAddress = ResolveBindAddress(IpAddress);
                    TcpListener listener = new TcpListener(bindAddress, Port);
                    listener.Start();

                    _listener = listener;
                    _running = true;
                    StartTime = DateTime.Now;

                    Thread acceptThread = new Thread(AcceptLoop);
                    acceptThread.IsBackground = true;
                    acceptThread.Name = "ModbusTCPServer.Accept";
                    _acceptThread = acceptThread;
                    acceptThread.Start();

                    ServerStateChanged?.Invoke(true);
                    return PlcResult.Ok("Modbus TCP Server listening on " + IpAddress + ":" + Port + ".");
                }
                catch (SocketException ex)
                {
                    _listener = null;
                    _running = false;
                    return PlcResult.Fail("Failed to listen on " + IpAddress + ":" + Port + " - " + ex.Message, -222);
                }
                catch (Exception ex)
                {
                    _listener = null;
                    _running = false;
                    return PlcResult.Fail("Failed to start Modbus TCP Server: " + ex.Message, -223);
                }
            }
        }

        /// <summary>Starts listening asynchronously.</summary>
        public Task<PlcResult> StartAsync()
        {
            return Task.Run(() => Start());
        }

        /// <summary>Stops listening and disconnects all active master clients.</summary>
        public void Stop()
        {
            List<TcpClient> clientsToClose;
            TcpListener? listenerToStop;

            lock (_syncLock)
            {
                if (!_running && _listener == null)
                {
                    return;
                }

                _running = false;
                StartTime = null;
                listenerToStop = _listener;
                _listener = null;

                clientsToClose = new List<TcpClient>(_clients);
                _clients.Clear();
            }

            if (listenerToStop != null)
            {
                try { listenerToStop.Stop(); } catch { }
            }

            for (int i = 0; i < clientsToClose.Count; i++)
            {
                try { clientsToClose[i].Close(); } catch { }
            }

            ServerStateChanged?.Invoke(false);
        }

        /// <summary>Stops listening asynchronously.</summary>
        public Task StopAsync()
        {
            return Task.Run(() => Stop());
        }

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            return Start();
        }

        /// <inheritdoc/>
        public override Task<PlcResult> ConnectAsync()
        {
            return StartAsync();
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            Stop();
        }

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.");
            }

            ModbusAddress parsed;
            ushort offset;
            try
            {
                parsed = ModbusAddress.Parse(address);
                offset = parsed.ToProtocolAddress(ZeroBasedAddressing);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>(ex.Message);
            }

            byte targetSlave = ResolveSlaveId(parsed.StationNumber, slaveId);
            ModbusSlaveDataStore? store = GetSlave(targetSlave);
            if (store == null)
            {
                return PlcResult.Fail<bool[]>("Virtual Modbus Slave ID " + targetSlave + " does not exist.");
            }

            if (parsed.DeviceType == ModbusDeviceType.Coil)
            {
                bool[] bits;
                if (!store.TryReadCoils(offset, quantity, out bits))
                {
                    return PlcResult.Fail<bool[]>("Coil address out of range: " + address);
                }
                return PlcResult.Ok(bits);
            }

            if (parsed.DeviceType == ModbusDeviceType.DiscreteInput)
            {
                bool[] bits;
                if (!store.TryReadDiscreteInputs(offset, quantity, out bits))
                {
                    return PlcResult.Fail<bool[]>("Discrete input address out of range: " + address);
                }
                return PlcResult.Ok(bits);
            }

            if (parsed.DeviceType == ModbusDeviceType.HoldingRegisterBit ||
                parsed.DeviceType == ModbusDeviceType.InputRegisterBit ||
                parsed.DeviceType == ModbusDeviceType.ExtendedRegisterBit)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                ushort[] words;
                bool ok;
                if (parsed.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    ok = store.TryReadInputRegisters(offset, wordCount, out words);
                }
                else
                {
                    ok = store.TryReadHoldingRegisters(offset, wordCount, out words);
                }
                if (!ok)
                {
                    return PlcResult.Fail<bool[]>("Register bit address out of range: " + address);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linear = parsed.BitIndex + i;
                    bits[i] = ((words[linear / 16] >> (linear % 16)) & 1) != 0;
                }
                return PlcResult.Ok(bits);
            }

            return PlcResult.Fail<bool[]>("Address '" + address + "' is not a bit or bit-in-register address.");
        }

        /// <inheritdoc/>
        public override Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.FromResult(ReadBool(address, quantity, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            return WriteBool(address, new bool[] { value }, slaveId);
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return Task.FromResult(WriteBool(address, value, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            ModbusAddress parsed;
            ushort offset;
            try
            {
                parsed = ModbusAddress.Parse(address);
                offset = parsed.ToProtocolAddress(ZeroBasedAddressing);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message);
            }

            byte targetSlave = ResolveSlaveId(parsed.StationNumber, slaveId);
            ModbusSlaveDataStore? store = GetSlave(targetSlave);
            if (store == null)
            {
                return PlcResult.Fail("Virtual Modbus Slave ID " + targetSlave + " does not exist.");
            }

            if (parsed.DeviceType == ModbusDeviceType.Coil)
            {
                if (!store.TryWriteCoils(offset, values))
                {
                    return PlcResult.Fail("Coil address out of range: " + address);
                }
                for (int i = 0; i < values.Length; i++)
                {
                    ushort numVal = 0;
                    if (values[i]) numVal = 1;
                    PointChanged?.Invoke(targetSlave, ModbusPointType.Coil, (ushort)(offset + i), numVal);
                }
                return PlcResult.Ok();
            }

            if (parsed.DeviceType == ModbusDeviceType.DiscreteInput)
            {
                if (!store.TryWriteDiscreteInputs(offset, values))
                {
                    return PlcResult.Fail("Discrete input address out of range: " + address);
                }
                for (int i = 0; i < values.Length; i++)
                {
                    ushort numVal = 0;
                    if (values[i]) numVal = 1;
                    PointChanged?.Invoke(targetSlave, ModbusPointType.DiscreteInput, (ushort)(offset + i), numVal);
                }
                return PlcResult.Ok();
            }

            if (parsed.DeviceType == ModbusDeviceType.HoldingRegisterBit ||
                parsed.DeviceType == ModbusDeviceType.InputRegisterBit ||
                parsed.DeviceType == ModbusDeviceType.ExtendedRegisterBit)
            {
                int totalBits = parsed.BitIndex + values.Length;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                ushort[] words;
                bool readOk;
                if (parsed.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    readOk = store.TryReadInputRegisters(offset, wordCount, out words);
                }
                else
                {
                    readOk = store.TryReadHoldingRegisters(offset, wordCount, out words);
                }
                if (!readOk)
                {
                    return PlcResult.Fail("Register bit address out of range: " + address);
                }

                for (int i = 0; i < values.Length; i++)
                {
                    int linear = parsed.BitIndex + i;
                    int wIdx = linear / 16;
                    int bIdx = linear % 16;
                    if (values[i])
                    {
                        words[wIdx] = (ushort)(words[wIdx] | (1 << bIdx));
                    }
                    else
                    {
                        words[wIdx] = (ushort)(words[wIdx] & ~(1 << bIdx));
                    }
                }

                if (parsed.DeviceType == ModbusDeviceType.InputRegisterBit)
                {
                    if (!store.TryWriteInputRegisters(offset, words))
                    {
                        return PlcResult.Fail("Failed to write input register bits: " + address);
                    }
                    for (int i = 0; i < words.Length; i++)
                    {
                        PointChanged?.Invoke(targetSlave, ModbusPointType.InputRegister, (ushort)(offset + i), words[i]);
                    }
                }
                else
                {
                    if (!store.TryWriteHoldingRegisters(offset, words))
                    {
                        return PlcResult.Fail("Failed to write holding register bits: " + address);
                    }
                    for (int i = 0; i < words.Length; i++)
                    {
                        PointChanged?.Invoke(targetSlave, ModbusPointType.HoldingRegister, (ushort)(offset + i), words[i]);
                    }
                }
                return PlcResult.Ok();
            }

            return PlcResult.Fail("Address '" + address + "' is not a bit or bit-in-register address.");
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            return Task.FromResult(WriteBool(address, values, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.");
            }

            ModbusAddress parsed;
            ushort offset;
            try
            {
                parsed = ModbusAddress.Parse(address);
                offset = parsed.ToProtocolAddress(ZeroBasedAddressing);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>(ex.Message);
            }

            byte targetSlave = ResolveSlaveId(parsed.StationNumber, slaveId);
            ModbusSlaveDataStore? store = GetSlave(targetSlave);
            if (store == null)
            {
                return PlcResult.Fail<ushort[]>("Virtual Modbus Slave ID " + targetSlave + " does not exist.");
            }

            ushort[] words;
            if (parsed.DeviceType == ModbusDeviceType.InputRegister)
            {
                if (!store.TryReadInputRegisters(offset, quantity, out words))
                {
                    return PlcResult.Fail<ushort[]>("Input register address out of range: " + address);
                }
                return PlcResult.Ok(words);
            }

            if (!store.TryReadHoldingRegisters(offset, quantity, out words))
            {
                return PlcResult.Fail<ushort[]>("Holding register address out of range: " + address);
            }
            return PlcResult.Ok(words);
        }

        /// <inheritdoc/>
        public override Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.FromResult(ReadWords(address, quantity, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.");
            }

            ModbusAddress parsed;
            ushort offset;
            try
            {
                parsed = ModbusAddress.Parse(address);
                offset = parsed.ToProtocolAddress(ZeroBasedAddressing);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message);
            }

            byte targetSlave = ResolveSlaveId(parsed.StationNumber, slaveId);
            ModbusSlaveDataStore? store = GetSlave(targetSlave);
            if (store == null)
            {
                return PlcResult.Fail("Virtual Modbus Slave ID " + targetSlave + " does not exist.");
            }

            if (parsed.DeviceType == ModbusDeviceType.InputRegister)
            {
                if (!store.TryWriteInputRegisters(offset, values))
                {
                    return PlcResult.Fail("Input register address out of range: " + address);
                }
                for (int i = 0; i < values.Length; i++)
                {
                    PointChanged?.Invoke(targetSlave, ModbusPointType.InputRegister, (ushort)(offset + i), values[i]);
                }
                return PlcResult.Ok();
            }

            if (!store.TryWriteHoldingRegisters(offset, values))
            {
                return PlcResult.Fail("Holding register address out of range: " + address);
            }
            for (int i = 0; i < values.Length; i++)
            {
                PointChanged?.Invoke(targetSlave, ModbusPointType.HoldingRegister, (ushort)(offset + i), values[i]);
            }
            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            return Task.FromResult(WriteWords(address, values, slaveId));
        }

        public new void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            Stop();
            base.Dispose();
        }

        #endregion

        #region Accept & Client Loop

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpListener? listener = _listener;
                if (listener == null)
                {
                    break;
                }

                try
                {
                    TcpClient client = listener.AcceptTcpClient();
                    client.NoDelay = true;

                    lock (_syncLock)
                    {
                        if (!_running)
                        {
                            try { client.Close(); } catch { }
                            break;
                        }
                        _clients.Add(client);
                    }

                    Thread clientThread = new Thread(() => ClientLoop(client));
                    clientThread.IsBackground = true;
                    clientThread.Name = "ModbusTCPServer.Client";
                    clientThread.Start();
                }
                catch
                {
                    if (!_running)
                    {
                        break;
                    }
                }
            }
        }

        private void ClientLoop(TcpClient client)
        {
            string remoteIp = "unknown";
            int remotePort = 0;
            try
            {
                if (client.Client != null && client.Client.RemoteEndPoint is IPEndPoint ep)
                {
                    remoteIp = ep.Address.ToString();
                    remotePort = ep.Port;
                }
            }
            catch { }

            ModbusTcpClientInfo clientInfo = new ModbusTcpClientInfo(remoteIp, remotePort, DateTime.Now);
            ClientConnected?.Invoke(this, clientInfo);

            try
            {
                using (NetworkStream stream = client.GetStream())
                {
                    byte[] mbapHeader = new byte[7];
                    while (_running)
                    {
                        if (!ReadExact(stream, mbapHeader, 7))
                        {
                            break;
                        }

                        ushort transactionId = (ushort)((mbapHeader[0] << 8) | mbapHeader[1]);
                        ushort protocolId = (ushort)((mbapHeader[2] << 8) | mbapHeader[3]);
                        ushort lengthField = (ushort)((mbapHeader[4] << 8) | mbapHeader[5]);
                        byte unitId = mbapHeader[6];

                        if (protocolId != 0 || lengthField < 2 || lengthField > 260)
                        {
                            break;
                        }

                        int pduLen = lengthField - 1;
                        byte[] pdu = new byte[pduLen];
                        if (!ReadExact(stream, pdu, pduLen))
                        {
                            break;
                        }

                        byte[]? response = ProcessRequest(clientInfo.ClientId, transactionId, unitId, pdu);
                        if (response != null)
                        {
                            stream.Write(response, 0, response.Length);
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                lock (_syncLock)
                {
                    _clients.Remove(client);
                }
                try { client.Close(); } catch { }

                clientInfo.IsConnected = false;
                clientInfo.DisconnectedAt = DateTime.Now;
                ClientDisconnected?.Invoke(this, clientInfo);
            }
        }

        // Only a server that registers its own Schneider I/O image handles function 0x5A.
        internal delegate byte IoReadHandler(byte[] pdu, out ushort start, out ushort count, out byte[] responsePdu);
        internal IoReadHandler? SchneiderIoRead { get; set; }

        private byte[]? ProcessRequest(string remoteEndPoint, ushort txId, byte unitId, byte[] pdu)
        {
            byte fc = pdu[0];
            ushort startAddr = 0;
            ushort quantity = 0;

            if (pdu.Length >= 3)
            {
                startAddr = (ushort)((pdu[1] << 8) | pdu[2]);
            }
            if (pdu.Length >= 5)
            {
                quantity = (ushort)((pdu[3] << 8) | pdu[4]);
            }

            ModbusSlaveDataStore? slave = GetSlave(unitId);
            if (slave == null || !slave.IsActive)
            {
                // 0x0B = Gateway Target Device Failed to Respond
                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x0B);
                return BuildExceptionResponse(txId, unitId, fc, 0x0B);
            }

            var readIo = SchneiderIoRead;
            if (fc == 0x5A && readIo != null)
            {
                byte error = readIo(pdu, out startAddr, out quantity, out var responsePdu);
                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, error);
                if (error != 0)
                {
                    return BuildExceptionResponse(txId, unitId, fc, error);
                }

                var response = new byte[7 + responsePdu.Length];
                WriteMbap(response, txId, (ushort)(1 + responsePdu.Length), unitId);
                responsePdu.CopyTo(response, 7);
                return response;
            }

            if (fc == 0x01)
            {
                // Read Coils
                if (pdu.Length < 5 || quantity < 1 || quantity > 2000)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                bool[] bits;
                if (!slave.TryReadCoils(startAddr, quantity, out bits))
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x02);
                    return BuildExceptionResponse(txId, unitId, fc, 0x02);
                }

                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0);
                return BuildReadBitsResponse(txId, unitId, fc, bits);
            }
            else if (fc == 0x02)
            {
                // Read Discrete Inputs
                if (pdu.Length < 5 || quantity < 1 || quantity > 2000)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                bool[] bits;
                if (!slave.TryReadDiscreteInputs(startAddr, quantity, out bits))
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x02);
                    return BuildExceptionResponse(txId, unitId, fc, 0x02);
                }

                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0);
                return BuildReadBitsResponse(txId, unitId, fc, bits);
            }
            else if (fc == 0x03)
            {
                // Read Holding Registers
                if (pdu.Length < 5 || quantity < 1 || quantity > 125)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                ushort[] regs;
                if (!slave.TryReadHoldingRegisters(startAddr, quantity, out regs))
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x02);
                    return BuildExceptionResponse(txId, unitId, fc, 0x02);
                }

                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0);
                return BuildReadRegistersResponse(txId, unitId, fc, regs);
            }
            else if (fc == 0x04)
            {
                // Read Input Registers
                if (pdu.Length < 5 || quantity < 1 || quantity > 125)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                ushort[] regs;
                if (!slave.TryReadInputRegisters(startAddr, quantity, out regs))
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x02);
                    return BuildExceptionResponse(txId, unitId, fc, 0x02);
                }

                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0);
                return BuildReadRegistersResponse(txId, unitId, fc, regs);
            }
            else if (fc == 0x05)
            {
                // Write Single Coil
                if (pdu.Length < 5)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, 1, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                ushort rawVal = quantity;
                if (rawVal != 0x0000 && rawVal != 0xFF00)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, 1, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                bool coilVal = rawVal == 0xFF00;
                if (!slave.TryWriteCoils(startAddr, new bool[] { coilVal }))
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, 1, 0x02);
                    return BuildExceptionResponse(txId, unitId, fc, 0x02);
                }

                ushort numVal = 0;
                if (coilVal) numVal = 1;
                PointChanged?.Invoke(unitId, ModbusPointType.Coil, startAddr, numVal);
                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, 1, 0);
                return BuildEchoWriteResponse(txId, unitId, fc, startAddr, rawVal);
            }
            else if (fc == 0x06)
            {
                // Write Single Register
                if (pdu.Length < 5)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, 1, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                ushort regVal = quantity;
                if (!slave.TryWriteHoldingRegisters(startAddr, new ushort[] { regVal }))
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, 1, 0x02);
                    return BuildExceptionResponse(txId, unitId, fc, 0x02);
                }

                PointChanged?.Invoke(unitId, ModbusPointType.HoldingRegister, startAddr, regVal);
                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, 1, 0);
                return BuildEchoWriteResponse(txId, unitId, fc, startAddr, regVal);
            }
            else if (fc == 0x0F)
            {
                // Write Multiple Coils
                if (pdu.Length < 6 || quantity < 1 || quantity > 1968)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                byte byteCount = pdu[5];
                int expectedBytes = (quantity + 7) / 8;
                if (byteCount != expectedBytes || pdu.Length < 6 + byteCount)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    bits[i] = ((pdu[6 + (i / 8)] >> (i % 8)) & 1) != 0;
                }

                if (!slave.TryWriteCoils(startAddr, bits))
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x02);
                    return BuildExceptionResponse(txId, unitId, fc, 0x02);
                }

                for (int i = 0; i < quantity; i++)
                {
                    ushort numVal = 0;
                    if (bits[i]) numVal = 1;
                    PointChanged?.Invoke(unitId, ModbusPointType.Coil, (ushort)(startAddr + i), numVal);
                }

                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0);
                return BuildEchoWriteResponse(txId, unitId, fc, startAddr, quantity);
            }
            else if (fc == 0x10)
            {
                // Write Multiple Registers
                if (pdu.Length < 6 || quantity < 1 || quantity > 123)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                byte byteCount = pdu[5];
                if (byteCount != quantity * 2 || pdu.Length < 6 + byteCount)
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x03);
                    return BuildExceptionResponse(txId, unitId, fc, 0x03);
                }

                ushort[] regs = new ushort[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    regs[i] = (ushort)((pdu[6 + (i * 2)] << 8) | pdu[7 + (i * 2)]);
                }

                if (!slave.TryWriteHoldingRegisters(startAddr, regs))
                {
                    RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x02);
                    return BuildExceptionResponse(txId, unitId, fc, 0x02);
                }

                for (int i = 0; i < quantity; i++)
                {
                    PointChanged?.Invoke(unitId, ModbusPointType.HoldingRegister, (ushort)(startAddr + i), regs[i]);
                }

                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0);
                return BuildEchoWriteResponse(txId, unitId, fc, startAddr, quantity);
            }
            else
            {
                // 0x01 = Illegal Function
                RaiseRequest(remoteEndPoint, txId, unitId, fc, startAddr, quantity, 0x01);
                return BuildExceptionResponse(txId, unitId, fc, 0x01);
            }
        }

        private void RaiseRequest(
            string remoteEndPoint,
            ushort txId,
            byte unitId,
            byte fc,
            ushort startAddr,
            ushort quantity,
            byte exceptionCode)
        {
            EventHandler<ModbusTcpServerRequest>? handler = RequestReceived;
            if (handler != null)
            {
                handler(this, new ModbusTcpServerRequest(
                    DateTime.Now,
                    remoteEndPoint,
                    txId,
                    unitId,
                    fc,
                    startAddr,
                    quantity,
                    exceptionCode));
            }
        }

        private static byte[] BuildReadBitsResponse(ushort txId, byte unitId, byte fc, bool[] bits)
        {
            int byteCount = (bits.Length + 7) / 8;
            ushort mbapLen = (ushort)(3 + byteCount);
            byte[] frame = new byte[9 + byteCount];
            WriteMbap(frame, txId, mbapLen, unitId);
            frame[7] = fc;
            frame[8] = (byte)byteCount;

            for (int i = 0; i < bits.Length; i++)
            {
                if (bits[i])
                {
                    frame[9 + (i / 8)] = (byte)(frame[9 + (i / 8)] | (1 << (i % 8)));
                }
            }
            return frame;
        }

        private static byte[] BuildReadRegistersResponse(ushort txId, byte unitId, byte fc, ushort[] regs)
        {
            int byteCount = regs.Length * 2;
            ushort mbapLen = (ushort)(3 + byteCount);
            byte[] frame = new byte[9 + byteCount];
            WriteMbap(frame, txId, mbapLen, unitId);
            frame[7] = fc;
            frame[8] = (byte)byteCount;

            for (int i = 0; i < regs.Length; i++)
            {
                frame[9 + (i * 2)] = (byte)((regs[i] >> 8) & 0xFF);
                frame[10 + (i * 2)] = (byte)(regs[i] & 0xFF);
            }
            return frame;
        }

        private static byte[] BuildEchoWriteResponse(ushort txId, byte unitId, byte fc, ushort addr, ushort valOrQty)
        {
            byte[] frame = new byte[12];
            WriteMbap(frame, txId, 6, unitId);
            frame[7] = fc;
            frame[8] = (byte)((addr >> 8) & 0xFF);
            frame[9] = (byte)(addr & 0xFF);
            frame[10] = (byte)((valOrQty >> 8) & 0xFF);
            frame[11] = (byte)(valOrQty & 0xFF);
            return frame;
        }

        private static byte[] BuildExceptionResponse(ushort txId, byte unitId, byte fc, byte exceptionCode)
        {
            byte[] frame = new byte[9];
            WriteMbap(frame, txId, 3, unitId);
            frame[7] = (byte)(fc | 0x80);
            frame[8] = exceptionCode;
            return frame;
        }

        private static void WriteMbap(byte[] frame, ushort txId, ushort length, byte unitId)
        {
            frame[0] = (byte)((txId >> 8) & 0xFF);
            frame[1] = (byte)(txId & 0xFF);
            frame[2] = 0x00;
            frame[3] = 0x00;
            frame[4] = (byte)((length >> 8) & 0xFF);
            frame[5] = (byte)(length & 0xFF);
            frame[6] = unitId;
        }

        private static bool ReadExact(NetworkStream stream, byte[] buffer, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, total, count - total);
                if (read <= 0)
                {
                    return false;
                }
                total += read;
            }
            return true;
        }

        private static IPAddress ResolveBindAddress(string ip)
        {
            if (string.IsNullOrWhiteSpace(ip) || ip == "0.0.0.0" || ip == "*")
            {
                return IPAddress.Any;
            }
            return IPAddress.Parse(ip.Trim());
        }

        #endregion
    }
}
