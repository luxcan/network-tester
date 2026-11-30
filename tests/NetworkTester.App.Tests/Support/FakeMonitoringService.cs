using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Monitoring;

namespace NetworkTester.App.Tests.Support;

/// <summary>Link detail's history seam: answers with <see cref="History"/> (fitted to the asked range) and records every query.</summary>
internal sealed class FakeMonitoringService : IMonitoringService
{
    private readonly Lock _lock = new();
    private readonly List<(DeviceId Peer, DateTimeOffset From, DateTimeOffset To)> _queries = [];

    /// <summary>Null = an empty history measured here.</summary>
    public LinkHistory? History { get; set; }

    public IReadOnlyList<(DeviceId Peer, DateTimeOffset From, DateTimeOffset To)> Queries
    {
        get
        {
            lock (_lock)
            {
                return [.. _queries];
            }
        }
    }

    public static LinkHistory.Totals EmptyTotals { get; } = new(null, PercentileValue.None, PercentileValue.None, PercentileValue.None,
        PercentileValue.None, 0, 0, null, null, null, null, null, null, null);

    public Task<LinkHistory> GetHistoryAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            _queries.Add((peerId, fromUtc, toUtc));
        }

        var history = History ?? new LinkHistory(peerId, fromUtc, toUtc, TimeSpan.FromMinutes(1), [], [], EmptyTotals,
            "Measured from HQ · 10 pps · 72 B", IsMeasuredHere: true);
        return Task.FromResult(history with { PeerId = peerId, FromUtc = fromUtc, ToUtc = toUtc });
    }

    public bool IsPausedFor(DeviceId peerId, out string? reason)
    {
        reason = null;
        return false;
    }
}
