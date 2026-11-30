using System.Security.Cryptography.X509Certificates;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>A public-only certificate and no KSP key: for identity tests that never open TLS.</summary>
internal sealed class FakeCertificateLoader : ICertificateLoader
{
    public List<DeviceId> Created { get; } = [];

    public List<DeviceId> Removed { get; } = [];

    public X509Certificate2 CreateServerCertificate(DeviceId deviceId, ReadOnlySpan<byte> pkcs8PrivateKey, ReadOnlySpan<byte> certificateDer)
    {
        Created.Add(deviceId);
        return X509CertificateLoader.LoadCertificate(certificateDer);
    }

    public void RemoveLeftoverKey(DeviceId deviceId) => Removed.Add(deviceId);
}
