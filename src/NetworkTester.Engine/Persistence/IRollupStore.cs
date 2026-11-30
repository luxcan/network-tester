using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;

namespace NetworkTester.Engine.Persistence;

public interface IRollupStore
{
    Task AppendAsync(MinuteRollup rollup, CancellationToken ct);

    /// <summary>Minute and hour rows in [from, to), oldest first.</summary>
    Task<IReadOnlyList<MinuteRollup>> ListAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}
