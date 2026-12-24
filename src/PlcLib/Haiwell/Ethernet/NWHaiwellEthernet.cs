using System;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Haiwell;

namespace NWPLC
{

    /// <summary>
    /// Ethernet communication client (TCP and UDP) for Haiwell PLC (Cloud, AT, BT, HT, FT Series).
    /// </summary>
    public class NWHaiwellEthernet : NWHaiwellBase
    {
        private TcpClient? _tcpClient;
        private NetworkStream? _networkStream;
        private UdpClient? _udpClient;
        private IPEndPoint? _remoteEndPoint;

        /// <summary>
        /// Haiwell PLC IP address (Default: "192.168.1.111").
        /// </summary>
        public string IpAddress { get; set; }

        /// <summary>
        /// Ethernet communication port (Default: 502).
        /// </summary>
        public int Port { get; set; }

        /// <summary>
        /// Indicates whether UDP mode is used (Default: false / TCP).
        /// </summary>
        public bool IsUdp { get; set; }

        /// <inheritdoc/>
        public override HaiwellTransportType TransportType
        {
            get
            {
                if (IsUdp)
                {
                    return HaiwellTransportType.Udp;
                }
                else
                {
                    return HaiwellTransportType.Tcp;
                }
            }
        }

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
        /// Initializes a new instance of <see cref="NWHaiwellEthernet"/>.
        /// </summary>
        public NWHaiwellEthernet(
            string ipAddress = "192.168.1.111",
            int port = 502,
            byte stationId = 1,
            bool isUdp = false,
            bool autoReconnect = true)
        {
            IpAddress = ipAddress;
            Port = port;
            SlaveId = stationId;
            IsUdp = isUdp;
            AutoReconnect = autoReconnect;
        }

        /// <inheritdoc/>
        protected override PlcResult ConnectCore()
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
                        return PlcResult.Fail("Connection to Haiwell PLC at " + IpAddress + ":" + Port + " timed out after " + ConnectTimeout + " ms.", PlcErrorCode.ConnectionTimeout);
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
                return PlcResult.Fail("Failed to connect to Haiwell PLC at " + IpAddress + ":" + Port + ": " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        protected override async Task<PlcResult> ConnectCoreAsync()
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
                        return PlcResult.Fail("Connection to Haiwell PLC at " + IpAddress + ":" + Port + " timed out after " + ConnectTimeout + " ms.", PlcErrorCode.ConnectionTimeout);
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
                return PlcResult.Fail("Failed to connect to Haiwell PLC at " + IpAddress + ":" + Port + ": " + ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        /// <inheritdoc/>
        protected override PlcResult DisconnectCore()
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

        /// <inheritdoc/>
        protected override Task<PlcResult> DisconnectCoreAsync()
        {
            return Task.FromResult(DisconnectCore());
        }

        /// <inheritdoc/>
        protected override PlcResult<byte[]> SendAndReceive(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode)
        {
            if (IsUdp)
            {
                if (_udpClient == null || _remoteEndPoint == null)
                {
                    return PlcResult.Fail<byte[]>("UDP client is not initialized.", PlcErrorCode.NotConnected);
                }

                try
                {
                    _udpClient.Send(requestFrame, requestFrame.Length);

                    IPEndPoint fromEp = new IPEndPoint(IPAddress.Any, 0);
                    byte[] responseBytes = _udpClient.Receive(ref fromEp);

                    if (responseBytes == null || responseBytes.Length == 0)
                    {
                        return PlcResult.Fail<byte[]>("Received empty UDP response.", PlcErrorCode.ReceiveTimeout);
                    }

                    return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.Udp, responseBytes, responseBytes.Length, transactionId, stationId, expectedFunctionCode);
                }
                catch (SocketException sex)
                {
                    if (sex.SocketErrorCode == SocketError.TimedOut)
                    {
                        return PlcResult.Fail<byte[]>("UDP communication timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
                    }
                    DisconnectCore();
                    return PlcResult.Fail<byte[]>("Socket error: " + sex.Message, (int)sex.SocketErrorCode);
                }
                catch (Exception ex)
                {
                    DisconnectCore();
                    return PlcResult.Fail<byte[]>("UDP communication error: " + ex.Message, PlcErrorCode.CommunicationError);
                }
            }
            else
            {
                if (_networkStream == null || !IsConnected)
                {
                    return PlcResult.Fail<byte[]>("Client is not connected to Haiwell PLC.", PlcErrorCode.NotConnected);
                }

                try
                {
                    while (_networkStream.DataAvailable)
                    {
                        _networkStream.ReadByte();
                    }

                    _networkStream.Write(requestFrame, 0, requestFrame.Length);
                    _networkStream.Flush();

                    byte[] headerBuffer = new byte[7];
                    int headerRead = ReadExactBytes(_networkStream, headerBuffer, 0, 7);
                    if (headerRead < 7)
                    {
                        DisconnectCore();
                        return PlcResult.Fail<byte[]>("Failed to read MBAP header from Haiwell PLC. Connection dropped.", PlcErrorCode.ConnectionLost);
                    }

                    ushort mbapLength = (ushort)((headerBuffer[4] << 8) | headerBuffer[5]);
                    if (mbapLength <= 1)
                    {
                        return PlcResult.Fail<byte[]>("Invalid MBAP length reported: " + mbapLength, PlcErrorCode.InvalidResponse);
                    }

                    int remainingPduLength = mbapLength - 1;
                    byte[] fullBuffer = new byte[7 + remainingPduLength];
                    Array.Copy(headerBuffer, 0, fullBuffer, 0, 7);

                    int pduRead = ReadExactBytes(_networkStream, fullBuffer, 7, remainingPduLength);
                    if (pduRead < remainingPduLength)
                    {
                        DisconnectCore();
                        return PlcResult.Fail<byte[]>("Truncated PDU received from Haiwell PLC.", PlcErrorCode.ConnectionLost);
                    }

                    return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.Tcp, fullBuffer, fullBuffer.Length, transactionId, stationId, expectedFunctionCode);
                }
                catch (Exception ex)
                {
                    DisconnectCore();
                    return PlcResult.Fail<byte[]>("Communication error: " + ex.Message, PlcErrorCode.CommunicationError);
                }
            }
        }

        /// <inheritdoc/>
        protected override async Task<PlcResult<byte[]>> SendAndReceiveAsync(byte[] requestFrame, ushort transactionId, byte stationId, byte expectedFunctionCode)
        {
            if (IsUdp)
            {
                if (_udpClient == null || _remoteEndPoint == null)
                {
                    return PlcResult.Fail<byte[]>("UDP client is not initialized.", PlcErrorCode.NotConnected);
                }

                try
                {
#if NET6_0_OR_GREATER
                    await _udpClient.SendAsync(requestFrame).ConfigureAwait(false);
#else
                    await _udpClient.SendAsync(requestFrame, requestFrame.Length).ConfigureAwait(false);
#endif
                    Task<UdpReceiveResult> receiveTask = _udpClient.ReceiveAsync();
                    Task completed = await Task.WhenAny(receiveTask, Task.Delay(ReceiveTimeout)).ConfigureAwait(false);

                    if (completed != receiveTask)
                    {
                        return PlcResult.Fail<byte[]>("UDP communication timed out after " + ReceiveTimeout + " ms.", PlcErrorCode.ReceiveTimeout);
                    }

                    UdpReceiveResult result = await receiveTask.ConfigureAwait(false);
                    byte[] responseBytes = result.Buffer;

                    if (responseBytes == null || responseBytes.Length == 0)
                    {
                        return PlcResult.Fail<byte[]>("Received empty UDP response.", PlcErrorCode.ReceiveTimeout);
                    }

                    return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.Udp, responseBytes, responseBytes.Length, transactionId, stationId, expectedFunctionCode);
                }
                catch (Exception ex)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                    return PlcResult.Fail<byte[]>("UDP communication error: " + ex.Message, PlcErrorCode.CommunicationError);
                }
            }
            else
            {
                if (_networkStream == null || !IsConnected)
                {
                    return PlcResult.Fail<byte[]>("Client is not connected to Haiwell PLC.", PlcErrorCode.NotConnected);
                }

                try
                {
                    while (_networkStream.DataAvailable)
                    {
                        _networkStream.ReadByte();
                    }

                    await _networkStream.WriteAsync(requestFrame, 0, requestFrame.Length).ConfigureAwait(false);
                    await _networkStream.FlushAsync().ConfigureAwait(false);

                    byte[] headerBuffer = new byte[7];
                    int headerRead = await ReadExactBytesAsync(_networkStream, headerBuffer, 0, 7).ConfigureAwait(false);
                    if (headerRead < 7)
                    {
                        await DisconnectCoreAsync().ConfigureAwait(false);
                        return PlcResult.Fail<byte[]>("Failed to read MBAP header from Haiwell PLC. Connection dropped.", PlcErrorCode.ConnectionLost);
                    }

                    ushort mbapLength = (ushort)((headerBuffer[4] << 8) | headerBuffer[5]);
                    if (mbapLength <= 1)
                    {
                        return PlcResult.Fail<byte[]>("Invalid MBAP length reported: " + mbapLength, PlcErrorCode.InvalidResponse);
                    }

                    int remainingPduLength = mbapLength - 1;
                    byte[] fullBuffer = new byte[7 + remainingPduLength];
                    Array.Copy(headerBuffer, 0, fullBuffer, 0, 7);

                    int pduRead = await ReadExactBytesAsync(_networkStream, fullBuffer, 7, remainingPduLength).ConfigureAwait(false);
                    if (pduRead < remainingPduLength)
                    {
                        await DisconnectCoreAsync().ConfigureAwait(false);
                        return PlcResult.Fail<byte[]>("Truncated PDU received from Haiwell PLC.", PlcErrorCode.ConnectionLost);
                    }

                    return HaiwellModbusProtocol.ExtractPdu(HaiwellTransportType.Tcp, fullBuffer, fullBuffer.Length, transactionId, stationId, expectedFunctionCode);
                }
                catch (Exception ex)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                    return PlcResult.Fail<byte[]>("Communication error: " + ex.Message, PlcErrorCode.CommunicationError);
                }
            }
        }

        private static int ReadExactBytes(NetworkStream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0)
                {
                    break;
                }
                total += read;
            }
            return total;
        }

        private static async Task<int> ReadExactBytesAsync(NetworkStream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = await stream.ReadAsync(buffer, offset + total, count - total).ConfigureAwait(false);
                if (read <= 0)
                {
                    break;
                }
                total += read;
            }
            return total;
        }
    }

    /// <summary>
    /// Haiwell PLC communication client using Modbus TCP over Ethernet (Default Port: 502).
    /// </summary>
    public class NWHaiwellTcp : NWHaiwellEthernet
    {
        /// <summary>
        /// Initializes a new instance of <see cref="NWHaiwellTcp"/>.
        /// </summary>
        public NWHaiwellTcp(string ipAddress = "192.168.1.111", int port = 502, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, isUdp: false, autoReconnect: autoReconnect)
        {
        }
    }

    /// <summary>
    /// Haiwell PLC communication client using Modbus UDP over Ethernet (Default Port: 502).
    /// </summary>
    public class NWHaiwellUdp : NWHaiwellEthernet
    {
        /// <summary>
        /// Initializes a new instance of <see cref="NWHaiwellUdp"/>.
        /// </summary>
        public NWHaiwellUdp(string ipAddress = "192.168.1.111", int port = 502, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, isUdp: true, autoReconnect: autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWHaiwellTcp"/>.
    /// </summary>
    [Obsolete("Use NWHaiwellTcp instead.", false)]
    public class HaiwellTcp : NWHaiwellTcp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="HaiwellTcp"/>.
        /// </summary>
        public HaiwellTcp(string ipAddress = "192.168.1.111", int port = 502, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWHaiwellUdp"/>.
    /// </summary>
    [Obsolete("Use NWHaiwellUdp instead.", false)]
    public class HaiwellUdp : NWHaiwellUdp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="HaiwellUdp"/>.
        /// </summary>
        public HaiwellUdp(string ipAddress = "192.168.1.111", int port = 502, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

}
