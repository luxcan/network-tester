using Microsoft.EntityFrameworkCore;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Entities;

namespace NetworkTester.Storage.Stores;

/// <summary>The Activity log: rows whose texts the writer composed. Kept 180 days (FEATURES 2.5).</summary>
public sealed class ActivityLog(IDbContextFactory<NetworkTesterDbContext> contexts) : IActivityLog
{
    public async Task AppendAsync(ActivityEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        context.Activity.Add(new ActivityEntity
        {
            UtcTicks = entry.Utc.UtcTicks,
            Kind = entry.Kind,
            EventText = entry.EventText,
            DevicesText = entry.DevicesText,
            StartedByText = entry.StartedByText,
            GrantedText = entry.GrantedText,
            VolumeBytes = entry.VolumeBytes,
            OutcomeText = entry.OutcomeText,
            OutcomeTone = entry.OutcomeTone,
            RunId = entry.RunId?.Value,
            PeerId = entry.PeerId?.Value,
        });
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ActivityEntry>> QueryAsync(ActivityQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.Limit, nameof(query));
        var from = query.FromUtc.UtcTicks;
        var to = query.ToUtc.UtcTicks;
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var rows = context.Activity.AsNoTracking().Where(a => a.UtcTicks >= from && a.UtcTicks < to);
        if (query.PeerId is { } peerId)
        {
            rows = rows.Where(a => a.PeerId == peerId.Value);
        }

        if (query.Kind is { } kind)
        {
            rows = rows.Where(a => a.Kind == kind);
        }

        var found = await rows
            .OrderByDescending(a => a.UtcTicks)
            .ThenByDescending(a => a.Id)
            .Take(query.Limit)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return [.. found.Select(row => new ActivityEntry(
            row.Id,
            StoredTime.FromTicks(row.UtcTicks),
            row.Kind,
            row.EventText,
            row.DevicesText,
            row.StartedByText,
            row.GrantedText,
            row.VolumeBytes,
            row.OutcomeText,
            row.OutcomeTone,
            row.RunId is { } runId ? new RunId(runId) : null,
            row.PeerId is { } peer ? new DeviceId(peer) : null))];
    }
}
