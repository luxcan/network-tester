using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Domain.Tests.Support;

namespace NetworkTester.Domain.Tests.Latency;

public class IntervalAggregatorTests
{
    private static readonly DeviceId s_peer = new(Guid.Parse("6f2b6a4e-1c1d-4d3e-9a51-0b7f3c2d1e0a"));
    private static readonly DateTimeOffset s_minute = new(2026, 3, 2, 9, 14, 0, TimeSpan.Zero);

    [Fact]
    public void PerSecond_MinP50MaxNotP99()
    {
        var raw = EchoSamples.Steady(100, 0).Rtt(i => 10 + (i % 50)).Build();

        var seconds = IntervalAggregator.PerSecond(raw);

        seconds.Should().HaveCount(2);
        var first = seconds[0];
        first.Second.Should().Be(0);
        first.StartUtc.Should().Be(EchoSamples.StartUtc);
        first.Sent.Should().Be(50);
        first.Received.Should().Be(50);
        first.MinMs.Should().BeApproximately(10, 1e-9);
        first.P50Ms.Should().BeApproximately(34, 1e-9);
        first.MaxMs.Should().BeApproximately(59, 1e-9);
        seconds[1].StartUtc.Should().Be(EchoSamples.StartUtc.AddSeconds(1));
    }

    [Fact]
    public void PerSecond_LostTickCountsLate()
    {
        var seconds = IntervalAggregator.PerSecond(EchoSamples.Steady(100, 10).Lose(3).Late(60).InFlight(99).Build());

        seconds[0].Lost.Should().Be(1);
        seconds[1].Lost.Should().Be(1);
        seconds[1].Sent.Should().Be(49);
        seconds[1].Received.Should().Be(48);
    }

    [Fact]
    public void PerSecond_UnderLoadFlagFromLoadDirection()
    {
        var seconds = IntervalAggregator.PerSecond(EchoSamples.Steady(150, 10).Loaded(TestDirection.ResponderToInitiator, 60, 90).Build());

        seconds[0].UnderLoad.Should().BeNull();
        seconds[1].UnderLoad.Should().Be(TestDirection.ResponderToInitiator);
        seconds[2].UnderLoad.Should().BeNull();
    }

    [Fact]
    public void Second_LiveEqualsBatch()
    {
        var builder = EchoSamples.Steady(250, 0).Rtt(i => 10 + Math.Sin(i) * 3).Lose(17).Large(every: 10, extraMs: 4);
        var raw = builder.Build();
        var samples = builder.BuildSamples();

        var batch = IntervalAggregator.PerSecond(raw);

        var live = new List<SecondInterval>();
        double? previous = null;
        var j = 0.0;
        for (var second = 0; second * 50 < samples.Length; second++)
        {
            var slice = samples.AsSpan(second * 50, Math.Min(50, samples.Length - (second * 50)));
            double? end = null, worst = null;
            foreach (var sample in slice)
            {
                if (sample.SizeClass != SizeClass.Small || sample.Status != EchoStatus.Received)
                {
                    continue;
                }

                var ms = sample.NetworkRttNs!.Value / 1e6;
                if (previous is { } before)
                {
                    j = RttJitterEstimator.Step(j, before, ms);
                    end = j;
                    worst = Math.Max(worst ?? 0, j);
                }

                previous = ms;
            }

            live.Add(IntervalAggregator.Second(second, EchoSamples.StartUtc.AddSeconds(second), slice, end, worst));
        }

        live.Should().BeEquivalentTo(batch, o => o.WithStrictOrdering());
    }

    [Fact]
    public void PerMinuteMinMs_NullForMinuteWithoutSmallEcho()
    {
        var raw = EchoSamples.Steady(30, 0, intervalNs: 10_000_000_000).Rtt(i => 10 + i).Lose(6, 7, 8, 9, 10, 11).Build();

        var minutes = IntervalAggregator.PerMinuteMinMs(raw);

        minutes.Should().HaveCount(5);
        minutes[0].Should().BeApproximately(10, 1e-9);
        minutes[1].Should().BeNull();
        minutes[2].Should().BeApproximately(22, 1e-9);
    }

    [Fact]
    public void Minute_SplitsLostForwardReverse_KeepsHistogram()
    {
        var samples = EchoSamples.Steady(600, 0, intervalNs: 100_000_000).Rtt(i => 10 + (i % 10)).Lose(100, 101, 102, 300).BuildSamples();

        var rollup = IntervalAggregator.Minute(s_peer, s_minute, samples, lostForward: 3, lostReverse: 1, underLoad: false, label: "after maintenance");

        rollup.Sent.Should().Be(600);
        rollup.Received.Should().Be(596);
        rollup.LostForward.Should().Be(3);
        rollup.LostReverse.Should().Be(1);
        rollup.MinUs.Should().Be(10_000);
        rollup.LongestGapMs.Should().Be(300);
        rollup.IsHourly.Should().BeFalse();
        rollup.Label.Should().Be("after maintenance");
        var histogram = LogHistogram.FromBytes(rollup.HistogramBytes);
        histogram.TotalCount.Should().Be(596);
        histogram.ValueAtPercentile(100).Should().BeApproximately(19_000, 19);
        rollup.JitterMeanUs.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Minute_NegativeLostCount_Throws()
    {
        var forward = () => IntervalAggregator.Minute(s_peer, s_minute, [], -1, 0, false, null);
        var reverse = () => IntervalAggregator.Minute(s_peer, s_minute, [], 0, -1, false, null);

        forward.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("lostForward");
        reverse.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("lostReverse");
    }

    [Fact]
    public void MergeToHour_MergesHistogram_MinOfMins_SumCounts()
    {
        var minutes = Enumerable.Range(0, 60).Select(m =>
        {
            var samples = EchoSamples.Steady(600, 10 + (m == 30 ? 0 : 1), intervalNs: 100_000_000).Lose(m == 59 ? [5] : []).BuildSamples();
            return IntervalAggregator.Minute(s_peer, s_minute.AddMinutes(m - 14), samples, m == 59 ? 1 : 0, m == 7 ? null : 0, m == 12, m == 3 ? "note" : null);
        }).ToArray();

        var hour = IntervalAggregator.MergeToHour(minutes);

        hour.IsHourly.Should().BeTrue();
        hour.MinuteUtc.Should().Be(new DateTimeOffset(2026, 3, 2, 9, 0, 0, TimeSpan.Zero));
        hour.Sent.Should().Be(36_000);
        hour.Received.Should().Be(35_999);
        hour.LostForward.Should().Be(1);
        hour.LostReverse.Should().BeNull();
        hour.MinUs.Should().Be(10_000);
        hour.UnderLoad.Should().BeTrue();
        hour.Label.Should().Be("note");
        hour.LongestGapMs.Should().Be(100);
        LogHistogram.FromBytes(hour.HistogramBytes).TotalCount.Should().Be(35_999);
    }

    [Fact]
    public void MergeToHour_MixedHoursOrPeers_Throws()
    {
        var a = IntervalAggregator.Minute(s_peer, s_minute, [], 0, 0, false, null);
        var b = a with { MinuteUtc = s_minute.AddHours(1) };
        var c = a with { PeerId = DeviceId.New() };

        FluentActions.Invoking(() => IntervalAggregator.MergeToHour([a, b])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => IntervalAggregator.MergeToHour([a, c])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => IntervalAggregator.MergeToHour([])).Should().Throw<ArgumentException>();
    }
}
