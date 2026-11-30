using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using NetworkTester.Storage.Logging;
using NetworkTester.Storage.Tests.Support;

namespace NetworkTester.Storage.Tests.Logging;

public sealed class DbLoggerTests
{
    /// <summary>
    /// The caller never waits on SQLite: another connection holds the write lock for the whole run, so the writer is
    /// stuck in SQLite's busy wait, and every call still returns at once. The bound is per call at the 99.9th
    /// percentile; the single worst call may include a stop-the-world gen0 GC or a preemption by a busy machine, neither
    /// of which is a wait on SQLite.
    /// </summary>
    [Fact]
    [Trait("Category", "Timing")]
    public async Task DbLogger_100kEntriesFrom8Threads_NeverBlocksOver1ms()
    {
        const int threads = 8;
        const int perThread = 12_500;
        const int warmUpCalls = 2_000;
        using var database = await TestDatabase.CreateAsync();
        var logger = database.Get<DbLoggerProvider>().CreateLogger("NetworkTester.Engine.Runs");
        for (var i = 0; i < warmUpCalls; i++)
        {
            LogProbeBatch(logger, i);
        }

        await using var writeLock = new SqliteConnection(DatabaseInitializer.ConnectionString(database.Paths));
        await writeLock.OpenAsync();
        await using (var begin = writeLock.CreateCommand())
        {
            begin.CommandText = "BEGIN IMMEDIATE;";
            await begin.ExecuteNonQueryAsync();
        }

        var callTicks = Enumerable.Range(0, threads).Select(_ => new long[perThread]).ToArray();
        using var start = new Barrier(threads);
        var workers = Enumerable.Range(0, threads).Select(t => Task.Factory.StartNew(() =>
        {
            start.SignalAndWait();
            for (var i = 0; i < perThread; i++)
            {
                var before = Stopwatch.GetTimestamp();
                LogProbeBatch(logger, i);
                callTicks[t][i] = Stopwatch.GetTimestamp() - before;
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(10));
        await using (var rollback = writeLock.CreateCommand())
        {
            rollback.CommandText = "ROLLBACK;";
            await rollback.ExecuteNonQueryAsync();
        }

        var sorted = callTicks.SelectMany(ticks => ticks).Order().ToArray();
        var p999 = Milliseconds(sorted[(int)(sorted.Length * 0.999)]);
        var worst = Milliseconds(sorted[^1]);
        p999.Should().BeLessThan(1, "a caller never waits on SQLite");
        // 250 ms, not 50: under `dotnet test NetworkTester.sln` other assemblies run beside this one (Engine.Tests' loopback
        // throughput and self-test saturate every core), and one call was once preempted for 55.7 ms (PRP 05 Deviation 16).
        // A call caught in SQLite's busy wait would wait for the ROLLBACK after all the workers, far beyond either bound.
        worst.Should().BeLessThan(250, "only a GC pause or a preemption, never SQLite's busy wait (up to 30 s), may stretch one call");
    }

    private static double Milliseconds(long stopwatchTicks) => stopwatchTicks * 1_000.0 / Stopwatch.Frequency;
    [Fact]
    public async Task DbLogger_BeyondMaxRows_TrimsOldest()
    {
        const int maxRows = 1_000;
        using var database = await TestDatabase.CreateAsync();
        var provider = database.Get<DbLoggerProvider>();
        provider.MaxRows = maxRows;
        var logger = provider.CreateLogger("NetworkTester.Engine.Peers");

        for (var i = 0; i < 3 * maxRows; i++)
        {
            logger.Log(LogLevel.Warning, new EventId(7), i, null, (state, _) => "entry " + state);
        }

        await database.FlushLogsAsync();

        var count = await database.ScalarAsync<long>("SELECT COUNT(*) FROM \"Logs\"");
        count.Should().BeInRange(1, maxRows + LogWriterQueue.MaxBatchRows);
        (await database.TextColumnAsync("SELECT \"Message\" FROM \"Logs\" ORDER BY \"Id\" DESC LIMIT 1")).Should().Equal("entry 2999");
        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM \"Logs\" WHERE \"Message\" = 'entry 0'")).Should().Be(0);
    }

    [Fact]
    public async Task DbLogger_ChannelFull_CountsDropsAndWritesOneDroppedRow()
    {
        using var database = await TestDatabase.CreateAsync();
        var queue = new LogWriterQueue(
            DatabaseInitializer.ConnectionString(database.Paths), database.Paths.DatabasePath, database.Time, capacity: 10, start: false);
        await using var provider = new DbLoggerProvider(queue, database.Time);
        var logger = provider.CreateLogger("NetworkTester.Engine.Monitoring");
        for (var i = 0; i < 100; i++)
        {
            logger.Log(LogLevel.Information, default, i, null, (state, _) => "row " + state);
        }

        queue.Start();
        await provider.DisposeAsync();

        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM \"Logs\"")).Should().Be(11);
        (await database.TextColumnAsync($"SELECT \"Message\" FROM \"Logs\" WHERE \"Category\" = '{LogWriterQueue.DroppedCategory}'"))
            .Should().Equal("90 log entries were dropped");
    }

    [Fact]
    public async Task DbLogger_EfCoreCategoryBelowWarning_IsNotEnabled()
    {
        using var database = await TestDatabase.CreateAsync();
        var provider = database.Get<DbLoggerProvider>();

        provider.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").IsEnabled(LogLevel.Information).Should().BeFalse();
        provider.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").IsEnabled(LogLevel.Warning).Should().BeTrue();
        provider.CreateLogger("NetworkTester.Engine.Runs").IsEnabled(LogLevel.Information).Should().BeTrue();
        provider.CreateLogger("NetworkTester.Engine.Runs").IsEnabled(LogLevel.Debug).Should().BeFalse("Information is the default minimum");
    }

    [Fact]
    public async Task DbLogger_LongMessageAndException_AreTruncated()
    {
        using var database = await TestDatabase.CreateAsync();
        var logger = database.Get<DbLoggerProvider>().CreateLogger("NetworkTester.Engine.Runs");
        var exception = new InvalidOperationException(new string('e', 20_000));

        logger.Log(LogLevel.Error, new EventId(3), new string('m', 5_000), exception, (state, _) => state);
        await database.FlushLogsAsync();

        (await database.ScalarAsync<long>("SELECT length(\"Message\") FROM \"Logs\"")).Should().Be(DbLogger.MaxMessageLength);
        (await database.ScalarAsync<long>("SELECT length(\"Exception\") FROM \"Logs\"")).Should().Be(DbLogger.MaxExceptionLength);
        (await database.ScalarAsync<long>("SELECT \"Level\" FROM \"Logs\"")).Should().Be((long)LogLevel.Error);
    }

    private static void LogProbeBatch(ILogger logger, int i) =>
        logger.Log(LogLevel.Information, new EventId(i), i, null, (state, _) => "probe batch " + state);
}
