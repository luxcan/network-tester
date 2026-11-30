using NetworkTester.App.Features.RunDetail;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Features;

/// <summary>"Both devices, per second" (RunDetail.dc.html, M-20).</summary>
public sealed class HostMetricRowsTests
{
    [Fact]
    public void Build_MockupSample_MatchesRowTexts()
    {
        var rows = HostMetricRows.Build([SnapshotBuilder.HostSample(TestTimes.Start.UtcTicks)], [SnapshotBuilder.HostSample(TestTimes.Start.UtcTicks)]);

        rows.Select(r => r.Label).Should().Equal(
            "CPU total · busiest core", "Network Tester's own CPU", "Network card · now in / out", "Other traffic on the PC",
            "Card errors · discards", "UDP receive drops · TCP retransmits", "Connection");
        rows.Select(r => r.LocalText).Should().Equal(
            "18 % · 31 %", "6 %", "Ethernet 1 Gbit/s · 12 / 401 Mbit/s", "3 Mbit/s", "0 · 0", "0 · 0.01 %",
            "Wired · no VPN client · clock synced ±0.8 ms");
        rows.Select(r => r.LocalSpark is not null).Should().Equal(true, false, true, false, false, false, false);
        rows.Select(r => r.SparkIsNic).Should().Equal(false, false, true, false, false, false, false);
    }

    [Fact]
    public void Build_NoPeerSamples_PeerColumnDashes()
    {
        var rows = HostMetricRows.Build([SnapshotBuilder.HostSample(TestTimes.Start.UtcTicks)], []);

        rows.Should().OnlyContain(r => r.PeerText == "—" && r.PeerSpark == null);
    }

    [Fact]
    public void Build_CountersSummedOverTheRun_RatesFromTheLastSecond()
    {
        var rows = HostMetricRows.Build(
            [SnapshotBuilder.HostSample(1, errors: 2), SnapshotBuilder.HostSample(2, errors: 3) with { CpuTotalPct = 40 }], []);

        rows[4].LocalText.Should().Be("5 · 0", "errors and discards are summed (§ 8 Q13)");
        rows[0].LocalText.Should().Be("40 % · 31 %", "rates are the last second");
    }

    [Fact]
    public void Build_WiFiHalfDuplexAndVpn_Worded()
    {
        var wifi = SnapshotBuilder.HostSample(1) with { Connection = ConnectionKind.WiFi, WifiSignalPct = 62, FullDuplex = false, NicName = "Wi-Fi", NicSpeedBps = 100_000_000 };
        var vpn = SnapshotBuilder.HostSample(1) with { Connection = ConnectionKind.Vpn, VpnAdapterInPath = true };

        var rows = HostMetricRows.Build([wifi], [vpn]);

        rows[2].LocalText.Should().Be("Wi-Fi 100 Mbit/s half duplex · 12 / 401 Mbit/s");
        rows[6].LocalText.Should().Be("Wi-Fi 62 % · no VPN client · clock synced ±0.8 ms");
        rows[6].PeerText.Should().Be("VPN client adapter · clock synced ±0.8 ms");
    }

    [Fact]
    public void Build_LongRun_SparklinesDecimatedToMax100PointsKeepingMax()
    {
        var samples = Enumerable.Range(0, 3600)
            .Select(i => SnapshotBuilder.HostSample(i, busiestCorePct: i == 1234 ? 98 : 30))
            .ToList();

        var rows = HostMetricRows.Build(samples, []);

        rows[0].LocalSpark!.Count.Should().BeLessThanOrEqualTo(HostMetricRows.MaxSparkPoints);
        rows[0].LocalSpark!.Max().Should().Be(98, "the bucket maximum keeps a single spike visible");
    }
}
