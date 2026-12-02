using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Omron;
using NWPLC.PlcLibServer.Omron;

namespace NWPLC
{
    /// <summary>
    /// Pure C# Omron FINS/TCP <b>server</b> (slave/simulator side) listening on TCP port 9600 (default).
    /// Inherits <see cref="PlcClientBase"/> (<see cref="IPlcClient"/>) so callers can read/write
    /// typed values (<c>WriteFloat</c>, <c>WriteInt32</c>, <c>WriteString</c>, <c>ReadFloat</c>, etc.)
    /// directly into the local server memory using the exact same API as Omron clients.
    /// </summary>
    public sealed class NWOmronFinsTcpServer : PlcClientBase
    {
        private readonly object _syncLock = new object();
        private readonly List<TcpClient> _clients = new List<TcpClient>();

        private TcpListener? _listener;
        private Thread? _acceptThread;
        private volatile bool _running;
        private bool _disposed;

        /// <summary>Local bind IP address (Default: "0.0.0.0" = all interfaces).</summary>
        public string IpAddress { get; }

        /// <summary>TCP port to listen on (Default: 9600).</summary>
        public int Port { get; }

        /// <summary>Server FINS node number returned during handshake (Default: 1).</summary>
        public byte ServerNode { get; set; }

        /// <summary>In-memory Omron PLC device image shared across all connected clients.</summary>
        public OmronFinsServerMemory Devices { get; }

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

        /// <summary>Raised when server running state changes.</summary>
        public event Action<bool>? ServerStateChanged;

        /// <summary>Raised for every FINS command processed.</summary>
        public event EventHandler<OmronFinsServerRequest>? RequestReceived;

        /// <summary>Raised when a FINS/TCP client connects (remote endpoint string).</summary>
        public event Action<string>? ClientConnected;

        /// <summary>Raised when a FINS/TCP client disconnects (remote endpoint string).</summary>
        public event Action<string>? ClientDisconnected;

        /// <summary>
        /// Initializes a new <see cref="NWOmronFinsTcpServer"/>.
        /// </summary>
        public NWOmronFinsTcpServer(string ipAddress = "0.0.0.0", int port = 9600, byte serverNode = 1)
        {
            if (ipAddress == null)
            {
                throw new ArgumentNullException(nameof(ipAddress));
            }
            if (port <= 0 || port > 65535)
            {
                throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
            }

            IpAddress = ipAddress;
            Port = port;
            ServerNode = serverNode;
            ByteOrder = EndianFormat.CDAB;
            Devices = new OmronFinsServerMemory();
        }

        #region Start / Stop

        public PlcResult Start()
        {
            lock (_syncLock)
            {
                if (_disposed)
                {
                    return PlcResult.Fail("NWOmronFinsTcpServer has already been disposed.", -231);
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

                    Thread acceptThread = new Thread(AcceptLoop);
                    acceptThread.IsBackground = true;
                    acceptThread.Name = "NWOmronFinsTcpServer.Accept";
                    _acceptThread = acceptThread;
                    acceptThread.Start();

                    ServerStateChanged?.Invoke(true);
                    return PlcResult.Ok("Omron FINS TCP Server listening on " + IpAddress + ":" + Port + ".");
                }
                catch (SocketException ex)
                {
                    _listener = null;
                    _running = false;
                    return PlcResult.Fail("Failed to listen on " + IpAddress + ":" + Port + " - " + ex.Message, -232);
                }
                catch (Exception ex)
                {
                    _listener = null;
                    _running = false;
                    return PlcResult.Fail("Failed to start Omron FINS TCP Server: " + ex.Message, -233);
                }
            }
        }

        public Task<PlcResult> StartAsync()
        {
            return Task.Run(() => Start());
        }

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

            OmronAddress parsed;
            try
            {
                parsed = OmronAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>(ex.Message);
            }

            OmronFinsServerArea area = MapOmronDeviceType(parsed.DeviceType);
            bool[] bits;
            if (!Devices.TryReadBits(area, parsed.AddressNumber, parsed.BitIndex, quantity, out bits))
            {
                return PlcResult.Fail<bool[]>("Omron address out of range: " + address);
            }
            return PlcResult.Ok(bits);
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

            OmronAddress parsed;
            try
            {
                parsed = OmronAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message);
            }

            OmronFinsServerArea area = MapOmronDeviceType(parsed.DeviceType);
            if (!Devices.TryWriteBits(area, parsed.AddressNumber, parsed.BitIndex, values))
            {
                return PlcResult.Fail("Omron address out of range: " + address);
            }
            return PlcResult.Ok();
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

            OmronAddress parsed;
            try
            {
                parsed = OmronAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>(ex.Message);
            }

            OmronFinsServerArea area = MapOmronDeviceType(parsed.DeviceType);
            ushort[] words;
            if (!Devices.TryReadWords(area, parsed.AddressNumber, quantity, out words))
            {
                return PlcResult.Fail<ushort[]>("Omron address out of range: " + address);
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

            OmronAddress parsed;
            try
            {
                parsed = OmronAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message);
            }

            OmronFinsServerArea area = MapOmronDeviceType(parsed.DeviceType);
            if (!Devices.TryWriteWords(area, parsed.AddressNumber, values))
            {
                return PlcResult.Fail("Omron address out of range: " + address);
            }
            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            return Task.FromResult(WriteWords(address, values, slaveId));
        }

        private static OmronFinsServerArea MapOmronDeviceType(OmronDeviceType devType)
        {
            switch (devType)
            {
                case OmronDeviceType.DM:
                case OmronDeviceType.DMBit:
                    return OmronFinsServerArea.DM;
                case OmronDeviceType.WR:
                case OmronDeviceType.WRBit:
                    return OmronFinsServerArea.WR;
                case OmronDeviceType.HR:
                case OmronDeviceType.HRBit:
                    return OmronFinsServerArea.HR;
                case OmronDeviceType.AR:
                case OmronDeviceType.ARBit:
                    return OmronFinsServerArea.AR;
                case OmronDeviceType.TIM:
                    return OmronFinsServerArea.TIM;
                case OmronDeviceType.CNT:
                    return OmronFinsServerArea.CNT;
                default:
                    return OmronFinsServerArea.CIO;
            }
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
                    clientThread.Name = "NWOmronFinsTcpServer.Client";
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
            string remoteEp = "unknown";
            byte defaultClientNode = 1;
            try
            {
                if (client.Client != null && client.Client.RemoteEndPoint is IPEndPoint ep)
                {
                    remoteEp = ep.Address + ":" + ep.Port;
                    byte[] ipBytes = ep.Address.GetAddressBytes();
                    if (ipBytes.Length == 4 && ipBytes[3] != 0)
                    {
                        defaultClientNode = ipBytes[3];
                    }
                }
            }
            catch { }

            ClientConnected?.Invoke(remoteEp);

            try
            {
                using (NetworkStream stream = client.GetStream())
                {
                    byte[] header = new byte[16];
                    while (_running)
                    {
                        // Read 16-byte FINS/TCP header: 'F','I','N','S' | length(4 BE) | command(4 BE) | errorCode(4 BE)
                        if (!ReadExact(stream, header, 16))
                        {
                            break;
                        }

                        if (header[0] != 0x46 || header[1] != 0x49 || header[2] != 0x4E || header[3] != 0x53)
                        {
                            break;
                        }

                        int lengthField = (header[4] << 24) | (header[5] << 16) | (header[6] << 8) | header[7];
                        int tcpCommand = (header[8] << 24) | (header[9] << 16) | (header[10] << 8) | header[11];

                        int remaining = lengthField - 8;
                        if (remaining < 0 || remaining > 65536)
                        {
                            break;
                        }

                        byte[] body = new byte[remaining];
                        if (remaining > 0 && !ReadExact(stream, body, remaining))
                        {
                            break;
                        }

                        if (tcpCommand == 0x00000000)
                        {
                            // Node address handshake request -> reply 24-byte handshake response (cmd = 0x00000001)
                            byte clientNode = defaultClientNode;
                            if (body.Length >= 4 && body[3] != 0)
                            {
                                clientNode = body[3];
                            }

                            byte[] handshakeResp = BuildHandshakeResponse(clientNode, ServerNode);
                            stream.Write(handshakeResp, 0, handshakeResp.Length);
                        }
                        else if (tcpCommand == 0x00000002)
                        {
                            // FINS frame exchange
                            byte[]? finsResp = ProcessFinsFrame(remoteEp, body);
                            if (finsResp != null)
                            {
                                byte[] tcpPacket = WrapFinsTcpFrame(finsResp);
                                stream.Write(tcpPacket, 0, tcpPacket.Length);
                            }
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
                ClientDisconnected?.Invoke(remoteEp);
            }
        }

        private byte[]? ProcessFinsFrame(string remoteEp, byte[] finsReq)
        {
            if (finsReq.Length < 12)
            {
                return null;
            }

            // 10-byte FINS header: ICF RSV GCT DNA DA1 DA2 SNA SA1 SA2 SID
            byte dna = finsReq[3];
            byte da1 = finsReq[4];
            byte da2 = finsReq[5];
            byte sna = finsReq[6];
            byte sa1 = finsReq[7];
            byte sa2 = finsReq[8];
            byte sid = finsReq[9];

            byte mrc = finsReq[10];
            byte src = finsReq[11];
            ushort cmdCode = (ushort)((mrc << 8) | src);

            if (cmdCode == 0x0101)
            {
                // Memory Area Read: [12]=areaCode, [13..14]=wordAddr BE, [15]=bitIdx, [16..17]=count BE
                if (finsReq.Length < 18)
                {
                    RaiseRequest(remoteEp, cmdCode, 0, 0, 0, 0, 0x1002);
                    return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1002, null);
                }

                byte areaCode = finsReq[12];
                ushort wordAddr = (ushort)((finsReq[13] << 8) | finsReq[14]);
                byte bitIdx = finsReq[15];
                ushort count = (ushort)((finsReq[16] << 8) | finsReq[17]);

                OmronFinsServerArea area;
                bool isBit;
                int effectiveWordAddr;
                if (!TryMapAreaCode(areaCode, wordAddr, out area, out isBit, out effectiveWordAddr))
                {
                    RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x1101);
                    return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1101, null);
                }

                if (isBit)
                {
                    bool[] bits;
                    if (!Devices.TryReadBits(area, effectiveWordAddr, bitIdx, count, out bits))
                    {
                        RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x1103);
                        return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1103, null);
                    }

                    byte[] payload = new byte[bits.Length];
                    for (int i = 0; i < bits.Length; i++)
                    {
                        if (bits[i]) payload[i] = 0x01;
                        else payload[i] = 0x00;
                    }

                    RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x0000);
                    return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x0000, payload);
                }
                else
                {
                    ushort[] words;
                    if (!Devices.TryReadWords(area, effectiveWordAddr, count, out words))
                    {
                        RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x1103);
                        return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1103, null);
                    }

                    byte[] payload = new byte[words.Length * 2];
                    for (int i = 0; i < words.Length; i++)
                    {
                        payload[i * 2] = (byte)((words[i] >> 8) & 0xFF);
                        payload[(i * 2) + 1] = (byte)(words[i] & 0xFF);
                    }

                    RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x0000);
                    return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x0000, payload);
                }
            }
            else if (cmdCode == 0x0102)
            {
                // Memory Area Write
                if (finsReq.Length < 18)
                {
                    RaiseRequest(remoteEp, cmdCode, 0, 0, 0, 0, 0x1002);
                    return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1002, null);
                }

                byte areaCode = finsReq[12];
                ushort wordAddr = (ushort)((finsReq[13] << 8) | finsReq[14]);
                byte bitIdx = finsReq[15];
                ushort count = (ushort)((finsReq[16] << 8) | finsReq[17]);

                OmronFinsServerArea area;
                bool isBit;
                int effectiveWordAddr;
                if (!TryMapAreaCode(areaCode, wordAddr, out area, out isBit, out effectiveWordAddr))
                {
                    RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x1101);
                    return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1101, null);
                }

                if (isBit)
                {
                    if (finsReq.Length < 18 + count)
                    {
                        RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x1002);
                        return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1002, null);
                    }

                    bool[] bits = new bool[count];
                    for (int i = 0; i < count; i++)
                    {
                        bits[i] = finsReq[18 + i] != 0;
                    }

                    if (!Devices.TryWriteBits(area, effectiveWordAddr, bitIdx, bits))
                    {
                        RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x1103);
                        return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1103, null);
                    }

                    RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x0000);
                    return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x0000, null);
                }
                else
                {
                    if (finsReq.Length < 18 + (count * 2))
                    {
                        RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x1002);
                        return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1002, null);
                    }

                    ushort[] words = new ushort[count];
                    for (int i = 0; i < count; i++)
                    {
                        words[i] = (ushort)((finsReq[18 + (i * 2)] << 8) | finsReq[18 + (i * 2) + 1]);
                    }

                    if (!Devices.TryWriteWords(area, effectiveWordAddr, words))
                    {
                        RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x1103);
                        return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x1103, null);
                    }

                    RaiseRequest(remoteEp, cmdCode, areaCode, wordAddr, bitIdx, count, 0x0000);
                    return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x0000, null);
                }
            }
            else if (cmdCode == 0x0501)
            {
                // Controller Data Read: return 40-byte model/version block
                byte[] info = new byte[40];
                byte[] modelBytes = Encoding.ASCII.GetBytes("CJ2M-CPU31          ");
                byte[] verBytes = Encoding.ASCII.GetBytes("V2.00               ");
                Buffer.BlockCopy(modelBytes, 0, info, 0, 20);
                Buffer.BlockCopy(verBytes, 0, info, 20, 20);

                RaiseRequest(remoteEp, cmdCode, 0, 0, 0, 0, 0x0000);
                return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x0000, info);
            }
            else
            {
                RaiseRequest(remoteEp, cmdCode, 0, 0, 0, 0, 0x0401);
                return BuildFinsResponse(sna, sa1, sa2, dna, da1, da2, sid, mrc, src, 0x0401, null);
            }
        }

        private static bool TryMapAreaCode(byte areaCode, ushort rawWordAddr, out OmronFinsServerArea area, out bool isBit, out int effectiveWordAddr)
        {
            effectiveWordAddr = rawWordAddr;
            switch (areaCode)
            {
                case 0x82: area = OmronFinsServerArea.DM; isBit = false; return true;
                case 0x02: area = OmronFinsServerArea.DM; isBit = true; return true;
                case 0xB0: area = OmronFinsServerArea.CIO; isBit = false; return true;
                case 0x30: area = OmronFinsServerArea.CIO; isBit = true; return true;
                case 0xB1: area = OmronFinsServerArea.WR; isBit = false; return true;
                case 0x31: area = OmronFinsServerArea.WR; isBit = true; return true;
                case 0xB2: area = OmronFinsServerArea.HR; isBit = false; return true;
                case 0x32: area = OmronFinsServerArea.HR; isBit = true; return true;
                case 0xB3: area = OmronFinsServerArea.AR; isBit = false; return true;
                case 0x33: area = OmronFinsServerArea.AR; isBit = true; return true;
                case 0x89:
                    isBit = false;
                    if (rawWordAddr >= 0x8000)
                    {
                        area = OmronFinsServerArea.CNT;
                        effectiveWordAddr = rawWordAddr - 0x8000;
                    }
                    else
                    {
                        area = OmronFinsServerArea.TIM;
                    }
                    return true;
                case 0x09:
                    isBit = true;
                    if (rawWordAddr >= 0x8000)
                    {
                        area = OmronFinsServerArea.CNT;
                        effectiveWordAddr = rawWordAddr - 0x8000;
                    }
                    else
                    {
                        area = OmronFinsServerArea.TIM;
                    }
                    return true;
                default:
                    area = OmronFinsServerArea.DM;
                    isBit = false;
                    return false;
            }
        }

        private void RaiseRequest(string remoteEp, ushort cmdCode, byte areaCode, ushort wordAddr, byte bitIdx, ushort count, ushort endCode)
        {
            EventHandler<OmronFinsServerRequest>? handler = RequestReceived;
            if (handler != null)
            {
                handler(this, new OmronFinsServerRequest(
                    DateTime.Now,
                    remoteEp,
                    cmdCode,
                    areaCode,
                    wordAddr,
                    bitIdx,
                    count,
                    endCode));
            }
        }

        private static byte[] BuildHandshakeResponse(byte clientNode, byte serverNode)
        {
            return new byte[]
            {
                0x46, 0x49, 0x4E, 0x53, // "FINS"
                0x00, 0x00, 0x00, 0x10, // Length = 16
                0x00, 0x00, 0x00, 0x01, // Command = 1 (Node Address Data Send)
                0x00, 0x00, 0x00, 0x00, // Error code = 0
                0x00, 0x00, 0x00, clientNode,
                0x00, 0x00, 0x00, serverNode
            };
        }

        private static byte[] BuildFinsResponse(
            byte destNet, byte destNode, byte destUnit,
            byte srcNet, byte srcNode, byte srcUnit,
            byte sid, byte mrc, byte src, ushort endCode, byte[]? payload)
        {
            int payloadLen = 0;
            if (payload != null)
            {
                payloadLen = payload.Length;
            }

            byte[] resp = new byte[14 + payloadLen];
            resp[0] = 0xC0; // ICF: Response
            resp[1] = 0x00; // RSV
            resp[2] = 0x02; // GCT
            resp[3] = destNet;
            resp[4] = destNode;
            resp[5] = destUnit;
            resp[6] = srcNet;
            resp[7] = srcNode;
            resp[8] = srcUnit;
            resp[9] = sid;
            resp[10] = mrc;
            resp[11] = src;
            resp[12] = (byte)((endCode >> 8) & 0xFF);
            resp[13] = (byte)(endCode & 0xFF);

            if (payload != null && payloadLen > 0)
            {
                Buffer.BlockCopy(payload, 0, resp, 14, payloadLen);
            }
            return resp;
        }

        private static byte[] WrapFinsTcpFrame(byte[] finsPayload)
        {
            int tcpLen = 8 + finsPayload.Length;
            byte[] packet = new byte[16 + finsPayload.Length];
            packet[0] = 0x46; // 'F'
            packet[1] = 0x49; // 'I'
            packet[2] = 0x4E; // 'N'
            packet[3] = 0x53; // 'S'
            packet[4] = (byte)((tcpLen >> 24) & 0xFF);
            packet[5] = (byte)((tcpLen >> 16) & 0xFF);
            packet[6] = (byte)((tcpLen >> 8) & 0xFF);
            packet[7] = (byte)(tcpLen & 0xFF);
            packet[8] = 0x00;
            packet[9] = 0x00;
            packet[10] = 0x00;
            packet[11] = 0x02; // Command = 2 (FINS Frame Send)
            packet[12] = 0x00;
            packet[13] = 0x00;
            packet[14] = 0x00;
            packet[15] = 0x00; // Error = 0
            Buffer.BlockCopy(finsPayload, 0, packet, 16, finsPayload.Length);
            return packet;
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
