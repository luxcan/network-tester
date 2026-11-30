using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Samples;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Clock;

/// <summary>
/// Echo samples (monotonic ns on each side) → <see cref="ClockOffsetSample"/>s in wall-clock ns: T1 / T4 through the
/// local anchor nearest the send time, T2 / T3 through the peer anchor nearest its receive time, so neither side's
/// crystal drift is baked in by one anchor (PRP 12 G10). Only small, received, non-warm-up probes that carry the
/// responder's times count. No peer anchor (an older peer) → no samples.
/// </summary>
internal static class ClockOffsetSampleBuilder
{
    public static ClockOffsetSample[] Build(ReadOnlySpan<EchoSample> samples, IReadOnlyList<ClockAnchorDto> localAnchors, IReadOnlyList<ClockAnchorDto> peerAnchors)
    {
        ArgumentNullException.ThrowIfNull(localAnchors);
        ArgumentNullException.ThrowIfNull(peerAnchors);
        if (localAnchors.Count == 0 || peerAnchors.Count == 0)
        {
            return [];
        }

        var local = Sorted(localAnchors);
        var peer = Sorted(peerAnchors);
        var result = new List<ClockOffsetSample>(samples.Length);
        foreach (var sample in samples)
        {
            if (sample.IsWarmup || sample.SizeClass != SizeClass.Small || sample.Status != EchoStatus.Received
                || sample.ReceiveNs is not { } receive || sample.ResponderReceiveNs is not { } responderReceive || sample.TurnaroundNs is not { } turnaround)
            {
                continue;
            }

            var localAnchor = Nearest(local, sample.SendNs);
            var peerAnchor = Nearest(peer, responderReceive);
            result.Add(new ClockOffsetSample(
                Wall(localAnchor, sample.SendNs),
                Wall(peerAnchor, responderReceive),
                Wall(peerAnchor, responderReceive + turnaround),
                Wall(localAnchor, receive)));
        }

        return [.. result];
    }

    private static ClockAnchorDto[] Sorted(IReadOnlyList<ClockAnchorDto> anchors) => [.. anchors.OrderBy(a => a.MonotonicNs)];

    private static long Wall(ClockAnchorDto anchor, long monotonicNs) => anchor.WallUtcNs + (monotonicNs - anchor.MonotonicNs);

    private static ClockAnchorDto Nearest(ClockAnchorDto[] sorted, long monotonicNs)
    {
        int low = 0, high = sorted.Length - 1;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (sorted[mid].MonotonicNs < monotonicNs)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        // low = the first anchor at or after the instant (or the last one); the one before may be nearer.
        if (low > 0 && monotonicNs - sorted[low - 1].MonotonicNs <= Math.Abs(sorted[low].MonotonicNs - monotonicNs))
        {
            return sorted[low - 1];
        }

        return sorted[low];
    }
}
