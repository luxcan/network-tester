using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Runs;

public sealed class RunQueriesTests
{
    [Fact]
    public async Task RunQueries_StoredRun_SnapshotEqualsLastLiveSnapshot()
    {
        await using var pair = await LoopbackPair.StartAsync();
        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.QuickCheck), CancellationToken.None);
        await AsyncAssert.CompletesAsync(session.Completion);
        var live = session.Current;

        var stored = await pair.Initiator.Queries.LoadSnapshotAsync(session.Id, CancellationToken.None);

        live.IsLive.Should().BeTrue();
        stored!.IsLive.Should().BeFalse();
        live.RttSeconds.Should().NotBeEmpty("the fake echo reported per-second intervals");
        stored.Should().BeEquivalentTo(live, o => o.Excluding(s => s.IsLive).WithStrictOrdering());
        stored.PairText.Should().Be("HQ ↔ Branch-02");
        stored.SetupText.Should().Be("30 s at 50 pps · small + large packets · no load · started by a.lee on HQ");
        stored.Outcome.Should().Be(RunOutcome.Completed);
        stored.ProgressFraction.Should().Be(1.0);
        stored.Request.Should().Be(pair.Request(ProfileKind.QuickCheck));
    }

    [Fact]
    public async Task RunQueries_UnknownRun_ReturnsNull()
    {
        await using var pair = await LoopbackPair.StartAsync();

        (await pair.Initiator.Queries.LoadSnapshotAsync(RunId.New(), CancellationToken.None)).Should().BeNull();
    }
}
