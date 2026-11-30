using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Platform.Windows.Security;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Control;

/// <summary>
/// A real identity (self-signed certificate on a named KSP key, PRP 07 G1) without a key file on disk: for TLS tests
/// below the listener. Disposing it releases the certificate and deletes the key.
/// </summary>
internal sealed class TestIdentity : IAsyncDisposable
{
    private readonly SandboxFolder _sandbox;
    private readonly IdentityProvider _provider;

    private TestIdentity(SandboxFolder sandbox, IdentityProvider provider, DeviceIdentity identity)
    {
        _sandbox = sandbox;
        _provider = provider;
        Identity = identity;
    }

    public DeviceIdentity Identity { get; }

    public IdentityProvider Provider => _provider;

    public static async Task<TestIdentity> CreateAsync(TimeProvider? time = null)
    {
        var sandbox = new SandboxFolder();
        var provider = new IdentityProvider(
            new FakeKeyStore(),
            new WindowsCertificateLoader(),
            new AppPaths(sandbox.AppDirectory),
            new FakeDeviceStore(),
            new FakeActivityLog(),
            new FakeLocalSystemInfo(),
            time ?? TestTimes.NewFakeTime(),
            NullLogger<IdentityProvider>.Instance);
        try
        {
            return new TestIdentity(sandbox, provider, await provider.LoadOrCreateAsync(CancellationToken.None));
        }
        catch
        {
            await provider.DisposeAsync();
            sandbox.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        _sandbox.Dispose();
    }
}
