using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NWPLC
{
    public sealed partial class NWOpcUaClient : NWOpcClientBase
    {
        private static readonly ITelemetryContext Telemetry = DefaultTelemetry.Create(_ => { });
        private static readonly SemaphoreSlim CertificateLock = new SemaphoreSlim(1, 1);
        private volatile ISession? session;

        internal OpcUaEndpoint? SelectedEndpoint { get; set; }
        public string EndpointUrl { get; set; }
        public bool UseSecurity { get; set; } = true;
        public string? UserName { get; set; }
        public string? Password { get; set; }
        public string SessionName { get; set; } = "NWPLC";
        public bool UseClientCertificateUri { get; set; }
        public string? UserCertificateFile { get; set; }
        public string? PrivateKeyFile { get; set; }
        public string? PrivateKeyPassword { get; set; }
        private X509Certificate2? loginCertificate;

        public string? TrustedServerThumbprint { get; set; }
        public string? UntrustedServerThumbprint { get; private set; }
        public override bool IsConnected => sessionHealthy && session?.Connected == true;

        public NWOpcUaClient(string endpointUrl)
        {
            EndpointUrl = endpointUrl;
        }

        public async Task<PlcResult<OpcUaEndpoint[]>> DiscoverAsync(CancellationToken cancellationToken = default)
        {
            if (!Uri.TryCreate(EndpointUrl, UriKind.Absolute, out var url) ||
                url.Scheme != "opc.tcp" || string.IsNullOrEmpty(url.Host) || !string.IsNullOrEmpty(url.UserInfo))
                return PlcResult.Fail<OpcUaEndpoint[]>("Enter an opc.tcp:// host and port.", PlcErrorCode.InvalidAddress);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ConnectTimeout);
            try
            {
                var token = timeout.Token;
                var config = await ConfigureAsync(token, false).ConfigureAwait(false);
                using var discovery = await DiscoveryClient.CreateAsync(config, url, DiagnosticsMasks.None, token)
                    .ConfigureAwait(false);
                var descriptions = await discovery.GetEndpointsAsync(null, token).ConfigureAwait(false);
                var endpoints = descriptions
                    .Where(item => Uri.TryCreate(item.EndpointUrl, UriKind.Absolute, out var endpoint) &&
                        endpoint.Scheme == "opc.tcp" && item.Server.ApplicationType != ApplicationType.DiscoveryServer &&
                        item.SecurityMode != MessageSecurityMode.Invalid)
                    .GroupBy(item => new { item.EndpointUrl, item.Server.ApplicationUri, item.SecurityPolicyUri, item.SecurityMode })
                    .Select(group => new OpcUaEndpoint(group.First(), Telemetry))
                    .ToArray();
                return PlcResult.Ok(endpoints);
            }
            catch (OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return PlcResult.Fail<OpcUaEndpoint[]>("Server discovery timed out.", PlcErrorCode.ConnectionTimeout);
            }
            catch (Exception ex)
            {
                return PlcResult.Fail<OpcUaEndpoint[]>(ex.Message, PlcErrorCode.ConnectionFailed);
            }
        }

        public async Task<OpcUaCertificateInfo> GetClientCertificateAsync(CancellationToken token = default)
        {
            var config = await ConfigureAsync(token, true).ConfigureAwait(false);
            var certificate = config.SecurityConfiguration.ApplicationCertificate.Certificate;
            if (certificate == null)
                throw new InvalidOperationException("OPC UA client certificate unavailable.");
            return new OpcUaCertificateInfo(certificate);
        }

        private async Task<ApplicationConfiguration> ConfigureAsync(CancellationToken token, bool loadCertificate)
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NWPLC", "OpcUa", "pki");
            string host = Utils.GetHostName();
            var config = new ApplicationConfiguration(Telemetry)
            {
                ApplicationName = "NWPLC Client",
                ApplicationUri = "urn:" + host + ":NWPLC:Client",
                ApplicationType = ApplicationType.Client,
                SecurityConfiguration = new SecurityConfiguration
                {
                    ApplicationCertificate = new CertificateIdentifier
                    {
                        StoreType = CertificateStoreType.Directory,
                        StorePath = Path.Combine(root, "own"),
                        SubjectName = "CN=NWPLC Client, DC=" + host
                    },
                    TrustedPeerCertificates = new CertificateTrustList
                    {
                        StoreType = CertificateStoreType.Directory, StorePath = Path.Combine(root, "trusted")
                    },
                    TrustedIssuerCertificates = new CertificateTrustList
                    {
                        StoreType = CertificateStoreType.Directory, StorePath = Path.Combine(root, "issuers")
                    },
                    RejectedCertificateStore = new CertificateStoreIdentifier
                    {
                        StoreType = CertificateStoreType.Directory, StorePath = Path.Combine(root, "rejected")
                    },
                    AutoAcceptUntrustedCertificates = false
                },
                TransportQuotas = new TransportQuotas { OperationTimeout = ReceiveTimeout },
                ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = 60000 }
            };
            await config.ValidateAsync(ApplicationType.Client, token).ConfigureAwait(false);
            if (loadCertificate)
            {
                await CertificateLock.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    var application = new ApplicationInstance(config, Telemetry);
                    if (!await application.CheckApplicationInstanceCertificatesAsync(true, null, token).ConfigureAwait(false))
                        throw new InvalidOperationException("Unable to load OPC UA client certificate.");
                }
                finally { CertificateLock.Release(); }
            }
            config.CertificateValidator.CertificateValidation += (_, args) =>
            {
                if (args.Error.StatusCode != StatusCodes.BadCertificateUntrusted)
                    return;
                var thumbprint = args.Certificate.Thumbprint;
                if (string.Equals(TrustedServerThumbprint, thumbprint, StringComparison.OrdinalIgnoreCase))
                    args.Accept = true;
                else
                    UntrustedServerThumbprint = thumbprint;
            };
            if (loadCertificate && UseClientCertificateUri)
            {
                var uri = X509Utils.GetApplicationUrisFromCertificate(
                    config.SecurityConfiguration.ApplicationCertificate.Certificate).FirstOrDefault();
                if (string.IsNullOrWhiteSpace(uri))
                    throw new InvalidOperationException("The client certificate has no application URI.");
                config.ApplicationUri = uri!;
            }
            return config;
        }

        public static OpcUaCertificateInfo InspectCertificate(string path)
        {
            using var certificate = ReadPublicCertificate(path);
            return new OpcUaCertificateInfo(certificate);
        }

        private static X509Certificate2 ReadPublicCertificate(string path)
        {
            var raw = File.ReadAllBytes(path);
            const string start = "-----BEGIN CERTIFICATE-----";
            const string end = "-----END CERTIFICATE-----";
            if (raw.Length > 0 && raw[0] == '-')
            {
                string pem = Encoding.ASCII.GetString(raw);
                int first = pem.IndexOf(start, StringComparison.Ordinal);
                int last = pem.IndexOf(end, StringComparison.Ordinal);
                if (first < 0 || last <= first)
                    throw new FormatException("Select a public X.509 certificate.");
                first += start.Length;
                raw = Convert.FromBase64String(pem.Substring(first, last - first));
            }
            return CertificateFactory.Create(raw);
        }

        private IUserIdentity CreateIdentity(EndpointDescription endpoint)
        {
            string? certificatePath = UserCertificateFile;
            string? keyPath = PrivateKeyFile;
            if (!string.IsNullOrEmpty(UserName) && !string.IsNullOrEmpty(certificatePath))
                throw new InvalidOperationException("Choose one authentication method.");

            UserTokenPolicy? policy;
            IUserIdentity identity;
            if (certificatePath != null && certificatePath.Length > 0)
            {
                if (keyPath == null || keyPath.Length == 0)
                    throw new InvalidOperationException("Select the certificate and its PEM private key.");
                policy = endpoint.UserIdentityTokens.FirstOrDefault(p => p.TokenType == UserTokenType.Certificate);
                if (policy == null)
                    throw new InvalidOperationException("The server does not accept certificate login.");
                using var certificate = ReadPublicCertificate(certificatePath);
                var keyBytes = File.ReadAllBytes(keyPath);
                try
                {
                    loginCertificate = CertificateFactory.CreateCertificateWithPEMPrivateKey(
                        certificate, keyBytes, (PrivateKeyPassword ?? "").AsSpan());
                }
                finally { Array.Clear(keyBytes, 0, keyBytes.Length); }
                identity = new UserIdentity(loginCertificate);
            }
            else if (!string.IsNullOrEmpty(UserName))
            {
                var selection = SelectedEndpoint ?? new OpcUaEndpoint(endpoint, Telemetry);
                policy = endpoint.UserIdentityTokens.FirstOrDefault(selection.CanUsePassword);
                if (policy == null)
                    throw new InvalidOperationException("Username authentication requires an encrypted channel or token.");
                identity = new UserIdentity(UserName, Encoding.UTF8.GetBytes(Password ?? ""));
            }
            else
            {
                policy = endpoint.UserIdentityTokens.FirstOrDefault(p => p.TokenType == UserTokenType.Anonymous);
                if (policy == null)
                    throw new InvalidOperationException("This endpoint requires authentication.");
                identity = new UserIdentity(new AnonymousIdentityToken());
            }

            identity.GetIdentityToken().PolicyId = policy.PolicyId;
            return identity;
        }

        protected override async Task OpenAsync()
        {
            UntrustedServerThumbprint = null;
            if (!Uri.TryCreate(EndpointUrl, UriKind.Absolute, out var url) || url.Scheme != "opc.tcp")
                throw new ArgumentException("Specify an opc.tcp:// endpoint.");
            if (SelectedEndpoint == null && !UseSecurity && !string.IsNullOrEmpty(UserName))
                throw new InvalidOperationException("Username authentication requires Sign & Encrypt.");

            using var timeout = new CancellationTokenSource(ConnectTimeout);
            var token = timeout.Token;
            var selected = SelectedEndpoint;
            var config = await ConfigureAsync(token, UseSecurity || UseClientCertificateUri).ConfigureAwait(false);
            EndpointDescription? endpoint;
            if (selected != null)
            {
                if (EndpointUrl != selected.Url || UseSecurity != selected.IsSecure)
                    throw new InvalidOperationException("Discover and select the endpoint again.");
                endpoint = selected.Description;
            }
            else
            {
                endpoint = await CoreClientUtils.SelectEndpointAsync(config, EndpointUrl, UseSecurity,
                    ConnectTimeout, Telemetry, token).ConfigureAwait(false);
                var mode = MessageSecurityMode.None;
                if (UseSecurity)
                    mode = MessageSecurityMode.SignAndEncrypt;
                if (endpoint == null || endpoint.SecurityMode != mode)
                    throw new InvalidOperationException("Server does not offer the requested security mode.");
            }

            var configured = new ConfiguredEndpoint(null, endpoint, EndpointConfiguration.Create(config));
            var identity = CreateIdentity(endpoint);
            var factory = new DefaultSessionFactory(Telemetry);
            session = await factory.CreateAsync(config, configured, false, UseSecurity, SessionName,
                60000, identity, null, token).ConfigureAwait(false);
            await RestoreMonitorsAsync().ConfigureAwait(false);
            lock (connectionEventLock)
            {
                sessionHealthy = true;
                session.KeepAlive += SessionKeepAlive;
                QueueConnectionState(true);
            }
        }

        protected override async Task CloseAsync()
        {
            ISession? current;
            lock (connectionEventLock)
            {
                current = session;
                session = null;
                sessionHealthy = false;
                if (current != null)
                    current.KeepAlive -= SessionKeepAlive;
                QueueConnectionState(false);
            }
            monitored.Clear();
            subscription = null;
            if (Volatile.Read(ref manualDisconnectRequests) > 0)
                requestedMonitors.Clear();
            try
            {
                if (current != null)
                {
                    using (current)
                    using (var timeout = new CancellationTokenSource(ReceiveTimeout))
                        await current.CloseAsync(ReceiveTimeout, true, timeout.Token).ConfigureAwait(false);
                }
            }
            finally
            {
                loginCertificate?.Dispose();
                loginCertificate = null;
            }
        }

        protected override bool IsConnectionError(Exception error)
        {
            if (error is ServiceResultException service)
            {
                switch (service.StatusCode)
                {
                    case StatusCodes.BadConnectionClosed:
                    case StatusCodes.BadServerNotConnected:
                    case StatusCodes.BadSessionClosed:
                    case StatusCodes.BadSessionIdInvalid:
                    case StatusCodes.BadSecureChannelClosed:
                    case StatusCodes.BadSecureChannelIdInvalid:
                    case StatusCodes.BadCommunicationError:
                    case StatusCodes.BadNotConnected:
                        return true;
                }
            }
            return error is IOException || error is System.Net.Sockets.SocketException;
        }

        protected override async Task<OpcBrowseItem[]> BrowseCoreAsync(string? parent)
        {
            var current = session!;
            NodeId node = ObjectIds.ObjectsFolder;
            if (!string.IsNullOrWhiteSpace(parent))
                node = NodeId.Parse(parent);
            var request = new BrowseDescription
            {
                NodeId = node,
                BrowseDirection = BrowseDirection.Forward,
                ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
                IncludeSubtypes = true,
                NodeClassMask = (uint)(NodeClass.Object | NodeClass.Variable),
                ResultMask = (uint)BrowseResultMask.All
            };

            var response = await current.BrowseAsync(null, null, 0, new BrowseDescriptionCollection { request },
                CancellationToken.None).ConfigureAwait(false);
            var result = response.Results[0];
            var items = new List<OpcBrowseItem>();
            while (true)
            {
                if (StatusCode.IsBad(result.StatusCode))
                    throw new ServiceResultException(result.StatusCode);
                foreach (var reference in result.References)
                {
                    var id = ExpandedNodeId.ToNodeId(reference.NodeId, current.NamespaceUris);
                    if (!NodeId.IsNull(id))
                        items.Add(new OpcBrowseItem(id.ToString(), reference.DisplayName.Text ?? reference.BrowseName.Name,
                            reference.NodeClass == NodeClass.Variable, true));
                }

                if (result.ContinuationPoint == null || result.ContinuationPoint.Length == 0)
                    break;
                var next = await current.BrowseNextAsync(null, false, new ByteStringCollection { result.ContinuationPoint },
                    CancellationToken.None).ConfigureAwait(false);
                result = next.Results[0];
            }
            return items.ToArray();
        }

        public Task<PlcResult<string>> ReadDisplayNameAsync(string address)
        {
            return ExecuteAsync(async () =>
            {
                var id = NodeId.Parse(address);
                var values = new ReadValueIdCollection
                {
                    new ReadValueId { NodeId = id, AttributeId = Attributes.DisplayName }
                };
                var response = await session!.ReadAsync(null, 0, TimestampsToReturn.Neither, values,
                    CancellationToken.None).ConfigureAwait(false);
                var result = response.Results[0];
                if (StatusCode.IsBad(result.StatusCode))
                    throw new ServiceResultException(result.StatusCode);
                return result.Value is LocalizedText displayName ? displayName.Text : id.ToString();
            });
        }

        protected override async Task<OpcTagValue[]> ReadCoreAsync(string[] addresses)
        {
            var ids = new ReadValueIdCollection();
            foreach (string address in addresses)
                ids.Add(new ReadValueId { NodeId = NodeId.Parse(address), AttributeId = Attributes.Value });
            var response = await session!.ReadAsync(null, 0, TimestampsToReturn.Both, ids, CancellationToken.None)
                .ConfigureAwait(false);
            if (response.Results.Count != addresses.Length)
                throw new InvalidOperationException("Unexpected number of OPC UA values.");

            var tags = new OpcTagValue[addresses.Length];
            for (int i = 0; i < addresses.Length; i++)
                tags[i] = ToTag(addresses[i], response.Results[i]);
            return tags;
        }

        private static OpcTagValue ToTag(string address, DataValue value)
        {
            var timestamp = value.SourceTimestamp;
            if (timestamp == DateTime.MinValue)
                timestamp = value.ServerTimestamp;
            return new OpcTagValue(address, value.Value, StatusCode.IsGood(value.StatusCode),
                value.StatusCode.ToString(), timestamp, value.SourceTimestamp, value.ServerTimestamp);
        }

        protected override async Task WriteCoreAsync(string address, object value)
        {
            var write = new WriteValue
            {
                NodeId = NodeId.Parse(address),
                AttributeId = Attributes.Value,
                Value = new DataValue(new Variant(value))
            };
            var response = await session!.WriteAsync(null, new WriteValueCollection { write }, CancellationToken.None)
                .ConfigureAwait(false);
            if (!StatusCode.IsGood(response.Results[0]))
                throw new ServiceResultException(response.Results[0]);
        }
    }
}
