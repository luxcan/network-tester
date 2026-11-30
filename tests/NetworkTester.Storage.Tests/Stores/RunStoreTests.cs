using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Maintenance;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Stores;

public sealed class RunStoreTests
{
    [Fact]
    public async Task RunStore_CreateSaveGet_RoundTripsRunIncludingSummaryAndPolymorphicSpecs()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var run = TestRuns.Full();
        await store.CreateAsync(run with { Outcome = RunOutcome.Running, Summary = RunSummary.Empty }, CancellationToken.None);

        await store.SaveAsync(run, CancellationToken.None);
        var stored = await store.GetAsync(run.Id, CancellationToken.None);

        stored.Should().BeEquivalentTo(run, options => options.RespectingRuntimeTypes());
        stored!.Granted.Select(spec => spec.GetType()).Should().Equal(
            typeof(Domain.Specs.UdpEchoSpec), typeof(Domain.Specs.TcpConnectSpec), typeof(Domain.Specs.TcpThroughputSpec), typeof(Domain.Specs.PathMtuSpec));
        stored.Summary.Latency!.HistogramBytes.Should().Equal(run.Summary.Latency!.HistogramBytes);
    }

    [Fact]
    public async Task RunStore_CreateSaveGet_RoundTripsVerdictAndPhases()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var run = TestRuns.Full();

        await store.CreateAsync(run, CancellationToken.None);
        var stored = await store.GetAsync(run.Id, CancellationToken.None);

        stored!.Verdict.Should().BeEquivalentTo(run.Verdict);
        stored.Phases.Should().Equal(run.Phases);
        stored.ThresholdsUsed.Should().Be(run.ThresholdsUsed);
    }

    [Fact]
    public async Task RunStore_Save_FillsSummaryColumns()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var run = TestRuns.Full();
        await store.CreateAsync(run with { Outcome = RunOutcome.Running, Summary = RunSummary.Empty }, CancellationToken.None);

        await store.SaveAsync(run, CancellationToken.None);

        (await database.ScalarAsync<long>("SELECT \"RttP50Us\" FROM \"Runs\"")).Should().Be(12_400);
        (await database.ScalarAsync<long>("SELECT \"LossPpm\" FROM \"Runs\"")).Should().Be(2_000, "3 of 1,500 small probes lost is 0.2 %");
        (await database.ScalarAsync<long>("SELECT \"JitterUs\" FROM \"Runs\"")).Should().Be(800);
        (await database.ScalarAsync<double>("SELECT \"ForwardMbps\" FROM \"Runs\"")).Should().Be(48.2);
        (await database.ScalarAsync<double>("SELECT \"ReverseMbps\" FROM \"Runs\"")).Should().Be(47.1);
        (await database.TextColumnAsync("SELECT \"TrustLevel\" FROM \"Runs\"")).Should().Equal("Amber");
        (await database.TextColumnAsync("SELECT \"Profile\" || '/' || \"State\" FROM \"Runs\"")).Should().Equal("CommissionLink/Completed");
    }

    [Fact]
    public async Task RunStore_AppendChunk_ThenRead_RoundTripsPayloadInChunkOrder()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var runId = RunId.New();
        var end = TestTimes.Start.AddHours(3);
        var chunks = new[]
        {
            TestRuns.Chunk(runId, SampleChunkKind.Intervals1s, 2, end, 3, 3, 3),
            TestRuns.Chunk(runId, SampleChunkKind.Intervals1s, 0, end.AddHours(-2), 1),
            TestRuns.Chunk(runId, SampleChunkKind.Intervals1s, 1, end.AddHours(-1), 2, 2),
        };
        foreach (var chunk in chunks)
        {
            await store.AppendChunkAsync(chunk, CancellationToken.None);
        }

        var read = await store.ReadChunksAsync(runId, SampleChunkKind.Intervals1s, CancellationToken.None).ToListAsync();

        read.Select(c => c.ChunkIndex).Should().Equal(0, 1, 2);
        read.Should().BeEquivalentTo(chunks, options => options.WithoutStrictOrdering());
    }

    [Fact]
    public async Task RunStore_AppendChunkSameKey_ReplacesPayload()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var runId = RunId.New();
        var end = TestTimes.Start.AddHours(1);
        await store.AppendChunkAsync(TestRuns.Chunk(runId, SampleChunkKind.Echo, 0, end, 1), CancellationToken.None);

        await store.AppendChunkAsync(TestRuns.Chunk(runId, SampleChunkKind.Echo, 0, end, 1, 2, 3), CancellationToken.None);

        var read = await store.ReadChunksAsync(runId, SampleChunkKind.Echo, CancellationToken.None).ToListAsync();
        read.Should().ContainSingle().Which.Payload.Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task RunStore_AppendRawChunk_GatePaused_IsSkipped_PerSecondChunkKept()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var guard = database.Get<DiskSpaceGuard>();
        guard.BudgetBytes = 1;
        await guard.RefreshAsync(CancellationToken.None);
        var runId = RunId.New();
        var end = TestTimes.Start.AddHours(1);

        await store.AppendChunkAsync(TestRuns.Chunk(runId, SampleChunkKind.Echo, 0, end, 1), CancellationToken.None);
        await store.AppendChunkAsync(TestRuns.Chunk(runId, SampleChunkKind.Intervals1s, 0, end, 2), CancellationToken.None);

        (await store.ReadChunksAsync(runId, SampleChunkKind.Echo, CancellationToken.None).ToListAsync()).Should().BeEmpty();
        (await store.ReadChunksAsync(runId, SampleChunkKind.Intervals1s, CancellationToken.None).ToListAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task RunStore_MarkOrphans_MarksRunningAsFailedWithReason()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var withChunk = TestRuns.Full() with { Outcome = RunOutcome.Running, EndedUtc = null };
        var withoutChunk = TestRuns.Full(TestTimes.Start.AddHours(1)) with { Outcome = RunOutcome.Running, EndedUtc = null };
        var completed = TestRuns.Full(TestTimes.Start.AddHours(2));
        await store.CreateAsync(withChunk, CancellationToken.None);
        await store.CreateAsync(withoutChunk, CancellationToken.None);
        await store.CreateAsync(completed, CancellationToken.None);
        var chunkEnd = TestTimes.Start.AddMinutes(20);
        await store.AppendChunkAsync(TestRuns.Chunk(withChunk.Id, SampleChunkKind.Intervals1s, 0, chunkEnd, 1), CancellationToken.None);

        var count = await store.MarkOrphansFailedAsync(run => "app closed at " + run.StartedBy.DeviceName, CancellationToken.None);

        count.Should().Be(2);
        var first = await store.GetAsync(withChunk.Id, CancellationToken.None);
        first!.Outcome.Should().Be(RunOutcome.Failed("app closed at HQ"));
        first.EndedUtc.Should().Be(chunkEnd);
        (await store.GetAsync(withoutChunk.Id, CancellationToken.None))!.EndedUtc.Should().Be(withoutChunk.StartedUtc);
        (await store.GetAsync(completed.Id, CancellationToken.None))!.Outcome.Should().Be(RunOutcome.Completed);
    }

    [Fact]
    public async Task RunStore_MarkOrphans_SkipsMonitoringRuns()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var monitoring = TestRuns.Full(profile: ProfileKind.Monitoring) with { Outcome = RunOutcome.Running };
        await store.CreateAsync(monitoring, CancellationToken.None);

        var count = await store.MarkOrphansFailedAsync(_ => "app closed", CancellationToken.None);

        count.Should().Be(0);
        (await store.GetAsync(monitoring.Id, CancellationToken.None))!.Outcome.Should().Be(RunOutcome.Running);
    }

    [Fact]
    public async Task RunStore_ListForPeer_ReturnsOnlyRangeOrderedNewestFirst()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var from = TestTimes.Start;
        var to = TestTimes.Start.AddHours(2);
        var atFrom = TestRuns.Full(from);
        var inside = TestRuns.Full(from.AddHours(1));
        var atTo = TestRuns.Full(to);
        var before = TestRuns.Full(from.AddTicks(-1));
        var otherPeer = TestRuns.Full(from.AddMinutes(5)) with { PeerId = Domain.Devices.DeviceId.New() };
        foreach (var run in new[] { atFrom, inside, atTo, before, otherPeer })
        {
            await store.CreateAsync(run, CancellationToken.None);
        }

        var listed = await store.ListForPeerAsync(TestRuns.Peer, from, to, CancellationToken.None);

        listed.Select(item => item.RunId).Should().Equal(inside.Id, atFrom.Id);
        listed[0].Should().Be(RunListItem.From(inside));
    }

    [Fact]
    public async Task RunStore_ListForPeer_ExcludesMonitoringRuns()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var monitoring = TestRuns.Full(profile: ProfileKind.Monitoring);
        var quickCheck = TestRuns.Full(TestTimes.Start.AddMinutes(1), ProfileKind.QuickCheck);
        await store.CreateAsync(monitoring, CancellationToken.None);
        await store.CreateAsync(quickCheck, CancellationToken.None);

        var listed = await store.ListForPeerAsync(TestRuns.Peer, TestTimes.Start, TestTimes.Start.AddDays(1), CancellationToken.None);

        listed.Should().ContainSingle().Which.RunId.Should().Be(quickCheck.Id);
    }

    [Fact]
    public async Task RunStore_SaveNotes_ChangesOnlyLabelAndNotes()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var run = TestRuns.Full();
        await store.CreateAsync(run, CancellationToken.None);
        const string everyOtherColumn = "SELECT \"PeerId\" || \"Profile\" || \"IsInitiator\" || \"SpecJson\" || \"GrantedJson\" || \"PlanJson\" || " +
            "\"ProtocolVersion\" || \"State\" || \"OutcomeJson\" || \"StartedUtcTicks\" || \"EndedUtcTicks\" || \"StartedByUser\" || " +
            "\"StartedByDevice\" || \"SummaryJson\" || \"BadgesJson\" || \"FindingsJson\" || \"ThresholdsJson\" || \"VerdictJson\" || " +
            "\"PhasesJson\" || \"RttP50Us\" || \"LossPpm\" || \"JitterUs\" || \"ForwardMbps\" || \"ReverseMbps\" || \"TrustLevel\" FROM \"Runs\"";
        var before = await database.TextColumnAsync(everyOtherColumn);

        await store.SaveNotesAsync(run.Id, "baseline", "Measured before the change window.", CancellationToken.None);

        (await database.TextColumnAsync(everyOtherColumn)).Should().Equal(before);
        var stored = await store.GetAsync(run.Id, CancellationToken.None);
        stored!.Label.Should().Be("baseline");
        stored.Notes.Should().Be("Measured before the change window.");
    }

    [Fact]
    public async Task RunStore_SaveRunWithClocks_RoundTripsClockJson()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var own = new SntpMeasurement("time.example.lan", 0.3, 0.5, TestTimes.Start);
        var run = TestRuns.Full() with
        {
            LocalClock = new ClockStatus(ClockStatusKind.Synced, 0.5, null) { OwnCheck = own },
            PeerClock = new ClockStatus(ClockStatusKind.OutOfSync, null, "Clock at Branch-02 is wrong by about 40 ms"),
            TimeSteps = [new TimeStep(TestTimes.Start.AddMinutes(2), 120_000_000_000, 2_000)],
        };
        await store.CreateAsync(run, CancellationToken.None);

        var stored = await store.GetAsync(run.Id, CancellationToken.None);

        stored!.LocalClock.Should().Be(run.LocalClock);
        stored.PeerClock.Should().Be(run.PeerClock);
        stored.TimeSteps.Should().Equal(run.TimeSteps);
    }

    [Fact]
    public async Task RunStore_RunWithoutClock_LeavesClockJsonNull()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var run = TestRuns.Full();
        await store.CreateAsync(run, CancellationToken.None);

        var stored = await store.GetAsync(run.Id, CancellationToken.None);

        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM Runs WHERE ClockJson IS NULL")).Should().Be(1);
        stored!.LocalClock.Should().BeNull();
        stored.TimeSteps.Should().BeEmpty();
    }
}
