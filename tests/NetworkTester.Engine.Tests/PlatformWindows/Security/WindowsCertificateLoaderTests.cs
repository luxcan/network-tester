using System.Security.Authentication;
using System.Security.Cryptography;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Platform.Windows.Security;

namespace NetworkTester.Engine.Tests.PlatformWindows.Security;

[Trait("Category", "Platform")]
public sealed class WindowsCertificateLoaderTests
{
    [Fact]
    public async Task WindowsCertificateLoader_LoadedIdentity_ServesMutualTlsOnLoopback()
    {
        await using var server = await TestIdentity.CreateAsync();
        await using var client = await TestIdentity.CreateAsync();

        await using var tls = await TlsLoopback.ConnectAsync(server.Identity, client.Identity);
        await tls.Client.WriteAsync(new byte[] { 42 });
        var read = new byte[1];
        await tls.Server.ReadExactlyAsync(read);

        read[0].Should().Be(42);
        tls.Server.SslProtocol.Should().BeOneOf(SslProtocols.Tls13, SslProtocols.Tls12);
        Fingerprint.FromCertificateDer(tls.Server.RemoteCertificate!.GetRawCertData()).Should().Be(client.Identity.Fingerprint);
        Fingerprint.FromCertificateDer(tls.Client.RemoteCertificate!.GetRawCertData()).Should().Be(server.Identity.Fingerprint);
    }

    [Fact]
    public async Task WindowsCertificateLoader_Released_DeletesTheNamedKey()
    {
        var identity = await TestIdentity.CreateAsync();
        var name = WindowsCertificateLoader.KeyName(identity.Identity.Id);
        CngKey.Exists(name, CngProvider.MicrosoftSoftwareKeyStorageProvider).Should().BeTrue("SChannel needs the named KSP key while the app runs");
        name.Should().StartWith("NetworkTester-");

        await identity.DisposeAsync();

        CngKey.Exists(name, CngProvider.MicrosoftSoftwareKeyStorageProvider).Should().BeFalse("the key is deleted when the certificate is released");
    }

    [Fact]
    public void WindowsCertificateLoader_NoLeftover_RemoveDoesNothing()
    {
        var remove = () => new WindowsCertificateLoader().RemoveLeftoverKey(DeviceId.New());

        remove.Should().NotThrow();
    }
}
