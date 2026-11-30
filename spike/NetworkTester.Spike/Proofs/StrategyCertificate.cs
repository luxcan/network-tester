using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace NetworkTester.Spike.Proofs;

/// <summary>A self-signed certificate whose private key is held the way one G1 strategy holds it.</summary>
internal sealed class StrategyCertificate(X509Certificate2 certificate, SslStreamCertificateContext? context, string? keyName, Action? cleanup) : IDisposable
{
    public X509Certificate2 Certificate { get; } = certificate;

    public SslStreamCertificateContext? Context { get; } = context;

    /// <summary>The CNG key container name when the key is persisted (strategies d and e), else null.</summary>
    public string? KeyName { get; } = keyName;

    public string Pin => Certificate.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256);

    public void Dispose()
    {
        Certificate.Dispose();
        cleanup?.Invoke();
    }
}
