using System;
using System.Threading.Tasks;
using NWPLC.PlcLibServer.Modbus;

namespace NWPLC
{
    /// <summary>Multi-slave Modbus TCP server with a vendor-neutral public name.</summary>
    public sealed class NWModbusTCPServer : IDisposable
    {
        private readonly ModbusTCPServer _server;

        public NWModbusTCPServer(string ipAddress = "0.0.0.0", int port = 502, int slaveCount = 1)
        {
            _server = new ModbusTCPServer(ipAddress, port, slaveCount);
        }

        /// <summary>Underlying server, including its legacy typed memory API.</summary>
        public ModbusTCPServer InnerServer { get { return _server; } }
        public string IpAddress { get { return _server.IpAddress; } }
        public int Port { get { return _server.Port; } }
        public bool ZeroBasedAddressing
        {
            get { return _server.ZeroBasedAddressing; }
            set { _server.ZeroBasedAddressing = value; }
        }
        public bool IsRunning { get { return _server.IsRunning; } }
        public bool IsConnected { get { return _server.IsConnected; } }
        public DateTime? StartTime { get { return _server.StartTime; } }
        public int SlaveCount { get { return _server.SlaveCount; } }

        public event Action<bool>? ServerStateChanged
        {
            add { _server.ServerStateChanged += value; }
            remove { _server.ServerStateChanged -= value; }
        }
        public event EventHandler<ModbusTcpClientInfo>? ClientConnected
        {
            add { _server.ClientConnected += value; }
            remove { _server.ClientConnected -= value; }
        }
        public event EventHandler<ModbusTcpClientInfo>? ClientDisconnected
        {
            add { _server.ClientDisconnected += value; }
            remove { _server.ClientDisconnected -= value; }
        }
        public event EventHandler<ModbusTcpServerRequest>? RequestReceived
        {
            add { _server.RequestReceived += value; }
            remove { _server.RequestReceived -= value; }
        }
        public event Action<byte, ModbusPointType, ushort, ushort>? PointChanged
        {
            add { _server.PointChanged += value; }
            remove { _server.PointChanged -= value; }
        }

        public ModbusSlaveDataStore AddSlave(byte slaveId, string? name = null)
        {
            return _server.AddSlave(slaveId, name);
        }
        public bool RemoveSlave(byte slaveId) { return _server.RemoveSlave(slaveId); }
        public ModbusSlaveDataStore? GetSlave(byte slaveId) { return _server.GetSlave(slaveId); }
        public ModbusSlaveDataStore[] GetAllSlaves() { return _server.GetAllSlaves(); }
        public bool SetSlaveActive(byte slaveId, bool active) { return _server.SetSlaveActive(slaveId, active); }
        public bool WriteHoldingRegister(byte slaveId, ushort address, ushort value)
        {
            return _server.WriteHoldingRegister(slaveId, address, value);
        }
        public bool WriteInputRegister(byte slaveId, ushort address, ushort value)
        {
            return _server.WriteInputRegister(slaveId, address, value);
        }
        public bool WriteCoil(byte slaveId, ushort address, bool value)
        {
            return _server.WriteCoil(slaveId, address, value);
        }
        public bool WriteDiscreteInput(byte slaveId, ushort address, bool value)
        {
            return _server.WriteDiscreteInput(slaveId, address, value);
        }
        public ushort? ReadHoldingRegister(byte slaveId, ushort address)
        {
            return _server.ReadHoldingRegister(slaveId, address);
        }
        public ushort? ReadInputRegister(byte slaveId, ushort address)
        {
            return _server.ReadInputRegister(slaveId, address);
        }
        public bool? ReadCoil(byte slaveId, ushort address) { return _server.ReadCoil(slaveId, address); }
        public bool? ReadDiscreteInput(byte slaveId, ushort address)
        {
            return _server.ReadDiscreteInput(slaveId, address);
        }

        public PlcResult Start() { return _server.Start(); }
        public Task<PlcResult> StartAsync() { return _server.StartAsync(); }
        public void Stop() { _server.Stop(); }
        public Task StopAsync() { return _server.StopAsync(); }
        public void Dispose() { _server.Dispose(); }
    }
}
