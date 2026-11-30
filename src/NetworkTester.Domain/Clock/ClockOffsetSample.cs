namespace NetworkTester.Domain.Clock;

/// <summary>
/// One echo probe in wall-clock nanoseconds since 1970-01-01 UTC: T1 (sent) and T4 (echo back) on this device's
/// clock, T2 (received) and T3 (echoed) on the peer's (M-19 step 3).
/// </summary>
public readonly record struct ClockOffsetSample(long T1WallNs, long T2WallNs, long T3WallNs, long T4WallNs);
