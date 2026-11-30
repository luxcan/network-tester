using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Clock;

/// <summary>Clock anchors (protocol.md P-4.1 <c>clockAnchor</c>, PRP 12 G10): this device's wall and monotonic clocks read together.</summary>
internal static class ClockAnchors
{
    /// <summary>Wall clock as ns since 1970-01-01 UTC, monotonic as <see cref="IMonotonicClock.NowNs"/>.</summary>
    public static ClockAnchorDto Now(IMonotonicClock clock, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(time);
        var monotonicNs = clock.NowNs();
        return new ClockAnchorDto(NtpTimestamp.ToUnixNs(time.GetUtcNow()), monotonicNs);
    }
}
