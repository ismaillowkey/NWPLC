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
    public sealed class NWIdecTcpServer : PlcClientBase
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

        /// <inheritdoc/>
        public override bool IsConnected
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

            IdecAddress parsed;
            try
            {
                parsed = IdecAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>(ex.Message);
            }

            if (parsed.BitIndex >= 0)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                ushort[] words;
                if (!Devices.TryReadWords(IdecServerArea.DataRegisterD, parsed.AddressNumber, wordCount, out words))
                {
                    return PlcResult.Fail<bool[]>("IDEC address out of range: " + address);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linear = parsed.BitIndex + i;
                    bits[i] = ((words[linear / 16] >> (linear % 16)) & 1) != 0;
                }
                return PlcResult.Ok(bits);
            }

            IdecServerArea area = MapIdecDeviceType(parsed.DeviceType, isBit: true);
            bool[] rawBits;
            if (!Devices.TryReadBits(area, parsed.AddressNumber, quantity, out rawBits))
            {
                return PlcResult.Fail<bool[]>("IDEC bit address out of range: " + address);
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

            IdecAddress parsed;
            try
            {
                parsed = IdecAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message);
            }

            if (parsed.BitIndex >= 0)
            {
                int totalBits = parsed.BitIndex + values.Length;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                ushort[] words;
                if (!Devices.TryReadWords(IdecServerArea.DataRegisterD, parsed.AddressNumber, wordCount, out words))
                {
                    return PlcResult.Fail("IDEC address out of range: " + address);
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

                if (!Devices.TryWriteWords(IdecServerArea.DataRegisterD, parsed.AddressNumber, words))
                {
                    return PlcResult.Fail("Failed to write IDEC bit-in-word: " + address);
                }
                return PlcResult.Ok();
            }

            IdecServerArea area = MapIdecDeviceType(parsed.DeviceType, isBit: true);
            if (!Devices.TryWriteBits(area, parsed.AddressNumber, values))
            {
                return PlcResult.Fail("IDEC bit address out of range: " + address);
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

            IdecAddress parsed;
            try
            {
                parsed = IdecAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>(ex.Message);
            }

            IdecServerArea area = MapIdecDeviceType(parsed.DeviceType, isBit: false);
            ushort[] words;
            if (!Devices.TryReadWords(area, parsed.AddressNumber, quantity, out words))
            {
                return PlcResult.Fail<ushort[]>("IDEC word address out of range: " + address);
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

            IdecAddress parsed;
            try
            {
                parsed = IdecAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail(ex.Message);
            }

            IdecServerArea area = MapIdecDeviceType(parsed.DeviceType, isBit: false);
            if (!Devices.TryWriteWords(area, parsed.AddressNumber, values))
            {
                return PlcResult.Fail("IDEC word address out of range: " + address);
            }
            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            return Task.FromResult(WriteWords(address, values, slaveId));
        }

        private static IdecServerArea MapIdecDeviceType(IdecDeviceType devType, bool isBit)
        {
            switch (devType)
            {
                case IdecDeviceType.Input: return IdecServerArea.InputX;
                case IdecDeviceType.Output: return IdecServerArea.OutputY;
                case IdecDeviceType.InternalRelay: return IdecServerArea.InternalRelayM;
                case IdecDeviceType.ShiftRegister: return IdecServerArea.ShiftRegisterR;
                case IdecDeviceType.TimerContact:
                case IdecDeviceType.TimerPreset:
                case IdecDeviceType.TimerCurrent:
                    if (isBit) return IdecServerArea.TimerContactT;
                    return IdecServerArea.TimerWordT;
                case IdecDeviceType.CounterContact:
                case IdecDeviceType.CounterPreset:
                case IdecDeviceType.CounterCurrent:
                    if (isBit) return IdecServerArea.CounterContactC;
                    return IdecServerArea.CounterWordC;
                default:
                    return IdecServerArea.DataRegisterD;
            }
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
            // Answer EasyBuilder Pro / HMI handshake probes (0RS, 0RE, 0RK, 0RN) before standard parsing.
            byte[]? probeResponse;
            if (IdecServerProtocol.TryHandleMaintenanceProbe(frame, 0, frame.Length, out probeResponse) && probeResponse != null)
            {
                return probeResponse;
            }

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
            // Timer ('_') and Counter ('`') N-item info read (10 hex chars per item, big-endian).
            if (request.DeviceCode == "_" || request.DeviceCode == "`")
            {
                IdecServerArea contactArea = IdecServerArea.TimerContactT;
                if (request.DeviceCode == "`")
                {
                    contactArea = IdecServerArea.CounterContactC;
                }

                ushort[] currents;
                bool[] contacts;
                if (!Devices.TryReadWords(request.Area, request.StartIndex, request.Count, out currents))
                {
                    return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
                }

                if (!Devices.TryReadBits(contactArea, request.StartIndex, request.Count, out contacts))
                {
                    return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
                }

                ushort[] presets = new ushort[currents.Length];
                return IdecServerProtocol.BuildMaintenanceReadTimerCounterInfoResponse(
                    stationText, currents, presets, contacts);
            }

            if (request.IsBitAccess)
            {
                bool[] bits;
                if (!Devices.TryReadBits(request.Area, request.StartIndex, request.Count, out bits))
                {
                    return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
                }

                char devChar = ' ';
                if (!string.IsNullOrEmpty(request.DeviceCode))
                {
                    devChar = request.DeviceCode[0];
                }

                // 1-bit lowercase commands return a single "0" or "1".
                if (devChar == 'x' || devChar == 'y' || devChar == 'm' || devChar == 'a' ||
                    devChar == 'r' || devChar == 'd' || devChar == 'e')
                {
                    string bitText = "0";
                    if (bits.Length > 0 && bits[0])
                    {
                        bitText = "1";
                    }
                    return IdecServerProtocol.BuildMaintenanceRawAck(stationText, bitText);
                }

                // N-byte packed bit areas return LSB-first hex bytes.
                if (IdecServerProtocol.IsPackedByteBitDevice(devChar))
                {
                    int byteCount = (bits.Length + 7) / 8;
                    return IdecServerProtocol.BuildMaintenanceReadPackedBitsResponse(stationText, bits, byteCount);
                }

                return IdecServerProtocol.BuildMaintenanceReadBitsResponse(stationText, bits);
            }

            ushort[] words;
            if (!Devices.TryReadWords(request.Area, request.StartIndex, request.Count, out words))
            {
                return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
            }

            // Support odd byte count word reads on D/A using the trailing two-hex count field from RawText.
            if (!string.IsNullOrEmpty(request.RawText) && request.RawText.Length >= 11)
            {
                string countHex = request.RawText.Substring(request.RawText.Length - 2, 2);
                int requestedBytes;
                if (int.TryParse(countHex, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out requestedBytes) &&
                    requestedBytes > 0 &&
                    (requestedBytes % 2) == 1)
                {
                    return IdecServerProtocol.BuildMaintenanceReadWordsByByteCountResponse(stationText, words, requestedBytes);
                }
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
                if (request.WordValues.Length > 0)
                {
                    if (!Devices.TryWriteWords(request.Area, request.StartIndex, request.WordValues))
                    {
                        return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
                    }
                }

                // Handle odd trailing high byte write for D/A (when data length mod 4 == 2).
                if (!string.IsNullOrEmpty(request.RawText) && request.RawText.Length >= 13)
                {
                    int fullWords = request.WordValues.Length;
                    string rest = request.RawText.Substring(5);
                    if (rest.Length >= 8)
                    {
                        // Locate the 4-digit or 5-digit address boundary to read the trailing hex byte.
                        for (int cand = 4; cand <= 5; cand++)
                        {
                            if (rest.Length < cand + 2)
                            {
                                continue;
                            }
                            int byteCount;
                            if (!int.TryParse(rest.Substring(cand, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out byteCount))
                            {
                                continue;
                            }
                            string data = rest.Substring(cand + 2);
                            if (data.Length == byteCount * 2 && (byteCount % 2) == 1)
                            {
                                byte highByte;
                                if (byte.TryParse(data.Substring(fullWords * 4, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out highByte))
                                {
                                    int tailAddr = request.StartIndex + fullWords;
                                    ushort[] existing;
                                    if (!Devices.TryReadWords(request.Area, tailAddr, 1, out existing))
                                    {
                                        return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
                                    }
                                    ushort merged = (ushort)((highByte << 8) | (existing[0] & 0x00FF));
                                    if (!Devices.TryWriteWords(request.Area, tailAddr, new ushort[] { merged }))
                                    {
                                        return IdecServerProtocol.BuildMaintenanceNak(stationText, RangeErrorCode);
                                    }
                                }
                                break;
                            }
                        }
                    }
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
