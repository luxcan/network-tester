using Microsoft.EntityFrameworkCore;
using NetworkTester.Domain;
using NetworkTester.Domain.Latency;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Stores;

namespace NetworkTester.Storage.Maintenance;

/// <summary>
/// FEATURES 2.5 retention, run hourly by the Engine (PRP 08). Deletes go in batches of <see cref="BatchRows"/> so a
/// long purge never holds the write lock; minute rollups older than 30 days become one hour row per pair, with the
/// histograms merged (never averaged percentiles, M-2.2). Timeline notes, revoked identities, devices, settings and
/// run rows are never deleted in the MVP; the Logs table is capped by row count in the log writer instead.
/// </summary>
public sealed class RetentionService(
    IDbContextFactory<NetworkTesterDbContext> contexts,
    DiskSpaceGuard guard,
    TimeProvider time) : IStorageMaintenance
{
    internal const int BatchRows = 5_000;

    public Task<StorageUsage> GetUsageAsync(CancellationToken ct) => guard.RefreshAsync(ct);

    public async Task RunRetentionAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var rawCutoff = (now - NetworkTesterDefaults.RawSampleRetention).UtcTicks;
        foreach (var kind in SampleRetentionClass.PerPacketRawKinds)
        {
            await DeleteInBatchesAsync(c => c.RunSamples.Where(s => s.Kind == kind && s.EndUtcTicks < rawCutoff).OrderBy(s => s.EndUtcTicks), ct).ConfigureAwait(false);
        }

        var perSecondCutoff = (now - NetworkTesterDefaults.PerSecondSampleRetention).UtcTicks;
        foreach (var kind in SampleRetentionClass.PerSecondKinds)
        {
            await DeleteInBatchesAsync(c => c.RunSamples.Where(s => s.Kind == kind && s.EndUtcTicks < perSecondCutoff).OrderBy(s => s.EndUtcTicks), ct).ConfigureAwait(false);
        }

        await DownsampleMinuteRollupsAsync(now - NetworkTesterDefaults.MinuteRollupRetention, ct).ConfigureAwait(false);

        var hourCutoff = (now - NetworkTesterDefaults.HourlyRollupRetention).UtcTicks;
        await DeleteInBatchesAsync(c => c.Rollups.Where(r => r.Resolution == RollupResolution.Hour && r.MinuteUtcTicks < hourCutoff).OrderBy(r => r.MinuteUtcTicks), ct).ConfigureAwait(false);

        var gapCutoff = (now - NetworkTesterDefaults.GapRetention).UtcTicks;
        await DeleteInBatchesAsync(c => c.Gaps.Where(g => g.EndUtcTicks != null && g.EndUtcTicks < gapCutoff).OrderBy(g => g.EndUtcTicks), ct).ConfigureAwait(false);

        var activityCutoff = (now - NetworkTesterDefaults.ActivityRetention).UtcTicks;
        await DeleteInBatchesAsync(c => c.Activity.Where(a => a.UtcTicks < activityCutoff).OrderBy(a => a.UtcTicks), ct).ConfigureAwait(false);

        var clockCutoff = (now - NetworkTesterDefaults.ClockCheckRetention).UtcTicks;
        await DeleteInBatchesAsync(c => c.ClockChecks.Where(k => k.AtUtcTicks < clockCutoff).OrderBy(k => k.AtUtcTicks), ct).ConfigureAwait(false);

        await guard.RefreshAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Every whole hour before the cutoff hour: its minute rows of one pair are merged by
    /// <see cref="IntervalAggregator.MergeToHour"/> and replaced by one Hour row, keyed by the hour's first minute,
    /// in one transaction.
    /// </summary>
    private async Task DownsampleMinuteRollupsAsync(DateTimeOffset cutoff, CancellationToken ct)
    {
        var cutoffHourTicks = cutoff.UtcTicks - (cutoff.UtcTicks % TimeSpan.TicksPerHour);
        List<(Guid PeerId, long HourTicks)> hours;
        var listing = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (listing.ConfigureAwait(false))
        {
            var keys = await listing.Rollups.AsNoTracking()
                .Where(r => r.Resolution == RollupResolution.Minute && r.MinuteUtcTicks < cutoffHourTicks)
                .Select(r => new { r.PeerId, HourTicks = r.MinuteUtcTicks - (r.MinuteUtcTicks % TimeSpan.TicksPerHour) })
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false);
            hours = [.. keys.Select(k => (k.PeerId, k.HourTicks)).OrderBy(k => k.HourTicks)];
        }

        foreach (var (peerId, hourTicks) in hours)
        {
            await MergeHourAsync(peerId, hourTicks, ct).ConfigureAwait(false);
        }
    }

    private async Task MergeHourAsync(Guid peerId, long hourTicks, CancellationToken ct)
    {
        var endTicks = hourTicks + TimeSpan.TicksPerHour;
        var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (context.ConfigureAwait(false))
        {
            var transaction = await context.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await using (transaction.ConfigureAwait(false))
            {
                var minutes = context.Rollups.Where(r => r.PeerId == peerId
                    && r.Resolution == RollupResolution.Minute
                    && r.MinuteUtcTicks >= hourTicks
                    && r.MinuteUtcTicks < endTicks);
                var rows = await minutes.AsNoTracking().OrderBy(r => r.MinuteUtcTicks).ToListAsync(ct).ConfigureAwait(false);
                if (rows.Count == 0)
                {
                    return;
                }

                var hour = IntervalAggregator.MergeToHour([.. rows.Select(RollupStore.ToRollup)]);
                await minutes.ExecuteDeleteAsync(ct).ConfigureAwait(false);
                context.Rollups.Add(RollupStore.ToEntity(hour));
                await context.SaveChangesAsync(ct).ConfigureAwait(false);
                await transaction.CommitAsync(ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Oldest first: <paramref name="rows"/> is ordered, so each batch is a defined set (no EF Core 10102 warning).</summary>
    private async Task DeleteInBatchesAsync<T>(Func<NetworkTesterDbContext, IOrderedQueryable<T>> rows, CancellationToken ct)
        where T : class
    {
        int deleted;
        do
        {
            var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using (context.ConfigureAwait(false))
            {
                deleted = await rows(context).Take(BatchRows).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            }
        }
        while (deleted == BatchRows);
    }
}
