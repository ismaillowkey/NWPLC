using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Keyence;

namespace NWPLC
{
    /// <summary>
    /// Backward-compatible Ethernet communication client (TCP and UDP) for Keyence KV-Series PLC (KV-5000, KV-3000, KV-7000, KV-8000, KV-Nano).
    /// Implements Keyence Host Link ASCII protocol on default Port 8501.
    /// </summary>
    [Obsolete("Use NWKeyenceTcp instead.", false)]
    public class NWKeyenceEthernet : PlcClientBase
    {
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private UdpClient? _udpClient;
        private IPEndPoint? _remoteEndPoint;
        private bool _disposed;

        /// <summary>
        /// Keyence PLC IP address (Default: "192.168.0.10").
        /// </summary>
        public string IpAddress { get; set; }

        /// <summary>
        /// Keyence Host Link communication port (Default: 8501).
        /// </summary>
        public int Port { get; set; }

        /// <summary>
        /// Determines whether to use UDP mode (Default: false / TCP).
        /// </summary>
        public bool IsUdp { get; set; }

        /// <inheritdoc/>
        public override bool IsConnected
        {
            get
            {
                if (IsUdp)
                {
                    if (_udpClient != null)
                    {
                        return true;
                    }
                    return false;
                }
                else
                {
                    if (_tcpClient == null)
                    {
                        return false;
                    }
                    if (_tcpClient.Client == null)
                    {
                        return false;
                    }
                    return _tcpClient.Connected;
                }
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWKeyenceEthernet"/> (Default AutoReconnect: true, Default ByteOrder: ABCD).
        /// </summary>
        public NWKeyenceEthernet(
            string ipAddress = "192.168.0.10",
            int port = 8501,
            bool isUdp = false,
            bool autoReconnect = true)
        {
            IpAddress = ipAddress;
            Port = port;
            IsUdp = isUdp;
            AutoReconnect = autoReconnect;
            ByteOrder = EndianFormat.ABCD;
        }

        #region Connect & Disconnect

        /// <inheritdoc/>
        public override PlcResult Connect()
        {
            _ioLock.Wait();
            try
            {
                return ConnectCore();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> ConnectAsync()
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await ConnectCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult ConnectCore()
        {
            try
            {
                DisconnectCore();

                if (IsUdp)
                {
                    IPAddress? ip;
                    if (!IPAddress.TryParse(IpAddress, out ip))
                    {
                        return PlcResult.Fail("Invalid IP address: " + IpAddress, PlcErrorCode.ConnectionFailed);
                    }

                    _remoteEndPoint = new IPEndPoint(ip, Port);
                    UdpClient client = new UdpClient();
                    client.Client.ReceiveTimeout = ReceiveTimeout;
                    client.Client.SendTimeout = ReceiveTimeout;
                    client.Connect(_remoteEndPoint);

                    _udpClient = client;
                    return PlcResult.Ok();
                }
                else
                {
                    WaitReconnectCooldown();
                    TcpClient client = new TcpClient();
                    IAsyncResult ar = client.BeginConnect(IpAddress, Port, null, null);
                    bool success = ar.AsyncWaitHandle.WaitOne(ConnectTimeout);

                    if (!success)
                    {
                        client.Close();
                        return PlcResult.Fail("Connection to Keyence PLC at " + IpAddress + ":" + Port + " timed out after " + ConnectTimeout + " ms.", PlcErrorCode.ConnectionTimeout);
                    }

                    client.EndConnect(ar);
                    client.ReceiveTimeout = ReceiveTimeout;
                    client.SendTimeout = ReceiveTimeout;

                    _tcpClient = client;
                    _networkStream = client.GetStream();

                    return PlcResult.Ok();
                }
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail("Failed to connect to Keyence PLC: " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        private async Task<PlcResult> ConnectCoreAsync()
        {
            try
            {
                await DisconnectCoreAsync().ConfigureAwait(false);

                if (IsUdp)
                {
                    return ConnectCore();
                }
                else
                {
                    await WaitReconnectCooldownAsync().ConfigureAwait(false);
                    TcpClient client = new TcpClient();
                    client.ReceiveTimeout = ReceiveTimeout;
                    client.SendTimeout = ReceiveTimeout;

#if NET6_0_OR_GREATER
                    using (CancellationTokenSource cts = new CancellationTokenSource(ConnectTimeout))
                    {
                        await client.ConnectAsync(IpAddress, Port, cts.Token).ConfigureAwait(false);
                    }
#else
                    Task connectTask = client.ConnectAsync(IpAddress, Port);
                    Task completed = await Task.WhenAny(connectTask, Task.Delay(ConnectTimeout)).ConfigureAwait(false);
                    if (completed != connectTask)
                    {
                        client.Close();
                        return PlcResult.Fail("Connection to Keyence PLC at " + IpAddress + ":" + Port + " timed out after " + ConnectTimeout + " ms.", PlcErrorCode.ConnectionTimeout);
                    }
                    await connectTask.ConfigureAwait(false);
#endif
                    _tcpClient = client;
                    _networkStream = client.GetStream();

                    return PlcResult.Ok();
                }
            }
            catch (Exception ex)
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                return PlcResult.Fail("Failed to connect to Keyence PLC: " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        public override void Disconnect()
        {
            _ioLock.Wait();
            try
            {
                DisconnectCore();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult DisconnectCore()
        {
            CloseTcpTransport(ref _tcpClient, ref _networkStream);

            if (_udpClient != null)
            {
                try
                {
                    _udpClient.Close();
                }
                catch
                {
                }
                _udpClient = null;
            }

            _remoteEndPoint = null;
            return PlcResult.Ok();
        }

        private Task<PlcResult> DisconnectCoreAsync()
        {
            return Task.FromResult(DisconnectCore());
        }

        #endregion

        #region Command Pipeline

        /// <summary>
        /// Executes a raw Keyence Host Link ASCII command synchronously.
        /// </summary>
        public PlcResult<string> ExecuteCommand(string command)
        {
            if (string.IsNullOrEmpty(command))
            {
                return PlcResult.Fail<string>("Command cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            if (!command.EndsWith("\r"))
            {
                command = command + "\r";
            }

            byte[] requestBytes = Encoding.ASCII.GetBytes(command);

            _ioLock.Wait();
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = ConnectCore();
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail<string>("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                PlcResult<string> firstResult = TransmitCommand(requestBytes);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }
                if (!AutoReconnect || IsConnected)
                {
                    return firstResult;
                }

                PlcResult reconnectResult = ConnectCore();
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult.Fail<string>(
                        "Connection lost and failed to reconnect: " + reconnectResult.ErrorMessage,
                        reconnectResult.ErrorCode);
                }

                return TransmitCommand(requestBytes);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private PlcResult<string> TransmitCommand(byte[] requestBytes)
        {
            try
            {
                if (IsUdp)
                {
                    if (_udpClient == null || _remoteEndPoint == null)
                    {
                        return PlcResult.Fail<string>("UDP client is not initialized.", PlcErrorCode.NotConnected);
                    }

                    _udpClient.Send(requestBytes, requestBytes.Length);

                    IPEndPoint fromEp = new IPEndPoint(IPAddress.Any, 0);
                    byte[] responseBytes = _udpClient.Receive(ref fromEp);

                    if (responseBytes == null || responseBytes.Length == 0)
                    {
                        return PlcResult.Fail<string>("Received empty UDP response.", PlcErrorCode.ReceiveTimeout);
                    }

                    string responseStr = Encoding.ASCII.GetString(responseBytes);
                    return PlcResult<string>.Ok(responseStr);
                }
                else
                {
                    if (_networkStream == null || !IsConnected)
                    {
                        return PlcResult.Fail<string>("Client is not connected to Keyence PLC.", PlcErrorCode.NotConnected);
                    }

                    while (_networkStream.DataAvailable)
                    {
                        _networkStream.ReadByte();
                    }

                    _networkStream.Write(requestBytes, 0, requestBytes.Length);
                    _networkStream.Flush();

                    string responseStr = ReadLineFromStream(_networkStream, ReceiveTimeout);
                    return PlcResult<string>.Ok(responseStr);
                }
            }
            catch (TimeoutException tex)
            {
                DisconnectCore();
                return PlcResult.Fail<string>("Communication timeout with Keyence PLC: " + tex.Message, PlcErrorCode.ReceiveTimeout);
            }
            catch (Exception ex)
            {
                DisconnectCore();
                return PlcResult.Fail<string>("Communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        /// <summary>
        /// Executes a raw Keyence Host Link ASCII command asynchronously.
        /// </summary>
        public async Task<PlcResult<string>> ExecuteCommandAsync(string command)
        {
            if (string.IsNullOrEmpty(command))
            {
                return PlcResult.Fail<string>("Command cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            if (!command.EndsWith("\r"))
            {
                command = command + "\r";
            }

            byte[] requestBytes = Encoding.ASCII.GetBytes(command);

            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsConnected && AutoReconnect)
                {
                    PlcResult reconn = await ConnectCoreAsync().ConfigureAwait(false);
                    if (!reconn.IsSuccess)
                    {
                        return PlcResult.Fail<string>("Auto-reconnect failed: " + reconn.ErrorMessage, reconn.ErrorCode);
                    }
                }

                PlcResult<string> firstResult = await TransmitCommandAsync(requestBytes).ConfigureAwait(false);
                if (firstResult.IsSuccess)
                {
                    return firstResult;
                }
                if (!AutoReconnect || IsConnected)
                {
                    return firstResult;
                }

                PlcResult reconnectResult = await ConnectCoreAsync().ConfigureAwait(false);
                if (!reconnectResult.IsSuccess)
                {
                    return PlcResult.Fail<string>(
                        "Connection lost and failed to reconnect: " + reconnectResult.ErrorMessage,
                        reconnectResult.ErrorCode);
                }

                return await TransmitCommandAsync(requestBytes).ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<PlcResult<string>> TransmitCommandAsync(byte[] requestBytes)
        {
            try
            {
                if (IsUdp)
                {
                    if (_udpClient == null || _remoteEndPoint == null)
                    {
                        return PlcResult.Fail<string>("UDP client is not initialized.", PlcErrorCode.NotConnected);
                    }

#if NET6_0_OR_GREATER
                    await _udpClient.SendAsync(requestBytes).ConfigureAwait(false);
#else
                    await _udpClient.SendAsync(requestBytes, requestBytes.Length).ConfigureAwait(false);
#endif
                    Task<UdpReceiveResult> receiveTask = _udpClient.ReceiveAsync();
                    Task completed = await Task.WhenAny(receiveTask, Task.Delay(ReceiveTimeout)).ConfigureAwait(false);

                    if (completed != receiveTask)
                    {
                        return PlcResult.Fail<string>("UDP communication timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
                    }

                    UdpReceiveResult result = await receiveTask.ConfigureAwait(false);
                    string responseStr = Encoding.ASCII.GetString(result.Buffer);
                    return PlcResult<string>.Ok(responseStr);
                }
                else
                {
                    if (_networkStream == null || !IsConnected)
                    {
                        return PlcResult.Fail<string>("Client is not connected to Keyence PLC.", PlcErrorCode.NotConnected);
                    }

                    while (_networkStream.DataAvailable)
                    {
                        _networkStream.ReadByte();
                    }

                    await _networkStream.WriteAsync(requestBytes, 0, requestBytes.Length).ConfigureAwait(false);
                    await _networkStream.FlushAsync().ConfigureAwait(false);

                    string responseStr = await ReadLineFromStreamAsync(_networkStream, ReceiveTimeout).ConfigureAwait(false);
                    return PlcResult<string>.Ok(responseStr);
                }
            }
            catch (TimeoutException tex)
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                return PlcResult.Fail<string>("Communication timeout with Keyence PLC: " + tex.Message, PlcErrorCode.ReceiveTimeout);
            }
            catch (Exception ex)
            {
                await DisconnectCoreAsync().ConfigureAwait(false);
                return PlcResult.Fail<string>("Communication error: " + ex.Message, PlcErrorCode.CommunicationError);
            }
        }

        private static string ReadLineFromStream(NetworkStream stream, int timeoutMs)
        {
            StringBuilder sb = new StringBuilder();
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);

            while (DateTime.UtcNow < deadline)
            {
                if (stream.DataAvailable)
                {
                    int b = stream.ReadByte();
                    if (b < 0)
                    {
                        break;
                    }

                    char c = (char)b;
                    if (c == '\r' || c == '\n')
                    {
                        if (sb.Length > 0)
                        {
                            break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                else
                {
                    Thread.Sleep(5);
                }
            }

            if (sb.Length == 0)
            {
                throw new TimeoutException("No response received within " + timeoutMs + " ms.");
            }

            return sb.ToString();
        }

        private static async Task<string> ReadLineFromStreamAsync(NetworkStream stream, int timeoutMs)
        {
            StringBuilder sb = new StringBuilder();
            byte[] singleBuffer = new byte[1];
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);

            while (DateTime.UtcNow < deadline)
            {
                if (stream.DataAvailable)
                {
                    int read = await stream.ReadAsync(singleBuffer, 0, 1).ConfigureAwait(false);
                    if (read <= 0)
                    {
                        break;
                    }

                    char c = (char)singleBuffer[0];
                    if (c == '\r' || c == '\n')
                    {
                        if (sb.Length > 0)
                        {
                            break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                else
                {
                    await Task.Delay(5).ConfigureAwait(false);
                }
            }

            if (sb.Length == 0)
            {
                throw new TimeoutException("No response received within " + timeoutMs + " ms.");
            }

            return sb.ToString();
        }

        #endregion

        #region Keyence CPU Specific Operations

        /// <summary>
        /// Queries the Keyence PLC CPU model name (e.g. "KV-5000").
        /// </summary>
        public PlcResult<string> GetCpuModel()
        {
            string cmd = KeyenceHostLinkProtocol.BuildQueryModelCommand();
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<string>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<string>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            if (tokens.Data.Length > 0)
            {
                return PlcResult<string>.Ok(tokens.Data[0]);
            }

            return PlcResult.Fail<string>("Empty model response received.", PlcErrorCode.InvalidResponse);
        }

        /// <summary>
        /// Queries the Keyence PLC CPU model name asynchronously.
        /// </summary>
        public async Task<PlcResult<string>> GetCpuModelAsync()
        {
            string cmd = KeyenceHostLinkProtocol.BuildQueryModelCommand();
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<string>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<string>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            if (tokens.Data.Length > 0)
            {
                return PlcResult<string>.Ok(tokens.Data[0]);
            }

            return PlcResult.Fail<string>("Empty model response received.", PlcErrorCode.InvalidResponse);
        }

        /// <summary>
        /// Queries the current Keyence PLC operating mode (RUN or PROGRAM).
        /// </summary>
        public PlcResult<KeyencePlcMode> GetPlcMode()
        {
            string cmd = KeyenceHostLinkProtocol.BuildQueryModeCommand();
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<KeyencePlcMode>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<KeyencePlcMode>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            if (tokens.Data.Length > 0)
            {
                if (tokens.Data[0] == "1")
                {
                    return PlcResult.Ok(KeyencePlcMode.Run);
                }
                else
                {
                    return PlcResult.Ok(KeyencePlcMode.Program);
                }
            }

            return PlcResult.Fail<KeyencePlcMode>("Empty mode response received.", PlcErrorCode.InvalidResponse);
        }

        /// <summary>
        /// Queries the Keyence PLC operating mode asynchronously.
        /// </summary>
        public async Task<PlcResult<KeyencePlcMode>> GetPlcModeAsync()
        {
            string cmd = KeyenceHostLinkProtocol.BuildQueryModeCommand();
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<KeyencePlcMode>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<KeyencePlcMode>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            if (tokens.Data.Length > 0)
            {
                if (tokens.Data[0] == "1")
                {
                    return PlcResult.Ok(KeyencePlcMode.Run);
                }
                else
                {
                    return PlcResult.Ok(KeyencePlcMode.Program);
                }
            }

            return PlcResult.Fail<KeyencePlcMode>("Empty mode response received.", PlcErrorCode.InvalidResponse);
        }

        /// <summary>
        /// Changes Keyence PLC operating mode (RUN or PROGRAM).
        /// </summary>
        public PlcResult SetPlcMode(KeyencePlcMode mode)
        {
            string cmd = KeyenceHostLinkProtocol.BuildModeCommand(mode);
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Changes Keyence PLC operating mode asynchronously.
        /// </summary>
        public async Task<PlcResult> SetPlcModeAsync(KeyencePlcMode mode)
        {
            string cmd = KeyenceHostLinkProtocol.BuildModeCommand(mode);
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Turns a single relay bit ON (1) using the ST command.
        /// </summary>
        public PlcResult SetBit(string address)
        {
            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            string cmd = KeyenceHostLinkProtocol.BuildSetBitCommand(parsed);
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Turns a single relay bit ON asynchronously.
        /// </summary>
        public async Task<PlcResult> SetBitAsync(string address)
        {
            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            string cmd = KeyenceHostLinkProtocol.BuildSetBitCommand(parsed);
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Turns a single relay bit OFF (0) using the RS command.
        /// </summary>
        public PlcResult ResetBit(string address)
        {
            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            string cmd = KeyenceHostLinkProtocol.BuildResetBitCommand(parsed);
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <summary>
        /// Turns a single relay bit OFF asynchronously.
        /// </summary>
        public async Task<PlcResult> ResetBitAsync(string address)
        {
            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            string cmd = KeyenceHostLinkProtocol.BuildResetBitCommand(parsed);
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        #endregion

        #region IPlcClient Primitive Overrides (ReadBool, WriteBool, ReadWords, WriteWords)

        /// <inheritdoc/>
        public override PlcResult<bool> ReadBool(string address, byte? slaveId = null)
        {
            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.BitIndex >= 0)
            {
                PlcResult<ushort[]> wordRes = ReadWords(parsed.DeviceCode, 1, slaveId);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool isBitSet = ((wordRes.Data[0] >> parsed.BitIndex) & 1) != 0;
                return PlcResult.Ok(isBitSet);
            }

            string cmd = KeyenceHostLinkProtocol.BuildReadCommand(parsed, 1);
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<bool>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<bool>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            if (tokens.Data.Length > 0)
            {
                string valStr = tokens.Data[0];
                bool val = (valStr == "1" || valStr.Equals("true", StringComparison.OrdinalIgnoreCase));
                return PlcResult.Ok(val);
            }

            return PlcResult.Fail<bool>("Empty response received for bit read.", PlcErrorCode.InvalidResponse);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool>> ReadBoolAsync(string address, byte? slaveId = null)
        {
            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.BitIndex >= 0)
            {
                PlcResult<ushort[]> wordRes = await ReadWordsAsync(parsed.DeviceCode, 1, slaveId).ConfigureAwait(false);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool isBitSet = ((wordRes.Data[0] >> parsed.BitIndex) & 1) != 0;
                return PlcResult.Ok(isBitSet);
            }

            string cmd = KeyenceHostLinkProtocol.BuildReadCommand(parsed, 1);
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<bool>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<bool>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            if (tokens.Data.Length > 0)
            {
                string valStr = tokens.Data[0];
                bool val = (valStr == "1" || valStr.Equals("true", StringComparison.OrdinalIgnoreCase));
                return PlcResult.Ok(val);
            }

            return PlcResult.Fail<bool>("Empty response received for bit read.", PlcErrorCode.InvalidResponse);
        }

        /// <inheritdoc/>
        public override PlcResult<bool[]> ReadBool(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.BitIndex >= 0)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = ReadWords(parsed.DeviceCode, wordCount, slaveId);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    bits[i] = ((wordRes.Data[linearBit / 16] >> (linearBit % 16)) & 1) != 0;
                }
                return PlcResult.Ok(bits);
            }

            string cmd = KeyenceHostLinkProtocol.BuildReadCommand(parsed, quantity);
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            bool[] results = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                if (i < tokens.Data.Length)
                {
                    results[i] = (tokens.Data[i] == "1");
                }
                else
                {
                    results[i] = false;
                }
            }

            return PlcResult.Ok(results);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<bool[]>> ReadBoolAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<bool[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<bool[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.BitIndex >= 0)
            {
                int totalBits = parsed.BitIndex + quantity;
                ushort wordCount = (ushort)((totalBits + 15) / 16);
                PlcResult<ushort[]> wordRes = await ReadWordsAsync(parsed.DeviceCode, wordCount, slaveId).ConfigureAwait(false);
                if (!wordRes.IsSuccess)
                {
                    return PlcResult.Fail<bool[]>(wordRes.ErrorMessage, wordRes.ErrorCode);
                }

                bool[] bits = new bool[quantity];
                for (int i = 0; i < quantity; i++)
                {
                    int linearBit = parsed.BitIndex + i;
                    bits[i] = ((wordRes.Data[linearBit / 16] >> (linearBit % 16)) & 1) != 0;
                }
                return PlcResult.Ok(bits);
            }

            string cmd = KeyenceHostLinkProtocol.BuildReadCommand(parsed, quantity);
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<bool[]>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            bool[] results = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                if (i < tokens.Data.Length)
                {
                    results[i] = (tokens.Data[i] == "1");
                }
                else
                {
                    results[i] = false;
                }
            }

            return PlcResult.Ok(results);
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool value, byte? slaveId = null)
        {
            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.BitIndex >= 0)
            {
                PlcResult<ushort[]> readRes = ReadWords(parsed.DeviceCode, 1, slaveId);
                if (!readRes.IsSuccess)
                {
                    return PlcResult.Fail("Failed to read base word before bit write: " + readRes.ErrorMessage, readRes.ErrorCode);
                }

                ushort current = readRes.Data[0];
                if (value)
                {
                    current = (ushort)(current | (1 << parsed.BitIndex));
                }
                else
                {
                    current = (ushort)(current & ~(1 << parsed.BitIndex));
                }

                return WriteWords(parsed.DeviceCode, new ushort[] { current }, slaveId);
            }

            if (value)
            {
                return SetBit(address);
            }
            else
            {
                return ResetBit(address);
            }
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool value, byte? slaveId = null)
        {
            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.BitIndex >= 0)
            {
                PlcResult<ushort[]> readRes = await ReadWordsAsync(parsed.DeviceCode, 1, slaveId).ConfigureAwait(false);
                if (!readRes.IsSuccess)
                {
                    return PlcResult.Fail("Failed to read base word before bit write: " + readRes.ErrorMessage, readRes.ErrorCode);
                }

                ushort current = readRes.Data[0];
                if (value)
                {
                    current = (ushort)(current | (1 << parsed.BitIndex));
                }
                else
                {
                    current = (ushort)(current & ~(1 << parsed.BitIndex));
                }

                return await WriteWordsAsync(parsed.DeviceCode, new ushort[] { current }, slaveId).ConfigureAwait(false);
            }

            if (value)
            {
                return await SetBitAsync(address).ConfigureAwait(false);
            }
            else
            {
                return await ResetBitAsync(address).ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public override PlcResult WriteBool(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.BitIndex >= 0)
            {
                return base.WriteBool(address, values, slaveId);
            }

            string[] strValues = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                {
                    strValues[i] = "1";
                }
                else
                {
                    strValues[i] = "0";
                }
            }

            string cmd = KeyenceHostLinkProtocol.BuildWriteCommand(parsed, strValues);
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteBoolAsync(string address, bool[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            if (parsed.BitIndex >= 0)
            {
                return await base.WriteBoolAsync(address, values, slaveId).ConfigureAwait(false);
            }

            string[] strValues = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                {
                    strValues[i] = "1";
                }
                else
                {
                    strValues[i] = "0";
                }
            }

            string cmd = KeyenceHostLinkProtocol.BuildWriteCommand(parsed, strValues);
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override PlcResult<ushort[]> ReadWords(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            string cmd = KeyenceHostLinkProtocol.BuildReadCommand(parsed, quantity, GetDefaultWordFormat(parsed));
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            ushort[] results = new ushort[quantity];
            for (int i = 0; i < quantity; i++)
            {
                if (i < tokens.Data.Length)
                {
                    ushort val;
                    if (ushort.TryParse(tokens.Data[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                    {
                        results[i] = val;
                    }
                    else
                    {
                        return PlcResult.Fail<ushort[]>("Failed to parse Keyence unsigned word token: " + tokens.Data[i]);
                    }
                }
            }

            return PlcResult.Ok(results);
        }

        /// <inheritdoc/>
        public override async Task<PlcResult<ushort[]>> ReadWordsAsync(string address, ushort quantity, byte? slaveId = null)
        {
            if (quantity == 0)
            {
                return PlcResult.Fail<ushort[]>("Quantity must be greater than 0.", PlcErrorCode.InvalidQuantity);
            }

            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<ushort[]>("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            string cmd = KeyenceHostLinkProtocol.BuildReadCommand(parsed, quantity, GetDefaultWordFormat(parsed));
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail<ushort[]>(tokens.ErrorMessage, tokens.ErrorCode);
            }

            ushort[] results = new ushort[quantity];
            for (int i = 0; i < quantity; i++)
            {
                if (i < tokens.Data.Length)
                {
                    ushort val;
                    if (ushort.TryParse(tokens.Data[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                    {
                        results[i] = val;
                    }
                    else
                    {
                        return PlcResult.Fail<ushort[]>("Failed to parse Keyence unsigned word token: " + tokens.Data[i]);
                    }
                }
            }

            return PlcResult.Ok(results);
        }

        /// <inheritdoc/>
        public override PlcResult WriteWords(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            string[] strValues = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                strValues[i] = values[i].ToString(CultureInfo.InvariantCulture);
            }

            string cmd = KeyenceHostLinkProtocol.BuildWriteCommand(parsed, strValues, GetDefaultWordFormat(parsed));
            PlcResult<string> rawRes = ExecuteCommand(cmd);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        /// <inheritdoc/>
        public override async Task<PlcResult> WriteWordsAsync(string address, ushort[] values, byte? slaveId = null)
        {
            if (values == null || values.Length == 0)
            {
                return PlcResult.Fail("Values array cannot be null or empty.", PlcErrorCode.InvalidValue);
            }

            KeyenceAddress parsed;
            try
            {
                parsed = KeyenceAddress.Parse(address);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail("Invalid address: " + ex.Message, PlcErrorCode.InvalidAddress);
            }

            string[] strValues = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                strValues[i] = values[i].ToString(CultureInfo.InvariantCulture);
            }

            string cmd = KeyenceHostLinkProtocol.BuildWriteCommand(parsed, strValues, GetDefaultWordFormat(parsed));
            PlcResult<string> rawRes = await ExecuteCommandAsync(cmd).ConfigureAwait(false);
            if (!rawRes.IsSuccess)
            {
                return PlcResult.Fail(rawRes.ErrorMessage, rawRes.ErrorCode);
            }

            PlcResult<string[]> tokens = KeyenceHostLinkProtocol.ParseResponse(rawRes.Data);
            if (!tokens.IsSuccess)
            {
                return PlcResult.Fail(tokens.ErrorMessage, tokens.ErrorCode);
            }

            return PlcResult.Ok();
        }

        #endregion

        private static KeyenceDataFormat GetDefaultWordFormat(KeyenceAddress parsed)
        {
            if (parsed.DeviceType == KeyenceDeviceType.TC ||
                parsed.DeviceType == KeyenceDeviceType.TS ||
                parsed.DeviceType == KeyenceDeviceType.CC ||
                parsed.DeviceType == KeyenceDeviceType.CS)
            {
                // Keyence Host Link timer/counter current and preset values use 32-bit (.D) format.
                return KeyenceDataFormat.DWordSigned;
            }

            return KeyenceDataFormat.WordUnsigned;
        }

        /// <inheritdoc/>
        public override void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Disconnect();
            _ioLock.Dispose();
            _disposed = true;
        }
    }

    /// <summary>
    /// Keyence KV-Series PLC communication client using Host Link protocol over TCP (Default Port: 8501).
    /// Supports KV-5000/3000/7000/8000/Nano.
    /// </summary>
#pragma warning disable CS0618
    public class NWKeyenceTcp : NWKeyenceEthernet
#pragma warning restore CS0618
    {
        /// <summary>
        /// Initializes a new instance of <see cref="NWKeyenceTcp"/>.
        /// </summary>
        public NWKeyenceTcp(string ipAddress = "192.168.0.10", int port = 8501, bool autoReconnect = true)
            : base(ipAddress, port, isUdp: false, autoReconnect: autoReconnect)
        {
        }
    }

    /// <summary>
    /// Keyence KV-Series PLC communication client using Host Link protocol over UDP (Default Port: 8501).
    /// Supports KV-5000/3000/7000/8000/Nano.
    /// </summary>
#pragma warning disable CS0618
    public class NWKeyenceUdp : NWKeyenceEthernet
#pragma warning restore CS0618
    {
        /// <summary>
        /// Initializes a new instance of <see cref="NWKeyenceUdp"/>.
        /// </summary>
        public NWKeyenceUdp(string ipAddress = "192.168.0.10", int port = 8501, bool autoReconnect = true)
            : base(ipAddress, port, isUdp: true, autoReconnect: autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias class for <see cref="NWKeyenceTcp"/>.
    /// </summary>
    [Obsolete("Use NWKeyenceTcp instead.", false)]
#pragma warning disable CS0618
    public class KeyenceEthernet : NWKeyenceEthernet
#pragma warning restore CS0618
    {
        /// <summary>
        /// Initializes a new instance of <see cref="KeyenceEthernet"/>.
        /// </summary>
        public KeyenceEthernet(string ipAddress = "192.168.0.10", int port = 8501, bool isUdp = false, bool autoReconnect = true)
            : base(ipAddress, port, isUdp, autoReconnect)
        {
        }
    }
}
