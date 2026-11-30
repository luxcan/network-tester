using Microsoft.EntityFrameworkCore;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Entities;

namespace NetworkTester.Storage.Stores;

/// <summary>Outages, closed-app spans and device-wide gaps such as LowDisk.</summary>
public sealed class GapStore(IDbContextFactory<NetworkTesterDbContext> contexts) : IGapStore
{
    public async Task<long> OpenAsync(Gap gap, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(gap);
        if (gap.EndUtc is { } end && end < gap.StartUtc)
        {
            throw new ArgumentException("A gap cannot end before it starts.", nameof(gap));
        }

        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = new GapEntity
        {
            PeerId = gap.PeerId?.Value,
            Kind = gap.Kind,
            StartUtcTicks = gap.StartUtc.UtcTicks,
            EndUtcTicks = gap.EndUtc?.UtcTicks,
            DeviceName = gap.DeviceName,
        };
        context.Gaps.Add(row);
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
        return row.Id;
    }

    public async Task CloseAsync(long gapId, DateTimeOffset endUtc, CancellationToken ct)
    {
        var end = endUtc.UtcTicks;
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var changed = await context.Gaps
            .Where(g => g.Id == gapId)
            .ExecuteUpdateAsync(set => set.SetProperty(g => g.EndUtcTicks, end), ct)
            .ConfigureAwait(false);
        if (changed == 0)
        {
            throw new KeyNotFoundException($"No gap {gapId}.");
        }
    }

    public async Task<IReadOnlyList<Gap>> ListAsync(
        DeviceId? peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var from = fromUtc.UtcTicks;
        var to = toUtc.UtcTicks;
        Guid? peer = peerId?.Value;
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var rows = await context.Gaps.AsNoTracking()
            .Where(g => (g.PeerId == null || g.PeerId == peer)
                && g.StartUtcTicks < to
                && (g.EndUtcTicks == null || g.EndUtcTicks > from))
            .OrderBy(g => g.StartUtcTicks)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return [.. rows.Select(row => new Gap(
            row.Id,
            row.PeerId is { } id ? new DeviceId(id) : null,
            row.Kind,
            StoredTime.FromTicks(row.StartUtcTicks),
            StoredTime.FromTicks(row.EndUtcTicks),
            row.DeviceName))];
    }
}
