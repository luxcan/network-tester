namespace NetworkTester.Domain.Latency;

/// <summary>The first level shift of a run (M-10): per-minute min RTT moved from <see cref="FromMs"/> to <see cref="ToMs"/>.</summary>
public sealed record LevelShift(double FromMs, double ToMs, DateTimeOffset AtUtc);
