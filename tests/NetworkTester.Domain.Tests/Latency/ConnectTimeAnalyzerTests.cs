using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Tests.Latency;

public class ConnectTimeAnalyzerTests
{
    private static ConnectAttempt Connected(int index, double ms, bool synRetransmitted = false) =>
        new(index, (long)(ms * 1_000_000), ConnectOutcome.Connected, synRetransmitted);

    [Fact]
    public void TenAttempts_P95TooFew_MinP50MaxValued()
    {
        var attempts = Enumerable.Range(0, 10).Select(i => Connected(i, 10 + i)).ToArray();

        var summary = ConnectTimeAnalyzer.Analyze(attempts);

        summary.Attempts.Should().Be(10);
        summary.Completed.Should().Be(10);
        summary.MinMs.Should().BeApproximately(10, 1e-9);
        summary.P50Ms.Should().BeApproximately(14, 1e-9);
        summary.MaxMs.Should().BeApproximately(19, 1e-9);
        summary.P95Ms.Should().Be(PercentileValue.TooFew);
        summary.Failures.Should().Be(0);
    }

    [Fact]
    public void SynRetransmitted_ExcludedFromStats_StillCompleted()
    {
        var rto = TimeSpan.FromSeconds(3);
        var slowNs = 3_100_000_000L;
        ConnectAttempt[] attempts =
        [
            Connected(0, 12),
            new(1, slowNs, ConnectOutcome.Connected, ConnectTimeAnalyzer.IsSynRetransmitted(slowNs, rto)),
            Connected(2, 14),
        ];

        var summary = ConnectTimeAnalyzer.Analyze(attempts);

        ConnectTimeAnalyzer.IsSynRetransmitted(2_999_999_999, rto).Should().BeFalse();
        ConnectTimeAnalyzer.IsSynRetransmitted(3_000_000_000, rto).Should().BeTrue();
        summary.Completed.Should().Be(3);
        summary.SynRetransmitted.Should().Be(1);
        summary.MaxMs.Should().BeApproximately(14, 1e-9);
    }

    [Fact]
    public void FailuresCountedByKind()
    {
        ConnectAttempt[] attempts =
        [
            Connected(0, 12),
            new(1, null, ConnectOutcome.Refused, false),
            new(2, null, ConnectOutcome.TimedOut, false),
            new(3, null, ConnectOutcome.Reset, false),
        ];

        var summary = ConnectTimeAnalyzer.Analyze(attempts);

        summary.Refused.Should().Be(1);
        summary.TimedOut.Should().Be(1);
        summary.Reset.Should().Be(1);
        summary.Failures.Should().Be(3);
        summary.Completed.Should().Be(1);
    }

    [Fact]
    public void NoAttempts_AllNull()
    {
        var summary = ConnectTimeAnalyzer.Analyze([]);

        summary.MinMs.Should().BeNull();
        summary.P95Ms.Should().Be(PercentileValue.None);
    }
}
