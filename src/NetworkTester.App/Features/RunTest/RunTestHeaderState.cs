namespace NetworkTester.App.Features.RunTest;

/// <summary>
/// The header line and what it blocks: <see cref="BlockAllReason"/> turns every card and Start off, <see cref="BlockHeavyReason"/>
/// only Throughput and Commission link. Each reason is the phrase after "Start is off: " (RunTestValidator).
/// </summary>
internal sealed record RunTestHeaderState(PeerReadiness Readiness, string Text, string? BlockAllReason, string? BlockHeavyReason);
