using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Domain.Tests.HostMetrics;

public sealed class HostMetricsSummarizerTests
{
    [Fact]
    public void Summarize_TwoSides_TakesMaximaAndDeltas()
    {
        var local = HostSeries.Steady(TestTimes.Start, 5)
            .WithBusiest(2, 1, 97)
            .With(1, 1, s => s with { NicErrors = 2, NicDiscards = 1, UdpReceiveDrops = 3, OtherTrafficBps = 120_000_000, PacingCpuPct = 90 })
            .With(3, 1, s => s with { UdpReceiveDrops = 4, OutBps = 950_000_000, OwnCpuPct = 7.5 })
            .Build();
        var peer = HostSeries.Steady(TestTimes.Start, 5, busiest: 40)
            .With(0, 5, s => s with { Connection = ConnectionKind.WiFi, WifiSignalPct = 70 })
            .With(4, 1, s => s with { WifiSignalPct = 55 })
            .Build();

        var summary = HostMetricsSummarizer.Summarize(local, peer, "HQ", "Branch-02");

        summary.Local.DeviceName.Should().Be("HQ");
        summary.Local.MaxBusiestCorePct.Should().Be(97);
        summary.Local.MaxOwnCpuPct.Should().Be(7.5);
        summary.Local.MaxNicLoadPct.Should().BeApproximately(95, 1e-9, "950 Mbit/s out of a 1 Gbit/s card");
        summary.Local.NicErrors.Should().Be(2);
        summary.Local.NicDiscards.Should().Be(1);
        summary.Local.UdpReceiveDrops.Should().Be(7, "the per-second deltas are summed");
        summary.Local.MaxOtherTrafficBps.Should().Be(120_000_000);
        summary.Local.Connection.Should().Be(ConnectionKind.Wired);
        summary.Local.NicName.Should().Be("Ethernet");
        summary.Local.NicSpeedBps.Should().Be(Summaries.GigabitBps);
        summary.Local.FullDuplex.Should().BeTrue();
        summary.Peer!.DeviceName.Should().Be("Branch-02");
        summary.Peer.MaxBusiestCorePct.Should().Be(40);
        summary.Peer.Connection.Should().Be(ConnectionKind.WiFi);
        summary.Peer.MinWifiSignalPct.Should().Be(55);
    }

    [Fact]
    public void Summarize_PacingThreadSpinning_ExPacingPeakBelowMeasuredPeak()
    {
        var local = HostSeries.Steady(TestTimes.Start, 3, cpu: 30, busiest: 99).All(s => s with { PacingCpuPct = 95 }).Build();

        var summary = HostMetricsSummarizer.Summarize(local, [], "HQ", "Branch-02");

        summary.Local.MaxBusiestCorePct.Should().Be(99);
        summary.Local.MaxBusiestCoreExPacingPct.Should().Be(30, "99 − 95 = 4, floored at the 30 % total");
    }

    [Fact]
    public void Summarize_NoPeerSamples_PeerNull()
    {
        var summary = HostMetricsSummarizer.Summarize(HostSeries.Steady(TestTimes.Start, 2).Build(), [], "HQ", "Branch-02");

        summary.Peer.Should().BeNull("an older peer without host-metrics-v1 sends no host samples");
        summary.Local.TcpRetransmitPct.Should().BeApproximately(0.01, 1e-9);
    }

    [Fact]
    public void Summarize_NoLocalSamples_ZerosAndUnknownConnection()
    {
        var summary = HostMetricsSummarizer.Summarize([], [], "HQ", "Branch-02");

        summary.Local.Should().Be(new HostSideSummary("HQ", 0, 0, 0, string.Empty, 0, null, 0, 0, 0, 0, 0, 0, ConnectionKind.Unknown, null, false));
    }

    [Fact]
    public void Summarize_VpnSecondAmongWired_ConnectionIsVpn()
    {
        var local = HostSeries.Steady(TestTimes.Start, 3).With(1, 1, s => s with { Connection = ConnectionKind.Vpn, VpnAdapterInPath = true }).Build();

        var summary = HostMetricsSummarizer.Summarize(local, [], "HQ", "Branch-02");

        summary.Local.Connection.Should().Be(ConnectionKind.Vpn);
        summary.Local.VpnAdapterInPath.Should().BeTrue();
    }

    [Theory]
    [InlineData(99.0, 30.0, 95.0, 30.0)]
    [InlineData(99.0, 30.0, null, 99.0)]
    [InlineData(99.0, 30.0, 0.0, 99.0)]
    [InlineData(99.0, 10.0, 50.0, 49.0)]
    public void BusiestCoreExPacing_PacingSubtracted_FlooredAtTotal(double busiest, double total, double? pacing, double expected)
    {
        var sample = HostSeries.Steady(TestTimes.Start, 1, cpu: total, busiest: busiest).All(s => s with { PacingCpuPct = pacing }).Build()[0];

        sample.BusiestCoreExPacingPct.Should().Be(expected);
    }
}
