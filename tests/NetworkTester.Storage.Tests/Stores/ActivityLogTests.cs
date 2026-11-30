using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Stores;

public sealed class ActivityLogTests
{
    private static readonly RunId s_runId = RunId.New();

    private static ActivityEntry Entry(int minute, ActivityKind kind, DeviceId? peerId) => new(
        0, TestTimes.Start.AddMinutes(minute), kind, "Quick check", "HQ → Branch-02", "a.lee (reported by HQ)", "30 s", 1_000_000,
        "Completed", OutcomeTone.Normal, s_runId, peerId);

    [Fact]
    public async Task ActivityLog_Query_FiltersByPeerKindAndRange_NewestFirst_HonoursLimit()
    {
        using var database = await TestDatabase.CreateAsync();
        var log = database.Get<IActivityLog>();
        var peer = DeviceId.New();
        var t0 = TestTimes.Start;
        await log.AppendAsync(Entry(0, ActivityKind.Test, peer), CancellationToken.None);
        await log.AppendAsync(Entry(1, ActivityKind.Test, peer), CancellationToken.None);
        await log.AppendAsync(Entry(2, ActivityKind.Test, peer), CancellationToken.None);
        await log.AppendAsync(Entry(3, ActivityKind.Paired, peer), CancellationToken.None);
        await log.AppendAsync(Entry(4, ActivityKind.Test, DeviceId.New()), CancellationToken.None);
        await log.AppendAsync(Entry(60, ActivityKind.Test, peer), CancellationToken.None);

        var found = await log.QueryAsync(new ActivityQuery(peer, ActivityKind.Test, t0, t0.AddMinutes(60), Limit: 2), CancellationToken.None);

        found.Select(e => e.Utc).Should().Equal(t0.AddMinutes(2), t0.AddMinutes(1));
        found[0].Should().Be(Entry(2, ActivityKind.Test, peer) with { Id = found[0].Id });
        found[0].Id.Should().BePositive();
    }

    [Fact]
    public async Task ActivityLog_QueryWithoutFilters_ReturnsEveryPeerAndKind()
    {
        using var database = await TestDatabase.CreateAsync();
        var log = database.Get<IActivityLog>();
        await log.AppendAsync(Entry(0, ActivityKind.Revoked, DeviceId.New()), CancellationToken.None);
        await log.AppendAsync(Entry(1, ActivityKind.RemoveFromPc, null), CancellationToken.None);

        var found = await log.QueryAsync(new ActivityQuery(null, null, TestTimes.Start, TestTimes.Start.AddHours(1), 100), CancellationToken.None);

        found.Select(e => e.Kind).Should().Equal(ActivityKind.RemoveFromPc, ActivityKind.Revoked);
    }
}
