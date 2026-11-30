using System.Data.Common;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Storage.Maintenance;

/// <summary>
/// The disk-space guard (FEATURES 2.5): pauses per-packet raw samples when free space falls below the floor or the
/// database reaches its budget, and records the pause as one device-wide LowDisk gap. Rollups, activity, settings,
/// logs and run rows are never paused. "Used" ignores freelist pages, because SQLite never shrinks the file (G5).
/// </summary>
public sealed partial class DiskSpaceGuard(
    IAppPaths paths,
    IDbContextFactory<NetworkTesterDbContext> contexts,
    IGapStore gaps,
    IDeviceStore devices,
    TimeProvider time,
    ILogger<DiskSpaceGuard> logger) : IRawSampleGate, IDisposable
{
    public const string LowDiskText = "Low disk: raw samples paused";

    internal const long ResumeExtraFreeBytes = 256L * 1000 * 1000;
    internal const double ResumeBudgetFraction = 0.95;
    internal static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(60);

    private const int SqliteFull = 13;

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private volatile bool _paused;
    private int _diskFullSignalled;
    private long? _lowDiskGapId;
    private DateTimeOffset? _pausedSinceUtc;
    private DiskFullMark? _diskFull;
    private long _lastRefreshUtcTicks;
    private long _budgetBytes = NetworkTesterDefaults.DiskBudgetBytes;
    private long _freeFloorBytes = NetworkTesterDefaults.FreeFloorBytes;

    public bool KeepRawSamples => !_paused;

    public string? PausedReason => _paused ? LowDiskText : null;

    /// <summary>The database's budget (<c>Storage.DiskBudgetBytes</c>), 5 GB by default.</summary>
    public long BudgetBytes
    {
        get => Interlocked.Read(ref _budgetBytes);
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            Interlocked.Exchange(ref _budgetBytes, value);
        }
    }

    /// <summary>The free space kept on the drive (<c>Storage.FreeFloorBytes</c>), 2 GB by default.</summary>
    public long FreeFloorBytes
    {
        get => Interlocked.Read(ref _freeFloorBytes);
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            Interlocked.Exchange(ref _freeFloorBytes, value);
        }
    }

    /// <summary>
    /// Measures, then pauses when free &lt; floor or used ≥ budget, and resumes only when free ≥ floor + 256 MB and
    /// used ≤ 95 % of the budget (hysteresis, § 8 Q6). After a write hit SQLITE_FULL, the used size at that moment is
    /// a ceiling too (a FAT32 file stops at 4 GiB with the drive far from full): the gate stays shut until used falls
    /// to 95 % of it or the drive gains 256 MB of free space.
    /// </summary>
    public async Task<StorageUsage> RefreshAsync(CancellationToken ct)
    {
        await _refreshLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var now = time.GetUtcNow();
            var used = await UsedBytesAsync(ct).ConfigureAwait(false);
            var free = FreeBytes();
            var budget = BudgetBytes;
            var floor = FreeFloorBytes;
            if (Interlocked.Exchange(ref _diskFullSignalled, 0) == 1)
            {
                _diskFull = new DiskFullMark(used, free);
            }

            var mustPause = free < floor || used >= budget || (_diskFull is { } full && used >= full.UsedBytes);
            var mayResume = free >= floor + ResumeExtraFreeBytes && used <= budget * ResumeBudgetFraction
                && (_diskFull is not { } mark || used <= mark.UsedBytes * ResumeBudgetFraction || free >= mark.FreeBytes + ResumeExtraFreeBytes);
            Interlocked.Exchange(ref _lastRefreshUtcTicks, now.UtcTicks);
            if (mustPause || (_paused && !mayResume))
            {
                await PauseAsync(now, used, budget, free, ct).ConfigureAwait(false);
            }
            else if (_paused || _lowDiskGapId is not null)
            {
                await ResumeAsync(now, ct).ConfigureAwait(false);
            }

            return new StorageUsage(used, budget, free, floor, _paused, PausedReason, now);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public void Dispose() => _refreshLock.Dispose();

    /// <summary>Whether a per-packet chunk may be written; re-measures at most every 60 s, and at once after SQLITE_FULL.</summary>
    internal async ValueTask<bool> AllowRawAsync(CancellationToken ct)
    {
        var last = Interlocked.Read(ref _lastRefreshUtcTicks);
        if (last == 0 || Volatile.Read(ref _diskFullSignalled) == 1 || time.GetUtcNow().UtcTicks - last >= RefreshInterval.Ticks)
        {
            await RefreshAsync(ct).ConfigureAwait(false);
        }

        return !_paused;
    }

    /// <summary>
    /// SQLITE_FULL from a write: pause now. The next refresh (the next per-packet chunk) takes the used size as a
    /// ceiling, stays paused, and records the LowDisk gap.
    /// </summary>
    internal void MarkDiskFull()
    {
        _paused = true;
        Interlocked.Exchange(ref _diskFullSignalled, 1);
    }

    internal static bool IsDiskFull(Exception ex) =>
        ex is SqliteException { SqliteErrorCode: SqliteFull }
        || ex is DbUpdateException { InnerException: SqliteException { SqliteErrorCode: SqliteFull } };

    private async Task PauseAsync(DateTimeOffset now, long used, long budget, long free, CancellationToken ct)
    {
        if (!_paused)
        {
            LogPaused(logger, used, budget, free);
        }

        _paused = true;
        _pausedSinceUtc ??= now;
        if (_lowDiskGapId is null)
        {
            try
            {
                var local = await devices.GetLocalAsync(ct).ConfigureAwait(false);
                _lowDiskGapId = await gaps.OpenAsync(new Gap(0, null, GapKind.LowDisk, _pausedSinceUtc.Value, null, local?.Name), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsDiskFull(ex))
            {
                // Stay paused; the next refresh tries again, with the gap starting when the pause did.
                LogGapNotRecorded(logger, ex);
            }
        }
    }

    private async Task ResumeAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (_lowDiskGapId is { } gapId)
        {
            await gaps.CloseAsync(gapId, now, ct).ConfigureAwait(false);
            _lowDiskGapId = null;
        }

        _paused = false;
        _pausedSinceUtc = null;
        _diskFull = null;
        LogResumed(logger);
    }

    /// <summary>(page_count − freelist_count) × page_size: the bytes the data really takes (G5).</summary>
    private async Task<long> UsedBytesAsync(CancellationToken ct)
    {
        var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (context.ConfigureAwait(false))
        {
            await context.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
            var connection = context.Database.GetDbConnection();
            var pages = await PragmaAsync(connection, "page_count", ct).ConfigureAwait(false);
            var freePages = await PragmaAsync(connection, "freelist_count", ct).ConfigureAwait(false);
            var pageSize = await PragmaAsync(connection, "page_size", ct).ConfigureAwait(false);
            return (pages - freePages) * pageSize;
        }
    }

    private static async Task<long> PragmaAsync(DbConnection connection, string pragma, CancellationToken ct)
    {
        var command = connection.CreateCommand();
        await using (command.ConfigureAwait(false))
        {
            command.CommandText = "PRAGMA " + pragma + ";";
            var value = await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return Convert.ToInt64(value, CultureInfo.InvariantCulture);
        }
    }

    private long FreeBytes() => new DriveInfo(Path.GetPathRoot(paths.DatabasePath)!).AvailableFreeSpace;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Low disk: raw samples paused ({UsedBytes} B used of {BudgetBytes} B budget, {FreeBytes} B free)")]
    private static partial void LogPaused(ILogger logger, long usedBytes, long budgetBytes, long freeBytes);

    [LoggerMessage(Level = LogLevel.Information, Message = "Disk space recovered: raw samples resumed")]
    private static partial void LogResumed(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Low disk: the LowDisk gap could not be recorded yet (disk full); retrying at the next check")]
    private static partial void LogGapNotRecorded(ILogger logger, Exception exception);

    /// <summary>What the database and drive measured at the first refresh after SQLITE_FULL.</summary>
    private readonly record struct DiskFullMark(long UsedBytes, long FreeBytes);
}
