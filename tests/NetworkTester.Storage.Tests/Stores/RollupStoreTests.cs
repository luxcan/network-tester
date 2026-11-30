using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Stores;

public sealed class RollupStoreTests
{
    [Fact]
    public async Task RollupStore_AppendThenList_RangeAndOrder()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRollupStore>();
        var peer = DeviceId.New();
        var t0 = TestTimes.Start;
        var rows = new[]
        {
            TestRollups.Minute(peer, t0.AddMinutes(2), 1_000),
            TestRollups.Minute(peer, t0, 2_000),
            TestRollups.Minute(peer, t0.AddMinutes(1), 3_000),
            TestRollups.Minute(peer, t0.AddMinutes(3), 4_000),
        };
        foreach (var row in rows)
        {
            await store.AppendAsync(row, CancellationToken.None);
        }

        await store.AppendAsync(TestRollups.Minute(DeviceId.New(), t0, 5_000), CancellationToken.None);

        var listed = await store.ListAsync(peer, t0, t0.AddMinutes(3), CancellationToken.None);

        listed.Select(r => r.MinuteUtc).Should().Equal(t0, t0.AddMinutes(1), t0.AddMinutes(2));
        listed[0].Should().BeEquivalentTo(rows[1]);
        listed[0].Resolution.Should().Be(RollupResolution.Minute);
    }

    [Fact]
    public async Task RollupStore_AppendSameMinuteTwice_ReplacesTheRow()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRollupStore>();
        var peer = DeviceId.New();
        var first = TestRollups.Minute(peer, TestTimes.Start, 1_000);
        await store.AppendAsync(first, CancellationToken.None);

        var merged = first with { Sent = first.Sent * 2, Received = first.Received * 2, Label = "merged" };
        await store.AppendAsync(merged, CancellationToken.None);

        var listed = await store.ListAsync(peer, TestTimes.Start, TestTimes.Start.AddMinutes(1), CancellationToken.None);
        listed.Should().ContainSingle("PRP 14 G5: a merged minute replaces its row, never a second one").Which.Should().BeEquivalentTo(merged);
    }
}
