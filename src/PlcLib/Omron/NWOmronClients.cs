using System;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Omron;

namespace NWPLC
{
    /// <summary>
    /// Abstract base client for Omron PLCs supporting direct USB, Ethernet FINS/UDP, FINS/TCP, and Serial Host Link communication.
    /// Provides unified polymorphic usage across all Omron controller families.
    /// </summary>
    public abstract class NWOmronBase : PlcClientBase
    {
        private readonly object _syncLock = new object();
        private readonly SemaphoreSlim _asyncLock = new SemaphoreSlim(1, 1);
        private OmronUsbDirectDriver? _usbDriver;
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private UdpClient? _udpClient;
        private SerialPort? _serialPort;

        /// <summary>
        /// Destination node address DA1 (Default: 0 for direct USB, or remote PLC node for FINS/TCP &amp; FINS/UDP).
        /// </summary>
        public byte DestinationNode
        {
            get { return SlaveId; }
            set { SlaveId = value; }
        }

        /// <summary>
        /// Source node address SA1 (Default: 1).
        /// </summary>
        public byte SourceNode { get; set; } = 1;

        /// <summary>
        /// Connection transport medium used by this client instance.
        /// </summary>
        public abstract OmronTransportType TransportType { get; }

        /// <summary>
        /// Active Omron PLC controller model.
        /// </summary>
        public abstract OmronPlcModel Model { get; }

        /// <summary>
        /// IP address (used when TransportType is FinsTcp or FinsUdp).
        /// </summary>
        public string IpAddress { get; set; } = "192.168.250.1";

        /// <summary>
        /// Port number (Default: 9600 for FINS/TCP and FINS/UDP).
        /// </summary>
        public int Port { get; set; } = 9600;

        /// <summary>
        /// USB device symbolic link path (used when TransportType is UsbDirect).
        /// </summary>
        public string UsbDevicePath { get; set; } = @"\\.\OmronUsb0";

        /// <summary>
        /// COM port name for Serial HostLink communication (e.g. "COM1", "COM3").
        /// </summary>
        public string PortName { get; set; } = "COM1";

        /// <summary>
        /// Serial baud rate (Default: 9600 for standard Omron HostLink).
        /// </summary>
        public int BaudRate { get; set; } = 9600;

        /// <summary>
        /// Serial parity (Default: Parity.Even for standard Omron HostLink).
        /// </summary>
        public Parity Parity { get; set; } = Parity.Even;

        /// <summary>
        /// Serial data bits (Default: 7 for standard Omron HostLink).
        /// </summary>
        public int DataBits { get; set; } = 7;

        /// <summary>
        /// Serial stop bits (Default: StopBits.Two for standard Omron HostLink).
        /// </summary>
        public StopBits StopBits { get; set; } = StopBits.Two;

        /// <summary>
        /// Omron PLC Unit Number in HostLink frame (Default: 0).
        /// </summary>
        public byte UnitNumber { get; set; } = 0;

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                if (TransportType == OmronTransportType.UsbDirect)
                {
                    if (_usbDriver != null)
                    {
                        return _usbDriver.IsOpen;
                    }
                    return false;
                }
                else if (TransportType == OmronTransportType.FinsUdp)
                {
                    return _udpClient != null;
                }
                else if (TransportType == OmronTransportType.SerialHostLink)
                {
                    if (_serialPort != null)
                    {
                        return _serialPort.IsOpen;
                    }
                    return false;
                }
                else
                {
                    if (_tcpClient != null && _tcpClient.Client != null)
                    {
                        return _tcpClient.Connected;
                    }
                    return false;
                }
            }
        }

        /// <summary>
        /// Base constructor.
        /// </summary>
        protected NWOmronBase(bool autoReconnect = false)
        {
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.ABCD;
            SlaveId = 0;
        }

        #region Connection Management

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            lock (_syncLock)
            {
                Disconnect();

                if (TransportType == OmronTransportType.UsbDirect)
                {
                    _usbDriver = new OmronUsbDirectDriver();
                    PlcResult res = _usbDriver.Open(UsbDevicePath);
                    if (!res.IsSuccess)
                    {
                        return res;
                    }
                    return PlcResult.Ok("Connected to Omron PLC " + Model + " via USB Direct (" + UsbDevicePath + ").");
                }
                else if (TransportType == OmronTransportType.FinsUdp)
                {
                    try
                    {
                        UdpClient udp = new UdpClient();
                        udp.Client.ReceiveTimeout = ReceiveTimeout;
                        udp.Client.SendTimeout = ReceiveTimeout;
                        udp.Connect(IpAddress, Port);
                        _udpClient = udp;

                        AutoDetectNodesIfNecessary();

                        return PlcResult.Ok("Connected to Omron PLC " + Model + " via FINS/UDP at " + IpAddress + ":" + Port + " (SourceNode: " + SourceNode + ", DestinationNode: " + DestinationNode + ").");
                    }
                    catch (Exception ex)
                    {
                        Disconnect();
                        return PlcResult.Fail("Failed to connect to Omron PLC via FINS/UDP: " + ex.Message, PlcErrorCode.ConnectionFailed);
                    }
                }
                else if (TransportType == OmronTransportType.SerialHostLink)
                {
                    try
                    {
                        SerialPort sp = new SerialPort(PortName, BaudRate, Parity, DataBits, StopBits);
                        sp.ReadTimeout = ReceiveTimeout;
                        sp.WriteTimeout = ReceiveTimeout;
                        sp.NewLine = "\r";
                        sp.Open();
                        _serialPort = sp;

                        return PlcResult.Ok("Connected to Omron PLC " + Model + " via Serial Host Link (" + PortName + ", " + BaudRate + " baud).");
                    }
                    catch (Exception ex)
                    {
                        Disconnect();
                        return PlcResult.Fail("Failed to open serial port " + PortName + ": " + ex.Message, PlcErrorCode.ConnectionFailed);
                    }
                }
                else
                {
                    try
                    {
                        TcpClient client = new TcpClient();
                        IAsyncResult ar = client.BeginConnect(IpAddress, Port, null, null);
                        bool success = ar.AsyncWaitHandle.WaitOne(ConnectTimeout);

                        if (!success)
                        {
                            client.Close();
                            return PlcResult.Fail("Connection to Omron PLC at " + IpAddress + ":" + Port + " timed out (" + ConnectTimeout + " ms).", PlcErrorCode.ConnectionTimeout);
                        }

                        client.EndConnect(ar);
                        client.ReceiveTimeout = ReceiveTimeout;
                        client.SendTimeout = ReceiveTimeout;

                        _tcpClient = client;
                        _networkStream = client.GetStream();

                        PlcResult hsRes = PerformFinsTcpHandshake();
                        if (!hsRes.IsSuccess)
                        {
                            Disconnect();
                            return hsRes;
                        }

                        return PlcResult.Ok("Connected to Omron PLC " + Model + " via FINS/TCP at " + IpAddress + ":" + Port + " (ClientNode: " + SourceNode + ", ServerNode: " + DestinationNode + ").");
                    }
                    catch (Exception ex)
                    {
                        Disconnect();
                        return PlcResult.Fail("Failed to connect to Omron PLC via FINS/TCP: " + ex.Message, PlcErrorCode.ConnectionFailed);
                    }
                }
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> ConnectAsync()
        {
            if (TransportType == OmronTransportType.UsbDirect || TransportType == OmronTransportType.FinsUdp || TransportType == OmronTransportType.SerialHostLink)
            {
                return await Task.Run(() => Connect()).ConfigureAwait(false);
            }

            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                Disconnect();

                TcpClient client = new TcpClient();
                using (CancellationTokenSource cts = new CancellationTokenSource(ConnectTimeout))
                {
#if NET6_0_OR_GREATER
                    await client.ConnectAsync(IpAddress, Port, cts.Token).ConfigureAwait(false);
#else
                    Task connectTask = client.ConnectAsync(IpAddress, Port);
                    Task timeoutTask = Task.Delay(ConnectTimeout, cts.Token);
                    Task completedTask = await Task.WhenAny(connectTask, timeoutTask).ConfigureAwait(false);

                    if (completedTask != connectTask)
                    {
                        client.Close();
                        return PlcResult.Fail("Async connection to Omron PLC at " + IpAddress + ":" + Port + " timed out.", PlcErrorCode.ConnectionTimeout);
                    }
                    await connectTask.ConfigureAwait(false);
#endif
                }

                client.ReceiveTimeout = ReceiveTimeout;
                client.SendTimeout = ReceiveTimeout;

                lock (_syncLock)
                {
                    _tcpClient = client;
                    _networkStream = client.GetStream();
                }

                PlcResult hsRes = await Task.Run(() => PerformFinsTcpHandshake()).ConfigureAwait(false);
                if (!hsRes.IsSuccess)
                {
                    Disconnect();
                    return hsRes;
                }

                return PlcResult.Ok("Connected to Omron PLC " + Model + " via FINS/TCP async at " + IpAddress + ":" + Port + " (ClientNode: " + SourceNode + ", ServerNode: " + DestinationNode + ").");
            }
            catch (Exception ex)
            {
                Disconnect();
                return PlcResult.Fail("Failed to connect async to Omron PLC: " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            lock (_syncLock)
            {
                if (_usbDriver != null)
                {
                    try { _usbDriver.Close(); } catch { }
                    _usbDriver = null;
                }

                if (_udpClient != null)
                {
                    try { _udpClient.Close(); } catch { }
                    _udpClient = null;
                }

                if (_serialPort != null)
                {
                    try { _serialPort.Close(); _serialPort.Dispose(); } catch { }
                    _serialPort = null;
                }

                if (_networkStream != null)
                {
                    try { _networkStream.Dispose(); } catch { }
                    _networkStream = null;
                }

                if (_tcpClient != null)
                {
                    try { _tcpClient.Close(); } catch { }
                    _tcpClient = null;
                }
            }
        }

        #endregion

        #region Low-Level Transmission & Auto Reconnect

        private static bool IsConnectionLostError(int errorCode)
        {
            if (errorCode == -101 || errorCode == -102 || errorCode == -103 || errorCode == -104 || errorCode == -105)
            {
                return true;
            }
            return false;
        }

        private PlcResult<byte[]> TransmitOnce(byte[] request, byte? unitOverride = null)
        {
            try
            {
                if (TransportType == OmronTransportType.UsbDirect)
                {
                    if (_usbDriver == null || !_usbDriver.IsOpen)
                    {
                        return PlcResult<byte[]>.Fail("Omron USB driver is not open.", PlcErrorCode.NotConnected);
                    }

                    PlcResult writeRes = _usbDriver.Write(request);
                    if (!writeRes.IsSuccess)
                    {
                        Disconnect();
                        return PlcResult<byte[]>.Fail(writeRes.ErrorMessage, writeRes.ErrorCode);
                    }

                    return _usbDriver.Read(2048);
                }
                else if (TransportType == OmronTransportType.FinsUdp)
                {
                    if (_udpClient == null)
                    {
                        return PlcResult<byte[]>.Fail("UDP socket is not initialized.", PlcErrorCode.NotConnected);
                    }

                    _udpClient.Send(request, request.Length);

                    IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
                    byte[] response = _udpClient.Receive(ref remoteEp);

                    if (response == null || response.Length == 0)
                    {
                        return PlcResult<byte[]>.Fail("No data received from Omron PLC via UDP.", PlcErrorCode.ReceiveTimeout);
                    }

                    return PlcResult<byte[]>.Ok(response);
                }
                else if (TransportType == OmronTransportType.SerialHostLink)
                {
                    if (_serialPort == null || !_serialPort.IsOpen)
                    {
                        return PlcResult<byte[]>.Fail("Serial port is not open.", PlcErrorCode.NotConnected);
                    }

                    byte targetUnit = UnitNumber;
                    if (unitOverride.HasValue)
                    {
                        targetUnit = unitOverride.Value;
                    }

                    string hostLinkCmd = BuildHostLinkFinsFrame(targetUnit, request);
                    _serialPort.DiscardInBuffer();
                    _serialPort.Write(hostLinkCmd);

                    string hostLinkResp = _serialPort.ReadTo("\r");
                    return ParseHostLinkFinsResponse(hostLinkResp);
                }
                else
                {
                    if (_networkStream == null)
                    {
                        return PlcResult<byte[]>.Fail("NetworkStream is not initialized.", PlcErrorCode.NotConnected);
                    }

                    while (_networkStream.DataAvailable)
                    {
                        _networkStream.ReadByte();
                    }

                    byte[] wrappedRequest = WrapFinsTcp(request);
                    _networkStream.Write(wrappedRequest, 0, wrappedRequest.Length);
                    _networkStream.Flush();

                    byte[] buffer = new byte[2048];
                    int bytesRead = _networkStream.Read(buffer, 0, buffer.Length);

                    if (bytesRead <= 0)
                    {
                        Disconnect();
                        return PlcResult<byte[]>.Fail("Connection closed by Omron PLC remote host.", PlcErrorCode.ConnectionLost);
                    }

                    byte[] response = new byte[bytesRead];
                    Array.Copy(buffer, 0, response, 0, bytesRead);
                    return UnwrapFinsTcp(response);
                }
            }
            catch (Exception ex)
            {
                if (TransportType == OmronTransportType.FinsTcp)
                {
                    Disconnect();
                }
                return PlcResult<byte[]>.Fail("Transmission error communicating with Omron PLC: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        /// <summary>
        /// Sends request and receives response synchronously with Auto Reconnect.
        /// </summary>
        protected virtual PlcResult<byte[]> SendAndReceive(byte[] request, byte? unitOverride = null)
        {
            lock (_syncLock)
            {
                if (!IsConnected)
                {
                    if (!AutoReconnect)
                    {
                        return PlcResult<byte[]>.Fail("Not connected to Omron PLC. AutoReconnect is disabled, please call Connect() first.", PlcErrorCode.NotConnected);
                    }

                    PlcResult connResult = Connect();
                    if (!connResult.IsSuccess)
                    {
                        return PlcResult<byte[]>.Fail(connResult.ErrorMessage, connResult.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = TransmitOnce(request, unitOverride);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }

                if (!AutoReconnect || !IsConnectionLostError(firstResult.ErrorCode))
                {
                    return firstResult;
                }

                PlcResult reconnectResult = Connect();
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult<byte[]>.Fail("Connection lost and failed to reconnect: " + reconnectResult.ErrorMessage, reconnectResult.ErrorCode);
                }

                return TransmitOnce(request, unitOverride);
            }
        }

        private async Task<PlcResult<byte[]>> TransmitOnceAsync(byte[] request, byte? unitOverride = null)
        {
            if (TransportType == OmronTransportType.UsbDirect || TransportType == OmronTransportType.SerialHostLink)
            {
                return await Task.Run(() => TransmitOnce(request, unitOverride)).ConfigureAwait(false);
            }
            else if (TransportType == OmronTransportType.FinsUdp)
            {
                try
                {
                    UdpClient? udp;
                    lock (_syncLock)
                    {
                        udp = _udpClient;
                    }

                    if (udp == null)
                    {
                        return PlcResult<byte[]>.Fail("UDP socket is not initialized.", PlcErrorCode.NotConnected);
                    }

                    using (CancellationTokenSource cts = new CancellationTokenSource(ReceiveTimeout))
                    {
                        await udp.SendAsync(request, request.Length).ConfigureAwait(false);
                        Task<UdpReceiveResult> receiveTask = udp.ReceiveAsync();
                        Task timeoutTask = Task.Delay(ReceiveTimeout, cts.Token);
                        Task completedTask = await Task.WhenAny(receiveTask, timeoutTask).ConfigureAwait(false);

                        if (completedTask != receiveTask)
                        {
                            return PlcResult<byte[]>.Fail("Response timeout communicating async via UDP with Omron PLC (" + ReceiveTimeout + " ms).", PlcErrorCode.ReceiveTimeout);
                        }

                        UdpReceiveResult receiveResult = await receiveTask.ConfigureAwait(false);
                        if (receiveResult.Buffer == null || receiveResult.Buffer.Length == 0)
                        {
                            return PlcResult<byte[]>.Fail("No data received from Omron PLC via UDP.", PlcErrorCode.ReceiveTimeout);
                        }

                        return PlcResult<byte[]>.Ok(receiveResult.Buffer);
                    }
                }
                catch (Exception ex)
                {
                    return PlcResult<byte[]>.Fail("Data transmission error communicating async via UDP with Omron PLC: " + ex.Message, PlcErrorCode.CommunicationError);
                }
            }

            try
            {
                NetworkStream? stream;
                lock (_syncLock)
                {
                    stream = _networkStream;
                }

                if (stream == null)
                {
                    return PlcResult<byte[]>.Fail("NetworkStream is not initialized.", PlcErrorCode.NotConnected);
                }

                using (CancellationTokenSource cts = new CancellationTokenSource(ReceiveTimeout))
                {
                    try
                    {
                        byte[] wrappedRequest = WrapFinsTcp(request);
                        await stream.WriteAsync(wrappedRequest, 0, wrappedRequest.Length, cts.Token).ConfigureAwait(false);
                        await stream.FlushAsync(cts.Token).ConfigureAwait(false);

                        byte[] buffer = new byte[2048];
                        Task<int> readTask = stream.ReadAsync(buffer, 0, buffer.Length, cts.Token);
                        Task timeoutTask = Task.Delay(ReceiveTimeout, cts.Token);
                        Task completedTask = await Task.WhenAny(readTask, timeoutTask).ConfigureAwait(false);

                        if (completedTask != readTask)
                        {
                            Disconnect();
                            return PlcResult<byte[]>.Fail("Response timeout communicating async with Omron PLC (" + ReceiveTimeout + " ms).", PlcErrorCode.ReceiveTimeout);
                        }

                        int bytesRead = await readTask.ConfigureAwait(false);

                        if (bytesRead <= 0)
                        {
                            Disconnect();
                            return PlcResult<byte[]>.Fail("Connection closed by Omron PLC remote host.", PlcErrorCode.ConnectionLost);
                        }

                        byte[] response = new byte[bytesRead];
                        Array.Copy(buffer, 0, response, 0, bytesRead);
                        return UnwrapFinsTcp(response);
                    }
                    catch (OperationCanceledException)
                    {
                        Disconnect();
                        return PlcResult<byte[]>.Fail("Response timeout communicating async with Omron PLC (" + ReceiveTimeout + " ms).", PlcErrorCode.ReceiveTimeout);
                    }
                }
            }
            catch (Exception ex)
            {
                Disconnect();
                return PlcResult<byte[]>.Fail("Data transmission error communicating async with Omron PLC: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        /// <summary>
        /// Sends request and receives response asynchronously with Auto Reconnect.
        /// </summary>
        protected virtual async Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] request, byte? unitOverride = null)
        {
            await _asyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected)
                {
                    if (!AutoReconnect)
                    {
                        return PlcResult<byte[]>.Fail("Not connected to Omron PLC. AutoReconnect is disabled, please call ConnectAsync() first.", PlcErrorCode.NotConnected);
                    }

                    _asyncLock.Release();
                    PlcResult connResult = await ConnectAsync().ConfigureAwait(false);
                    await _asyncLock.WaitAsync().ConfigureAwait(false);

                    if (!connResult.IsSuccess)
                    {
                        return PlcResult<byte[]>.Fail(connResult.ErrorMessage, connResult.ErrorCode);
                    }
                }

                PlcResult<byte[]> firstResult = await TransmitOnceAsync(request, unitOverride).ConfigureAwait(false);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }

                if (!AutoReconnect || !IsConnectionLostError(firstResult.ErrorCode))
                {
                    return firstResult;
                }

                _asyncLock.Release();
                PlcResult reconnectResult = await ConnectAsync().ConfigureAwait(false);
                await _asyncLock.WaitAsync().ConfigureAwait(false);

                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult<byte[]>.Fail("Connection lost and failed to reconnect async: " + reconnectResult.ErrorMessage, reconnectResult.ErrorCode);
                }

                return await TransmitOnceAsync(request, unitOverride).ConfigureAwait(false);
            }
            finally
            {
                _asyncLock.Release();
            }
        }

        #region Protocol Helper Methods

        private byte ResolveTargetNode(OmronAddress addr, byte? slaveId)
        {
            if (slaveId.HasValue)
            {
                return slaveId.Value;
            }
            if (addr.StationOverride.HasValue)
            {
                return addr.StationOverride.Value;
            }
            return DestinationNode;
        }

        private static byte? ResolveUnitOverride(OmronAddress addr, byte? slaveId)
        {
            if (slaveId.HasValue)
            {
                return slaveId.Value;
            }
            if (addr.StationOverride.HasValue)
            {
                return addr.StationOverride.Value;
            }
            return null;
        }

        private void AutoDetectNodesIfNecessary()
        {
            if (DestinationNode == 0)
            {
                DestinationNode = 1;
            }

            if (SourceNode == 0)
            {
                try
                {
                    using (Socket testSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        testSocket.Connect(IpAddress, Port);
                        if (testSocket.LocalEndPoint is IPEndPoint localEp)
                        {
                            byte[] localBytes = localEp.Address.GetAddressBytes();
                            if (localBytes.Length == 4)
                            {
                                SourceNode = localBytes[3];
                            }
                        }
                    }
                }
                catch
                {
                    SourceNode = 1;
                }
            }
        }

        private PlcResult PerformFinsTcpHandshake()
        {
            try
            {
                if (_networkStream == null)
                {
                    return PlcResult.Fail("NetworkStream not available for FINS/TCP handshake.", PlcErrorCode.NotConnected);
                }

                byte[] nodeReq = new byte[20];
                nodeReq[0] = 0x46; // 'F'
                nodeReq[1] = 0x49; // 'I'
                nodeReq[2] = 0x4E; // 'N'
                nodeReq[3] = 0x53; // 'S'
                nodeReq[7] = 0x0C; // Length = 12 bytes

                _networkStream.Write(nodeReq, 0, nodeReq.Length);
                _networkStream.Flush();

                byte[] resp = new byte[24];
                int bytesRead = _networkStream.Read(resp, 0, resp.Length);

                if (bytesRead >= 24 && resp[0] == 0x46 && resp[1] == 0x49 && resp[2] == 0x4E && resp[3] == 0x53)
                {
                    uint errCode = (uint)((resp[12] << 24) | (resp[13] << 16) | (resp[14] << 8) | resp[15]);
                    if (errCode != 0)
                    {
                        return PlcResult.Fail("FINS/TCP handshake rejected with error: 0x" + errCode.ToString("X8"), (int)errCode);
                    }

                    SourceNode = resp[19];
                    DestinationNode = resp[23];
                    return PlcResult.Ok();
                }

                return PlcResult.Fail("Invalid FINS/TCP handshake response received from PLC.", PlcErrorCode.InvalidResponse);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("FINS/TCP handshake failed: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private static byte[] WrapFinsTcp(byte[] request)
        {
            byte[] wrapped = new byte[16 + request.Length];
            wrapped[0] = 0x46; // 'F'
            wrapped[1] = 0x49; // 'I'
            wrapped[2] = 0x4E; // 'N'
            wrapped[3] = 0x53; // 'S'
            int len = 8 + request.Length;
            wrapped[4] = (byte)(len >> 24);
            wrapped[5] = (byte)(len >> 16);
            wrapped[6] = (byte)(len >> 8);
            wrapped[7] = (byte)(len & 0xFF);
            wrapped[8] = 0x00;
            wrapped[9] = 0x00;
            wrapped[10] = 0x00;
            wrapped[11] = 0x02; // Command 2: Send Frame
            wrapped[12] = 0x00;
            wrapped[13] = 0x00;
            wrapped[14] = 0x00;
            wrapped[15] = 0x00; // Error Code 0
            Array.Copy(request, 0, wrapped, 16, request.Length);
            return wrapped;
        }

        private static PlcResult<byte[]> UnwrapFinsTcp(byte[] response)
        {
            if (response == null || response.Length < 16)
            {
                return PlcResult<byte[]>.Fail("Invalid FINS/TCP response packet.", PlcErrorCode.InvalidResponse);
            }

            if (response[0] == 0x46 && response[1] == 0x49 && response[2] == 0x4E && response[3] == 0x53)
            {
                uint errCode = (uint)((response[12] << 24) | (response[13] << 16) | (response[14] << 8) | response[15]);
                if (errCode != 0)
                {
                    return PlcResult<byte[]>.Fail("FINS/TCP header error returned by PLC: 0x" + errCode.ToString("X8"), (int)errCode);
                }

                int payloadLen = response.Length - 16;
                byte[] payload = new byte[payloadLen];
                Array.Copy(response, 16, payload, 0, payloadLen);
                return PlcResult<byte[]>.Ok(payload);
            }
            else
            {
                return PlcResult<byte[]>.Ok(response);
            }
        }

        private static string BuildHostLinkFinsFrame(byte unitNumber, byte[] finsBinary)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('@');
            sb.Append(unitNumber.ToString("X2"));
            sb.Append("FA");

            for (int i = 0; i < finsBinary.Length; i++)
            {
                sb.Append(finsBinary[i].ToString("X2"));
            }

            string content = sb.ToString();
            int fcs = 0;
            for (int i = 0; i < content.Length; i++)
            {
                fcs ^= (byte)content[i];
            }

            sb.Append(fcs.ToString("X2"));
            sb.Append("*\r");
            return sb.ToString();
        }

        private static PlcResult<byte[]> ParseHostLinkFinsResponse(string hostLinkResp)
        {
            if (string.IsNullOrEmpty(hostLinkResp) || hostLinkResp.Length < 11)
            {
                return PlcResult<byte[]>.Fail("Invalid or incomplete Host Link response from Omron PLC.", PlcErrorCode.InvalidResponse);
            }

            string clean = hostLinkResp.Trim('\r', '\n');
            if (!clean.StartsWith("@"))
            {
                return PlcResult<byte[]>.Fail("Host Link response must start with '@': " + clean, PlcErrorCode.InvalidResponse);
            }

            int starIndex = clean.IndexOf('*');
            if (starIndex < 0)
            {
                return PlcResult<byte[]>.Fail("Host Link response missing '*' terminator: " + clean, PlcErrorCode.InvalidResponse);
            }

            string contentWithFcs = clean.Substring(0, starIndex);
            if (contentWithFcs.Length < 7)
            {
                return PlcResult<byte[]>.Fail("Host Link response frame too short: " + clean, PlcErrorCode.InvalidResponse);
            }

            string textPart = contentWithFcs.Substring(0, contentWithFcs.Length - 2);
            string receivedFcs = contentWithFcs.Substring(contentWithFcs.Length - 2);

            int calculatedFcs = 0;
            for (int i = 0; i < textPart.Length; i++)
            {
                calculatedFcs ^= (byte)textPart[i];
            }

            if (!string.Equals(receivedFcs, calculatedFcs.ToString("X2"), StringComparison.OrdinalIgnoreCase))
            {
                return PlcResult<byte[]>.Fail("Host Link FCS checksum mismatch: expected " + calculatedFcs.ToString("X2") + ", got " + receivedFcs, PlcErrorCode.InvalidResponse);
            }

            if (textPart.Length < 5)
            {
                return PlcResult<byte[]>.Fail("Host Link response body too short.", PlcErrorCode.InvalidResponse);
            }

            string hexPayload = textPart.Substring(5);
            if (hexPayload.Length % 2 != 0)
            {
                return PlcResult<byte[]>.Fail("Invalid odd-length hex payload in Host Link response.", PlcErrorCode.InvalidResponse);
            }

            int byteCount = hexPayload.Length / 2;
            byte[] finsBytes = new byte[byteCount];
            for (int i = 0; i < byteCount; i++)
            {
                finsBytes[i] = Convert.ToByte(hexPayload.Substring(i * 2, 2), 16);
            }

            return PlcResult<byte[]>.Ok(finsBytes);
        }

        #endregion

        #endregion

        #region Word / Register Operations

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            OmronAddress addr;
            try
            {
                addr = OmronAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult<ushort[]>.Fail("Invalid Omron address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (quantity == 0)
            {
                return PlcResult<ushort[]>.Fail("Word quantity to read must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            byte targetNode = ResolveTargetNode(addr, slaveId);
            byte sid = OmronFinsProtocol.NextSid();
            byte areaCode = OmronFinsProtocol.GetFinsAreaCode(addr.DeviceType, isBit: false);
            byte[] req = OmronFinsProtocol.BuildReadCommand(sid, areaCode, (ushort)addr.AddressNumber, 0x00, quantity, targetNode, SourceNode);

            PlcResult<byte[]> rawRes = SendAndReceive(req, ResolveUnitOverride(addr, slaveId));
            if (!rawRes.IsSuccess || rawRes.Data == null)
            {
                return PlcResult<ushort[]>.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<byte[]> parsed = OmronFinsProtocol.ParseFinsResponse(rawRes.Data);
            if (!parsed.IsSuccess || parsed.Data == null)
            {
                return PlcResult<ushort[]>.Fail(parsed.ErrorMessage, parsed.ErrorCode);
            }

            byte[] data = parsed.Data;
            int actualWords = data.Length / 2;
            ushort[] words = new ushort[actualWords];

            for (int i = 0; i < actualWords; i++)
            {
                int offset = i * 2;
                words[i] = (ushort)((data[offset] << 8) | data[offset + 1]);
            }

            return PlcResult<ushort[]>.Ok(words);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            OmronAddress addr;
            try
            {
                addr = OmronAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult<ushort[]>.Fail("Invalid Omron address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (quantity == 0)
            {
                return PlcResult<ushort[]>.Fail("Word quantity to read must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            byte targetNode = ResolveTargetNode(addr, slaveId);
            byte sid = OmronFinsProtocol.NextSid();
            byte areaCode = OmronFinsProtocol.GetFinsAreaCode(addr.DeviceType, isBit: false);
            byte[] req = OmronFinsProtocol.BuildReadCommand(sid, areaCode, (ushort)addr.AddressNumber, 0x00, quantity, targetNode, SourceNode);

            PlcResult<byte[]> rawRes = await SendAndReceiveAsync(req, ResolveUnitOverride(addr, slaveId)).ConfigureAwait(false);
            if (!rawRes.IsSuccess || rawRes.Data == null)
            {
                return PlcResult<ushort[]>.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<byte[]> parsed = OmronFinsProtocol.ParseFinsResponse(rawRes.Data);
            if (!parsed.IsSuccess || parsed.Data == null)
            {
                return PlcResult<ushort[]>.Fail(parsed.ErrorMessage, parsed.ErrorCode);
            }

            byte[] data = parsed.Data;
            int actualWords = data.Length / 2;
            ushort[] words = new ushort[actualWords];

            for (int i = 0; i < actualWords; i++)
            {
                int offset = i * 2;
                words[i] = (ushort)((data[offset] << 8) | data[offset + 1]);
            }

            return PlcResult<ushort[]>.Ok(words);
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array to write cannot be empty.", PlcErrorCode.InvalidValue);
            }

            OmronAddress addr;
            try
            {
                addr = OmronAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Omron address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetNode = ResolveTargetNode(addr, slaveId);
            byte sid = OmronFinsProtocol.NextSid();
            byte areaCode = OmronFinsProtocol.GetFinsAreaCode(addr.DeviceType, isBit: false);
            byte[] req = OmronFinsProtocol.BuildWriteWordsCommand(sid, areaCode, (ushort)addr.AddressNumber, values, targetNode, SourceNode);

            PlcResult<byte[]> rawRes = SendAndReceive(req, ResolveUnitOverride(addr, slaveId));
            if (!rawRes.IsSuccess || rawRes.Data == null)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<byte[]> parsed = OmronFinsProtocol.ParseFinsResponse(rawRes.Data);
            if (!parsed.IsSuccess)
            {
                return PlcResult.Fail(parsed.ErrorMessage, parsed.ErrorCode);
            }

            return PlcResult.Ok("Successfully wrote " + values.Length + " words to " + address);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array to write cannot be empty.", PlcErrorCode.InvalidValue);
            }

            OmronAddress addr;
            try
            {
                addr = OmronAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid Omron address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetNode = ResolveTargetNode(addr, slaveId);
            byte sid = OmronFinsProtocol.NextSid();
            byte areaCode = OmronFinsProtocol.GetFinsAreaCode(addr.DeviceType, isBit: false);
            byte[] req = OmronFinsProtocol.BuildWriteWordsCommand(sid, areaCode, (ushort)addr.AddressNumber, values, targetNode, SourceNode);

            PlcResult<byte[]> rawRes = await SendAndReceiveAsync(req, ResolveUnitOverride(addr, slaveId)).ConfigureAwait(false);
            if (!rawRes.IsSuccess || rawRes.Data == null)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<byte[]> parsed = OmronFinsProtocol.ParseFinsResponse(rawRes.Data);
            if (!parsed.IsSuccess)
            {
                return PlcResult.Fail(parsed.ErrorMessage, parsed.ErrorCode);
            }

            return PlcResult.Ok("Successfully wrote async " + values.Length + " words to " + address);
        }

        #endregion

        #region Boolean / Bit Operations

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult<bool[]>.Fail("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
            }

            OmronAddress addr;
            try
            {
                addr = OmronAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult<bool[]>.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetNode = ResolveTargetNode(addr, slaveId);
            byte sid = OmronFinsProtocol.NextSid();
            byte areaCode = OmronFinsProtocol.GetFinsAreaCode(addr.DeviceType, isBit: true);
            byte[] req = OmronFinsProtocol.BuildReadCommand(sid, areaCode, (ushort)addr.AddressNumber, (byte)addr.BitIndex, quantity, targetNode, SourceNode);

            PlcResult<byte[]> rawRes = SendAndReceive(req, ResolveUnitOverride(addr, slaveId));
            if (!rawRes.IsSuccess || rawRes.Data == null)
            {
                return PlcResult<bool[]>.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<byte[]> parsed = OmronFinsProtocol.ParseFinsResponse(rawRes.Data);
            if (!parsed.IsSuccess || parsed.Data == null || parsed.Data.Length == 0)
            {
                return PlcResult<bool[]>.Fail(parsed.ErrorMessage, parsed.ErrorCode);
            }

            bool[] result = new bool[quantity];
            for (int i = 0; i < quantity && i < parsed.Data.Length; i++)
            {
                result[i] = parsed.Data[i] != 0;
            }
            return PlcResult<bool[]>.Ok(result);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult<bool[]>.Fail("Quantity must be greater than zero.", PlcErrorCode.InvalidQuantity);
            }

            OmronAddress addr;
            try
            {
                addr = OmronAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult<bool[]>.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetNode = ResolveTargetNode(addr, slaveId);
            byte sid = OmronFinsProtocol.NextSid();
            byte areaCode = OmronFinsProtocol.GetFinsAreaCode(addr.DeviceType, isBit: true);
            byte[] req = OmronFinsProtocol.BuildReadCommand(sid, areaCode, (ushort)addr.AddressNumber, (byte)addr.BitIndex, quantity, targetNode, SourceNode);

            PlcResult<byte[]> rawRes = await SendAndReceiveAsync(req, ResolveUnitOverride(addr, slaveId)).ConfigureAwait(false);
            if (!rawRes.IsSuccess || rawRes.Data == null)
            {
                return PlcResult<bool[]>.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<byte[]> parsed = OmronFinsProtocol.ParseFinsResponse(rawRes.Data);
            if (!parsed.IsSuccess || parsed.Data == null || parsed.Data.Length == 0)
            {
                return PlcResult<bool[]>.Fail(parsed.ErrorMessage, parsed.ErrorCode);
            }

            bool[] result = new bool[quantity];
            for (int i = 0; i < quantity && i < parsed.Data.Length; i++)
            {
                result[i] = parsed.Data[i] != 0;
            }
            return PlcResult<bool[]>.Ok(result);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            return WriteBool(address, new bool[] { value }, slaveId);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            return await WriteBoolAsync(address, new bool[] { value }, slaveId).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be empty.", PlcErrorCode.InvalidValue);
            }

            OmronAddress addr;
            try
            {
                addr = OmronAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetNode = ResolveTargetNode(addr, slaveId);
            byte sid = OmronFinsProtocol.NextSid();
            byte areaCode = OmronFinsProtocol.GetFinsAreaCode(addr.DeviceType, isBit: true);
            byte[] req = OmronFinsProtocol.BuildWriteBitsCommand(sid, areaCode, (ushort)addr.AddressNumber, (byte)addr.BitIndex, values, targetNode, SourceNode);

            PlcResult<byte[]> rawRes = SendAndReceive(req, ResolveUnitOverride(addr, slaveId));
            if (!rawRes.IsSuccess || rawRes.Data == null)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<byte[]> parsed = OmronFinsProtocol.ParseFinsResponse(rawRes.Data);
            if (!parsed.IsSuccess)
            {
                return PlcResult.Fail(parsed.ErrorMessage, parsed.ErrorCode);
            }

            return PlcResult.Ok("Successfully wrote " + values.Length + " bit(s) to " + address);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Boolean values array cannot be empty.", PlcErrorCode.InvalidValue);
            }

            OmronAddress addr;
            try
            {
                addr = OmronAddress.Parse(address, Model);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid bit address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            byte targetNode = ResolveTargetNode(addr, slaveId);
            byte sid = OmronFinsProtocol.NextSid();
            byte areaCode = OmronFinsProtocol.GetFinsAreaCode(addr.DeviceType, isBit: true);
            byte[] req = OmronFinsProtocol.BuildWriteBitsCommand(sid, areaCode, (ushort)addr.AddressNumber, (byte)addr.BitIndex, values, targetNode, SourceNode);

            PlcResult<byte[]> rawRes = await SendAndReceiveAsync(req, ResolveUnitOverride(addr, slaveId)).ConfigureAwait(false);
            if (!rawRes.IsSuccess || rawRes.Data == null)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<byte[]> parsed = OmronFinsProtocol.ParseFinsResponse(rawRes.Data);
            if (!parsed.IsSuccess)
            {
                return PlcResult.Fail(parsed.ErrorMessage, parsed.ErrorCode);
            }

            return PlcResult.Ok("Successfully wrote async " + values.Length + " bit(s) to " + address);
        }

        #endregion
    }

    /// <summary>
    /// Specialized client for Omron PLCs communicating over Ethernet using FINS/TCP (Port 9600).
    /// Supports CP Series (with CP1W-MODTCP61 or CP1W-CIF41/ETN), CJ Series (CJ1, CJ2), and CS Series controllers.
    /// </summary>
    public class NWOmronFinsTcp : NWOmronBase
    {
        private readonly OmronPlcModel _plcModel;

        /// <inheritdoc/>
        public override OmronTransportType TransportType
        {
            get { return OmronTransportType.FinsTcp; }
        }

        /// <inheritdoc/>
        public override OmronPlcModel Model
        {
            get { return _plcModel; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronFinsTcp"/> client.
        /// </summary>
        public NWOmronFinsTcp(
            string ipAddress = "192.168.250.1",
            int port = 9600,
            byte destinationNode = 0,
            byte sourceNode = 1,
            bool autoReconnect = false,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(autoReconnect)
        {
            if (string.IsNullOrEmpty(ipAddress))
            {
                IpAddress = "192.168.250.1";
            }
            else
            {
                IpAddress = ipAddress;
            }

            Port = port;
            DestinationNode = destinationNode;
            SourceNode = sourceNode;
            _plcModel = model;
        }
    }

    /// <summary>
    /// Specialized client for Omron PLCs communicating over Ethernet using FINS/UDP (Port 9600).
    /// Identical to the Weintek HMI "OMRON ETHERNET" driver.
    /// </summary>
    public class NWOmronFinsUdp : NWOmronBase
    {
        private readonly OmronPlcModel _plcModel;

        /// <inheritdoc/>
        public override OmronTransportType TransportType
        {
            get { return OmronTransportType.FinsUdp; }
        }

        /// <inheritdoc/>
        public override OmronPlcModel Model
        {
            get { return _plcModel; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronFinsUdp"/> client.
        /// </summary>
        public NWOmronFinsUdp(
            string ipAddress = "192.168.2.32",
            int port = 9600,
            byte destinationNode = 1,
            byte sourceNode = 0,
            bool autoReconnect = false,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(autoReconnect)
        {
            if (string.IsNullOrEmpty(ipAddress))
            {
                IpAddress = "192.168.2.32";
            }
            else
            {
                IpAddress = ipAddress;
            }

            Port = port;
            DestinationNode = destinationNode;
            SourceNode = sourceNode;
            _plcModel = model;
        }
    }

    /// <summary>
    /// Specialized client for Omron PLCs (CJ, CS, CP Series) communicating over Serial Port (RS-232 / RS-422 / RS-485)
    /// using Omron Host Link FINS protocol ("@00FA...[FCS]*\r").
    /// </summary>
    public class NWOmronSerial : NWOmronBase
    {
        private readonly OmronPlcModel _plcModel;

        /// <inheritdoc/>
        public override OmronTransportType TransportType
        {
            get { return OmronTransportType.SerialHostLink; }
        }

        /// <inheritdoc/>
        public override OmronPlcModel Model
        {
            get { return _plcModel; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronSerial"/> client.
        /// </summary>
        public NWOmronSerial(
            string portName = "COM1",
            int baudRate = 9600,
            Parity parity = Parity.Even,
            int dataBits = 7,
            StopBits stopBits = StopBits.Two,
            byte unitNumber = 0,
            bool autoReconnect = false,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(autoReconnect)
        {
            if (string.IsNullOrEmpty(portName))
            {
                PortName = "COM1";
            }
            else
            {
                PortName = portName;
            }

            BaudRate = baudRate;
            Parity = parity;
            DataBits = dataBits;
            StopBits = stopBits;
            UnitNumber = unitNumber;
            DestinationNode = unitNumber;
            SourceNode = 0;
            _plcModel = model;
        }
    }

    /// <summary>
    /// Specialized client for Omron CP Series PLCs (CP1E, CP1L, CP1H) connected directly via USB cable (Type-B port).
    /// </summary>
    public class NWOmronUsb : NWOmronBase
    {
        /// <inheritdoc/>
        public override OmronTransportType TransportType
        {
            get { return OmronTransportType.UsbDirect; }
        }

        /// <inheritdoc/>
        public override OmronPlcModel Model
        {
            get { return OmronPlcModel.CPSeries; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronUsb"/> client.
        /// </summary>
        public NWOmronUsb(
            string usbDevicePath = @"\\.\OmronUsb0",
            byte destinationNode = 0,
            byte sourceNode = 1,
            bool autoReconnect = false)
            : base(autoReconnect)
        {
            if (string.IsNullOrEmpty(usbDevicePath))
            {
                UsbDevicePath = @"\\.\OmronUsb0";
            }
            else
            {
                UsbDevicePath = usbDevicePath;
            }

            DestinationNode = destinationNode;
            SourceNode = sourceNode;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronUsb"/> client specifying auto reconnect preference.
        /// </summary>
        public NWOmronUsb(bool autoReconnect)
            : this(@"\\.\OmronUsb0", 0, 1, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatible base alias for <see cref="NWOmronBase"/>.
    /// </summary>
    public abstract class NNOmron : NWOmronBase
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NNOmron"/> class.
        /// </summary>
        protected NNOmron(bool autoReconnect = false)
            : base(autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWOmronFinsTcp"/>.
    /// </summary>
    public class OmronFinsTcp : NWOmronFinsTcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OmronFinsTcp"/> class.
        /// </summary>
        public OmronFinsTcp(
            string ipAddress = "192.168.250.1",
            int port = 9600,
            byte destinationNode = 0,
            byte sourceNode = 1,
            bool autoReconnect = false,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(ipAddress, port, destinationNode, sourceNode, autoReconnect, model)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWOmronFinsUdp"/>.
    /// </summary>
    public class OmronFinsUdp : NWOmronFinsUdp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OmronFinsUdp"/> class.
        /// </summary>
        public OmronFinsUdp(
            string ipAddress = "192.168.2.32",
            int port = 9600,
            byte destinationNode = 1,
            byte sourceNode = 0,
            bool autoReconnect = false,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(ipAddress, port, destinationNode, sourceNode, autoReconnect, model)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWOmronSerial"/>.
    /// </summary>
    public class OmronSerialCJCSCP : NWOmronSerial
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OmronSerialCJCSCP"/> class.
        /// </summary>
        public OmronSerialCJCSCP(
            string portName = "COM1",
            int baudRate = 9600,
            Parity parity = Parity.Even,
            int dataBits = 7,
            StopBits stopBits = StopBits.Two,
            byte unitNumber = 0,
            bool autoReconnect = false,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(portName, baudRate, parity, dataBits, stopBits, unitNumber, autoReconnect, model)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWOmronUsb"/>.
    /// </summary>
    public class OmronCPUsb : NWOmronUsb
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OmronCPUsb"/> class.
        /// </summary>
        public OmronCPUsb(
            string usbDevicePath = @"\\.\OmronUsb0",
            byte destinationNode = 0,
            byte sourceNode = 1,
            bool autoReconnect = false)
            : base(usbDevicePath, destinationNode, sourceNode, autoReconnect)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="OmronCPUsb"/> class specifying auto reconnect preference.
        /// </summary>
        public OmronCPUsb(bool autoReconnect)
            : base(autoReconnect)
        {
        }
    }
}
