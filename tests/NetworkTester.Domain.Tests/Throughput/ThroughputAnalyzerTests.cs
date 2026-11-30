using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;

namespace NetworkTester.Domain.Tests.Throughput;

public class ThroughputAnalyzerTests
{
    private const long Second = 1_000_000_000;
    private const TestDirection Forward = TestDirection.InitiatorToResponder;

    private static long BytesPerSecond(double mbps) => (long)(mbps * 1e6 / 8);

    /// <summary>2 omit seconds, then <paramref name="mbpsPerSecond"/> one value per second, split evenly over the streams.</summary>
    private static ThroughputDirectionRaw Raw(
        double[] mbpsPerSecond,
        int rateMbps = 400,
        long? spanNs = null,
        int streams = 4,
        IReadOnlyList<StreamTcpStats>? stats = null,
        string autoTuning = "normal",
        double[]? streamShare = null)
    {
        var share = streamShare ?? Enumerable.Repeat(1.0 / streams, streams).ToArray();
        var intervals = new List<ThroughputInterval>();
        for (var s = 0; s < 2; s++)
        {
            intervals.Add(new ThroughputInterval(Forward, s, BytesPerSecond(900), true, share.Select(f => (long)(BytesPerSecond(900) * f)).ToArray()));
        }

        for (var i = 0; i < mbpsPerSecond.Length; i++)
        {
            var bytes = BytesPerSecond(mbpsPerSecond[i]);
            intervals.Add(new ThroughputInterval(Forward, i + 2, bytes, false, share.Select(f => (long)(bytes * f)).ToArray()));
        }

        var afterOmit = intervals.Where(i => !i.IsOmit).Sum(i => i.ReceivedBytes);
        return new ThroughputDirectionRaw(
            Forward,
            rateMbps,
            TimeSpan.FromSeconds(mbpsPerSecond.Length + 2),
            intervals,
            afterOmit,
            spanNs ?? (mbpsPerSecond.Length * Second),
            stats ?? [],
            autoTuning);
    }

    [Fact]
    public void Goodput_IsBytesAfterOmitOverSpan_NotMeanOfSeconds()
    {
        // Eight full seconds at 400 and a final 0.5 s at 400 Mbit/s that the receiver counted as 25 MB.
        var raw = Raw([400, 400, 400, 400, 400, 400, 400, 400, 200], spanNs: (8 * Second) + (Second / 2));

        var result = ThroughputAnalyzer.AnalyzeDirection(raw, null);

        result.GoodputMbps.Should().BeApproximately(400, 1e-9);
    }

    [Fact]
    public void P10P90_ExcludeOmitAndPartialSecond()
    {
        var raw = Raw([100, 200, 300, 400, 500, 600, 700, 800, 900, 1000, 5], spanNs: (10 * Second) + (Second / 10));

        var result = ThroughputAnalyzer.AnalyzeDirection(raw, null);

        result.P10Mbps.Should().BeApproximately(100, 1e-9);
        result.P90Mbps.Should().BeApproximately(900, 1e-9);
    }

    [Fact]
    public void StreamRatio_FastestOverSlowest()
    {
        var raw = Raw([340, 340, 340], streamShare: [100 / 340.0, 100 / 340.0, 100 / 340.0, 40 / 340.0]);

        var result = ThroughputAnalyzer.AnalyzeDirection(raw, null);

        result.StreamRatio!.Value.Should().BeApproximately(2.5, 1e-6);
        result.StreamMbps.Should().HaveCount(4);
        result.StreamMbps[3].Should().BeApproximately(40, 1e-3);
        result.AnyStreamEmpty.Should().BeFalse();
    }

    [Fact]
    public void StreamRatio_EmptyStream_NullAndFlagged()
    {
        var result = ThroughputAnalyzer.AnalyzeDirection(Raw([300, 300], streamShare: [0.5, 0.5, 0]), null);

        result.StreamRatio.Should().BeNull();
        result.AnyStreamEmpty.Should().BeTrue();
    }

    [Fact]
    public void ReachedRate_At95Percent()
    {
        ThroughputAnalyzer.AnalyzeDirection(Raw([380, 380, 380, 380]), null).ReachedRate.Should().BeTrue();
        ThroughputAnalyzer.AnalyzeDirection(Raw([379, 379, 379, 379]), null).ReachedRate.Should().BeFalse();
    }

    [Fact]
    public void WindowLimited_CwndOverRttMatchesGoodput()
    {
        var stats = Enumerable.Range(0, 4).Select(s => new StreamTcpStats(s, 40_000, 0, 100_000_000, 256 * 1024, "CUBIC")).ToArray();
        var raw = Raw([208, 208, 208, 208, 208, 208, 208, 208], stats: stats);

        var result = ThroughputAnalyzer.AnalyzeDirection(raw, null);

        (256 * 1024 * 8.0 / 40_000).Should().BeApproximately(52.4, 0.1);
        result.WindowLimited.Should().BeTrue();
        result.SmoothedRttMs.Should().Be(40);
        result.CongestionControl.Should().Be("CUBIC");
        result.RetransmitPct.Should().Be(0);
        ThroughputAnalyzer.AnalyzeDirection(Raw([100, 100, 100], stats: stats), null).WindowLimited.Should().BeFalse();
    }

    [Fact]
    public void WindowLimited_AutoTuningDisabled()
    {
        ThroughputAnalyzer.AnalyzeDirection(Raw([200, 200], autoTuning: "Disabled"), null).WindowLimited.Should().BeTrue();
        ThroughputAnalyzer.AnalyzeDirection(Raw([200, 200], autoTuning: "restricted"), null).WindowLimited.Should().BeTrue();
        ThroughputAnalyzer.AnalyzeDirection(Raw([390, 390], autoTuning: "disabled"), null).WindowLimited.Should().BeFalse();
        ThroughputAnalyzer.AnalyzeDirection(Raw([200, 200]), null).WindowLimited.Should().BeFalse();
    }

    [Fact]
    public void NoSenderStats_RetransmitAndRttNull()
    {
        var result = ThroughputAnalyzer.AnalyzeDirection(Raw([300, 300]), null);

        result.RetransmitPct.Should().BeNull();
        result.SmoothedRttMs.Should().BeNull();
        result.CongestionControl.Should().BeNull();
        result.StreamStats.Should().BeEmpty();
    }

    [Fact]
    public void RetransmitPct_RetransmittedOverSent()
    {
        StreamTcpStats[] stats =
        [
            new(0, 30_000, 1_000, 100_000, 65_536, "CUBIC"),
            new(1, 50_000, 0, 100_000, 65_536, "NewReno"),
            new(2, 40_000, 1_000, 200_000, 65_536, "CUBIC"),
        ];

        var result = ThroughputAnalyzer.AnalyzeDirection(Raw([300, 300], streams: 3, stats: stats), null);

        result.RetransmitPct.Should().BeApproximately(0.5, 1e-12);
        result.SmoothedRttMs.Should().Be(40);
        result.CongestionControl.Should().Be("CUBIC");
    }

    [Fact]
    public void PercentOfLinkSpeed_OnlyWhenLinkSet()
    {
        ThroughputAnalyzer.AnalyzeDirection(Raw([400, 400]), 500).PercentOfLinkSpeed.Should().BeApproximately(80, 1e-9);
        ThroughputAnalyzer.AnalyzeDirection(Raw([400, 400]), null).PercentOfLinkSpeed.Should().BeNull();
    }

    [Fact]
    public void Analyze_MissingDirection_IsNull()
    {
        var summary = ThroughputAnalyzer.Analyze(Raw([400]), null, null);

        summary.Forward.Should().NotBeNull();
        summary.Reverse.Should().BeNull();
    }

    [Fact]
    public void SuggestStreams_BdpFormula()
    {
        ThroughputAnalyzer.SuggestStreams(400, 40, "normal", 16).Should().Be(1);
        ThroughputAnalyzer.SuggestStreams(400, 40, "restricted", 16).Should().Be(1);
        ThroughputAnalyzer.SuggestStreams(1000, 200, "normal", 16).Should().Be(2);
        ThroughputAnalyzer.SuggestStreams(1000, 200, "restricted", 16).Should().Be(6);
        ThroughputAnalyzer.SuggestStreams(1000, 200, "restricted", 4).Should().Be(4);
        ThroughputAnalyzer.SuggestStreams(10, 0, "normal", 4).Should().Be(1);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1)]
    public void SuggestStreams_RttNotFiniteOrNegative_Throws(double rtt)
    {
        var suggest = () => ThroughputAnalyzer.SuggestStreams(400, rtt, "normal", 16);

        suggest.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("rttMs");
    }
}
