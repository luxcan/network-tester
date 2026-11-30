namespace NetworkTester.Domain.Clock;

/// <summary>A wall-clock step (M-19): when, at which monotonic instant of this device, and by how much (+ forward).</summary>
public sealed record TimeStep(DateTimeOffset AtUtc, long MonotonicNs, double StepMs);
