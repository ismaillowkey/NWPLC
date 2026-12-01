using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Idec;
using NWPLC.PlcLibServer.Idec;

namespace NWPLC
{
    /// <summary>
    /// TCP <b>server</b> (slave side) that emulates an IDEC PLC (FC6A / MicroSmart / Micro).
    /// It answers the same requests that <see cref="NWIdecFC6ATcp"/> and its siblings send,
    /// which makes it usable as a PLC simulator, an integration-test double, or a gateway endpoint.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This type is deliberately <b>outside</b> <see cref="IPlcClient"/>: it is not a client,
    /// it never connects anywhere, and it only listens. Device values are kept in an
    /// in-memory image exposed through <see cref="Devices"/>.
    /// </para>
    /// <para>
    /// The IDEC client selects its wire protocol from the TCP port, so this server follows the
    /// same rule: <see cref="Port"/> 502 speaks Modbus TCP, every other port speaks
    /// IDEC Maintenance / Computer Link ASCII (the real PLC uses 2101).
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// NWIdecTcpServer server = new NWIdecTcpServer("127.0.0.1", 2101);
    ///
    /// PlcResult startResult = server.Start();
    /// if (!startResult.IsSuccess)
    /// {
    ///     Console.WriteLine(startResult.ErrorMessage);
    ///     return;
    /// }
    ///
    /// // Seed D100 = 1234 so a client can read it back.
    /// server.Devices.TryWriteWords(IdecServerArea.DataRegisterD, 100, new ushort[] { 1234 });
    ///
    /// server.Stop();
    /// server.Dispose();
    /// </code>
    /// </example>
    public sealed class NWIdecTcpServer : IDisposable
    {
        private const string RangeErrorCode = "06";
        private const int MaxMaintenanceFrameLength = 2048;

        private readonly object _syncLock = new object();
        private readonly List<TcpClient> _clients = new List<TcpClient>();

        private TcpListener? _listener;
        private Thread? _acceptThread;
        private volatile bool _running;
        private bool _disposed;

        /// <summary>
        /// IP address the server binds to (Default: "0.0.0.0" = every local interface).
        /// </summary>
        public string IpAddress { get; }

        /// <summary>
        /// TCP port the server listens on (Default: 2101, the IDEC Maintenance port).
        /// </summary>
        public int Port { get; }

        /// <summary>
        /// Wire protocol served on <see cref="Port"/>. Fixed at construction time by the same
        /// rule the IDEC client uses: 502 = Modbus TCP, anything else = Maintenance ASCII.
        /// </summary>
        public IdecServerTransport Transport { get; }

        /// <summary>
        /// Device memory image served to every connected client.
        /// Use it to preload values before a client connects or to inspect values after a write.
        /// </summary>
        public IdecServerDeviceMemory Devices { get; }

        /// <summary>
        /// Raised for every request that arrives, before the response is written back.
        /// Useful for logging or protocol tracing.
        /// </summary>
        public event EventHandler<IdecServerRequest>? RequestReceived;

        /// <summary>
        /// True while the listener is accepting connections.
        /// </summary>
        public bool IsRunning
        {
            get { return _running; }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWIdecTcpServer"/>.
        /// </summary>
        /// <param name="ipAddress">Local IP address to bind. Use "0.0.0.0" to bind all interfaces.</param>
        /// <param name="port">TCP port to listen on. Default 2101 (Maintenance ASCII); use 502 for Modbus TCP.</param>
        public NWIdecTcpServer(string ipAddress = "0.0.0.0", int port = 2101)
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

            // Same rule the IDEC client uses to pick its codec.
            if (port == 502)
            {
                Transport = IdecServerTransport.ModbusTcp;
            }
            else
            {
                Transport = IdecServerTransport.MaintenanceAscii;
            }

            Devices = new IdecServerDeviceMemory();
            _running = false;
        }

        #region Start / Stop

        /// <summary>
        /// Starts listening for IDEC connections.
        /// Returns a failed <see cref="PlcResult"/> when the port is already in use or the
        /// address cannot be bound; it never throws for those conditions.
        /// </summary>
        public PlcResult Start()
        {
            lock (_syncLock)
            {
                if (_disposed)
                {
                    return PlcResult.Fail("Server has already been disposed.", -211);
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
                    acceptThread.Name = "NWIdecTcpServer.Accept";
                    _acceptThread = acceptThread;
                    acceptThread.Start();

                    return PlcResult.Ok();
                }
                catch (SocketException ex)
                {
                    _listener = null;
                    _running = false;
                    return PlcResult.Fail(
                        "Failed to listen on " + IpAddress + ":" + Port + " - " + ex.Message, -212);
                }
                catch (Exception ex)
                {
                    _listener = null;
                    _running = false;
                    return PlcResult.Fail(
                        "Failed to start the IDEC server: " + ex.Message, -213);
                }
            }
        }

        /// <summary>
        /// Stops the listener and closes every open client connection.
        /// </summary>
        public void Stop()
        {
            TcpListener? listenerToStop;
            Thread? acceptThreadToStop;
            TcpClient[] clientsToClose;

            lock (_syncLock)
            {
                if (!_running && _listener == null)
                {
                    return;
                }

                _running = false;
                listenerToStop = _listener;
                acceptThreadToStop = _acceptThread;
                _listener = null;
                _acceptThread = null;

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

            for (int i = 0; i < clientsToClose.Length; i++)
            {
                CloseClient(clientsToClose[i]);
            }

            // Wait for the accept loop to unwind so a following Start() cannot race with it.
            if (acceptThreadToStop != null)
            {
                if (acceptThreadToStop.IsAlive)
                {
                    acceptThreadToStop.Join(2000);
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

        /// <summary>
        /// Stops the listener and releases the device memory.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Stop();
            _disposed = true;
        }

        #endregion

        #region Connection handling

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
                clientThread.Name = "NWIdecTcpServer.Client";
                clientThread.Start(client);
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
                client.ReceiveTimeout = 10000;
                client.SendTimeout = 10000;

                NetworkStream stream = client.GetStream();

                while (_running)
                {
                    byte[]? frame;

                    if (Transport == IdecServerTransport.ModbusTcp)
                    {
                        frame = ReadModbusFrame(stream);
                    }
                    else
                    {
                        frame = ReadMaintenanceFrame(stream);
                    }

                    if (frame == null)
                    {
                        break;
                    }

                    byte[] response;
                    if (Transport == IdecServerTransport.ModbusTcp)
                    {
                        response = ProcessModbusFrame(frame);
                    }
                    else
                    {
                        response = ProcessMaintenanceFrame(frame);
                    }

                    // The IDEC client reads the answer with a single Read(), so the whole
                    // response has to leave in one write.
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

        #endregion

        #region Request processing

        private byte[] ProcessModbusFrame(byte[] frame)
        {
            IdecServerRequest? request;
            byte exceptionCode;
            string errorMessage;

            bool parsed = IdecServerProtocol.TryParseModbusRequest(
                frame, 0, frame.Length, out request, out exceptionCode, out errorMessage);

            if (!parsed || request == null)
            {
                return IdecServerProtocol.BuildModbusExceptionResponse(frame, exceptionCode);
            }

            RaiseRequestReceived(request);

            if (request.IsRead)
            {
                return HandleModbusRead(frame, request);
            }

            return HandleModbusWrite(frame, request);
        }

        private byte[] HandleModbusRead(byte[] frame, IdecServerRequest request)
        {
            if (request.IsBitAccess)
            {
                bool[] bits;
                if (!Devices.TryReadBits(request.Area, request.StartIndex, request.Count, out bits))
                {
                    return IdecServerProtocol.BuildModbusExceptionResponse(
                        frame, IdecServerProtocol.ExceptionIllegalDataAddress);
                }

                return IdecServerProtocol.BuildModbusReadBitsResponse(frame, bits);
            }

            ushort[] words;
            if (!Devices.TryReadWords(request.Area, request.StartIndex, request.Count, out words))
            {
                return IdecServerProtocol.BuildModbusExceptionResponse(
                    frame, IdecServerProtocol.ExceptionIllegalDataAddress);
            }

            return IdecServerProtocol.BuildModbusReadWordsResponse(frame, words);
        }

        private byte[] HandleModbusWrite(byte[] frame, IdecServerRequest request)
        {
            if (request.IsBitAccess)
            {
                if (!Devices.TryWriteBits(request.Area, request.StartIndex, request.BitValues))
                {
                    return IdecServerProtocol.BuildModbusExceptionResponse(
                        frame, IdecServerProtocol.ExceptionIllegalDataAddress);
                }
            }
            else
            {
                if (!Devices.TryWriteWords(request.Area, request.StartIndex, request.WordValues))
                {
                    return IdecServerProtocol.BuildModbusExceptionResponse(
                        frame, IdecServerProtocol.ExceptionIllegalDataAddress);
                }
            }

            // FC 05, 06, 0F and 10 are acknowledged by echoing the request header.
            return IdecServerProtocol.BuildModbusWriteEcho(frame);
        }

        private byte[] ProcessMaintenanceFrame(byte[] frame)
        {
            string stationText = ReadMaintenanceStation(frame);

            IdecServerRequest? request;
            string errorCode;
            string errorMessage;

            bool parsed = IdecServerProtocol.TryParseMaintenanceRequest(
                frame, 0, frame.Length, out request, out errorCode, out errorMessage);

            if (!parsed || request == null)
            {
                return IdecServerProtocol.BuildMaintenanceNak(stationText, errorCode);
            }

            RaiseRequestReceived(request);

            if (request.IsRead)
            {
                return HandleMaintenanceRead(stationText, request);
            }

            return HandleMaintenanceWrite(stationText, request);
        }

        private byte[] HandleMaintenanceRead(string stationText, IdecServerRequest request)
        {
            if (request.IsBitAccess)
            {
                bool[] bits;
                if (!Devices.TryReadBits(request.Area, request.StartIndex, request.Count, out bits))
                {
                    return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
                }

                return IdecServerProtocol.BuildMaintenanceReadBitsResponse(stationText, bits);
            }

            ushort[] words;
            if (!Devices.TryReadWords(request.Area, request.StartIndex, request.Count, out words))
            {
                return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
            }

            return IdecServerProtocol.BuildMaintenanceReadWordsResponse(stationText, words);
        }

        private byte[] HandleMaintenanceWrite(string stationText, IdecServerRequest request)
        {
            if (request.IsBitAccess)
            {
                if (!Devices.TryWriteBits(request.Area, request.StartIndex, request.BitValues))
                {
                    return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
                }
            }
            else
            {
                if (!Devices.TryWriteWords(request.Area, request.StartIndex, request.WordValues))
                {
                    return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
                }
            }

            return IdecServerProtocol.BuildMaintenanceWriteResponse(stationText);
        }

        private void RaiseRequestReceived(IdecServerRequest request)
        {
            EventHandler<IdecServerRequest>? handler = RequestReceived;
            if (handler == null)
            {
                return;
            }

            try
            {
                handler(this, request);
            }
            catch (Exception)
            {
                // A subscriber fault must never break the protocol conversation.
            }
        }

        #endregion

        #region Framing

        /// <summary>
        /// Reads one complete Modbus TCP frame: 7 byte MBAP header, then the declared body.
        /// </summary>
        private static byte[]? ReadModbusFrame(NetworkStream stream)
        {
            byte[]? header = ReadExact(stream, 7);
            if (header == null)
            {
                return null;
            }

            int declaredLength = (header[4] << 8) | header[5];

            // The length field counts the unit id plus the PDU, so the body after the
            // header is length - 1 bytes.
            int bodyLength = declaredLength - 1;
            if (bodyLength < 1)
            {
                return null;
            }

            byte[]? body = ReadExact(stream, bodyLength);
            if (body == null)
            {
                return null;
            }

            byte[] frame = new byte[header.Length + body.Length];
            Array.Copy(header, 0, frame, 0, header.Length);
            Array.Copy(body, 0, frame, header.Length, body.Length);
            return frame;
        }

        /// <summary>
        /// Reads one complete Maintenance ASCII frame, which starts with ENQ and ends with CR.
        /// </summary>
        private static byte[]? ReadMaintenanceFrame(NetworkStream stream)
        {
            List<byte> buffer = new List<byte>(64);

            while (buffer.Count < MaxMaintenanceFrameLength)
            {
                int value = stream.ReadByte();
                if (value < 0)
                {
                    return null;
                }

                buffer.Add((byte)value);

                if (value == IdecServerProtocol.Cr)
                {
                    return buffer.ToArray();
                }
            }

            return null;
        }

        /// <summary>
        /// Extracts the two character station field of a Maintenance frame for the NAK reply.
        /// </summary>
        private static string ReadMaintenanceStation(byte[] frame)
        {
            if (frame == null || frame.Length < 3)
            {
                return "FF";
            }

            return Encoding.ASCII.GetString(frame, 1, 2);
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
