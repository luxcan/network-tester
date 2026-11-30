using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Verdicts;
using static NetworkTester.Domain.Tests.Support.Summaries;

namespace NetworkTester.Domain.Tests.Verdicts;

public class CallsVerdictEvaluatorTests
{
    public static TheoryData<string, CallsMetric, string> FailingCases => new()
    {
        { "loss", CallsMetric.Loss, "Not good for calls: loss 1.4 %, limit 1 %" },
        { "gap", CallsMetric.Gap, "Not good for calls: gap 340 ms, limit 200" },
        { "p95", CallsMetric.RttP95, "Not good for calls: RTT p95 320 ms, limit 300" },
        { "pdv", CallsMetric.Pdv, "Not good for calls: PDV 72 ms, limit 50" },
        { "forward", CallsMetric.ForwardJitter, "Not good for calls: HQ → Branch-02 jitter 34 ms, limit 30" },
        { "reverse", CallsMetric.ReverseJitter, "Not good for calls: Branch-02 → HQ jitter 34 ms, limit 30" },
    };

    public static TheoryData<string, bool> BoundaryCases => new()
    {
        { "loss", false },
        { "gap", true },
        { "p95", false },
        { "pdv", false },
        { "jitter", false },
    };

    [Fact]
    public void Pass_WithOneLoss_TextWordForWord()
    {
        var verdict = Judge(LatencyResult(), ProfileKind.CommissionLink);

        verdict.IsGood.Should().BeTrue();
        verdict.Level.Should().Be(Level.Green);
        verdict.FailingMetric.Should().BeNull();
        verdict.Text.Should().Be("Good for calls when idle: p95 14.1 ms, 1 of 2,900 lost, no gap over 20 ms");
        verdict.Failures.Should().BeEmpty();
        verdict.NotJudged.Should().BeEmpty();
    }

    [Fact]
    public void Pass_ZeroLoss_QuickCheck_MedianText()
    {
        var latency = LatencyResult() with { Small = Rtt(p50: 4.1, p95: 5.2), SmallLoss = Loss(lost: 0) };

        Judge(latency, ProfileKind.QuickCheck).Text.Should().Be("Good for calls: 4.1 ms median, no loss");
        Judge(latency, ProfileKind.Latency).Text.Should().Be("Good for calls: 4.1 ms median, no loss");
    }

    [Fact]
    public void Pass_ZeroLoss_CommissionLink_P95NoLoss()
    {
        var latency = LatencyResult() with { SmallLoss = Loss(lost: 0) };

        Judge(latency, ProfileKind.CommissionLink).Text.Should().Be("Good for calls when idle: p95 14.1 ms, no loss");
    }

    [Theory]
    [MemberData(nameof(FailingCases))]
    public void Fail_EachMetric_TextWordForWord(string metric, CallsMetric expectedMetric, string expectedText)
    {
        var verdict = Judge(Failing(metric), ProfileKind.Latency);

        verdict.IsGood.Should().BeFalse();
        verdict.Level.Should().Be(Level.Red);
        verdict.FailingMetric.Should().Be(expectedMetric);
        verdict.Text.Should().Be(expectedText);
        verdict.Failures.Should().Equal(expectedText);
    }

    [Fact]
    public void Fail_SeveralMetrics_NamesFirstInOrder_KeepsAll()
    {
        var latency = LatencyResult() with { Small = Rtt(pdv: 72), SmallLoss = Loss(sent: 1_000, lost: 14) };

        var verdict = Judge(latency, ProfileKind.Latency);

        verdict.FailingMetric.Should().Be(CallsMetric.Loss);
        verdict.Text.Should().Be("Not good for calls: loss 1.4 %, limit 1 %");
        verdict.Failures.Should().Equal("Not good for calls: loss 1.4 %, limit 1 %", "Not good for calls: PDV 72 ms, limit 50");
    }

    [Theory]
    [MemberData(nameof(BoundaryCases))]
    public void Boundaries(string metric, bool passes)
    {
        var latency = metric switch
        {
            "loss" => LatencyResult() with { SmallLoss = Loss(sent: 1_000, lost: 10) },
            "gap" => LatencyResult() with { SmallLoss = Loss(gapMs: 200) },
            "p95" => LatencyResult() with { Small = Rtt(p95: 300) },
            "pdv" => LatencyResult() with { Small = Rtt(pdv: 50) },
            _ => LatencyResult() with { Directional = Directional(reverseJitter: 30) },
        };

        Judge(latency, ProfileKind.Latency).IsGood.Should().Be(passes);
    }

    [Fact]
    public void PdvTooFewSamples_AmberNeverGreen()
    {
        var verdict = Judge(LatencyResult() with { Small = Rtt(pdv: null) }, ProfileKind.CommissionLink);

        verdict.IsGood.Should().BeFalse();
        verdict.Level.Should().Be(Level.Amber);
        verdict.FailingMetric.Should().BeNull();
        verdict.Text.Should().Be(
            "Good for calls when idle: p95 14.1 ms, 1 of 2,900 lost, no gap over 20 ms · PDV not judged: too few samples");
        verdict.NotJudged.Should().Equal("PDV not judged: too few samples");
    }

    [Fact]
    public void NoResponderTimes_JitterNotJudged_Amber()
    {
        var verdict = Judge(LatencyResult() with { Directional = null }, ProfileKind.CommissionLink);

        verdict.Level.Should().Be(Level.Amber);
        verdict.IsGood.Should().BeFalse();
        verdict.NotJudged.Should().Equal("Per-direction jitter not judged: no responder timestamps");
        verdict.Text.Should().EndWith(" · Per-direction jitter not judged: no responder timestamps");
    }

    [Fact]
    public void P95TooFew_AndNoLossSamples_EveryPhraseNamed()
    {
        var latency = LatencyResult() with { Small = Rtt(p95: null), SmallLoss = Loss(sent: 0, lost: 0, gapMs: 0) };

        var verdict = Judge(latency, ProfileKind.CommissionLink);

        verdict.Level.Should().Be(Level.Amber);
        verdict.NotJudged.Should().Equal("Loss not judged: no samples", "RTT p95 not judged: too few samples");
    }

    [Fact]
    public void JudgesPerDirectionJitter_NotRttJitter()
    {
        var latency = LatencyResult() with { Jitter = Jitter(meanMs: 40), Directional = Directional(10, 10) };

        Judge(latency, ProfileKind.Latency).IsGood.Should().BeTrue();
    }

    [Fact]
    public void NoEchoes_Red()
    {
        var verdict = Judge(LatencyResult() with { NoEchoes = true }, ProfileKind.QuickCheck);

        verdict.IsGood.Should().BeFalse();
        verdict.Level.Should().Be(Level.Red);
        verdict.FailingMetric.Should().Be(CallsMetric.Loss);
        verdict.Text.Should().Be("Not good for calls: no echoes");
    }

    [Fact]
    public void Text_HasNoFinalPeriod()
    {
        var texts = new[]
        {
            Judge(LatencyResult(), ProfileKind.Latency).Text,
            Judge(Failing("loss"), ProfileKind.Latency).Text,
            Judge(LatencyResult() with { Directional = null }, ProfileKind.Latency).Text,
            Judge(LatencyResult() with { NoEchoes = true }, ProfileKind.Latency).Text,
        };

        texts.Should().OnlyContain(t => !t.EndsWith('.'));
    }

    [Fact]
    public void UsesTheThresholdsPassedIn()
    {
        var strict = CallsThresholds.Provisional with { Version = 2, MaxRttP95Ms = 10 };

        var verdict = CallsVerdictEvaluator.Evaluate(LatencyResult(), strict, ProfileKind.Latency, Local, Peer);

        verdict.Text.Should().Be("Not good for calls: RTT p95 14.1 ms, limit 10");
    }

    private static CallsVerdict Judge(LatencySummary latency, ProfileKind profile) =>
        CallsVerdictEvaluator.Evaluate(latency, Calls, profile, Local, Peer);

    private static LatencySummary Failing(string metric) => metric switch
    {
        "loss" => LatencyResult() with { SmallLoss = Loss(sent: 1_000, lost: 14) },
        "gap" => LatencyResult() with { SmallLoss = Loss(gapMs: 340) },
        "p95" => LatencyResult() with { Small = Rtt(p95: 320) },
        "pdv" => LatencyResult() with { Small = Rtt(pdv: 72) },
        "forward" => LatencyResult() with { Directional = Directional(forwardJitter: 34) },
        _ => LatencyResult() with { Directional = Directional(reverseJitter: 34) },
    };
}
