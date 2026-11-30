using Microsoft.EntityFrameworkCore;
using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Entities;

namespace NetworkTester.Storage.Stores;

/// <summary>The <c>ClockChecks</c> table (PRP 12): one row per own SNTP check, offset and bound in whole microseconds.</summary>
public sealed class ClockCheckStore(IDbContextFactory<NetworkTesterDbContext> contexts) : IClockCheckStore
{
    private const double MicrosecondsPerMs = 1_000;

    public async Task AppendAsync(SntpMeasurement measurement, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        ArgumentException.ThrowIfNullOrWhiteSpace(measurement.Server);
        if (!double.IsFinite(measurement.OffsetMs) || !double.IsFinite(measurement.BoundMs) || measurement.BoundMs < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(measurement), "The offset must be finite and the bound finite and not negative.");
        }

        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        context.ClockChecks.Add(new ClockCheckEntity
        {
            AtUtcTicks = measurement.AtUtc.UtcTicks,
            Server = measurement.Server,
            OffsetUs = ToMicroseconds(measurement.OffsetMs),
            BoundUs = ToMicroseconds(measurement.BoundMs),
        });
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<SntpMeasurement?> LatestAsync(CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.ClockChecks.AsNoTracking()
            .OrderByDescending(c => c.AtUtcTicks)
            .ThenByDescending(c => c.Id)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
        return row is null
            ? null
            : new SntpMeasurement(row.Server, row.OffsetUs / MicrosecondsPerMs, row.BoundUs / MicrosecondsPerMs, StoredTime.FromTicks(row.AtUtcTicks));
    }

    private static long ToMicroseconds(double ms) => (long)Math.Round(ms * MicrosecondsPerMs, MidpointRounding.AwayFromZero);
}
