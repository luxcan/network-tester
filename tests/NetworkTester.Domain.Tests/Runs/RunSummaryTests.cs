using System.Text.Json;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Tests.Support;
using NetworkTester.Domain.Throughput;

namespace NetworkTester.Domain.Tests.Runs;

public class RunSummaryTests
{
    [Fact]
    public void JsonRoundTrip_AllSummaries()
    {
        var analyzer = new LatencyAnalyzer();
        var latency = analyzer.Analyze(EchoSamples.Steady(1_500, 12)
            .Rtt(i => 12 + (i % 9 * 0.2))
            .Large(every: 10)
            .Warmup(5)
            .Lose([.. Enumerable.Range(400, 60)])
            .WithBitmap()
            .WithResponderTimes(100_000_000_000_000, 30)
            .Build());
        var loaded = EchoSamples.Steady(200, 30, 50_000_000).Loaded(TestDirection.InitiatorToResponder, 0, 200).Build();
        var intervals = Enumerable.Range(0, 5)
            .Select(s => new ThroughputInterval(TestDirection.ResponderToInitiator, s, 10_000_000, s < 2, s < 2 ? [5_000_000, 5_000_000] : [10_000_000, 0]))
            .ToArray();
        var throughputRaw = new ThroughputDirectionRaw(
            TestDirection.ResponderToInitiator, 100, TimeSpan.FromSeconds(5), intervals, 30_000_000, 3_000_000_000,
            [new StreamTcpStats(0, 40_000, 10, 1_000, 65_536, "CUBIC")], "normal");
        var summary = new RunSummary
        {
            Latency = latency,
            Connect = ConnectTimeAnalyzer.Analyze([new ConnectAttempt(0, 12_000_000, ConnectOutcome.Connected, false), new ConnectAttempt(1, null, ConnectOutcome.Refused, false)]),
            Throughput = ThroughputAnalyzer.Analyze(null, throughputRaw, 200),
            UnderLoad = LoadedLatencySummary.Compute(latency, loaded, null, latency),
            Mtu = MtuAnalyzer.Analyze([new MtuProbeResult(TestDirection.InitiatorToResponder, 1372, 1, true, false, false, false)], IpVersion.IPv4, null),
        };

        summary.Throughput!.Reverse!.AnyStreamEmpty.Should().BeTrue();
        summary.Latency!.SmallLoss.Bursts.Should().NotBeEmpty();

        var json = JsonSerializer.Serialize(summary);
        var copy = JsonSerializer.Deserialize<RunSummary>(json)!;

        copy.Should().BeEquivalentTo(summary);
        copy.Latency!.HistogramBytes.Should().Equal(summary.Latency.HistogramBytes);
    }

    [Fact]
    public void Empty_HasNoSummaries()
    {
        RunSummary.Empty.Latency.Should().BeNull();
        RunSummary.Empty.Mtu.Should().BeNull();
    }
}
