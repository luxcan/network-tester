using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// TCP handshake time (M-12), ms, over completed attempts that were not SYN-retransmitted. With 10 attempts p95 reads
/// "too few samples"; <see cref="SynRetransmitted"/> attempts still count as <see cref="Completed"/>.
/// </summary>
public sealed record ConnectTimeSummary(
    int Attempts,
    int Completed,
    double? MinMs,
    double? P50Ms,
    PercentileValue P95Ms,
    double? MaxMs,
    int Refused,
    int TimedOut,
    int Reset,
    int SynRetransmitted)
{
    public int Failures => Refused + TimedOut + Reset;
}
