using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An in-memory <see cref="IGapStore"/>: overlapping gaps, a peer's plus the device-wide ones, oldest first.</summary>
internal sealed class InMemoryGapStore : IGapStore
{
    private readonly Lock _lock = new();
    private readonly List<Gap> _gaps = [];

    public Task<long> OpenAsync(Gap gap, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(gap);
        lock (_lock)
        {
            var stored = gap with { Id = _gaps.Count + 1 };
            _gaps.Add(stored);
            return Task.FromResult(stored.Id);
        }
    }

    public Task CloseAsync(long gapId, DateTimeOffset endUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            var index = _gaps.FindIndex(g => g.Id == gapId);
            if (index < 0)
            {
                throw new KeyNotFoundException($"No gap {gapId}.");
            }

            _gaps[index] = _gaps[index] with { EndUtc = endUtc };
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Gap>> ListAsync(DeviceId? peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<Gap>>([.. _gaps
                .Where(g => g.PeerId is null || (peerId is not null && g.PeerId == peerId))
                .Where(g => g.StartUtc < toUtc && (g.EndUtc ?? DateTimeOffset.MaxValue) > fromUtc)
                .OrderBy(g => g.StartUtc)]);
        }
    }
}
