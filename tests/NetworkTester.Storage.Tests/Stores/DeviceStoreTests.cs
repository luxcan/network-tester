using System.Globalization;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Stores;

public sealed class DeviceStoreTests
{
    private static PeerDevice NewPeer(string name = "Branch-02", byte fingerprintSeed = 0x11) => new(
        DeviceId.New(),
        name,
        "branch02.example.lan",
        "branch02.example.lan:47200",
        "10.20.0.5",
        new Fingerprint([.. Enumerable.Range(fingerprintSeed, Fingerprint.Length).Select(i => (byte)i)]),
        "1.0.0",
        1,
        TestTimes.Start,
        "a.lee",
        DialDirections.Both,
        ViaNat: true,
        TestTimes.Start.AddDays(1),
        "203.0.113.7",
        RevokedUtc: null);

    [Fact]
    public async Task DeviceStore_UpsertPeerThenFind_RoundTripsEveryField()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IDeviceStore>();
        var peer = NewPeer();

        await store.UpsertPeerAsync(peer, CancellationToken.None);
        var found = await store.FindPeerAsync(peer.Id, CancellationToken.None);
        var byFingerprint = await store.FindPeerByFingerprintAsync(peer.Fingerprint, CancellationToken.None);

        found.Should().Be(peer);
        byFingerprint.Should().Be(peer);
    }

    [Fact]
    public async Task DeviceStore_DeletePeer_RemovesRowAndLinkSettingsOnly()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IDeviceStore>();
        var undone = NewPeer();
        var kept = NewPeer("DR-Site", fingerprintSeed: 0x22);
        var local = new LocalDevice(DeviceId.New(), "HQ", "hq.example.lan", "hq.example.lan", null, 47200, 47201);
        await store.SaveLocalAsync(local, CancellationToken.None);
        await store.UpsertPeerAsync(undone, CancellationToken.None);
        await store.UpsertPeerAsync(kept, CancellationToken.None);
        await store.SaveLinkSettingsAsync(LinkSettings.DefaultFor(undone.Id) with { LinkSpeedMbps = 100 }, CancellationToken.None);

        await store.DeletePeerAsync(undone.Id, CancellationToken.None);
        await store.DeletePeerAsync(local.Id, CancellationToken.None);
        await store.DeletePeerAsync(DeviceId.New(), CancellationToken.None);

        (await store.FindPeerAsync(undone.Id, CancellationToken.None)).Should().BeNull();
        (await store.GetLinkSettingsAsync(undone.Id, CancellationToken.None)).Should().Be(LinkSettings.DefaultFor(undone.Id));
        (await store.FindPeerAsync(kept.Id, CancellationToken.None)).Should().Be(kept);
        (await store.GetLocalAsync(CancellationToken.None)).Should().Be(local, "the local row is never a peer to undo");
    }

    [Fact]
    public async Task DeviceStore_UtcOffsetMinutes_RoundTripsAndNullMeansUnknown()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IDeviceStore>();
        var peer = NewPeer() with { UtcOffsetMinutes = -300 };
        var unknown = NewPeer("DR-Site", fingerprintSeed: 0x22);

        await store.UpsertPeerAsync(peer, CancellationToken.None);
        await store.UpsertPeerAsync(unknown, CancellationToken.None);

        (await store.FindPeerAsync(peer.Id, CancellationToken.None))!.UtcOffsetMinutes.Should().Be(-300);
        (await store.FindPeerAsync(unknown.Id, CancellationToken.None))!.UtcOffsetMinutes.Should().BeNull();
    }

    [Fact]
    public async Task DeviceStore_UpsertTwice_UpdatesTheRow()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IDeviceStore>();
        var peer = NewPeer();
        await store.UpsertPeerAsync(peer, CancellationToken.None);

        var moved = peer with { AdvertisedAddress = "10.20.0.6:47200", PreviousAddress = peer.AdvertisedAddress };
        await store.UpsertPeerAsync(moved, CancellationToken.None);

        (await store.ListPeersAsync(includeRevoked: true, CancellationToken.None)).Should().Equal(moved);
    }

    [Fact]
    public async Task DeviceStore_FindPeer_GuidStoredUpperCase()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IDeviceStore>();
        var peer = NewPeer();
        await store.UpsertPeerAsync(peer, CancellationToken.None);

        var stored = await database.TextColumnAsync("SELECT \"Id\" FROM \"Devices\"");

        stored.Should().Equal(peer.Id.Value.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant());
        (await store.FindPeerAsync(peer.Id, CancellationToken.None)).Should().NotBeNull("the lookup must hit (G6)");
    }

    [Fact]
    public async Task DeviceStore_Revoke_AddsDenyListAndClearsCertificate()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IDeviceStore>();
        var peer = NewPeer();
        var other = NewPeer("DR-Site", 0x60);
        await store.UpsertPeerAsync(peer, CancellationToken.None);
        await store.UpsertPeerAsync(other, CancellationToken.None);
        var revokedAt = TestTimes.Start.AddDays(3);

        await store.RevokeAsync(peer.Id, revokedAt, CancellationToken.None);

        (await store.IsDeniedAsync(peer.Fingerprint, CancellationToken.None)).Should().BeTrue();
        (await store.IsDeniedAsync(other.Fingerprint, CancellationToken.None)).Should().BeFalse();
        (await store.ListPeersAsync(includeRevoked: false, CancellationToken.None)).Should().Equal(other);
        var all = await store.ListPeersAsync(includeRevoked: true, CancellationToken.None);
        all.Should().HaveCount(2);
        all.Single(p => p.Id == peer.Id).RevokedUtc.Should().Be(revokedAt);
        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM \"Devices\" WHERE \"CertificateDer\" IS NOT NULL")).Should().Be(0);
    }

    [Fact]
    public async Task DeviceStore_GetLinkSettings_Absent_ReturnsDefaults()
    {
        using var database = await TestDatabase.CreateAsync();
        var peerId = DeviceId.New();

        var settings = await database.Get<IDeviceStore>().GetLinkSettingsAsync(peerId, CancellationToken.None);

        settings.Should().Be(LinkSettings.DefaultFor(peerId));
    }

    [Fact]
    public async Task DeviceStore_SaveLinkSettings_RoundTrips()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IDeviceStore>();
        var settings = LinkSettings.DefaultFor(DeviceId.New()) with
        {
            LinkSpeedMbps = 500,
            Metered = true,
            LastLightProfile = ProfileKind.Latency,
        };

        await store.SaveLinkSettingsAsync(settings, CancellationToken.None);

        (await store.GetLinkSettingsAsync(settings.PeerId, CancellationToken.None)).Should().Be(settings);
    }

    [Fact]
    public async Task DeviceStore_SaveLocal_KeepsOneLocalRowAndNoPeer()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IDeviceStore>();
        var first = new LocalDevice(DeviceId.New(), "HQ", "hq.example.lan", "10.20.0.1:47200", null, 47200, 47201);
        var second = first with { Id = DeviceId.New(), InterfaceAddress = "10.20.0.1" };

        await store.SaveLocalAsync(first, CancellationToken.None);
        await store.SaveLocalAsync(second, CancellationToken.None);

        (await store.GetLocalAsync(CancellationToken.None)).Should().Be(second);
        (await store.ListPeersAsync(includeRevoked: true, CancellationToken.None)).Should().BeEmpty();
    }
}
