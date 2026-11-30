using System.Security.Cryptography.X509Certificates;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Platform;

/// <summary>
/// Makes the identity's private key usable by the OS TLS stack for BOTH server and client authentication
/// (PRP 07 G1). Windows (docs/spike-report.md § 3, strategy e′): SChannel refuses every in-memory key, so the PKCS#8 is
/// imported into a NAMED Microsoft Software KSP key <c>NetworkTester-&lt;DeviceId&gt;</c>, which lives in
/// <c>%APPDATA%\Microsoft\Crypto\Keys</c> while the app runs — the exception to "no trace" the user accepted on
/// 29 Nov 2026 (CLAUDE.md § Portability). Never try an in-memory key first.
/// </summary>
public interface ICertificateLoader
{
    /// <summary>The certificate bound to the imported key. Release it, then call <see cref="RemoveLeftoverKey"/>.</summary>
    X509Certificate2 CreateServerCertificate(DeviceId deviceId, ReadOnlySpan<byte> pkcs8PrivateKey, ReadOnlySpan<byte> certificateDer);

    /// <summary>
    /// Deletes the named key of <paramref name="deviceId"/> if it exists: at start (residue of a killed process) and
    /// after the certificate is released. Does nothing when there is none.
    /// </summary>
    void RemoveLeftoverKey(DeviceId deviceId);
}
