namespace NetworkTester.Engine.Peers;

/// <summary>
/// The monitoring echo of a pair while this device runs it (PRP 14, P-5): since when, and the last time an echo came
/// back. <see cref="ReachabilityRules"/> reads it for "Degraded" when echoes stop while heartbeats go on (§8 Q6).
/// </summary>
internal sealed record EchoActivity(DateTimeOffset ActiveSinceUtc, DateTimeOffset? LastEchoUtc);
