using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NWPLC.PlcLibServer.Keyence;

namespace NWPLC
{
    /// <summary>
    /// TCP server for Keyence KV Upper Link ASCII commands on port 8501.
    /// Its in-memory device image is shared by all connected clients.
    /// </summary>
    [Obsolete("Use NWKeyenceKVTCPServer instead.", false)]
    public sealed class KeyenceKVTCPServer : IDisposable
    {
        private const int MaxCommandLength = 1048576;
        private readonly object _sync = new object();
        private readonly List<TcpClient> _clients = new List<TcpClient>();
        private TcpListener? _listener;
        private Thread? _acceptThread;
        private volatile bool _running;
        private bool _disposed;
        private bool _runMode = true;

        public string IpAddress { get; }
        public int Port { get; }
        public KeyenceKvServerMemory Devices { get; }
        public bool IsRunning { get { return _running; } }

        public event Action<bool>? ServerStateChanged;
        public event Action<string>? ClientConnected;
        public event Action<string>? ClientDisconnected;
        public event EventHandler<KeyenceKvServerRequest>? RequestReceived;

        public KeyenceKVTCPServer(string ipAddress = "0.0.0.0", int port = 8501)
        {
            if (ipAddress == null) throw new ArgumentNullException(nameof(ipAddress));
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            IpAddress = ipAddress;
            Port = port;
            Devices = new KeyenceKvServerMemory();
        }

        public PlcResult Start()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return PlcResult.Fail("Keyence KV TCP server has been disposed.", PlcErrorCode.NotSupported);
                }
                if (_running)
                {
                    return PlcResult.Ok();
                }

                if (!IPAddress.TryParse(IpAddress, out IPAddress? bindAddress))
                {
                    return PlcResult.Fail("Invalid bind IP address: " + IpAddress, PlcErrorCode.InvalidAddress);
                }

                try
                {
                    _listener = new TcpListener(bindAddress, Port);
                    _listener.Start();
                    _running = true;
                    _acceptThread = new Thread(AcceptLoop);
                    _acceptThread.IsBackground = true;
                    _acceptThread.Name = "KeyenceKVTCPServer.Accept";
                    _acceptThread.Start();
                }
                catch (Exception ex)
                {
                    _running = false;
                    _listener = null;
                    return PlcResult.Fail("Failed to start Keyence KV TCP server: " + ex.Message, PlcErrorCode.ConnectionFailed);
                }
            }

            RaiseStateChanged(true);
            return PlcResult.Ok("Keyence KV TCP server listening on " + IpAddress + ":" + Port + ".");
        }

        public void Stop()
        {
            TcpListener? listener;
            Thread? acceptThread;
            List<TcpClient> clients;
            lock (_sync)
            {
                if (!_running && _listener == null)
                {
                    return;
                }
                _running = false;
                listener = _listener;
                _listener = null;
                acceptThread = _acceptThread;
                _acceptThread = null;
                clients = new List<TcpClient>(_clients);
                _clients.Clear();
            }

            if (listener != null) listener.Stop();
            foreach (TcpClient client in clients) client.Close();
            if (acceptThread != null && acceptThread != Thread.CurrentThread) acceptThread.Join(1000);
            RaiseStateChanged(false);
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client;
                try
                {
                    TcpListener? listener = _listener;
                    if (listener == null) break;
                    client = listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    if (!_running) break;
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                lock (_sync)
                {
                    if (!_running)
                    {
                        client.Close();
                        break;
                    }
                    _clients.Add(client);
                }

                Thread clientThread = new Thread(() => ClientLoop(client));
                clientThread.IsBackground = true;
                clientThread.Name = "KeyenceKVTCPServer.Client";
                clientThread.Start();
            }
        }

        private void ClientLoop(TcpClient client)
        {
            string remote = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
            RaiseClientConnected(remote);
            try
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    StringBuilder command = new StringBuilder();
                    while (_running)
                    {
                        int next = stream.ReadByte();
                        if (next < 0) break;
                        if (next == '\n' && command.Length == 0) continue;
                        if (next == '\r')
                        {
                            if (command.Length == 0) continue;
                            string response;
                            KeyenceKvServerRequest request;
                            lock (_sync)
                            {
                                response = KeyenceKvServerProtocol.Execute(command.ToString(), Devices, ref _runMode,
                                    remote, out request);
                            }
                            command.Clear();
                            byte[] bytes = Encoding.ASCII.GetBytes(response + KeyenceKvServerProtocol.Terminator);
                            stream.Write(bytes, 0, bytes.Length);
                            RaiseRequestReceived(request);
                            continue;
                        }
                        if (next == '\n') continue;
                        if (command.Length >= MaxCommandLength)
                        {
                            byte[] error = Encoding.ASCII.GetBytes("E1" + KeyenceKvServerProtocol.Terminator);
                            stream.Write(error, 0, error.Length);
                            command.Clear();
                            continue;
                        }
                        command.Append((char)next);
                    }
                }
            }
            catch (System.IO.IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                lock (_sync)
                {
                    _clients.Remove(client);
                }
                RaiseClientDisconnected(remote);
            }
        }

        private void RaiseStateChanged(bool running)
        {
            try { ServerStateChanged?.Invoke(running); } catch { }
        }

        private void RaiseClientConnected(string endpoint)
        {
            try { ClientConnected?.Invoke(endpoint); } catch { }
        }

        private void RaiseClientDisconnected(string endpoint)
        {
            try { ClientDisconnected?.Invoke(endpoint); } catch { }
        }

        private void RaiseRequestReceived(KeyenceKvServerRequest request)
        {
            try { RequestReceived?.Invoke(this, request); } catch { }
        }

        public void Dispose()
        {
            Stop();
            lock (_sync)
            {
                _disposed = true;
            }
        }
    }
}
