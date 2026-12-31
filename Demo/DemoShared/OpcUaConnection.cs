using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NWPLC.DemoShared
{
    internal sealed class OpcUaConnection
    {
        public OpcUaEndpoint Endpoint { get; }
        public string? UserName { get; }
        public string? Password { get; }
        public string? CertificatePath { get; set; }
        public string? KeyPath { get; set; }
        public string? KeyPassword { get; set; }
        public string SessionName { get; set; } = "NWPLC";
        public bool UseCertificateUri { get; set; }
        public bool Subscribe { get; set; }
        public int Interval { get; set; } = 500;
        public string? TrustedThumbprint { get; }

        public OpcUaConnection(OpcUaEndpoint endpoint, string? userName, string? password, bool trust)
        {
            Endpoint = endpoint;
            UserName = userName;
            Password = password;
            if (trust)
                TrustedThumbprint = endpoint.ServerCertificate?.Thumbprint;
        }

        public NWOpcUaClient CreateClient()
        {
            var client = Endpoint.CreateClient();
            client.UserName = UserName;
            client.Password = Password;
            client.UserCertificateFile = CertificatePath;
            client.PrivateKeyFile = KeyPath;
            client.PrivateKeyPassword = KeyPassword;
            client.SessionName = SessionName;
            client.UseClientCertificateUri = UseCertificateUri;
            client.TrustedServerThumbprint = TrustedThumbprint;
            return client;
        }

        public bool Matches(OpcUaEndpoint candidate)
        {
            return candidate.Url == Endpoint.Url && candidate.ServerName == Endpoint.ServerName &&
                candidate.SecurityMode == Endpoint.SecurityMode && candidate.SecurityPolicy == Endpoint.SecurityPolicy &&
                candidate.ServerCertificate?.Thumbprint == Endpoint.ServerCertificate?.Thumbprint;
        }
    }

    internal sealed class OpcUaDiscovery
    {
        public const string Certificate = "Certificate & Private Key";
        public const string Anonymous = "Anonymous";
        public const string Credentials = "Username & Password";
        public string Status { get; private set; } = "";
        public string ClientCertificate { get; private set; } = "";
        public OpcUaEndpoint? Selected { get; private set; }

        public async Task<OpcUaEndpoint[]> SearchAsync(string url, CancellationToken token)
        {
            Selected = null;
            ClientCertificate = "";
            using var client = new NWOpcUaClient(url.Trim()) { ConnectTimeout = 10000 };
            var result = await client.DiscoverAsync(token);
            token.ThrowIfCancellationRequested();
            if (!result.IsSuccess)
            {
                Status = result.ErrorMessage;
                return Array.Empty<OpcUaEndpoint>();
            }

            var endpoints = result.Data;
            Status = "Select a security policy and mode.";
            if (endpoints.Length == 0)
                Status = "No OPC UA endpoints found.";
            if (endpoints.Any(item => item.IsSecure))
            {
                try
                {
                    var certificate = await client.GetClientCertificateAsync(token);
                    ClientCertificate = Describe(certificate);
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    ClientCertificate = ex.Message;
                }
            }
            return endpoints;
        }

        public string[] Select(OpcUaEndpoint? item)
        {
            Selected = item;
            var choices = new List<string>();
            if (item == null)
            {
                Status = "Select a security policy and mode.";
                return choices.ToArray();
            }
            if (item.SupportsAnonymous)
                choices.Add(Anonymous);
            if (item.SupportsUserName)
                choices.Add(Credentials);
            if (item.SupportsCertificate)
                choices.Add(Certificate);
            Status = item.Url;
            if (choices.Count == 0)
                Status = "No supported authentication method. Username and password require encryption.";
            return choices.ToArray();
        }

        public static string Describe(OpcUaCertificateInfo? certificate)
        {
            if (certificate == null)
                return "No certificate advertised.";
            return "Subject   " + certificate.Subject + Environment.NewLine +
                "Issuer   " + certificate.Issuer + Environment.NewLine +
                "Valid   " + certificate.ValidFrom.ToString("yyyy-MM-dd") + "  –  " +
                certificate.ValidUntil.ToString("yyyy-MM-dd") + Environment.NewLine +
                "Thumbprint   " + certificate.Thumbprint;
        }

        public bool VerifyServerFile(string file)
        {
            try
            {
                var certificate = NWOpcUaClient.InspectCertificate(file);
                if (certificate.Thumbprint == Selected?.ServerCertificate?.Thumbprint)
                {
                    Status = "Imported certificate matches the selected server.";
                    return true;
                }
                Status = "The imported certificate does not match this server.";
            }
            catch (Exception ex) { Status = ex.Message; }
            return false;
        }

        public OpcUaConnection? Apply(string? auth, string? name, string? password, bool trust,
            string? certificate, string? key, string? keyPassword, string? sessionName, bool useUri,
            bool subscribe, string? intervalText)
        {
            if (Selected == null)
                return null;
            if (string.IsNullOrWhiteSpace(sessionName))
            {
                Status = "Enter a session name.";
                return null;
            }
            int interval = 500;
            if (subscribe && (!int.TryParse(intervalText, out interval) || interval < 100 || interval > 60000))
            {
                Status = "Enter a subscription interval from 100 to 60000 ms.";
                return null;
            }

            var selection = new OpcUaConnection(Selected, null, null, trust);
            if (auth == Credentials && Selected.SupportsUserName)
            {
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(password))
                {
                    Status = "Enter a username and password.";
                    return null;
                }
                selection = new OpcUaConnection(Selected, name, password, trust);
            }
            else if (auth == Certificate && Selected.SupportsCertificate)
            {
                if (!System.IO.File.Exists(certificate) || !System.IO.File.Exists(key))
                {
                    Status = "Select an X.509 certificate and a PEM private key.";
                    return null;
                }
                selection.CertificatePath = certificate;
                selection.KeyPath = key;
                selection.KeyPassword = keyPassword;
            }
            else if (auth != Anonymous || !Selected.SupportsAnonymous)
                return null;

            selection.SessionName = sessionName!.Trim();
            selection.UseCertificateUri = useUri;
            selection.Subscribe = subscribe;
            selection.Interval = interval;
            return selection;
        }
    }
}
