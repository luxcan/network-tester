using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Domain.Tests.Support;

namespace NetworkTester.Domain.Tests.Latency;

public class LatencyAnalyzerTests
{
    private static readonly LatencyAnalyzer s_analyzer = new();

    [Fact]
    public void Histogram_SameMicrosecondsAsAMonitoringMinute()
    {
        var builder = EchoSamples.Steady(3, 12);
        for (var i = 0; i < 3; i++)
        {
            builder = builder.ArriveAt(i, EchoSamples.SendNsOf(i) + EchoSamples.TurnaroundNs + 500_500);
        }

        var raw = builder.Build();
        var minute = IntervalAggregator.Minute(DeviceId.New(), EchoSamples.StartUtc, raw.Samples.Span, 0, 0, false, null);

        var run = s_analyzer.Analyze(raw);

        run.HistogramBytes.Should().Equal(minute.HistogramBytes);
        LogHistogram.FromBytes(run.HistogramBytes).ValueAtPercentile(50).Should().Be(501.5);
    }

    [Fact]
    public void HeadlineUsesSmallProbesOnly()
    {
        double Rtt(int i) => 12 + (i % 7 * 0.1);
        var smallOnly = s_analyzer.Analyze(EchoSamples.Steady(1_500, 0).Rtt(Rtt).Large(every: 10, extraMs: 0).Build());
        var withSlowLarge = s_analyzer.Analyze(EchoSamples.Steady(1_500, 0).Rtt(Rtt).Large(every: 10, extraMs: 5).Build());

        withSlowLarge.Small.Should().BeEquivalentTo(smallOnly.Small);
        withSlowLarge.Jitter.Should().BeEquivalentTo(smallOnly.Jitter);
        withSlowLarge.HistogramBytes.Should().Equal(smallOnly.HistogramBytes);
        withSlowLarge.Large!.MinMs!.Value.Should().BeGreaterThan(smallOnly.Large!.MinMs!.Value + 4.9);
    }

    [Fact]
    public void QuickCheckDefaults_P99AndPdvValued()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(1_500, 12).Rtt(i => 12 + (i % 20 * 0.1)).Large(every: 10).Warmup(5).Build());

        summary.Small.Count.Should().BeGreaterThanOrEqualTo(1_000);
        summary.Small.P99Ms.TooFewSamples.Should().BeFalse();
        summary.Small.P99Ms.Value.Should().NotBeNull();
        summary.Small.PdvMs.Value!.Value.Should().BeApproximately(summary.Small.P99Ms.Value!.Value - summary.Small.MinMs!.Value, 1e-12);
        summary.Large!.P99Ms.Should().Be(PercentileValue.TooFew);
        summary.Large.PdvMs.Should().Be(PercentileValue.TooFew);
    }

    [Fact]
    public void Stats_MinP50AvgMax()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(4, 0).Rtt(i => new[] { 10.0, 12, 11, 15 }[i]).Build());

        summary.Small.MinMs.Should().BeApproximately(10, 1e-9);
        summary.Small.P50Ms.Should().BeApproximately(11, 1e-9);
        summary.Small.AvgMs.Should().BeApproximately(12, 1e-9);
        summary.Small.MaxMs.Should().BeApproximately(15, 1e-9);
        summary.Small.RawAvgMs.Should().BeApproximately(12.05, 1e-9);
        summary.Small.P95Ms.Should().Be(PercentileValue.TooFew);
        summary.Large.Should().BeNull();
        summary.LargeLoss.Should().BeNull();
    }

    [Fact]
    public void NegativeNetworkRtt_DiscardedAndCounted()
    {
        var samples = EchoSamples.Steady(100, 10).BuildSamples();
        var bad = samples[50];
        samples[50] = new EchoSample(
            bad.Seq, bad.SizeClass, bad.PayloadBytes, bad.SendNs, bad.SendNs + 1_000, 5_000, null, EchoStatus.Received, false, null);
        var raw = EchoSamples.Steady(100, 10).Build() with { Samples = samples };

        var summary = s_analyzer.Analyze(raw);

        summary.DiscardedSamples.Should().Be(1);
        summary.Small.Count.Should().Be(99);
        summary.Small.MinMs.Should().BeApproximately(10, 1e-9);
    }

    [Fact]
    public void NoEchoesAtAll_NoEchoesTrue_NotJust100PercentLoss()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(100, 10).Lose([.. Enumerable.Range(0, 100)]).Build());

        summary.NoEchoes.Should().BeTrue();
        summary.ReturnPathBlocked.Should().BeFalse();
        summary.SmallLoss.LossPercent.Should().Be(100);
    }

    [Fact]
    public void ZeroSamples_NoEchoesFalse()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(0, 10).Build());

        summary.NoEchoes.Should().BeFalse();
        summary.Small.Count.Should().Be(0);
        summary.Duration.Should().Be(TimeSpan.Zero);
        summary.HistogramBytes.Should().Equal(0x00);
    }

    [Fact]
    public void ResponderGotAll_InitiatorNothing_ReturnPathBlocked()
    {
        var raw = EchoSamples.Steady(100, 10).LoseReverse([.. Enumerable.Range(0, 100)]).WithBitmap().Build();

        var summary = s_analyzer.Analyze(raw);

        summary.NoEchoes.Should().BeTrue();
        summary.ReturnPathBlocked.Should().BeTrue();
        summary.SmallLoss.LostReverse.Should().Be(100);
    }

    [Fact]
    public void MtuHint_LargeLost3Of30_SmallFine()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(300, 10).Large(every: 10).Lose(9, 99, 199).Build());

        summary.LargeLoss!.Lost.Should().Be(3);
        summary.MtuHint.Should().BeTrue();
    }

    [Fact]
    public void MtuHint_SendFailedMessageSize()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(300, 10).Large(every: 10).SendFailed(9).WithLocalPmtuCache(1400).Build());

        summary.LargeSendFailures.Should().Be(1);
        summary.LargeLoss!.Sent.Should().Be(29);
        summary.LargeLoss.Lost.Should().Be(0);
        summary.LocalPmtuCacheBytes.Should().Be(1400);
        summary.MtuHint.Should().BeTrue();
    }

    [Fact]
    public void NoMtuHint_WhenSmallAlsoLossy()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(300, 10).Large(every: 10).Lose(9, 99, 199, 0, 1, 2).Build());

        summary.SmallLoss.LossPercent!.Value.Should().BeGreaterThan(0.5);
        summary.MtuHint.Should().BeFalse();
    }

    [Fact]
    public void Warmup_ReportedSeparately()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(100, 10).Warmup(5).Lose(3).Build());

        summary.WarmupSent.Should().Be(5);
        summary.WarmupLost.Should().Be(1);
        summary.SmallLoss.Sent.Should().Be(95);
        summary.SmallLoss.Lost.Should().Be(0);
        summary.Small.Count.Should().Be(95);
    }

    [Fact]
    public void ShortRun_LevelShiftNotEvaluated()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(3_000, 10).Build());

        summary.LevelShiftEvaluated.Should().BeFalse();
        summary.LevelShift.Should().BeNull();
        summary.Duration.Should().Be(TimeSpan.FromMilliseconds(59_980));
        summary.FirstSendUtc.Should().Be(EchoSamples.StartUtc);
    }

    [Fact]
    public void LongRun_LevelShiftDetected()
    {
        const int perMinute = 300;
        var raw = EchoSamples.Steady(20 * perMinute, 12, intervalNs: 200_000_000).Rtt(i => i / perMinute >= 12 ? 19 : 12).Build();

        var summary = s_analyzer.Analyze(raw);

        summary.LevelShiftEvaluated.Should().BeTrue();
        summary.LevelShift.Should().Be(new LevelShift(12, 19, EchoSamples.StartUtc.AddMinutes(12)));
    }

    [Fact]
    public void Directional_PresentWithResponderTimes()
    {
        var summary = s_analyzer.Analyze(EchoSamples.Steady(500, 10).WithResponderTimes(1_000, 0).Loaded(TestDirection.InitiatorToResponder, 0, 10).Build());

        summary.Directional.Should().NotBeNull();
        summary.Directional!.Segments.Should().Be(1);
    }
}
