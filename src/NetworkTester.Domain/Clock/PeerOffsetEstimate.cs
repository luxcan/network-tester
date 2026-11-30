namespace NetworkTester.Domain.Clock;

/// <summary>
/// The peer cross-check estimate (M-19 step 3): offset = peer clock − this clock at the end of the samples, bound =
/// ± min RTT / 2, the drift of the peer's clock against this one, and how many fastest probes it rests on.
/// </summary>
public sealed record PeerOffsetEstimate(double OffsetMs, double BoundMs, double DriftPpm, int SampleCount);
