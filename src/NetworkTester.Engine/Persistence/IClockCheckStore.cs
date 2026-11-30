using NetworkTester.Domain.Clock;

namespace NetworkTester.Engine.Persistence;

/// <summary>The <c>ClockChecks</c> table: every own SNTP check (contracts.md § 5.2, PRP 12).</summary>
public interface IClockCheckStore
{
    Task AppendAsync(SntpMeasurement measurement, CancellationToken ct);

    Task<SntpMeasurement?> LatestAsync(CancellationToken ct);
}
