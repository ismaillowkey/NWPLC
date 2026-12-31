using Opc.Ua;
using System;
using System.Linq;
using System.Security.Cryptography.X509Certificates;

namespace NWPLC
{
    public sealed class OpcUaCertificateInfo
    {
        public string Subject { get; }
        public string Issuer { get; }
        public DateTime ValidFrom { get; }
        public DateTime ValidUntil { get; }
        public string Thumbprint { get; }

        internal OpcUaCertificateInfo(X509Certificate2 certificate)
        {
            Subject = certificate.Subject;
            Issuer = certificate.Issuer;
            ValidFrom = certificate.NotBefore;
            ValidUntil = certificate.NotAfter;
            Thumbprint = certificate.Thumbprint;
        }
    }

    public sealed class OpcUaEndpoint
    {
        internal EndpointDescription Description { get; }
        public string Url => Description.EndpointUrl;
        public string ServerName { get; }
        public string SecurityPolicy { get; }
        public string SecurityMode { get; }
        public bool IsSecure => Description.SecurityMode != MessageSecurityMode.None;
        public bool SupportsAnonymous { get; }
        public bool SupportsCertificate { get; }
        public bool SupportsUserName { get; }
        public OpcUaCertificateInfo? ServerCertificate { get; }

        internal OpcUaEndpoint(EndpointDescription description, ITelemetryContext telemetry)
        {
            Description = description;
            ServerName = description.Server.ApplicationName?.Text ?? description.Server.ApplicationUri;
            SecurityPolicy = SecurityPolicies.GetDisplayName(description.SecurityPolicyUri);
            SecurityMode = description.SecurityMode.ToString();
            if (description.SecurityMode == MessageSecurityMode.SignAndEncrypt)
                SecurityMode = "Sign & Encrypt";

            if (description.ServerCertificate?.Length > 0)
            {
                var chain = Utils.ParseCertificateChainBlob(description.ServerCertificate, telemetry, false);
                if (chain.Count > 0)
                    ServerCertificate = new OpcUaCertificateInfo(chain[0]);
            }

            SupportsCertificate = description.UserIdentityTokens.Any(policy => policy.TokenType == UserTokenType.Certificate);
            SupportsAnonymous = description.UserIdentityTokens.Any(policy => policy.TokenType == UserTokenType.Anonymous);
            SupportsUserName = description.UserIdentityTokens.Any(CanUsePassword);
        }

        internal bool CanUsePassword(UserTokenPolicy policy)
        {
            if (policy.TokenType != UserTokenType.UserName)
                return false;
            if (Description.SecurityMode == MessageSecurityMode.SignAndEncrypt)
                return true;
            return ServerCertificate != null && !string.IsNullOrEmpty(policy.SecurityPolicyUri) &&
                policy.SecurityPolicyUri != SecurityPolicies.None;
        }

        public NWOpcUaClient CreateClient()
        {
            return new NWOpcUaClient(Url) { SelectedEndpoint = this, UseSecurity = IsSecure };
        }
    }
}
