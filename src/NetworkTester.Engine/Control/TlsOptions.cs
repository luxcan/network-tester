using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Security;

namespace NetworkTester.Engine.Control;

/// <summary>
/// The P-2 TLS options of both ends: mutual TLS, TLS 1.3 | 1.2, no revocation check, no renegotiation, the own
/// certificate through an offline <see cref="SslStreamCertificateContext"/> (no chain build touches the network, G14),
/// and a validation callback that sees only the presented certificate's fingerprint.
/// </summary>
internal static class TlsOptions
{
    public static SslServerAuthenticationOptions Server(DeviceIdentity identity, Func<Fingerprint, bool> accept) => new()
    {
        ServerCertificateContext = SslStreamCertificateContext.Create(identity.Certificate, additionalCertificates: null, offline: true),
        ClientCertificateRequired = true,
        EnabledSslProtocols = CipherSuitePolicy.EnabledProtocols,
        CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
        AllowRenegotiation = false,
        RemoteCertificateValidationCallback = (_, certificate, _, _) => Validate(certificate, accept),
    };

    public static SslClientAuthenticationOptions Client(DeviceIdentity identity, string targetHost, Func<Fingerprint, bool> accept) => new()
    {
        TargetHost = targetHost,
        ClientCertificateContext = SslStreamCertificateContext.Create(identity.Certificate, additionalCertificates: null, offline: true),
        EnabledSslProtocols = CipherSuitePolicy.EnabledProtocols,
        CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
        AllowRenegotiation = false,
        RemoteCertificateValidationCallback = (_, certificate, _, _) => Validate(certificate, accept),
    };

    /// <summary>Chain and name errors are ignored by design: only the fingerprint decides (P-2, P-7.4).</summary>
    private static bool Validate(X509Certificate? certificate, Func<Fingerprint, bool> accept)
    {
        if (certificate is null)
        {
            return false;
        }

        var der = certificate.GetRawCertData();
        return der.Length > 0 && accept(Fingerprint.FromCertificateDer(der));
    }
}
