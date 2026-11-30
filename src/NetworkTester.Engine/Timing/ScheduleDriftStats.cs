namespace NetworkTester.Engine.Timing;

/// <summary>
/// How late the pacer sent (measurement.md M-16 "Schedule drift"): <see cref="LateCount"/> of <see cref="Sent"/> left
/// more than <see cref="DriftLimitNs"/> after their slot; p99 by nearest rank (1 µs resolution up to 10 ms).
/// </summary>
public readonly record struct ScheduleDriftStats(long Sent, long LateCount, long DriftLimitNs, long P99DriftNs, long MaxDriftNs);
