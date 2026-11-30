using Microsoft.EntityFrameworkCore;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Entities;

namespace NetworkTester.Storage.Stores;

/// <summary>
/// Monitoring rollups, one row per pair and minute (or hour after retention). Never paused by the disk gate. Append is an
/// upsert on the key: a minute that monitoring merged (a segment realigned after a time step or restart, PRP 14 G5)
/// replaces its row instead of failing on the primary key.
/// </summary>
public sealed class RollupStore(IDbContextFactory<NetworkTesterDbContext> contexts) : IRollupStore
{
    public async Task AppendAsync(MinuteRollup rollup, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rollup);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var entity = ToEntity(rollup);
        var existing = await context.Rollups
            .FirstOrDefaultAsync(r => r.PeerId == entity.PeerId && r.MinuteUtcTicks == entity.MinuteUtcTicks, ct)
            .ConfigureAwait(false);
        if (existing is null)
        {
            context.Rollups.Add(entity);
        }
        else
        {
            context.Entry(existing).CurrentValues.SetValues(entity);
        }

        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MinuteRollup>> ListAsync(
        DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var from = fromUtc.UtcTicks;
        var to = toUtc.UtcTicks;
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var rows = await context.Rollups.AsNoTracking()
            .Where(r => r.PeerId == peerId.Value && r.MinuteUtcTicks >= from && r.MinuteUtcTicks < to)
            .OrderBy(r => r.MinuteUtcTicks)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return [.. rows.Select(ToRollup)];
    }

    internal static RollupEntity ToEntity(MinuteRollup rollup) => new()
    {
        PeerId = rollup.PeerId.Value,
        MinuteUtcTicks = rollup.MinuteUtc.UtcTicks,
        Sent = rollup.Sent,
        Received = rollup.Received,
        LostForward = rollup.LostForward,
        LostReverse = rollup.LostReverse,
        MinUs = rollup.MinUs,
        Histogram = rollup.HistogramBytes,
        JitterMeanUs = rollup.JitterMeanUs,
        LongestGapMs = rollup.LongestGapMs,
        UnderLoad = rollup.UnderLoad,
        Label = rollup.Label,
        Resolution = rollup.Resolution,
    };

    internal static MinuteRollup ToRollup(RollupEntity row) => new(
        new DeviceId(row.PeerId),
        StoredTime.FromTicks(row.MinuteUtcTicks),
        row.Sent,
        row.Received,
        row.LostForward,
        row.LostReverse,
        row.MinUs,
        row.Histogram,
        row.JitterMeanUs,
        row.LongestGapMs,
        row.UnderLoad,
        row.Label,
        IsHourly: row.Resolution == RollupResolution.Hour);
}
