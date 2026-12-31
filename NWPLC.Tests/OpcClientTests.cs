using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Opc.Ua;
using Opc.Ua.Configuration;
using Opc.Ua.Server;
using Xunit;

namespace NWPLC.Tests
{
    public sealed class OpcClientTests
    {
        [Fact]
        public async Task DisconnectedClientsReturnPlcErrors()
        {
            using var ua = new NWOpcUaClient("opc.tcp://localhost:4840");
            Assert.False(ua.AutoReconnect);
            using var invalid = new NWOpcUaClient("invalid");
            Assert.False((await invalid.DiscoverAsync()).IsSuccess);
            Assert.Equal(PlcErrorCode.NotConnected, ua.ReadString("ns=2;s=Text").ErrorCode);
            Assert.False((await ua.WriteStringAsync("ns=2;s=Text", "")).IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidAddress, ua.ReadInt32("").ErrorCode);
            Assert.Equal(PlcErrorCode.InvalidQuantity, ua.ReadWords("ns=2;s=Array", 0).ErrorCode);
            if (OperatingSystem.IsWindows())
            {
                using var da = new NWOpcDaClient("NWPLC.Missing." + Guid.NewGuid().ToString("N"));
                Assert.False(da.AutoReconnect);
                Assert.False((await da.ConnectAsync()).IsSuccess);
                Assert.False(da.ReadString("Text").IsSuccess);
                Assert.False(da.WriteInt32("Number", 10).IsSuccess);
            }
        }

        [Fact]
        public async Task BrowseAndReadWriteNativeValues()
        {
            var telemetry = DefaultTelemetry.Create(_ => { });
            var folder = Directory.CreateTempSubdirectory("NWPLC-OpcTests-");
            var server = new LocalServer();
            try
            {
                int port;
                using (var reservation = new TcpListener(IPAddress.Loopback, 0))
                {
                    reservation.Start();
                    port = ((IPEndPoint)reservation.LocalEndpoint).Port;
                }
                string url = "opc.tcp://127.0.0.1:" + port + "/nwopc";
                var config = new ApplicationConfiguration(telemetry)
                {
                    ApplicationName = "NWPLC Test",
                    ApplicationUri = "urn:" + Utils.GetHostName() + ":NWPLC:Test",
                    ApplicationType = ApplicationType.Server,
                    ServerConfiguration = new ServerConfiguration
                    {
                        BaseAddresses = { url },
                        SecurityPolicies =
                        {
                            new ServerSecurityPolicy
                            {
                                SecurityMode = MessageSecurityMode.None, SecurityPolicyUri = SecurityPolicies.None
                            },
                            new ServerSecurityPolicy
                            {
                                SecurityMode = MessageSecurityMode.SignAndEncrypt,
                                SecurityPolicyUri = SecurityPolicies.Basic256Sha256
                            }
                        },
                        UserTokenPolicies =
                        {
                            new UserTokenPolicy(UserTokenType.Anonymous),
                            new UserTokenPolicy(UserTokenType.UserName) { SecurityPolicyUri = SecurityPolicies.Basic256Sha256 },
                            new UserTokenPolicy(UserTokenType.Certificate) { SecurityPolicyUri = SecurityPolicies.Basic256Sha256 }
                        }
                    },
                    SecurityConfiguration = new SecurityConfiguration
                    {
                        ApplicationCertificate = new CertificateIdentifier
                        {
                            StoreType = CertificateStoreType.Directory,
                            StorePath = Path.Combine(folder.FullName, "own"),
                            SubjectName = "CN=NWPLC Test, DC=" + Utils.GetHostName()
                        },
                        TrustedUserCertificates = new CertificateTrustList
                        {
                            StoreType = CertificateStoreType.Directory, StorePath = Path.Combine(folder.FullName, "users")
                        },
                        UserIssuerCertificates = new CertificateTrustList
                        {
                            StoreType = CertificateStoreType.Directory, StorePath = Path.Combine(folder.FullName, "user-issuers")
                        },
                        TrustedIssuerCertificates = new CertificateTrustList
                        {
                            StoreType = CertificateStoreType.Directory, StorePath = Path.Combine(folder.FullName, "issuer")
                        },
                        TrustedPeerCertificates = new CertificateTrustList
                        {
                            StoreType = CertificateStoreType.Directory, StorePath = Path.Combine(folder.FullName, "trusted")
                        },
                        RejectedCertificateStore = new CertificateStoreIdentifier
                        {
                            StoreType = CertificateStoreType.Directory, StorePath = Path.Combine(folder.FullName, "rejected")
                        }
                    },
                    TransportQuotas = new TransportQuotas()
                };

                await config.ValidateAsync(ApplicationType.Server);
                var app = new ApplicationInstance(config, telemetry);
                Assert.True(await app.CheckApplicationInstanceCertificatesAsync(true));
                await app.StartAsync(server);
                using var discovery = new NWOpcUaClient("opc.tcp://127.0.0.1:" + port) { ConnectTimeout = 10000 };
                var search = await discovery.DiscoverAsync();
                Assert.True(search.IsSuccess, search.ErrorMessage);
                var open = Assert.Single(search.Data.Where(e => e.SecurityMode == "None"));
                Assert.Equal("None", open.SecurityPolicy);
                Assert.True(open.SupportsAnonymous);
                Assert.False(string.IsNullOrWhiteSpace(open.ServerName));
                var encrypted = Assert.Single(search.Data.Where(e => e.SecurityPolicy == "Basic256Sha256"));
                Assert.Equal("Sign & Encrypt", encrypted.SecurityMode);
                Assert.True(encrypted.SupportsUserName);
                Assert.True(encrypted.SupportsCertificate);
                Assert.NotNull(encrypted.ServerCertificate);
                Assert.Equal(config.SecurityConfiguration.ApplicationCertificate.Certificate.Thumbprint,
                    encrypted.ServerCertificate.Thumbprint);
                var localCertificate = await discovery.GetClientCertificateAsync();
                Assert.False(string.IsNullOrEmpty(localCertificate.Thumbprint));
                config.CertificateValidator.CertificateValidation += (_, args) =>
                {
                    if (args.Error.StatusCode == StatusCodes.BadCertificateUntrusted &&
                        args.Certificate.Thumbprint == localCertificate.Thumbprint)
                        args.Accept = true;
                };
                using var keyPair = RSA.Create(2048);
                var request = new CertificateRequest("CN=NWPLC Test User", keyPair,
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using var userCertificate = request.CreateSelfSigned(
                    DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
                string certPath = Path.Combine(folder.FullName, "user.cer");
                string keyPath = Path.Combine(folder.FullName, "user.pem");
                await File.WriteAllBytesAsync(certPath, userCertificate.RawData);
                await File.WriteAllTextAsync(keyPath, keyPair.ExportEncryptedPkcs8PrivateKeyPem("test-only",
                    new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 10000)));
                Assert.Equal(userCertificate.Thumbprint, NWOpcUaClient.InspectCertificate(certPath).Thumbprint);
                var publicStore = Directory.CreateDirectory(Path.Combine(folder.FullName, "users", "certs"));
                await File.WriteAllBytesAsync(Path.Combine(publicStore.FullName, "user.der"), userCertificate.RawData);
                server.AcceptLocalUsers(userCertificate.Thumbprint);
                using (var secured = encrypted.CreateClient())
                {
                    secured.TrustedServerThumbprint = encrypted.ServerCertificate.Thumbprint;
                    secured.ConnectTimeout = 10000;
                    secured.SessionName = "NWPLC Login";
                    secured.UseClientCertificateUri = true;
                    secured.UserName = "test-user";
                    secured.Password = "test-only";
                    var login = await secured.ConnectAsync();
                    Assert.True(login.IsSuccess, login.ErrorMessage);
                    Assert.Equal(UserTokenType.UserName, server.LastLogin);
                    await secured.DisconnectAsync();
                    secured.UserName = null;
                    secured.Password = null;
                    secured.UserCertificateFile = certPath;
                    secured.PrivateKeyFile = keyPath;
                    secured.PrivateKeyPassword = "test-only";
                    var certificateLogin = await secured.ConnectAsync();
                    Assert.True(certificateLogin.IsSuccess, certificateLogin.ErrorMessage);
                    Assert.Equal(UserTokenType.Certificate, server.LastLogin);
                }

                using var client = open.CreateClient();
                client.SessionName = "NWPLC discovery test";
                client.ConnectTimeout = 10000;
                var connection = await client.ConnectAsync();
                Assert.True(connection.IsSuccess, connection.ErrorMessage);
                var browse = await client.BrowseAsync();
                Assert.True(browse.IsSuccess, browse.ErrorMessage);
                string text = browse.Data.Single(item => item.Name == "Text").Address;
                string number = browse.Data.Single(item => item.Name == "Number").Address;
                var displayName = await client.ReadDisplayNameAsync(number);
                Assert.True(displayName.IsSuccess, displayName.ErrorMessage);
                Assert.Equal("Number", displayName.Data);

                const string value = "  Hamba ✓ 中文  ";
                var write = await client.WriteStringAsync(text, value);
                Assert.True(write.IsSuccess, write.ErrorMessage);
                Assert.Equal(value, client.ReadString(text).Data);
                Assert.True(client.WriteInt32(number, -2147483647).IsSuccess);
                Assert.Equal(-2147483647, (await client.ReadInt32Async(number)).Data);
                var notification = new TaskCompletionSource<OpcTagValue>(TaskCreationOptions.RunContinuationsAsynchronously);
                var progress = new Progress<OpcTagValue>(change =>
                {
                    if (change.Value is int value && value == 395)
                        notification.TrySetResult(change);
                });
                var invalid = await client.SubscribeAsync(number, 99, progress);
                Assert.False(invalid.IsSuccess);
                var subscribed = await client.SubscribeAsync(number, 100, progress);
                Assert.True(subscribed.IsSuccess, subscribed.ErrorMessage);
                using (var writer = open.CreateClient())
                {
                    var second = await writer.ConnectAsync();
                    Assert.True(second.IsSuccess, second.ErrorMessage);
                    Assert.True((await writer.WriteInt32Async(number, 395)).IsSuccess);
                }
                var update = await notification.Task.WaitAsync(TimeSpan.FromSeconds(8));
                Assert.Equal(number, update.Address);
                Assert.True(update.IsGood);
                Assert.True((await client.UnsubscribeAsync(number)).IsSuccess);
                Assert.False(client.ReadString(number).IsSuccess);
                Assert.False(client.WriteBool(number, true).IsSuccess);
                var tags = await client.ReadTagsAsync(text, number, "ns=1;s=Missing");
                Assert.True(tags.IsSuccess, tags.ErrorMessage);
                Assert.Equal(value, tags.Data[0].Value);
                Assert.True(tags.Data[1].IsGood);
                Assert.NotEqual(DateTime.MinValue, tags.Data[1].SourceTimestamp);
                Assert.NotEqual(DateTime.MinValue, tags.Data[1].ServerTimestamp);
                Assert.False(tags.Data[2].IsGood);
                Assert.True(client.WriteString(text, "").IsSuccess);
                Assert.Equal("", (await client.ReadStringAsync(text)).Data);
                await VerifyReconnectAndConnectionEventsAsync(server, open, number);
                await client.DisconnectAsync();
                Assert.False(client.IsConnected);
                Assert.False(client.ReadInt32(number).IsSuccess);
                await server.StopAsync();
            }
            finally
            {
                server.Dispose();
                folder.Delete(true);
            }
        }

        private static async Task VerifyReconnectAndConnectionEventsAsync(LocalServer server, OpcUaEndpoint endpoint, string number)
        {
            using var client = endpoint.CreateClient();
            client.AutoReconnect = true;
            client.ConnectTimeout = 10000;
            client.ReceiveTimeout = 3000;
            var transitions = new ConcurrentQueue<string>();
            var initialOpen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var idleLoss = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reopened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var manuallyClosed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            int opens = 0;
            int closes = 0;

            // A faulty application observer must not prevent later observers or fail PLC calls.
            client.ConnectionOpened += (_, __) => throw new InvalidOperationException("Test observer failure");
            client.ConnectionOpened += (_, __) =>
            {
                transitions.Enqueue("opened");
                int count = Interlocked.Increment(ref opens);
                if (count == 1)
                    initialOpen.TrySetResult(true);
                else if (count == 2)
                {
                    // Re-enter synchronously: callbacks must not hold the PLC operation semaphore.
                    var read = client.ReadInt32(number);
                    reopened.TrySetResult(read.IsSuccess);
                }
            };
            client.ConnectionClosed += (_, __) =>
            {
                transitions.Enqueue("closed");
                int count = Interlocked.Increment(ref closes);
                if (count == 1)
                    idleLoss.TrySetResult(true);
                if (count == 3)
                    manuallyClosed.TrySetResult(true);
            };

            var first = await client.ConnectAsync();
            Assert.True(first.IsSuccess, first.ErrorMessage);
            await initialOpen.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True((await client.ConnectAsync()).IsSuccess); // No duplicate opened event.
            var resumed = new TaskCompletionSource<OpcTagValue>(TaskCreationOptions.RunContinuationsAsynchronously);
            var updates = new Progress<OpcTagValue>(tag =>
            {
                if (tag.Value is int value && value == 863)
                    resumed.TrySetResult(tag);
            });
            Assert.True((await client.SubscribeAsync(number, 100, updates)).IsSuccess);

            // Drop real server sessions while the client is idle: keep-alive must signal loss.
            await server.DropSessionsAsync();
            await idleLoss.Task.WaitAsync(TimeSpan.FromSeconds(25));
            Assert.False(client.IsConnected);
            var repairedRead = await client.ReadInt32Async(number);
            Assert.True(repairedRead.IsSuccess, repairedRead.ErrorMessage);
            Assert.True(await reopened.Task.WaitAsync(TimeSpan.FromSeconds(10)));

            // A different connection publishes a new value: the original callback must resume.
            using (var writer = endpoint.CreateClient())
            {
                Assert.True((await writer.ConnectAsync()).IsSuccess);
                Assert.True((await writer.WriteInt32Async(number, 863)).IsSuccess);
            }
            var notification = await resumed.Task.WaitAsync(TimeSpan.FromSeconds(8));
            Assert.Equal(number, notification.Address);
            Assert.True(notification.IsGood);
            Assert.True((await client.UnsubscribeAsync(number)).IsSuccess);

            // This time the write itself discovers the dead session and must retry successfully.
            await server.DropSessionsAsync();
            var repairedWrite = await client.WriteInt32Async(number, 864);
            Assert.True(repairedWrite.IsSuccess, repairedWrite.ErrorMessage);
            Assert.Equal(864, (await client.ReadInt32Async(number)).Data);
            await client.DisconnectAsync();
            await manuallyClosed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await client.DisconnectAsync(); // No duplicate closed event.
            Assert.Equal(PlcErrorCode.NotConnected, (await client.ReadInt32Async(number)).ErrorCode);
            Assert.Equal(new[] { "opened", "closed", "opened", "closed", "opened", "closed" }, transitions.ToArray());
        }

        private sealed class LocalServer : StandardServer
        {
            public UserTokenType LastLogin { get; private set; }

            public async Task DropSessionsAsync()
            {
                foreach (var session in CurrentInstance.SessionManager.GetSessions())
                    await CurrentInstance.CloseSessionAsync(null, session.Id, true, CancellationToken.None);
            }

            public void AcceptLocalUsers(string expectedThumbprint)
            {
                CurrentInstance.SessionManager.ImpersonateUser += (_, args) =>
                {
                    if (args.NewIdentity is UserNameIdentityToken username)
                    {
                        Assert.Equal("test-user", username.UserName);
                        Assert.Equal("test-only", System.Text.Encoding.UTF8.GetString(username.DecryptedPassword));
                        LastLogin = UserTokenType.UserName;
                        args.Identity = new UserIdentity(username);
                    }
                    else if (args.NewIdentity is X509IdentityToken x509)
                    {
                        using var presented = CertificateFactory.Create(x509.CertificateData);
                        if (presented.Thumbprint != expectedThumbprint)
                            throw new ServiceResultException(StatusCodes.BadIdentityTokenRejected);
                        LastLogin = UserTokenType.Certificate;
                        args.Identity = new UserIdentity(x509);
                    }
                };
            }

            protected override MasterNodeManager CreateMasterNodeManager(IServerInternal server, ApplicationConfiguration config)
            {
                return new MasterNodeManager(server, config, null, new TestNodes(server, config));
            }
        }

        private sealed class TestNodes : CustomNodeManager2
        {
            public TestNodes(IServerInternal server, ApplicationConfiguration config)
                : base(server, config, "urn:NWPLC:Test:Nodes") { }

            public override void CreateAddressSpace(IDictionary<NodeId, IList<IReference>> references)
            {
                base.CreateAddressSpace(references);
                if (!references.TryGetValue(ObjectIds.ObjectsFolder, out var children))
                {
                    children = new List<IReference>();
                    references.Add(ObjectIds.ObjectsFolder, children);
                }
                AddVariable(children, "Text", DataTypeIds.String, "hello");
                AddVariable(children, "Number", DataTypeIds.Int32, 1);
            }

            private void AddVariable(IList<IReference> children, string name, NodeId type, object initial)
            {
                var variable = new BaseDataVariableState(null)
                {
                    NodeId = new NodeId(name, NamespaceIndex),
                    BrowseName = new QualifiedName(name, NamespaceIndex),
                    DisplayName = name,
                    TypeDefinitionId = VariableTypeIds.BaseDataVariableType,
                    DataType = type,
                    ValueRank = ValueRanks.Scalar,
                    AccessLevel = AccessLevels.CurrentReadOrWrite,
                    UserAccessLevel = AccessLevels.CurrentReadOrWrite,
                    Value = initial,
                    StatusCode = StatusCodes.Good,
                    Timestamp = DateTime.UtcNow
                };
                variable.AddReference(ReferenceTypeIds.Organizes, true, ObjectIds.ObjectsFolder);
                children.Add(new NodeStateReference(ReferenceTypeIds.Organizes, false, variable.NodeId));
                AddPredefinedNode(SystemContext, variable);
            }
        }
    }
}
