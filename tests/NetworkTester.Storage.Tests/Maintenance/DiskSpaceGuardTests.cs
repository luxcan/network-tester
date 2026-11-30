using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Maintenance;
using NetworkTester.Storage.Stores;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Maintenance;

public sealed class DiskSpaceGuardTests
{
    private static async Task<TestDatabase> CreateAsync()
    {
        var database = await TestDatabase.CreateAsync();
        await database.Get<IDeviceStore>().SaveLocalAsync(
            new LocalDevice(DeviceId.New(), "HQ", "hq.example.lan", "10.20.0.1:47200", null, 47200, 47201), CancellationToken.None);
        database.Get<DiskSpaceGuard>().FreeFloorBytes = 0;
        return database;
    }

    [Fact]
    public async Task DiskSpaceGuard_UsedAtBudget_PausesAndOpensOneLowDiskGap()
    {
        using var database = await CreateAsync();
        var guard = database.Get<DiskSpaceGuard>();
        guard.BudgetBytes = 1;

        var usage = await guard.RefreshAsync(CancellationToken.None);
        await guard.RefreshAsync(CancellationToken.None);

        guard.KeepRawSamples.Should().BeFalse();
        guard.PausedReason.Should().Be("Low disk: raw samples paused");
        usage.IsLowDisk.Should().BeTrue();
        usage.UsedBytes.Should().BePositive();
        var gaps = await database.Get<IGapStore>().ListAsync(null, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None);
        gaps.Should().ContainSingle().Which.Should().Be(new Gap(gaps[0].Id, null, GapKind.LowDisk, TestTimes.Start, null, "HQ"));
    }

    [Fact]
    public async Task DiskSpaceGuard_Recovers_ClosesGapWithEnd()
    {
        using var database = await CreateAsync();
        var guard = database.Get<DiskSpaceGuard>();
        guard.BudgetBytes = 1;
        var paused = await guard.RefreshAsync(CancellationToken.None);

        guard.BudgetBytes = (long)(paused.UsedBytes / 0.97);
        database.Time.Advance(TimeSpan.FromMinutes(5));
        await guard.RefreshAsync(CancellationToken.None);
        guard.KeepRawSamples.Should().BeFalse("above 95 % of the budget the gate stays shut (hysteresis)");

        guard.BudgetBytes = 1_000_000_000_000;
        database.Time.Advance(TimeSpan.FromMinutes(5));
        var resumed = await guard.RefreshAsync(CancellationToken.None);

        guard.KeepRawSamples.Should().BeTrue();
        guard.PausedReason.Should().BeNull();
        resumed.IsLowDisk.Should().BeFalse();
        var gap = (await database.Get<IGapStore>().ListAsync(null, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Should().ContainSingle().Subject;
        gap.StartUtc.Should().Be(TestTimes.Start);
        gap.EndUtc.Should().Be(TestTimes.Start.AddMinutes(10));
    }

    [Fact]
    public async Task DiskSpaceGuard_Paused_RollupAppendStillWrites()
    {
        using var database = await CreateAsync();
        var guard = database.Get<DiskSpaceGuard>();
        guard.BudgetBytes = 1;
        await guard.RefreshAsync(CancellationToken.None);
        var peer = DeviceId.New();

        await database.Get<IRollupStore>().AppendAsync(TestRollups.Minute(peer, TestTimes.Start, 1_000), CancellationToken.None);

        guard.KeepRawSamples.Should().BeFalse();
        (await database.Get<IRollupStore>().ListAsync(peer, TestTimes.Start, TestTimes.Start.AddMinutes(1), CancellationToken.None))
            .Should().ContainSingle();
    }

    [Fact]
    public async Task DiskSpaceGuard_UsedBytes_IgnoresFreelistPages()
    {
        using var database = await CreateAsync();
        var guard = database.Get<DiskSpaceGuard>();
        var peer = DeviceId.New();
        await using (var context = await database.Contexts.CreateDbContextAsync())
        {
            context.Rollups.AddRange(Enumerable.Range(0, 400).Select(i => RollupStoreRow(peer, i)));
            await context.SaveChangesAsync();
        }

        await database.ScalarAsync<long>("PRAGMA wal_checkpoint(TRUNCATE);");
        var before = await guard.RefreshAsync(CancellationToken.None);
        var lengthBefore = new FileInfo(database.Paths.DatabasePath).Length;

        await using (var context = await database.Contexts.CreateDbContextAsync())
        {
            await context.Database.ExecuteSqlRawAsync("DELETE FROM \"Rollups\" WHERE \"Sent\" % 2 = 0");
        }

        await database.ScalarAsync<long>("PRAGMA wal_checkpoint(TRUNCATE);");
        var after = await guard.RefreshAsync(CancellationToken.None);

        new FileInfo(database.Paths.DatabasePath).Length.Should().Be(lengthBefore, "SQLite never shrinks the file (G5)");
        after.UsedBytes.Should().BeLessThan(before.UsedBytes - (100 * 4096));
    }

    [Fact]
    public async Task DiskSpaceGuard_GapWriteHitsDiskFull_AppendChunkReturnsAndGapIsRecordedLater()
    {
        using var database = await CreateAsync();
        var gaps = new DiskFullGapStore(database.Get<IGapStore>()) { IsFull = true };
        using var guard = new DiskSpaceGuard(
            database.Paths, database.Contexts, gaps, database.Get<IDeviceStore>(), database.Time, NullLogger<DiskSpaceGuard>.Instance)
        {
            BudgetBytes = 1,
            FreeFloorBytes = 0,
        };
        var store = new RunStore(database.Contexts, guard, NullLogger<RunStore>.Instance);
        var runId = RunId.New();

        var append = () => store.AppendChunkAsync(TestRuns.Chunk(runId, SampleChunkKind.Echo, 0, TestTimes.Start, 1), CancellationToken.None);

        await append.Should().NotThrowAsync("a full disk never throws out of AppendChunkAsync (FEATURES 2.5)");
        guard.KeepRawSamples.Should().BeFalse();
        (await database.Get<IGapStore>().ListAsync(null, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Should().BeEmpty();

        gaps.IsFull = false;
        database.Time.Advance(DiskSpaceGuard.RefreshInterval);
        await append.Should().NotThrowAsync();

        guard.KeepRawSamples.Should().BeFalse();
        var gap = (await database.Get<IGapStore>().ListAsync(null, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Should().ContainSingle().Subject;
        gap.StartUtc.Should().Be(TestTimes.Start, "the gap starts when the pause did, not when it could first be written");
        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM \"RunSamples\"")).Should().Be(0);
    }

    [Fact]
    public async Task DiskSpaceGuard_MarkDiskFull_StaysPausedWithOneGapUntilTheDataShrinks()
    {
        using var database = await CreateAsync();
        var guard = database.Get<DiskSpaceGuard>();
        var peer = DeviceId.New();
        await using (var context = await database.Contexts.CreateDbContextAsync())
        {
            context.Rollups.AddRange(Enumerable.Range(0, 400).Select(i => RollupStoreRow(peer, i)));
            await context.SaveChangesAsync();
        }

        guard.MarkDiskFull();
        (await guard.AllowRawAsync(CancellationToken.None)).Should().BeFalse("SQLITE_FULL pauses at once, with the budget and the floor far away");
        database.Time.Advance(TimeSpan.FromMinutes(5));
        await guard.RefreshAsync(CancellationToken.None);
        guard.KeepRawSamples.Should().BeFalse("the used size at SQLITE_FULL is a ceiling until the data shrinks");

        await using (var context = await database.Contexts.CreateDbContextAsync())
        {
            await context.Database.ExecuteSqlRawAsync("DELETE FROM \"Rollups\" WHERE \"Sent\" % 2 = 0");
        }

        database.Time.Advance(TimeSpan.FromMinutes(5));
        await guard.RefreshAsync(CancellationToken.None);

        guard.KeepRawSamples.Should().BeTrue();
        var gap = (await database.Get<IGapStore>().ListAsync(null, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Should().ContainSingle().Subject;
        gap.Kind.Should().Be(GapKind.LowDisk);
        gap.StartUtc.Should().Be(TestTimes.Start);
        gap.EndUtc.Should().Be(TestTimes.Start.AddMinutes(10));
    }

    private static Entities.RollupEntity RollupStoreRow(DeviceId peer, int minute) => new()
    {
        PeerId = peer.Value,
        MinuteUtcTicks = TestTimes.Start.AddMinutes(minute).UtcTicks,
        Sent = minute,
        Received = minute,
        Histogram = new byte[8_192],
        Resolution = Domain.Latency.RollupResolution.Minute,
    };

    /// <summary>The real gap store, except that a write fails with SQLITE_FULL while <see cref="IsFull"/> is set.</summary>
    private sealed class DiskFullGapStore(IGapStore inner) : IGapStore
    {
        public bool IsFull { get; set; }

        public Task<long> OpenAsync(Gap gap, CancellationToken ct) =>
            IsFull ? throw DiskFull() : inner.OpenAsync(gap, ct);

        public Task CloseAsync(long gapId, DateTimeOffset endUtc, CancellationToken ct) =>
            IsFull ? throw DiskFull() : inner.CloseAsync(gapId, endUtc, ct);

        public Task<IReadOnlyList<Gap>> ListAsync(DeviceId? peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) =>
            inner.ListAsync(peerId, fromUtc, toUtc, ct);

        private static DbUpdateException DiskFull() =>
            new("An error occurred while saving the entity changes.", new SqliteException("SQLite Error 13: 'database or disk is full'.", 13));
    }
}
