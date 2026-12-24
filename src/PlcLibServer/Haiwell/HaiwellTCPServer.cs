using System;
using System.Globalization;
using System.Threading.Tasks;
using NWPLC.PlcLibServer.Modbus;

namespace NWPLC
{
    /// <summary>
    /// Haiwell PLC Modbus TCP <b>server</b> (slave/simulator side) built on top of <see cref="ModbusTCPServer"/>
    /// with 0-based addressing and the official Haiwell PLC Modbus Communication Address Table.
    /// </summary>
    /// <remarks>
    /// Official Haiwell PLC Modbus address offsets (0-based):
    /// <list type="bullet">
    ///   <item><description>Bit Components (FC 01, 02, 05, 15): X=0..1023 (1x Read-Only), Y=1536..2559, M=3072..15359, T=15360..16383, C=16384..16639, SM=16896..17111, S=28672..30719.</description></item>
    ///   <item><description>Register Components (FC 03, 04, 06, 16): CR=0..255, AI=0..255 (3x Read-Only), AQ=256..511, V=512..15359, TV=15360..16383, CV=16384..16639, SV=17408..18308.</description></item>
    /// </list>
    /// Inherits <see cref="PlcClientBase"/> so callers can read and write typed values using native Haiwell addresses
    /// (for example <c>X0</c>, <c>Y0</c>, <c>M0</c>, <c>V0</c>, <c>TV0</c>, <c>CV0</c>, <c>AI0</c>, <c>AQ0</c>, <c>S0</c>, <c>SM0</c>, <c>SV0</c>)
    /// directly against the local server memory.
    /// </remarks>
    [Obsolete("Use NWHaiwellTCPServer instead.", false)]
    public sealed class HaiwellTCPServer : PlcClientBase
    {
        private readonly ModbusTCPServer _modbusServer;
        private bool _disposed;

        /// <summary>Local IP address to bind (Default: "0.0.0.0" = all interfaces).</summary>
        public string IpAddress
        {
            get { return _modbusServer.IpAddress; }
        }

        /// <summary>TCP port to listen on (Default: 502).</summary>
        public int Port
        {
            get { return _modbusServer.Port; }
        }

        /// <summary>True while the server is actively listening.</summary>
        public bool IsRunning
        {
            get { return _modbusServer.IsRunning; }
        }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get { return _modbusServer.IsConnected; }
        }

        /// <summary>Timestamp when the server started, or null when stopped.</summary>
        public DateTime? StartTime
        {
            get { return _modbusServer.StartTime; }
        }

        /// <summary>Number of configured virtual slaves.</summary>
        public int SlaveCount
        {
            get { return _modbusServer.SlaveCount; }
        }

        /// <summary>Underlying <see cref="ModbusTCPServer"/> engine powering Haiwell TCP communication.</summary>
        public ModbusTCPServer InnerServer
        {
            get { return _modbusServer; }
        }

        /// <summary>Raised when server running state changes.</summary>
        public event Action<bool>? ServerStateChanged;

        /// <summary>Raised when a Haiwell TCP / Modbus TCP client connects.</summary>
        public event EventHandler<ModbusTcpClientInfo>? ClientConnected;

        /// <summary>Raised when a Haiwell TCP / Modbus TCP client disconnects.</summary>
        public event EventHandler<ModbusTcpClientInfo>? ClientDisconnected;

        /// <summary>Raised for every Modbus TCP request processed.</summary>
        public event EventHandler<ModbusTcpServerRequest>? RequestReceived;

        /// <summary>Raised when any coil or register value is written (slaveId, pointType, address, value).</summary>
        public event Action<byte, ModbusPointType, ushort, ushort>? PointChanged;

        /// <summary>
        /// Initializes a new <see cref="HaiwellTCPServer"/>.
        /// </summary>
        /// <param name="ipAddress">Local bind IP ("0.0.0.0" for all interfaces, or "127.0.0.1").</param>
        /// <param name="port">TCP port to listen on (Default: 502).</param>
        /// <param name="slaveCount">Initial number of virtual slaves to create (1..247, Default: 1).</param>
        public HaiwellTCPServer(string ipAddress = "0.0.0.0", int port = 502, int slaveCount = 1)
        {
            _modbusServer = new ModbusTCPServer(ipAddress, port, slaveCount);
            _modbusServer.ZeroBasedAddressing = true;
            ByteOrder = EndianFormat.CDAB;
            SlaveId = 1;

            _modbusServer.ServerStateChanged += OnServerStateChanged;
            _modbusServer.ClientConnected += OnClientConnected;
            _modbusServer.ClientDisconnected += OnClientDisconnected;
            _modbusServer.RequestReceived += OnRequestReceived;
            _modbusServer.PointChanged += OnPointChanged;
        }

        private void OnServerStateChanged(bool running)
        {
            ServerStateChanged?.Invoke(running);
        }

        private void OnClientConnected(object? sender, ModbusTcpClientInfo e)
        {
            ClientConnected?.Invoke(this, e);
        }

        private void OnClientDisconnected(object? sender, ModbusTcpClientInfo e)
        {
            ClientDisconnected?.Invoke(this, e);
        }

        private void OnRequestReceived(object? sender, ModbusTcpServerRequest e)
        {
            RequestReceived?.Invoke(this, e);
        }

        private void OnPointChanged(byte slaveId, ModbusPointType pointType, ushort address, ushort value)
        {
            PointChanged?.Invoke(slaveId, pointType, address, value);
        }

        #region Lifecycle

        /// <summary>Starts listening for incoming Haiwell TCP client connections.</summary>
        public PlcResult Start()
        {
            if (_disposed)
            {
                return PlcResult.Fail("HaiwellTCPServer has already been disposed.", -231);
            }

            return _modbusServer.Start();
        }

        /// <summary>Stops listening and disconnects all active clients.</summary>
        public void Stop()
        {
            _modbusServer.Stop();
        }

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            return Start();
        }

        /// <inheritdoc/>
        public override Task<PlcResult> ConnectAsync()
        {
            return Task.FromResult(Start());
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            Stop();
        }

        /// <inheritdoc/>
        public new void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _modbusServer.ServerStateChanged -= OnServerStateChanged;
            _modbusServer.ClientConnected -= OnClientConnected;
            _modbusServer.ClientDisconnected -= OnClientDisconnected;
            _modbusServer.RequestReceived -= OnRequestReceived;
            _modbusServer.PointChanged -= OnPointChanged;
            _modbusServer.Dispose();
            base.Dispose();
        }

        #endregion

        #region Slave Management

        /// <summary>Adds (or returns existing) virtual slave for the given Unit ID (1..247).</summary>
        public ModbusSlaveDataStore AddSlave(byte slaveId, string? name = null)
        {
            return _modbusServer.AddSlave(slaveId, name);
        }

        /// <summary>Removes a virtual slave by Unit ID.</summary>
        public bool RemoveSlave(byte slaveId)
        {
            return _modbusServer.RemoveSlave(slaveId);
        }

        /// <summary>Gets the data store for a specific Slave ID, or null if not registered.</summary>
        public ModbusSlaveDataStore? GetSlave(byte slaveId)
        {
            return _modbusServer.GetSlave(slaveId);
        }

        /// <summary>Returns a snapshot of all registered virtual slaves ordered by Slave ID.</summary>
        public ModbusSlaveDataStore[] GetAllSlaves()
        {
            return _modbusServer.GetAllSlaves();
        }

        /// <summary>Sets a virtual slave online (true) or offline (false) to simulate device disconnect.</summary>
        public bool SetSlaveActive(byte slaveId, bool active)
        {
            return _modbusServer.SetSlaveActive(slaveId, active);
        }

        #endregion

        #region Direct Raw Helpers

        /// <summary>Writes a single Holding Register (4x, 0-based offset) to the target slave.</summary>
        public bool WriteHoldingRegister(byte slaveId, ushort address, ushort value)
        {
            return _modbusServer.WriteHoldingRegister(slaveId, address, value);
        }

        /// <summary>Writes a single Input Register (3x, 0-based offset) to the target slave.</summary>
        public bool WriteInputRegister(byte slaveId, ushort address, ushort value)
        {
            return _modbusServer.WriteInputRegister(slaveId, address, value);
        }

        /// <summary>Writes a single Coil (0x, 0-based offset) to the target slave.</summary>
        public bool WriteCoil(byte slaveId, ushort address, bool value)
        {
            return _modbusServer.WriteCoil(slaveId, address, value);
        }

        /// <summary>Writes a single Discrete Input (1x, 0-based offset) to the target slave.</summary>
        public bool WriteDiscreteInput(byte slaveId, ushort address, bool value)
        {
            return _modbusServer.WriteDiscreteInput(slaveId, address, value);
        }

        #endregion

        #region PlcClientBase Primitives (Official Haiwell Modbus Address Map)

        private struct ParsedHaiwellTarget
        {
            public byte SlaveId;
            public ModbusPointType PointType;
            public ushort Offset;
            public int BitIndex;
        }

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult<bool[]>.Ok(Array.Empty<bool>());
            }

            ParsedHaiwellTarget target;
            string? parseError;
            if (!TryParseOfficialHaiwellAddress(address, slaveId, out target, out parseError))
            {
                return PlcResult<bool[]>.Fail(parseError ?? "Invalid Haiwell address.", -1);
            }

            ModbusSlaveDataStore? store = GetSlave(target.SlaveId);
            if (store == null)
            {
                return PlcResult<bool[]>.Fail("Slave ID " + target.SlaveId + " is not registered.", -2);
            }

            // Handle bit-in-register access (e.g. V0.3)
            if (target.BitIndex >= 0)
            {
                bool[] bitResult = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int totalBit = target.BitIndex + i;
                    int wordOffset = target.Offset + (totalBit / 16);
                    int bitInWord = totalBit % 16;
                    if (wordOffset > ushort.MaxValue)
                    {
                        return PlcResult<bool[]>.Fail("Bit address out of range.", -3);
                    }

                    ushort[] wordValues;
                    bool ok;
                    if (target.PointType == ModbusPointType.InputRegister)
                    {
                        ok = store.TryReadInputRegisters((ushort)wordOffset, 1, out wordValues);
                    }
                    else
                    {
                        ok = store.TryReadHoldingRegisters((ushort)wordOffset, 1, out wordValues);
                    }

                    if (!ok || wordValues.Length == 0)
                    {
                        return PlcResult<bool[]>.Fail("Failed to read register bit at " + address + ".", -4);
                    }

                    bitResult[i] = ((wordValues[0] >> bitInWord) & 1) == 1;
                }

                return PlcResult<bool[]>.Ok(bitResult);
            }

            bool[] values;
            bool readOk;
            if (target.PointType == ModbusPointType.DiscreteInput)
            {
                readOk = store.TryReadDiscreteInputs(target.Offset, quantity, out values);
            }
            else if (target.PointType == ModbusPointType.Coil)
            {
                readOk = store.TryReadCoils(target.Offset, quantity, out values);
            }
            else
            {
                return PlcResult<bool[]>.Fail("Address '" + address + "' is not a bit address.", -5);
            }

            if (!readOk)
            {
                return PlcResult<bool[]>.Fail("Failed to read bits at '" + address + "'.", -6);
            }

            return PlcResult<bool[]>.Ok(values);
        }

        /// <inheritdoc/>
        public override Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            return Task.FromResult(ReadBool(address, quantity, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            ParsedHaiwellTarget target;
            string? parseError;
            if (!TryParseOfficialHaiwellAddress(address, slaveId, out target, out parseError))
            {
                return PlcResult.Fail(parseError ?? "Invalid Haiwell address.", -1);
            }

            ModbusSlaveDataStore? store = GetSlave(target.SlaveId);
            if (store == null)
            {
                return PlcResult.Fail("Slave ID " + target.SlaveId + " is not registered.", -2);
            }

            // Handle bit-in-register access (e.g. V0.3)
            if (target.BitIndex >= 0)
            {
                ushort[] wordValues;
                bool readOk;
                if (target.PointType == ModbusPointType.InputRegister)
                {
                    readOk = store.TryReadInputRegisters(target.Offset, 1, out wordValues);
                }
                else
                {
                    readOk = store.TryReadHoldingRegisters(target.Offset, 1, out wordValues);
                }

                if (!readOk || wordValues.Length == 0)
                {
                    return PlcResult.Fail("Failed to read register bit at '" + address + "'.", -4);
                }

                ushort updated = wordValues[0];
                if (value)
                {
                    updated = (ushort)(updated | (1 << target.BitIndex));
                }
                else
                {
                    updated = (ushort)(updated & ~(1 << target.BitIndex));
                }

                bool writeWordOk;
                if (target.PointType == ModbusPointType.InputRegister)
                {
                    writeWordOk = _modbusServer.WriteInputRegister(target.SlaveId, target.Offset, updated);
                }
                else
                {
                    writeWordOk = _modbusServer.WriteHoldingRegister(target.SlaveId, target.Offset, updated);
                }

                if (!writeWordOk)
                {
                    return PlcResult.Fail("Failed to write register bit at '" + address + "'.", -7);
                }

                return PlcResult.Ok();
            }

            bool ok;
            if (target.PointType == ModbusPointType.DiscreteInput)
            {
                ok = _modbusServer.WriteDiscreteInput(target.SlaveId, target.Offset, value);
            }
            else if (target.PointType == ModbusPointType.Coil)
            {
                ok = _modbusServer.WriteCoil(target.SlaveId, target.Offset, value);
            }
            else
            {
                return PlcResult.Fail("Address '" + address + "' is not a bit address.", -5);
            }

            if (!ok)
            {
                return PlcResult.Fail("Failed to write bit at '" + address + "'.", -8);
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return Task.FromResult(WriteBool(address, value, slaveId));
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult<ushort[]>.Ok(Array.Empty<ushort>());
            }

            ParsedHaiwellTarget target;
            string? parseError;
            if (!TryParseOfficialHaiwellAddress(address, slaveId, out target, out parseError))
            {
                return PlcResult<ushort[]>.Fail(parseError ?? "Invalid Haiwell address.", -1);
            }

            ModbusSlaveDataStore? store = GetSlave(target.SlaveId);
            if (store == null)
            {
                return PlcResult<ushort[]>.Fail("Slave ID " + target.SlaveId + " is not registered.", -2);
            }

            ushort[] values;
            bool ok;
            if (target.PointType == ModbusPointType.InputRegister)
            {
                ok = store.TryReadInputRegisters(target.Offset, quantity, out values);
            }
            else if (target.PointType == ModbusPointType.HoldingRegister)
            {
                ok = store.TryReadHoldingRegisters(target.Offset, quantity, out values);
            }
            else
            {
                return PlcResult<ushort[]>.Fail("Address '" + address + "' is not a register address.", -9);
            }

            if (!ok)
            {
                return PlcResult<ushort[]>.Fail("Failed to read words at '" + address + "'.", -10);
            }

            return PlcResult<ushort[]>.Ok(values);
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
                return PlcResult.Ok();
            }

            ParsedHaiwellTarget target;
            string? parseError;
            if (!TryParseOfficialHaiwellAddress(address, slaveId, out target, out parseError))
            {
                return PlcResult.Fail(parseError ?? "Invalid Haiwell address.", -1);
            }

            ModbusSlaveDataStore? store = GetSlave(target.SlaveId);
            if (store == null)
            {
                return PlcResult.Fail("Slave ID " + target.SlaveId + " is not registered.", -2);
            }

            if (target.PointType != ModbusPointType.HoldingRegister && target.PointType != ModbusPointType.InputRegister)
            {
                return PlcResult.Fail("Address '" + address + "' is not a register address.", -9);
            }

            for (int i = 0; i < values.Length; i++)
            {
                int currentAddr = target.Offset + i;
                if (currentAddr > ushort.MaxValue)
                {
                    return PlcResult.Fail("Register address out of range.", -3);
                }

                bool ok;
                if (target.PointType == ModbusPointType.InputRegister)
                {
                    ok = _modbusServer.WriteInputRegister(target.SlaveId, (ushort)currentAddr, values[i]);
                }
                else
                {
                    ok = _modbusServer.WriteHoldingRegister(target.SlaveId, (ushort)currentAddr, values[i]);
                }

                if (!ok)
                {
                    return PlcResult.Fail("Failed to write word at offset " + currentAddr + ".", -11);
                }
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            return Task.FromResult(WriteWords(address, values, slaveId));
        }

        /// <summary>
        /// Parses a Haiwell PLC address string using the official Haiwell PLC Modbus Communication Address Table (0-based).
        /// Supports station prefixes (<c>2#V0</c>, <c>s=2;V0</c>), bit-in-word (<c>V0.3</c>),
        /// Haiwell native symbols (<c>X, Y, M, T, C, SM, S, CR, AI, AQ, V, TV, CV, SV</c>),
        /// and direct Modbus prefixes (<c>0x, 1x, 3x, 4x</c>).
        /// </summary>
        private bool TryParseOfficialHaiwellAddress(
            string address,
            byte? slaveIdOverride,
            out ParsedHaiwellTarget target,
            out string? error)
        {
            target = default(ParsedHaiwellTarget);
            error = null;

            if (string.IsNullOrWhiteSpace(address))
            {
                error = "Address cannot be null or empty.";
                return false;
            }

            string working = address.Trim();
            byte effectiveSlaveId = SlaveId;
            if (slaveIdOverride.HasValue)
            {
                effectiveSlaveId = slaveIdOverride.Value;
            }

            // Support station prefix "s=2;V0"
            if (working.StartsWith("s=", StringComparison.OrdinalIgnoreCase) ||
                working.StartsWith("station=", StringComparison.OrdinalIgnoreCase))
            {
                int semiIdx = working.IndexOf(';');
                if (semiIdx > 0)
                {
                    string stnPart = working.Substring(0, semiIdx);
                    int eqIdx = stnPart.IndexOf('=');
                    if (eqIdx >= 0)
                    {
                        byte parsedStn;
                        if (byte.TryParse(stnPart.Substring(eqIdx + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedStn))
                        {
                            if (!slaveIdOverride.HasValue)
                            {
                                effectiveSlaveId = parsedStn;
                            }
                        }
                    }
                    working = working.Substring(semiIdx + 1).Trim();
                }
            }

            // Support station prefix "2#V0"
            int hashIdx = working.IndexOf('#');
            if (hashIdx >= 0)
            {
                string stnPart = working.Substring(0, hashIdx).Trim();
                byte parsedStn;
                if (byte.TryParse(stnPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedStn))
                {
                    if (!slaveIdOverride.HasValue)
                    {
                        effectiveSlaveId = parsedStn;
                    }
                    working = working.Substring(hashIdx + 1).Trim();
                }
                else
                {
                    error = "Invalid station / slave ID before '#': " + stnPart;
                    return false;
                }
            }

            // Optional bit-in-register suffix (e.g. V0.5)
            int bitIndex = -1;
            int dotIdx = working.IndexOf('.');
            if (dotIdx > 0)
            {
                string bitStr = working.Substring(dotIdx + 1).Trim();
                int parsedBit;
                if (!int.TryParse(bitStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedBit) || parsedBit < 0 || parsedBit > 15)
                {
                    error = "Invalid bit index (0-15) in address: " + address;
                    return false;
                }
                bitIndex = parsedBit;
                working = working.Substring(0, dotIdx).Trim();
            }

            string upper = working.ToUpperInvariant();
            int index;

            // Direct Modbus prefixes (0-based)
            if (upper.StartsWith("0X") || upper.StartsWith("0:"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.Coil, index, -1, out target, out error);
            }

            if (upper.StartsWith("1X") || upper.StartsWith("1:"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.DiscreteInput, index, -1, out target, out error);
            }

            if (upper.StartsWith("3X") || upper.StartsWith("3:"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.InputRegister, index, bitIndex, out target, out error);
            }

            if (upper.StartsWith("4X") || upper.StartsWith("4:"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.HoldingRegister, index, bitIndex, out target, out error);
            }

            // Official Haiwell 2-letter prefixes first
            if (upper.StartsWith("SM"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.Coil, 16896 + index, -1, out target, out error);
            }

            if (upper.StartsWith("SV"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.HoldingRegister, 17408 + index, bitIndex, out target, out error);
            }

            if (upper.StartsWith("TV"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.HoldingRegister, 15360 + index, bitIndex, out target, out error);
            }

            if (upper.StartsWith("CV"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.HoldingRegister, 16384 + index, bitIndex, out target, out error);
            }

            if (upper.StartsWith("AI"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.InputRegister, 0 + index, bitIndex, out target, out error);
            }

            if (upper.StartsWith("AQ"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.HoldingRegister, 256 + index, bitIndex, out target, out error);
            }

            if (upper.StartsWith("CR"))
            {
                if (!TryParseIndex(upper.Substring(2), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.HoldingRegister, 0 + index, bitIndex, out target, out error);
            }

            // Official Haiwell 1-letter prefixes
            if (upper.StartsWith("X"))
            {
                if (!TryParseIndex(upper.Substring(1), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.DiscreteInput, 0 + index, -1, out target, out error);
            }

            if (upper.StartsWith("Y"))
            {
                if (!TryParseIndex(upper.Substring(1), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.Coil, 1536 + index, -1, out target, out error);
            }

            if (upper.StartsWith("M"))
            {
                if (!TryParseIndex(upper.Substring(1), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.Coil, 3072 + index, -1, out target, out error);
            }

            if (upper.StartsWith("T"))
            {
                if (!TryParseIndex(upper.Substring(1), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.Coil, 15360 + index, -1, out target, out error);
            }

            if (upper.StartsWith("C"))
            {
                if (!TryParseIndex(upper.Substring(1), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.Coil, 16384 + index, -1, out target, out error);
            }

            if (upper.StartsWith("S"))
            {
                if (!TryParseIndex(upper.Substring(1), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.Coil, 28672 + index, -1, out target, out error);
            }

            if (upper.StartsWith("V"))
            {
                if (!TryParseIndex(upper.Substring(1), out index))
                {
                    error = "Invalid numeric index in address: " + address;
                    return false;
                }
                return BuildTarget(effectiveSlaveId, ModbusPointType.HoldingRegister, 512 + index, bitIndex, out target, out error);
            }

            error = "Unrecognized Haiwell address format: '" + address + "'. Supported: X, Y, M, T, C, SM, S, CR, AI, AQ, V, TV, CV, SV, 0x, 1x, 3x, 4x.";
            return false;
        }

        private static bool TryParseIndex(string indexStr, out int index)
        {
            index = 0;
            if (string.IsNullOrWhiteSpace(indexStr))
            {
                return false;
            }

            int parsed;
            if (!int.TryParse(indexStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                return false;
            }

            if (parsed < 0)
            {
                return false;
            }

            index = parsed;
            return true;
        }

        private static bool BuildTarget(
            byte slaveId,
            ModbusPointType pointType,
            int offset,
            int bitIndex,
            out ParsedHaiwellTarget target,
            out string? error)
        {
            target = default(ParsedHaiwellTarget);
            error = null;

            if (offset < 0 || offset > ushort.MaxValue)
            {
                error = "Mapped Modbus address offset out of range (0..65535): " + offset;
                return false;
            }

            target = new ParsedHaiwellTarget
            {
                SlaveId = slaveId,
                PointType = pointType,
                Offset = (ushort)offset,
                BitIndex = bitIndex
            };
            return true;
        }

        #endregion
    }
}
