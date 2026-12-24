using System;
using NWPLC.PlcLibServer.Keyence;

namespace NWPLC
{
    /// <summary>Keyence KV TCP server with a consistent public name.</summary>
    public sealed class NWKeyenceKVTCPServer : IDisposable
    {
        private readonly KeyenceKVTCPServer _server;

        public NWKeyenceKVTCPServer(string ipAddress = "0.0.0.0", int port = 8501)
        {
            _server = new KeyenceKVTCPServer(ipAddress, port);
        }

        /// <summary>Underlying server for existing integrations.</summary>
        public KeyenceKVTCPServer InnerServer { get { return _server; } }
        public string IpAddress { get { return _server.IpAddress; } }
        public int Port { get { return _server.Port; } }
        public KeyenceKvServerMemory Devices { get { return _server.Devices; } }
        public bool IsRunning { get { return _server.IsRunning; } }

        public event Action<bool>? ServerStateChanged
        {
            add { _server.ServerStateChanged += value; }
            remove { _server.ServerStateChanged -= value; }
        }
        public event Action<string>? ClientConnected
        {
            add { _server.ClientConnected += value; }
            remove { _server.ClientConnected -= value; }
        }
        public event Action<string>? ClientDisconnected
        {
            add { _server.ClientDisconnected += value; }
            remove { _server.ClientDisconnected -= value; }
        }
        public event EventHandler<KeyenceKvServerRequest>? RequestReceived
        {
            add { _server.RequestReceived += value; }
            remove { _server.RequestReceived -= value; }
        }

        public PlcResult Start() { return _server.Start(); }
        public void Stop() { _server.Stop(); }
        public void Dispose() { _server.Dispose(); }
    }
}
