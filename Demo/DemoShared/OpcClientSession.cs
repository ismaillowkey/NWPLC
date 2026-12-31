using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace NWPLC.DemoShared
{
    internal sealed class OpcClientSession
    {
        public const string UaKey = "OPC UA Client";
        public const string DaKey = "OPC DA Client";
        public bool IsUa { get; }
        public string AddressLabel => IsUa ? "NodeId" : "Item ID";
        public bool UsesSubscription => IsUa && Connection?.Subscribe == true;
        public bool IsConnected => client?.IsConnected == true;
        public string Status { get; private set; } = "Disconnected";
        public List<OpcTagValue> Tags { get; } = new List<OpcTagValue>();
        private readonly Dictionary<string, string> displayNames = new Dictionary<string, string>(StringComparer.Ordinal);
        public event Action? Changed;

        private NWOpcClientBase? client;
        private bool reading;
        private bool closed;
        private bool connecting;
        public OpcUaConnection? Connection { get; set; }

        public OpcClientSession(string key)
        {
            IsUa = key == UaKey;
        }

        public void Report(string message)
        {
            if (closed)
                return;
            Status = message;
            Changed?.Invoke();
        }

        public async Task<string[]> ScanAsync()
        {
            if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
            {
                Report("OPC DA requires Windows.");
                return Array.Empty<string>();
            }
            try
            {
                Report("Scanning local servers...");
                var servers = await Task.Run(NWOpcDaClient.DiscoverLocalServers);
                Report(servers.Length + " servers found");
                return servers;
            }
            catch (Exception ex)
            {
                Report(ex.Message);
                return Array.Empty<string>();
            }
        }

        public async Task<bool> ConnectAsync(string target)
        {
            if (closed || connecting || IsConnected)
                return false;

            connecting = true;
            try
            {
                if (client != null)
                {
                    await DisconnectAsync();
                    if (closed)
                        return false;
                }

                target = target.Trim();
                if (IsUa)
                {
                    if (Connection == null || Connection.Endpoint.Url != target)
                    {
                        Report("Select an endpoint in Discover Server.");
                        return false;
                    }
                    client = Connection.CreateClient();
                }
                else
                {
                    if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
                    {
                        Report("OPC DA requires Windows.");
                        return false;
                    }
                    client = new NWOpcDaClient(target);
                }

                var current = client;
                Report("Connecting...");
                var result = await current.ConnectAsync();
                if (current != client)
                    return false;
                if (!result.IsSuccess)
                {
                    client = null;
                    if (current is NWOpcUaClient ua && ua.UntrustedServerThumbprint != null)
                        Report("Open Discover Server and verify the server certificate before trusting it.");
                    else
                        Report(result.ErrorMessage);
                    await current.DisconnectAsync();
                    return false;
                }
                Tags.Clear();
                displayNames.Clear();
                Report("Connected");
                return true;
            }
            finally { connecting = false; }
        }

        public async Task DisconnectAsync()
        {
            var current = client;
            client = null;
            Tags.Clear();
            displayNames.Clear();
            if (current != null)
                await current.DisconnectAsync();
            Report("Disconnected");
        }

        public void CloseSession()
        {
            closed = true;
            Connection = null;
            Changed = null;
            client?.Dispose();
            client = null;
            Tags.Clear();
            displayNames.Clear();
        }

        public async Task<OpcBrowseItem[]> BrowseAsync(string? parent = null)
        {
            var current = client;
            if (current == null)
                return Array.Empty<OpcBrowseItem>();
            var result = await current.BrowseAsync(parent);
            if (current != client)
                return Array.Empty<OpcBrowseItem>();
            if (!result.IsSuccess)
            {
                Report(result.ErrorMessage);
                return Array.Empty<OpcBrowseItem>();
            }
            if (IsUa)
            {
                foreach (var item in result.Data)
                {
                    if (item.IsVariable)
                        displayNames[item.Address] = item.Name;
                }
            }
            Report("Browse completed");
            return result.Data;
        }

        public async Task<PlcResult<OpcUaNodeAttributes>> ReadAttributesAsync(string address)
        {
            var current = client as NWOpcUaClient;
            if (current == null)
                return PlcResult.Fail<OpcUaNodeAttributes>("OPC UA is disconnected.", PlcErrorCode.NotConnected);
            var result = await current.ReadAttributesAsync(address);
            if (current != client)
                return PlcResult.Fail<OpcUaNodeAttributes>("OPC UA is disconnected.", PlcErrorCode.NotConnected);
            return result;
        }

        public async Task AddAsync(string address)
        {
            var current = client;
            if (current == null)
                return;
            var result = await current.ReadTagAsync(address);
            if (current != client)
                return;
            if (!result.IsSuccess)
            {
                Report(result.ErrorMessage);
                return;
            }
            if (!Tags.Any(tag => tag.Address == address))
            {
                if (IsUa && !displayNames.ContainsKey(address) && current is NWOpcUaClient uaClient)
                {
                    var name = await uaClient.ReadDisplayNameAsync(address);
                    if (current != client)
                        return;
                    if (name.IsSuccess)
                        displayNames[address] = name.Data;
                }
                Tags.Add(result.Data);
                if (UsesSubscription && current is NWOpcUaClient ua)
                {
                    var changes = new Progress<OpcTagValue>(value =>
                    {
                        if (current != client) return;
                        int index = Tags.FindIndex(tag => tag.Address == value.Address);
                        if (index < 0) return;
                        Tags[index] = value;
                        Changed?.Invoke();
                    });
                    var watch = await ua.SubscribeAsync(address, Connection!.Interval, changes);
                    if (current != client) return;
                    if (!watch.IsSuccess)
                    {
                        Tags.RemoveAll(tag => tag.Address == address);
                        Report(watch.ErrorMessage);
                        return;
                    }
                }
            }
            Report(result.Data.Quality);
        }

        public async Task RemoveAsync(OpcTagValue tag)
        {
            if (UsesSubscription && client is NWOpcUaClient ua)
            {
                var result = await ua.UnsubscribeAsync(tag.Address);
                if (client != ua) return;
                if (!result.IsSuccess)
                {
                    Report(result.ErrorMessage);
                    return;
                }
            }
            Tags.RemoveAll(item => item.Address == tag.Address);
            displayNames.Remove(tag.Address);
            Changed?.Invoke();
        }

        public async Task RefreshAsync()
        {
            var current = client;
            if (reading || current == null || Tags.Count == 0)
                return;
            reading = true;
            try
            {
                var addresses = Tags.Select(tag => tag.Address).ToArray();
                var result = await current.ReadTagsAsync(addresses);
                if (current != client || !addresses.SequenceEqual(Tags.Select(tag => tag.Address)))
                    return;
                if (!result.IsSuccess)
                {
                    Report(result.ErrorMessage);
                    return;
                }
                Tags.Clear();
                Tags.AddRange(result.Data);
                Changed?.Invoke();
            }
            finally { reading = false; }
        }

        public async Task WriteAsync(OpcTagValue tag, string input)
        {
            var current = client;
            if (current == null)
                return;
            if (!tag.IsGood || tag.Value == null || tag.Value is Array)
            {
                Report("Select a scalar with good quality.");
                return;
            }
            try
            {
                PlcResult result;
                if (tag.Value is string)
                    result = await current.WriteStringAsync(tag.Address, input);
                else
                {
                    if (tag.Value is bool && (input == "0" || input == "1"))
                        input = (input == "1").ToString();
                    object value;
                    if (tag.Value is Guid)
                        value = Guid.Parse(input);
                    else
                        value = Convert.ChangeType(input, tag.Value.GetType(), CultureInfo.InvariantCulture);
                    result = await current.WriteValueAsync(tag.Address, value);
                }
                if (current != client)
                    return;
                if (!result.IsSuccess)
                {
                    Report(result.ErrorMessage);
                    return;
                }
                Report("Write succeeded");
                if (!UsesSubscription)
                    await RefreshAsync();
            }
            catch (Exception ex) { Report(ex.Message); }
        }

        public string[] Columns(OpcTagValue tag)
        {
            string text = Convert.ToString(tag.Value, CultureInfo.InvariantCulture) ?? "";
            if (tag.Value is Array array)
                text = string.Join(", ", array.Cast<object>());
            string typeName = tag.Value?.GetType().Name ?? "";
            if (tag.Value is float || tag.Value is float[])
                typeName = tag.Value is float[] ? "Float[]" : "Float";
            if (tag.Value is byte[])
                typeName = "ByteString";

            string time = FormatTime(tag.Timestamp);
            if (!IsUa)
                return new[] { tag.Address, typeName, text, tag.Quality, time };

            string name = tag.Address;
            if (displayNames.TryGetValue(tag.Address, out var displayName))
                name = displayName;
            return new[] { tag.Address, name, text, typeName, FormatTime(tag.SourceTimestamp),
                FormatTime(tag.ServerTimestamp), tag.Quality };
        }

        private static string FormatTime(DateTime timestamp)
        {
            if (timestamp == DateTime.MinValue)
                return "";
            return timestamp.ToLocalTime().ToString("hh:mm:ss.fff tt", CultureInfo.InvariantCulture);
        }
    }
}

