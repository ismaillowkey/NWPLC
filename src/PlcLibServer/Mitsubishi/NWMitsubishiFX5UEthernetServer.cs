using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Mitsubishi;
using NWPLC.PlcLibServer.Mitsubishi;

namespace NWPLC
{
    /// <summary>
    /// Ethernet <b>server</b> (slave side) that emulates a Mitsubishi MELSEC FX5U PLC
    /// speaking MC Protocol 3E frame (binary) over TCP (default) or UDP on port 5007.
    /// Set <see cref="IsUDP"/> to true before <see cref="Start"/> to listen on UDP.
    /// It answers the same requests that <see cref="NWMitsubishiFX5UEthernet"/> sends,
    /// which makes it usable as a PLC simulator, an integration-test double, or a
    /// gateway endpoint for another system.
    /// </summary>
    /// <remarks>
    /// This type is deliberately <b>outside</b> <see cref="IPlcClient"/>: it is not a client,
    /// it never connects anywhere, and it only listens. Device values are kept in an
    /// in-memory image exposed through <see cref="Devices"/>.
    /// </remarks>
    /// <example>
    /// <code>
    /// NWMitsubishiFX5UEthernetServer server = new NWMitsubishiFX5UEthernetServer("127.0.0.1", 5007);
    /// server.IsUDP = false; // false = TCP (default), true = MC 3E over UDP
    ///
    /// PlcResult startResult = server.Start();
    /// if (!startResult.IsSuccess)
    /// {
    ///     Console.WriteLine(startResult.ErrorMessage);
    ///     return;
    /// }
    ///
    /// // Seed D100 = 1234 so a client can read it back.
    /// server.Devices.TryWriteWords(0xA8, 100, new ushort[] { 1234 });
    ///
    /// server.Stop();
    /// server.Dispose();
    /// </code>
    /// </example>
    public sealed class NWMitsubishiFX5UEthernetServer : PlcClientBase
    {
        private readonly object _syncLock = new object();
        private readonly List<TcpClient> _clients = new List<TcpClient>();

        private TcpListener? _listener;
        private Thread? _acceptThread;
        private UdpClient? _udpClient;
        private Thread? _udpThread;
        private volatile bool _running;
        private bool _disposed;

        /// <summary>
        /// IP address the server binds to (Default: "0.0.0.0" = every local interface).
        /// </summary>
        public string IpAddress { get; }

        /// <summary>
        /// MC Protocol TCP port the server listens on (Default: 5007, the FX5U built-in Ethernet port).
        /// </summary>
        public int Port { get; }

        /// <summary>
        /// When true, <see cref="Start"/> listens for MC Protocol 3E datagrams over UDP instead of TCP.
        /// Default is false (TCP). Set this before calling Start(); call Stop() first to switch
        /// transport while the server is already running.
        /// </summary>
        public bool IsUDP { get; set; }

        /// <summary>
        /// Device memory image served to every connected client.
        /// Use it to preload values before a client connects or to inspect values after a write.
        /// </summary>
        public MitsubishiMcDeviceMemory Devices { get; }

        /// <summary>
        /// Raised for every request that arrives, before the response is written back.
        /// Useful for logging or protocol tracing.
        /// </summary>
        public event EventHandler<MitsubishiMcServerRequest>? RequestReceived;

        /// <summary>
        /// True while the listener (TCP or UDP) is running.
        /// </summary>
        public bool IsRunning
        {
            get { return _running; }
        }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get { return _running; }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWMitsubishiFX5UEthernetServer"/>.
        /// </summary>
        /// <param name="ipAddress">Local IP address to bind. Use "0.0.0.0" to bind all interfaces.</param>
        /// <param name="port">TCP port to listen on. Default 5007.</param>
        public NWMitsubishiFX5UEthernetServer(string ipAddress = "0.0.0.0", int port = 5007)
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
            Devices = new MitsubishiMcDeviceMemory();
            _running = false;
        }

        #region Start / Stop

        /// <summary>
        /// Starts listening for MC Protocol requests (TCP or UDP according to <see cref="IsUDP"/>).
        /// Returns a failed <see cref="PlcResult"/> when the port is already in use or the
        /// address cannot be bound; it never throws for those conditions.
        /// </summary>
        public PlcResult Start()
        {
            lock (_syncLock)
            {
                if (_disposed)
                {
                    return PlcResult.Fail("Server has already been disposed.", -201);
                }

                if (_running)
                {
                    return PlcResult.Ok();
                }

                try
                {
                    IPAddress bindAddress = ResolveBindAddress(IpAddress);

                    if (IsUDP)
                    {
                        UdpClient udp = new UdpClient(new IPEndPoint(bindAddress, Port));
                        _udpClient = udp;
                        _running = true;

                        Thread udpThread = new Thread(UdpLoop);
                        udpThread.IsBackground = true;
                        udpThread.Name = "NWMitsubishiFX5UEthernetServer.Udp";
                        _udpThread = udpThread;
                        udpThread.Start();

                        return PlcResult.Ok();
                    }

                    TcpListener listener = new TcpListener(bindAddress, Port);
                    listener.Start();

                    _listener = listener;
                    _running = true;

                    Thread acceptThread = new Thread(AcceptLoop);
                    acceptThread.IsBackground = true;
                    acceptThread.Name = "NWMitsubishiFX5UEthernetServer.Accept";
                    _acceptThread = acceptThread;
                    acceptThread.Start();

                    return PlcResult.Ok();
                }
                catch (SocketException ex)
                {
                    _listener = null;
                    _udpClient = null;
                    _running = false;
                    return PlcResult.Fail(
                        "Failed to listen on " + IpAddress + ":" + Port + " - " + ex.Message, -202);
                }
                catch (Exception ex)
                {
                    _listener = null;
                    _udpClient = null;
                    _running = false;
                    return PlcResult.Fail(
                        "Failed to start the Mitsubishi MC server: " + ex.Message, -203);
                }
            }
        }

        /// <summary>
        /// Stops the listener (TCP or UDP) and closes every open client connection.
        /// </summary>
        public void Stop()
        {
            TcpListener? listenerToStop;
            Thread? acceptThreadToStop;
            UdpClient? udpToStop;
            Thread? udpThreadToStop;
            TcpClient[] clientsToClose;

            lock (_syncLock)
            {
                if (!_running && _listener == null && _udpClient == null)
                {
                    return;
                }

                _running = false;
                listenerToStop = _listener;
                acceptThreadToStop = _acceptThread;
                udpToStop = _udpClient;
                udpThreadToStop = _udpThread;
                _listener = null;
                _acceptThread = null;
                _udpClient = null;
                _udpThread = null;

                clientsToClose = _clients.ToArray();
                _clients.Clear();
            }

            if (listenerToStop != null)
            {
                try
                {
                    listenerToStop.Stop();
                }
                catch (SocketException)
                {
                    // The listener was already torn down by the OS; nothing left to do.
                }
            }

            if (udpToStop != null)
            {
                try
                {
                    udpToStop.Close();
                }
                catch (SocketException)
                {
                }
            }

            for (int i = 0; i < clientsToClose.Length; i++)
            {
                CloseClient(clientsToClose[i]);
            }

            // Wait for the loops to unwind so a following Start() cannot race with them.
            if (acceptThreadToStop != null)
            {
                if (acceptThreadToStop.IsAlive)
                {
                    acceptThreadToStop.Join(2000);
                }
            }

            if (udpThreadToStop != null)
            {
                if (udpThreadToStop.IsAlive)
                {
                    udpThreadToStop.Join(2000);
                }
            }
        }

        /// <summary>
        /// Asynchronous counterpart of <see cref="Stop"/>; the wait for the accept loop
        /// is moved off the calling thread.
        /// </summary>
        public Task StopAsync()
        {
            return Task.Run(new Action(Stop));
        }

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            return Start();
        }

        /// <inheritdoc/>
        public override Task<PlcResult> ConnectAsync()
        {
            return Task.Run(new Func<PlcResult>(Start));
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

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>(ex.Message);
            }

            if (parsed.IsBitInWord)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                ushort[] words;
                if (!Devices.TryReadWords(parsed.DeviceCode, parsed.DeviceIndex, wordCount, out words))
                {
                    return PlcResult.Fail<bool[]>("Mitsubishi address out of range: " + address);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linear = parsed.BitIndex + i;
                    bits[i] = ((words[linear / 16] >> (linear % 16)) & 1) != 0;
                }
                return PlcResult.Ok(bits);
            }

            bool[] rawBits;
            if (!Devices.TryReadBits(parsed.DeviceCode, parsed.DeviceIndex, quantity, out rawBits))
            {
                return PlcResult.Fail<bool[]>("Mitsubishi bit address out of range: " + address);
            }
            return PlcResult.Ok(rawBits);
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

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message);
            }

            if (parsed.IsBitInWord)
            {
                int totalBits = parsed.BitIndex + values.Length;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                ushort[] words;
                if (!Devices.TryReadWords(parsed.DeviceCode, parsed.DeviceIndex, wordCount, out words))
                {
                    return PlcResult.Fail("Mitsubishi address out of range: " + address);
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

                if (!Devices.TryWriteWords(parsed.DeviceCode, parsed.DeviceIndex, words))
                {
                    return PlcResult.Fail("Failed to write Mitsubishi bit-in-word: " + address);
                }
                return PlcResult.Ok();
            }

            if (!Devices.TryWriteBits(parsed.DeviceCode, parsed.DeviceIndex, values))
            {
                return PlcResult.Fail("Mitsubishi bit address out of range: " + address);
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

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>(ex.Message);
            }

            ushort[] words;
            if (!Devices.TryReadWords(parsed.DeviceCode, parsed.DeviceIndex, quantity, out words))
            {
                return PlcResult.Fail<ushort[]>("Mitsubishi word address out of range: " + address);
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

            MitsubishiAddress parsed;
            try
            {
                parsed = MitsubishiAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message);
            }

            if (!Devices.TryWriteWords(parsed.DeviceCode, parsed.DeviceIndex, values))
            {
                return PlcResult.Fail("Mitsubishi word address out of range: " + address);
            }
            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            return Task.FromResult(WriteWords(address, values, slaveId));
        }

        /// <summary>
        /// Stops the listener and releases the device memory.
        /// </summary>
        public new void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Stop();
            _disposed = true;
            base.Dispose();
        }

        #endregion

        #region Request processing

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpListener? listener = _listener;
                if (listener == null)
                {
                    return;
                }

                TcpClient client;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    // Stop() tears the listener down which surfaces here as a socket error.
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (InvalidOperationException)
                {
                    return;
                }

                lock (_syncLock)
                {
                    if (!_running)
                    {
                        CloseClient(client);
                        return;
                    }

                    _clients.Add(client);
                }

                Thread clientThread = new Thread(ClientLoop);
                clientThread.IsBackground = true;
                clientThread.Name = "NWMitsubishiFX5UEthernetServer.Client";
                clientThread.Start(client);
            }
        }

        private void UdpLoop()
        {
            while (true)
            {
                UdpClient? udp = _udpClient;
                if (udp == null || !_running)
                {
                    return;
                }

                IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                byte[] request;
                try
                {
                    request = udp.Receive(ref remote);
                }
                catch (SocketException)
                {
                    if (!_running)
                    {
                        return;
                    }
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                if (request == null || request.Length < MitsubishiMcProtocol.RequestHeaderLength)
                {
                    continue;
                }

                int declaredLength = request[7] | (request[8] << 8);
                if (declaredLength == 0 ||
                    request.Length != MitsubishiMcProtocol.RequestHeaderLength + declaredLength)
                {
                    SendUdpResponse(
                        udp,
                        MitsubishiMcServerProtocol.BuildErrorResponse(
                            MitsubishiMcServerProtocol.EndCodeLengthMismatch),
                        remote);
                    continue;
                }

                SendUdpResponse(udp, ProcessFrame(request), remote);
            }
        }

        private static void SendUdpResponse(UdpClient udp, byte[] response, IPEndPoint remote)
        {
            if (response == null || response.Length == 0)
            {
                return;
            }

            try
            {
                udp.Send(response, response.Length, remote);
            }
            catch (SocketException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private void ClientLoop(object? state)
        {
            TcpClient? client = state as TcpClient;
            if (client == null)
            {
                return;
            }

            try
            {
                client.SendTimeout = 10000;

                NetworkStream stream = client.GetStream();

                while (_running)
                {
                    byte[]? header = ReadExact(stream, MitsubishiMcProtocol.RequestHeaderLength);
                    if (header == null)
                    {
                        break;
                    }

                    ushort declaredLength = (ushort)(header[7] | (header[8] << 8));
                    if (declaredLength == 0)
                    {
                        byte[] lengthError = MitsubishiMcServerProtocol.BuildErrorResponse(
                            MitsubishiMcServerProtocol.EndCodeLengthMismatch);
                        stream.Write(lengthError, 0, lengthError.Length);
                        break;
                    }

                    byte[]? body = ReadExact(stream, declaredLength);
                    if (body == null)
                    {
                        break;
                    }

                    byte[] frame = new byte[header.Length + body.Length];
                    Array.Copy(header, 0, frame, 0, header.Length);
                    Array.Copy(body, 0, frame, header.Length, body.Length);

                    byte[] response = ProcessFrame(frame);
                    stream.Write(response, 0, response.Length);
                    stream.Flush();
                }
            }
            catch (ObjectDisposedException)
            {
                // Stop() closed the socket while this loop was blocked on a read.
            }
            catch (System.IO.IOException)
            {
                // Peer reset the connection or the read timed out.
            }
            catch (SocketException)
            {
                // Transport level failure; the connection is unusable.
            }
            finally
            {
                lock (_syncLock)
                {
                    _clients.Remove(client);
                }

                CloseClient(client);
            }
        }

        private byte[] ProcessFrame(byte[] frame)
        {
            MitsubishiMcServerRequest? request;
                        ushort parseEndCode;

                        bool parsed = MitsubishiMcServerProtocol.TryParseRequest(
                            frame,
                            0,
                            frame.Length,
                            out request,
                            out parseEndCode,
                            out _);

            if (!parsed || request == null)
            {
                return MitsubishiMcServerProtocol.BuildErrorResponse(parseEndCode);
            }

            EventHandler<MitsubishiMcServerRequest>? handler = RequestReceived;
            if (handler != null)
            {
                try
                {
                    handler(this, request);
                }
                catch (Exception)
                {
                    // A subscriber fault must never break the protocol conversation.
                }
            }

            ushort validateEndCode;

                        if (!MitsubishiMcServerProtocol.ValidateRequest(request, out validateEndCode, out _))
                        {
                return MitsubishiMcServerProtocol.BuildResponse(request, validateEndCode, null);
            }

            if (request.IsRead)
            {
                return HandleRead(request);
            }

            return HandleWrite(request);
        }

        private byte[] HandleRead(MitsubishiMcServerRequest request)
        {
            if (request.IsWordUnits)
            {
                ushort[] words;
                if (!Devices.TryReadWords(request.DeviceCode, request.DeviceNumber, request.Points, out words))
                {
                    return MitsubishiMcServerProtocol.BuildResponse(
                        request, MitsubishiMcServerProtocol.EndCodeDeviceOutOfRange, null);
                }

                byte[] wordPayload = MitsubishiMcServerProtocol.EncodeWordPayload(words);
                return MitsubishiMcServerProtocol.BuildResponse(
                    request, MitsubishiMcServerProtocol.EndCodeSuccess, wordPayload);
            }

            bool[] bits;
            if (!Devices.TryReadBits(request.DeviceCode, request.DeviceNumber, request.Points, out bits))
            {
                return MitsubishiMcServerProtocol.BuildResponse(
                    request, MitsubishiMcServerProtocol.EndCodeDeviceOutOfRange, null);
            }

            byte[] bitPayload = MitsubishiMcServerProtocol.EncodeBitReadPayload(bits);
            return MitsubishiMcServerProtocol.BuildResponse(
                request, MitsubishiMcServerProtocol.EndCodeSuccess, bitPayload);
        }

        private byte[] HandleWrite(MitsubishiMcServerRequest request)
        {
            if (request.IsWordUnits)
            {
                ushort[] words = MitsubishiMcServerProtocol.DecodeWordPayload(request.Payload, request.Points);

                if (!Devices.TryWriteWords(request.DeviceCode, request.DeviceNumber, words))
                {
                    return MitsubishiMcServerProtocol.BuildResponse(
                        request, MitsubishiMcServerProtocol.EndCodeDeviceOutOfRange, null);
                }

                // A batch write responses carries no data section, only the end code.
                return MitsubishiMcServerProtocol.BuildResponse(
                    request, MitsubishiMcServerProtocol.EndCodeSuccess, null);
            }

            bool[] bits = MitsubishiMcServerProtocol.DecodeBitWritePayload(request.Payload, request.Points);

            if (!Devices.TryWriteBits(request.DeviceCode, request.DeviceNumber, bits))
            {
                return MitsubishiMcServerProtocol.BuildResponse(
                    request, MitsubishiMcServerProtocol.EndCodeDeviceOutOfRange, null);
            }

            return MitsubishiMcServerProtocol.BuildResponse(
                request, MitsubishiMcServerProtocol.EndCodeSuccess, null);
        }

        #endregion

        #region Helpers

        private static IPAddress ResolveBindAddress(string ipAddress)
        {
            IPAddress? parsed;
            if (IPAddress.TryParse(ipAddress, out parsed) && parsed != null)
            {
                return parsed;
            }

            // "localhost" and machine names are resolved through DNS.
            IPAddress[] addresses = Dns.GetHostAddresses(ipAddress);
            if (addresses.Length == 0)
            {
                throw new ArgumentException("Cannot resolve the bind address '" + ipAddress + "'.", nameof(ipAddress));
            }

            for (int i = 0; i < addresses.Length; i++)
            {
                if (addresses[i].AddressFamily == AddressFamily.InterNetwork)
                {
                    return addresses[i];
                }
            }

            return addresses[0];
        }

        private static byte[]? ReadExact(NetworkStream stream, int count)
        {
            byte[] buffer = new byte[count];
            int offset = 0;

            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0)
                {
                    return null;
                }

                offset += read;
            }

            return buffer;
        }

        private static void CloseClient(TcpClient client)
        {
            try
            {
                client.Close();
            }
            catch (ObjectDisposedException)
            {
                // Already closed.
            }
            catch (SocketException)
            {
                // Already closed by the peer.
            }
        }

        #endregion
    }
}