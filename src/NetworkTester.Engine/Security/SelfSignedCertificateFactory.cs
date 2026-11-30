using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Security;

/// <summary>
/// A new identity's key pair and self-signed certificate (PRP 07 § 5): ECDSA P-256, SHA-256, subject
/// <c>CN=Network Tester &lt;DeviceId&gt;</c>, valid from now − 1 day to now + 30 years, KeyUsage DigitalSignature
/// (critical), EKU serverAuth + clientAuth, random 16-byte serial. Only the fingerprint is ever checked (P-7.4).
/// </summary>
internal static class SelfSignedCertificateFactory
{
    private const int SerialBytes = 16;
    private const int ValidityYears = 30;
    private const string ServerAuthOid = "1.3.6.1.5.5.7.3.1";
    private const string ClientAuthOid = "1.3.6.1.5.5.7.3.2";

    /// <summary>The PKCS#8 private key (the caller zeroes it) and the certificate DER.</summary>
    public static (byte[] Pkcs8, byte[] CertificateDer) Create(DeviceId id, DateTimeOffset nowUtc)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Network Tester " + id, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(ServerAuthOid), new Oid(ClientAuthOid)], critical: false));
        var serial = RandomNumberGenerator.GetBytes(SerialBytes);
        serial[0] &= 0x7F; // a positive INTEGER
        var signer = X509SignatureGenerator.CreateForECDsa(key);
        using var certificate = request.Create(request.SubjectName, signer, nowUtc.AddDays(-1), nowUtc.AddYears(ValidityYears), serial);
        return (key.ExportPkcs8PrivateKey(), certificate.RawData);
    }
}
