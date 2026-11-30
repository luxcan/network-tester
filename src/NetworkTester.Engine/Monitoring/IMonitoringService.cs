using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Monitoring;

/// <summary>Continuous monitoring (FEATURES 2.4, M-22): a pair's history for link detail, and whether it is paused.</summary>
public interface IMonitoringService
{
    /// <summary>Minute points for ranges up to 24 h, hour points beyond; the gaps and totals of the range (PRP 19 draws it).</summary>
    Task<LinkHistory> GetHistoryAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);

    /// <summary>True with "Latency run in progress" while a Latency run on the pair (either side) holds monitoring off.</summary>
    bool IsPausedFor(DeviceId peerId, out string? reason);
}
