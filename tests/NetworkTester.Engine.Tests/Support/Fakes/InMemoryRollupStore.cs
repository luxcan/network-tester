using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An in-memory <see cref="IRollupStore"/>: [from, to), oldest first; append replaces a row of the same key (PRP 14).</summary>
internal sealed class InMemoryRollupStore : IRollupStore
{
    private readonly Lock _lock = new();
    private readonly List<MinuteRollup> _rollups = [];

    public Task AppendAsync(MinuteRollup rollup, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rollup);
        lock (_lock)
        {
            _rollups.RemoveAll(r => r.PeerId == rollup.PeerId && r.MinuteUtc == rollup.MinuteUtc);
            _rollups.Add(rollup);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MinuteRollup>> ListAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<MinuteRollup>>([.. _rollups
                .Where(r => r.PeerId == peerId && r.MinuteUtc >= fromUtc && r.MinuteUtc < toUtc)
                .OrderBy(r => r.MinuteUtc)]);
        }
    }
}
