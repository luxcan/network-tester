namespace NetworkTester.Domain.Samples;

/// <summary>One TCP connect try (M-12); <see cref="DurationNs"/> is null unless it connected.</summary>
public readonly record struct ConnectAttempt(int Index, long? DurationNs, ConnectOutcome Outcome, bool SynRetransmitted);
