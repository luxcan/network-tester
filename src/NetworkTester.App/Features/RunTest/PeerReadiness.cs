namespace NetworkTester.App.Features.RunTest;

/// <summary>
/// The Run test modal's header line state (TestModal.dc.html, FEATURES 2.4): the dot is Ok / Warn / TextMuted / Error.
/// <see cref="BusyHeavy"/> covers every "Quick check and Latency still work" case (a busy peer, this device serving a heavy
/// test, throughput not allowed): only the heavy cards are off.
/// </summary>
public enum PeerReadiness
{
    Ready,
    BusyHeavy,
    AppClosed,
    Unavailable,
}
