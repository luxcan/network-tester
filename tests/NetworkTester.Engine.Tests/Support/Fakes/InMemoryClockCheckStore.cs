using System.Collections.Concurrent;
using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An in-memory <see cref="IClockCheckStore"/>.</summary>
internal sealed class InMemoryClockCheckStore : IClockCheckStore
{
    public ConcurrentQueue<SntpMeasurement> Checks { get; } = new();

    public Task AppendAsync(SntpMeasurement measurement, CancellationToken ct)
    {
        Checks.Enqueue(measurement);
        return Task.CompletedTask;
    }

    public Task<SntpMeasurement?> LatestAsync(CancellationToken ct) =>
        Task.FromResult(Checks.OrderBy(c => c.AtUtc).LastOrDefault());
}
