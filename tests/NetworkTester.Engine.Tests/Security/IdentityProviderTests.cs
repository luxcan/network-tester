using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Activity;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Security;

public sealed class IdentityProviderTests : IDisposable
{
    private const string Replaced =
        "This copy's identity belongs to another PC or user, so it has a new identity. Pair it again with the other devices.";

    private readonly SandboxFolder _sandbox = new();
    private readonly FakeKeyStore _keys = new();
    private readonly FakeCertificateLoader _loader = new();
    private readonly FakeDeviceStore _devices = new();
    private readonly FakeActivityLog _activity = new();
    private readonly FakeLocalSystemInfo _system = new() { Hostname = "hq.example.lan" };

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public async Task IdentityProvider_NoKey_CreatesAndSavesIdentity()
    {
        await using var provider = NewProvider();

        var identity = await provider.LoadOrCreateAsync(CancellationToken.None);

        _keys.SaveCount.Should().Be(1);
        _keys.SavedPath.Should().Be(new AppPaths(_sandbox.AppDirectory).IdentityKeyPath);
        identity.CreatedThisStart.Should().BeTrue();
        identity.ReplacedReason.Should().BeNull();
        identity.Fingerprint.Should().Be(Domain.Devices.Fingerprint.FromCertificateDer(identity.CertificateDer));
        identity.Certificate.Subject.Should().Be("CN=Network Tester " + identity.Id);
        var local = await _devices.GetLocalAsync(CancellationToken.None);
        local!.Id.Should().Be(identity.Id);
        local.Name.Should().Be("hq.example.lan");
        _activity.Entries.Should().BeEmpty();
        provider.Current.Should().BeSameAs(identity);
    }

    [Fact]
    public async Task IdentityProvider_ExistingKey_LoadsSameFingerprint()
    {
        DeviceIdentity first;
        await using (var start1 = NewProvider())
        {
            first = await start1.LoadOrCreateAsync(CancellationToken.None);
        }

        await using var start2 = NewProvider();
        var second = await start2.LoadOrCreateAsync(CancellationToken.None);

        second.Id.Should().Be(first.Id);
        second.Fingerprint.Should().Be(first.Fingerprint);
        second.CreatedThisStart.Should().BeFalse();
        _keys.SaveCount.Should().Be(1);
        _loader.Removed.Should().Contain(first.Id, "the named key is released on dispose and any leftover removed at start");
    }

    [Fact]
    public async Task IdentityProvider_KeyNotForThisUser_CreatesNewIdentityWithReason()
    {
        _keys.NextLoad = new KeyLoadResult.NotForThisUser();
        await using var provider = NewProvider();

        var identity = await provider.LoadOrCreateAsync(CancellationToken.None);

        identity.CreatedThisStart.Should().BeTrue();
        identity.ReplacedReason.Should().Be(Replaced);
        _keys.SaveCount.Should().Be(1);
        var row = _activity.Entries.Should().ContainSingle().Subject;
        row.Kind.Should().Be(ActivityKind.IdentityChanged);
        row.EventText.Should().Be("Identity changed");
        row.DevicesText.Should().Be("hq.example.lan");
        row.GrantedText.Should().Be("New fingerprint " + identity.Fingerprint.ShortForm);
        row.OutcomeText.Should().Be("This copy's identity belongs to another PC or user");
        row.OutcomeTone.Should().Be(OutcomeTone.Error);
    }

    [Fact]
    public async Task IdentityProvider_KeyCorrupt_CreatesNewIdentity()
    {
        _keys.NextLoad = new KeyLoadResult.Corrupt("test");
        await using var provider = NewProvider();

        var identity = await provider.LoadOrCreateAsync(CancellationToken.None);

        identity.CreatedThisStart.Should().BeTrue();
        identity.ReplacedReason.Should().Be(Replaced);
        _activity.Entries.Should().ContainSingle(e => e.Kind == ActivityKind.IdentityChanged);
    }

    [Fact]
    public async Task IdentityProvider_DecryptedBlobDoesNotParse_CreatesNewIdentity()
    {
        _keys.NextLoad = new KeyLoadResult.Loaded([9, 9, 9]);
        await using var provider = NewProvider();

        var identity = await provider.LoadOrCreateAsync(CancellationToken.None);

        identity.ReplacedReason.Should().Be(Replaced);
    }

    [Fact]
    public async Task IdentityProvider_Replaced_KeepsLocalNameAndPorts()
    {
        await using (var first = NewProvider())
        {
            var old = await first.LoadOrCreateAsync(CancellationToken.None);
            await _devices.SaveLocalAsync(new Domain.Devices.LocalDevice(old.Id, "HQ", "hq.example.lan", "hq.example.lan", null, 47300, 47301), CancellationToken.None);
        }

        _keys.NextLoad = new KeyLoadResult.NotForThisUser();
        await using var second = NewProvider();
        var replaced = await second.LoadOrCreateAsync(CancellationToken.None);

        var local = await _devices.GetLocalAsync(CancellationToken.None);
        local.Should().Be(new Domain.Devices.LocalDevice(replaced.Id, "HQ", "hq.example.lan", "hq.example.lan", null, 47300, 47301));
        _activity.Entries.Should().ContainSingle().Which.DevicesText.Should().Be("HQ");
    }

    [Fact]
    public async Task IdentityProvider_CurrentBeforeLoad_Throws()
    {
        await using var provider = NewProvider();

        var current = () => provider.Current;

        current.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task IdentityProvider_StoreFailsAfterKeyImport_RemovesTheKspKey()
    {
        _keys.NextLoad = new KeyLoadResult.NotForThisUser();
        await using var provider = NewProvider(new FailingActivityLog());

        var load = () => provider.LoadOrCreateAsync(CancellationToken.None);

        await load.Should().ThrowAsync<InvalidOperationException>().WithMessage("The activity store is down.");
        var id = _loader.Created.Should().ContainSingle().Subject;
        _loader.Removed.Should().Equal([id, id], "the leftover check at start, then the cleanup of the failed load");
        var current = () => provider.Current;
        current.Should().Throw<InvalidOperationException>();
    }

    private IdentityProvider NewProvider(IActivityLog? activity = null) => new(
        _keys, _loader, new AppPaths(_sandbox.AppDirectory), _devices, activity ?? _activity, _system, TestTimes.NewFakeTime(), NullLogger<IdentityProvider>.Instance);

    private sealed class FailingActivityLog : IActivityLog
    {
        public Task AppendAsync(ActivityEntry entry, CancellationToken ct) => throw new InvalidOperationException("The activity store is down.");

        public Task<IReadOnlyList<ActivityEntry>> QueryAsync(ActivityQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<ActivityEntry>>([]);
    }
}
