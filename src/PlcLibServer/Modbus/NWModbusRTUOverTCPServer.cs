using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Modbus;

namespace NWPLC.PlcLibServer.Modbus
{
    /// <summary>Multi-slave Modbus RTU server over a TCP connection.</summary>
    public sealed class NWModbusRTUOverTCPServer : IDisposable
    {
        private readonly object _sync = new object();
        private readonly List<TcpClient> _clients = new List<TcpClient>();
        private TcpListener? _listener;
        private volatile bool _running;
        private bool _disposed;

        /// <summary>Local address to listen on.</summary>
        public string IpAddress { get; }
        /// <summary>TCP port to listen on.</summary>
        public int Port { get; }
        /// <summary>Shared device image containing independent slave memories.</summary>
        public ModbusTCPServer InnerServer { get; }
        /// <summary>Whether the listener is active.</summary>
        public bool IsRunning { get { return _running; } }
        /// <summary>Raised after a valid RTU request is processed.</summary>
        public event EventHandler<ModbusTcpServerRequest>? RequestReceived;
        /// <summary>Raised when a TCP client connects.</summary>
        public event EventHandler<ModbusTcpClientInfo>? ClientConnected;
        /// <summary>Raised when a TCP client disconnects.</summary>
        public event EventHandler<ModbusTcpClientInfo>? ClientDisconnected;

        public NWModbusRTUOverTCPServer(string ipAddress = "0.0.0.0", int port = 502, int slaveCount = 1)
        {
            InnerServer = new ModbusTCPServer(ipAddress, port, slaveCount);
            IpAddress = ipAddress;
            Port = port;
        }

        public ModbusSlaveDataStore AddSlave(byte slaveId, string? name = null)
        {
            return InnerServer.AddSlave(slaveId, name);
        }

        public bool RemoveSlave(byte slaveId)
        {
            return InnerServer.RemoveSlave(slaveId);
        }

        public ModbusSlaveDataStore? GetSlave(byte slaveId)
        {
            return InnerServer.GetSlave(slaveId);
        }

        public ModbusSlaveDataStore[] GetAllSlaves()
        {
            return InnerServer.GetAllSlaves();
        }

        public int SlaveCount { get { return InnerServer.SlaveCount; } }

        public bool SetSlaveActive(byte slaveId, bool active)
        {
            return InnerServer.SetSlaveActive(slaveId, active);
        }

        public bool WriteHoldingRegister(byte slaveId, ushort address, ushort value)
        {
            return InnerServer.WriteHoldingRegister(slaveId, address, value);
        }

        public bool WriteInputRegister(byte slaveId, ushort address, ushort value)
        {
            return InnerServer.WriteInputRegister(slaveId, address, value);
        }

        public bool WriteCoil(byte slaveId, ushort address, bool value)
        {
            return InnerServer.WriteCoil(slaveId, address, value);
        }

        public bool WriteDiscreteInput(byte slaveId, ushort address, bool value)
        {
            return InnerServer.WriteDiscreteInput(slaveId, address, value);
        }

        public ushort? ReadHoldingRegister(byte slaveId, ushort address)
        {
            return InnerServer.ReadHoldingRegister(slaveId, address);
        }

        public ushort? ReadInputRegister(byte slaveId, ushort address)
        {
            return InnerServer.ReadInputRegister(slaveId, address);
        }

        public bool? ReadCoil(byte slaveId, ushort address)
        {
            return InnerServer.ReadCoil(slaveId, address);
        }

        public bool? ReadDiscreteInput(byte slaveId, ushort address)
        {
            return InnerServer.ReadDiscreteInput(slaveId, address);
        }

        public PlcResult Start()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return PlcResult.Fail("Server has been disposed.", PlcErrorCode.NotSupported);
                }
                if (_running)
                {
                    return PlcResult.Ok();
                }
                try
                {
                    IPAddress address;
                    if (IpAddress == "0.0.0.0" || IpAddress == "*")
                    {
                        address = IPAddress.Any;
                    }
                    else
                    {
                        address = IPAddress.Parse(IpAddress);
                    }
                    TcpListener listener = new TcpListener(address, Port);
                    listener.Start();
                    _listener = listener;
                    _running = true;
                    Thread thread = new Thread(() => AcceptLoop(listener));
                    thread.IsBackground = true;
                    thread.Start();
                    return PlcResult.Ok();
                }
                catch (Exception ex)
                {
                    if (_listener != null)
                    {
                        _listener.Stop();
                    }
                    _listener = null;
                    _running = false;
                    return PlcResult.Fail("Failed to start RTU over TCP server: " + ex.Message,
                        PlcErrorCode.ConnectionFailed);
                }
            }
        }

        public Task<PlcResult> StartAsync()
        {
            return Task.Run(() => Start());
        }

        public void Stop()
        {
            lock (_sync)
            {
                _running = false;
                if (_listener != null)
                {
                    _listener.Stop();
                    _listener = null;
                }
                foreach (TcpClient client in _clients)
                {
                    client.Close();
                }
                _clients.Clear();
            }
        }

        public Task StopAsync()
        {
            return Task.Run(() => Stop());
        }

        public void Dispose()
        {
            Stop();
            _disposed = true;
            InnerServer.Dispose();
        }

        private void AcceptLoop(TcpListener listener)
        {
            while (_running)
            {
                try
                {
                    TcpClient client = listener.AcceptTcpClient();
                    client.NoDelay = true;
                    lock (_sync)
                    {
                        if (!_running)
                        {
                            client.Close();
                            break;
                        }
                        _clients.Add(client);
                    }
                    Thread thread = new Thread(() => ClientLoop(client));
                    thread.IsBackground = true;
                    thread.Start();
                }
                catch (SocketException)
                {
                    if (!_running)
                    {
                        break;
                    }
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
            }
        }

        private void ClientLoop(TcpClient client)
        {
            IPEndPoint? endpoint = client.Client.RemoteEndPoint as IPEndPoint;
            string remoteIp = "unknown";
            int remotePort = 0;
            if (endpoint != null)
            {
                remoteIp = endpoint.Address.ToString();
                remotePort = endpoint.Port;
            }
            ModbusTcpClientInfo info = new ModbusTcpClientInfo(remoteIp, remotePort, DateTime.Now);
            try
            {
                ClientConnected?.Invoke(this, info);
            }
            catch (Exception)
            {
                // Observer failures must not stop the client session.
            }
            try
            {
                using (NetworkStream stream = client.GetStream())
                {
                    while (_running)
                    {
                        byte[] header = new byte[2];
                        if (!ReadExact(stream, header, 2))
                        {
                            break;
                        }
                        byte fc = header[1];
                        int length = 8;
                        byte[] request;
                        if (fc == 0x0F || fc == 0x10)
                        {
                            byte[] prefix = new byte[7];
                            prefix[0] = header[0];
                            prefix[1] = fc;
                            if (!ReadExact(stream, prefix, 2, 5))
                            {
                                break;
                            }
                            int byteCount = prefix[6];
                            if (byteCount < 1 || byteCount > 246)
                            {
                                break;
                            }
                            request = new byte[9 + byteCount];
                            Array.Copy(prefix, request, 7);
                            if (!ReadExact(stream, request, 7, byteCount + 2))
                            {
                                break;
                            }
                        }
                        else
                        {
                            request = new byte[length];
                            Array.Copy(header, request, 2);
                            if (!ReadExact(stream, request, 2, 6))
                            {
                                break;
                            }
                        }
                        ushort expectedCrc = ModbusCrc16.Compute(request, 0, request.Length - 2);
                        ushort actualCrc = (ushort)(request[request.Length - 2] | (request[request.Length - 1] << 8));
                        if (expectedCrc != actualCrc)
                        {
                            break;
                        }
                        byte[] response = ProcessRequest(info.ClientId, request);
                        stream.Write(response, 0, response.Length);
                    }
                }
            }
            catch (Exception)
            {
                // A disconnected client only ends its own session.
            }
            finally
            {
                lock (_sync)
                {
                    _clients.Remove(client);
                }
                client.Close();
                info.IsConnected = false;
                info.DisconnectedAt = DateTime.Now;
                try
                {
                    ClientDisconnected?.Invoke(this, info);
                }
                catch (Exception)
                {
                    // Observer failures must not escape the client thread.
                }
            }
        }

        private byte[] ProcessRequest(string remote, byte[] request)
        {
            byte unit = request[0];
            byte fc = request[1];
            ushort address = (ushort)((request[2] << 8) | request[3]);
            ushort value = (ushort)((request[4] << 8) | request[5]);
            ushort quantity = value;
            if (fc == 0x05 || fc == 0x06)
            {
                quantity = 1;
            }
            byte exception = 0;
            byte[]? response = null;
            ModbusSlaveDataStore? slave = GetSlave(unit);
            if (slave == null || !slave.IsActive)
            {
                exception = 0x0B;
            }
            else if (fc == 0x01 || fc == 0x02)
            {
                if (quantity < 1 || quantity > 2000)
                {
                    exception = 0x03;
                }
                else
                {
                    bool[] bits;
                    bool ok;
                    if (fc == 0x01)
                    {
                        ok = slave.TryReadCoils(address, quantity, out bits);
                    }
                    else
                    {
                        ok = slave.TryReadDiscreteInputs(address, quantity, out bits);
                    }
                    if (!ok)
                    {
                        exception = 0x02;
                    }
                    else
                    {
                        response = new byte[5 + (quantity + 7) / 8];
                        response[0] = unit;
                        response[1] = fc;
                        response[2] = (byte)((quantity + 7) / 8);
                        for (int i = 0; i < bits.Length; i++)
                        {
                            if (bits[i]) response[3 + i / 8] |= (byte)(1 << (i % 8));
                        }
                    }
                }
            }
            else if (fc == 0x03 || fc == 0x04)
            {
                if (quantity < 1 || quantity > 125)
                {
                    exception = 0x03;
                }
                else
                {
                    ushort[] words;
                    bool ok;
                    if (fc == 0x03)
                    {
                        ok = slave.TryReadHoldingRegisters(address, quantity, out words);
                    }
                    else
                    {
                        ok = slave.TryReadInputRegisters(address, quantity, out words);
                    }
                    if (!ok)
                    {
                        exception = 0x02;
                    }
                    else
                    {
                        response = new byte[5 + words.Length * 2];
                        response[0] = unit;
                        response[1] = fc;
                        response[2] = (byte)(words.Length * 2);
                        for (int i = 0; i < words.Length; i++)
                        {
                            response[3 + i * 2] = (byte)(words[i] >> 8);
                            response[4 + i * 2] = (byte)words[i];
                        }
                    }
                }
            }
            else if (fc == 0x05 || fc == 0x06)
            {
                bool ok = false;
                if (fc == 0x05)
                {
                    if (value != 0 && value != 0xFF00)
                    {
                        exception = 0x03;
                    }
                    else
                    {
                        ok = slave.TryWriteCoils(address, new bool[] { value == 0xFF00 });
                    }
                }
                else
                {
                    ok = slave.TryWriteHoldingRegisters(address, new ushort[] { value });
                }
                if (exception == 0 && !ok) exception = 0x02;
                if (exception == 0)
                {
                    response = new byte[8];
                    Array.Copy(request, response, 6);
                }
            }
            else if (fc == 0x0F || fc == 0x10)
            {
                int byteCount = request[6];
                int expectedBytes;
                int max;
                if (fc == 0x0F)
                {
                    expectedBytes = (quantity + 7) / 8;
                    max = 1968;
                }
                else
                {
                    expectedBytes = quantity * 2;
                    max = 123;
                }
                if (quantity < 1 || quantity > max || byteCount != expectedBytes)
                {
                    exception = 0x03;
                }
                else if (fc == 0x0F)
                {
                    bool[] bits = new bool[quantity];
                    for (int i = 0; i < bits.Length; i++) bits[i] = (request[7 + i / 8] & (1 << (i % 8))) != 0;
                    if (!slave.TryWriteCoils(address, bits)) exception = 0x02;
                }
                else
                {
                    ushort[] words = new ushort[quantity];
                    for (int i = 0; i < words.Length; i++) words[i] = (ushort)((request[7 + i * 2] << 8) | request[8 + i * 2]);
                    if (!slave.TryWriteHoldingRegisters(address, words)) exception = 0x02;
                }
                if (exception == 0)
                {
                    response = new byte[8];
                    Array.Copy(request, response, 6);
                }
            }
            else
            {
                exception = 0x01;
            }

            try
            {
                RequestReceived?.Invoke(this, new ModbusTcpServerRequest(DateTime.Now, remote, 0,
                    unit, fc, address, quantity, exception));
            }
            catch (Exception)
            {
                // Logging subscribers cannot prevent a valid protocol response.
            }
            if (response == null)
            {
                response = new byte[] { unit, (byte)(fc | 0x80), exception, 0, 0 };
            }
            ModbusCrc16.AppendToFrame(response);
            return response;
        }

        private static bool ReadExact(NetworkStream stream, byte[] buffer, int count)
        {
            return ReadExact(stream, buffer, 0, count);
        }

        private static bool ReadExact(NetworkStream stream, byte[] buffer, int offset, int count)
        {
            int received = 0;
            while (received < count)
            {
                int read = stream.Read(buffer, offset + received, count - received);
                if (read == 0) return false;
                received += read;
            }
            return true;
        }
    }
}
