using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Stores;

public sealed class GapStoreTests
{
    [Fact]
    public async Task GapStore_OpenClose_ListIncludesOpenGap()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IGapStore>();
        var peer = DeviceId.New();
        var t0 = TestTimes.Start;
        var closedId = await store.OpenAsync(new Gap(0, peer, GapKind.Outage, t0, null, null), CancellationToken.None);
        await store.CloseAsync(closedId, t0.AddMinutes(2), CancellationToken.None);
        var openId = await store.OpenAsync(new Gap(0, null, GapKind.LowDisk, t0.AddMinutes(5), null, "HQ"), CancellationToken.None);
        await store.OpenAsync(new Gap(0, DeviceId.New(), GapKind.Outage, t0, null, null), CancellationToken.None);

        var forPeer = await store.ListAsync(peer, t0, t0.AddHours(1), CancellationToken.None);
        var deviceWide = await store.ListAsync(null, t0, t0.AddHours(1), CancellationToken.None);

        forPeer.Should().Equal(
            new Gap(closedId, peer, GapKind.Outage, t0, t0.AddMinutes(2), null),
            new Gap(openId, null, GapKind.LowDisk, t0.AddMinutes(5), null, "HQ"));
        deviceWide.Should().ContainSingle().Which.EndUtc.Should().BeNull();
    }

    [Fact]
    public async Task GapStore_ClosedBeforeRange_IsNotListed()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IGapStore>();
        var peer = DeviceId.New();
        var t0 = TestTimes.Start;
        await store.OpenAsync(new Gap(0, peer, GapKind.Outage, t0.AddHours(-2), t0.AddHours(-1), null), CancellationToken.None);
        await store.OpenAsync(new Gap(0, peer, GapKind.Outage, t0.AddMinutes(-5), t0, null), CancellationToken.None);

        (await store.ListAsync(peer, t0, t0.AddHours(1), CancellationToken.None)).Should().BeEmpty();
    }
}
