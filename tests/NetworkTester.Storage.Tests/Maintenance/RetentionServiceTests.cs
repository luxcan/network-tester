using NetworkTester.Domain;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Maintenance;

public sealed class RetentionServiceTests
{
    [Fact]
    public async Task Retention_RawEchoChunkOlderThan30Days_Deleted_PerSecondKept()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var runId = RunId.New();
        var old = TestTimes.Start - NetworkTesterDefaults.RawSampleRetention - TimeSpan.FromMinutes(1);
        var recent = TestTimes.Start - NetworkTesterDefaults.RawSampleRetention + TimeSpan.FromMinutes(1);
        await store.AppendChunkAsync(TestRuns.Chunk(runId, SampleChunkKind.Echo, 0, old, 1), CancellationToken.None);
        await store.AppendChunkAsync(TestRuns.Chunk(runId, SampleChunkKind.Echo, 1, recent, 2), CancellationToken.None);
        await store.AppendChunkAsync(TestRuns.Chunk(runId, SampleChunkKind.Intervals1s, 0, old, 3), CancellationToken.None);

        await database.Get<IStorageMaintenance>().RunRetentionAsync(CancellationToken.None);

        (await store.ReadChunksAsync(runId, SampleChunkKind.Echo, CancellationToken.None).ToListAsync())
            .Select(c => c.ChunkIndex).Should().Equal(1);
        (await store.ReadChunksAsync(runId, SampleChunkKind.Intervals1s, CancellationToken.None).ToListAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Retention_BatchedDeletes_LogNoUnorderedRowLimitWarning()
    {
        using var database = await TestDatabase.CreateAsync();

        await database.Get<IStorageMaintenance>().RunRetentionAsync(CancellationToken.None);
        await database.FlushLogsAsync();

        // EF Core's RowLimitingOperationWithoutOrderByWarning (10102): each hourly run used to add six to the capped Logs table.
        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM Logs WHERE EventId = 10102")).Should().Be(0);
    }

    [Fact]
    public async Task Retention_PerSecondChunkOlderThanTwoYears_Deleted()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var runId = RunId.New();
        var old = TestTimes.Start - NetworkTesterDefaults.PerSecondSampleRetention - TimeSpan.FromMinutes(1);
        await store.AppendChunkAsync(TestRuns.Chunk(runId, SampleChunkKind.ThroughputIntervals, 0, old, 1), CancellationToken.None);

        await database.Get<IStorageMaintenance>().RunRetentionAsync(CancellationToken.None);

        (await store.ReadChunksAsync(runId, SampleChunkKind.ThroughputIntervals, CancellationToken.None).ToListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Retention_ManyOldRawChunks_AllDeletedAcrossBatches()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IRunStore>();
        var runId = RunId.New();
        var old = TestTimes.Start - NetworkTesterDefaults.RawSampleRetention - TimeSpan.FromDays(1);
        await using (var context = await database.Contexts.CreateDbContextAsync())
        {
            context.RunSamples.AddRange(Enumerable.Range(0, 5_100).Select(i => new Entities.RunSampleEntity
            {
                RunId = runId.Value,
                Kind = SampleChunkKind.Connect,
                ChunkIndex = i,
                StartUtcTicks = old.UtcTicks,
                EndUtcTicks = old.UtcTicks,
                Payload = [1],
            }));
            await context.SaveChangesAsync();
        }

        await database.Get<IStorageMaintenance>().RunRetentionAsync(CancellationToken.None);

        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM \"RunSamples\"")).Should().Be(0);
    }

    [Fact]
    public async Task Retention_MinuteRollupsOlderThan30Days_BecomeOneHourRowWithMergedHistogram()
    {
        using var database = await TestDatabase.CreateAsync();
        var rollups = database.Get<IRollupStore>();
        var peer = DeviceId.New();
        var hour = new DateTimeOffset(2025, 12, 1, 8, 0, 0, TimeSpan.Zero);
        var all = new List<long>();
        for (var minute = 0; minute < 60; minute++)
        {
            long[] values = [10_000 + (minute * 100), 12_000 + (minute * 37), 30_000 + (minute * minute * 5)];
            all.AddRange(values);
            await rollups.AppendAsync(TestRollups.Minute(peer, hour.AddMinutes(minute), values), CancellationToken.None);
        }

        var recentMinute = TestTimes.Start.AddMinutes(-5);
        await rollups.AppendAsync(TestRollups.Minute(peer, recentMinute, 9_000), CancellationToken.None);

        await database.Get<IStorageMaintenance>().RunRetentionAsync(CancellationToken.None);

        var stored = await rollups.ListAsync(peer, hour.AddDays(-1), TestTimes.Start, CancellationToken.None);
        stored.Should().HaveCount(2);
        var merged = stored[0];
        merged.Resolution.Should().Be(RollupResolution.Hour);
        merged.MinuteUtc.Should().Be(hour);
        merged.Sent.Should().Be(60 * 4);
        merged.Received.Should().Be(60 * 3);
        merged.MinUs.Should().Be(10_000);
        var expected = new LogHistogram();
        foreach (var value in all)
        {
            expected.Record(value);
        }

        LogHistogram.FromBytes(merged.HistogramBytes).ValueAtPercentile(95).Should().Be(expected.ValueAtPercentile(95));
        stored[1].Resolution.Should().Be(RollupResolution.Minute);
    }

    [Fact]
    public async Task Retention_HourRollupsOlderThanTwoYears_Deleted()
    {
        using var database = await TestDatabase.CreateAsync();
        var rollups = database.Get<IRollupStore>();
        var peer = DeviceId.New();
        var tooOld = TestTimes.Start - NetworkTesterDefaults.HourlyRollupRetention - TimeSpan.FromHours(2);
        var kept = TestTimes.Start - NetworkTesterDefaults.HourlyRollupRetention + TimeSpan.FromHours(2);
        await rollups.AppendAsync(TestRollups.Minute(peer, tooOld, 1_000) with { IsHourly = true }, CancellationToken.None);
        await rollups.AppendAsync(TestRollups.Minute(peer, kept, 1_000) with { IsHourly = true }, CancellationToken.None);

        await database.Get<IStorageMaintenance>().RunRetentionAsync(CancellationToken.None);

        (await rollups.ListAsync(peer, DateTimeOffset.MinValue, TestTimes.Start, CancellationToken.None))
            .Select(r => r.MinuteUtc).Should().Equal(kept);
    }

    [Fact]
    public async Task Retention_ActivityOlderThan180Days_Deleted()
    {
        using var database = await TestDatabase.CreateAsync();
        var log = database.Get<IActivityLog>();
        ActivityEntry Entry(DateTimeOffset utc) => new(0, utc, ActivityKind.SettingsChanged, "Settings changed", "HQ", "a.lee", "", null, "Saved", OutcomeTone.Normal, null, null);
        await log.AppendAsync(Entry(TestTimes.Start - NetworkTesterDefaults.ActivityRetention - TimeSpan.FromMinutes(1)), CancellationToken.None);
        await log.AppendAsync(Entry(TestTimes.Start - TimeSpan.FromDays(1)), CancellationToken.None);

        await database.Get<IStorageMaintenance>().RunRetentionAsync(CancellationToken.None);

        (await log.QueryAsync(new ActivityQuery(null, null, DateTimeOffset.MinValue, TestTimes.Start, 10), CancellationToken.None))
            .Should().ContainSingle().Which.Utc.Should().Be(TestTimes.Start - TimeSpan.FromDays(1));
    }

    [Fact]
    public async Task Retention_ClosedGapsOlderThanTwoYearsAndOldClockChecks_Deleted_OpenGapKept()
    {
        using var database = await TestDatabase.CreateAsync();
        var gaps = database.Get<IGapStore>();
        var old = TestTimes.Start - NetworkTesterDefaults.GapRetention - TimeSpan.FromDays(1);
        await gaps.OpenAsync(new Gap(0, null, GapKind.HostDown, old, old.AddMinutes(5), "HQ"), CancellationToken.None);
        await gaps.OpenAsync(new Gap(0, null, GapKind.LowDisk, old, null, "HQ"), CancellationToken.None);
        await using (var context = await database.Contexts.CreateDbContextAsync())
        {
            var clockOld = TestTimes.Start - NetworkTesterDefaults.ClockCheckRetention - TimeSpan.FromMinutes(1);
            context.ClockChecks.Add(new Entities.ClockCheckEntity { AtUtcTicks = clockOld.UtcTicks, Server = "time.example.lan", OffsetUs = 300, BoundUs = 900 });
            context.ClockChecks.Add(new Entities.ClockCheckEntity { AtUtcTicks = TestTimes.Start.UtcTicks, Server = "time.example.lan", OffsetUs = 200, BoundUs = 800 });
            await context.SaveChangesAsync();
        }

        await database.Get<IStorageMaintenance>().RunRetentionAsync(CancellationToken.None);

        (await gaps.ListAsync(null, DateTimeOffset.MinValue, TestTimes.Start, CancellationToken.None))
            .Should().ContainSingle().Which.Kind.Should().Be(GapKind.LowDisk);
        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM \"ClockChecks\"")).Should().Be(1);
    }
}
