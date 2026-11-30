using System.Net;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Counters;
using NetworkTester.Platform.Windows.Interop;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Platform.Windows.Power;

namespace NetworkTester.Engine.Tests.PlatformWindows.Counters;

public sealed class WindowsHostMetricsSourceTests
{
    [Fact]
    public void DescribeRouteTo_Loopback_ReturnsAnInterface()
    {
        using var source = NewSource();

        var nic = source.DescribeRouteTo(IPAddress.Loopback);

        nic.InterfaceId.Should().NotBeEmpty("Windows always has a route to 127.0.0.1");
        nic.SpeedBps.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Sample_TwiceOneSecondApart_PercentagesInRange()
    {
        using var source = NewSource();
        var nic = source.DescribeRouteTo(IPAddress.Loopback);
        source.Sample(nic, 0, 0);
        await Task.Delay(TimeSpan.FromSeconds(1));

        var sample = source.Sample(nic, 0, 0);

        sample.CpuTotalPct.Should().BeInRange(0, 100);
        sample.BusiestCorePct.Should().BeInRange(sample.CpuTotalPct, 100);
        sample.OwnCpuPct.Should().BeInRange(0, 100);
        sample.TcpRetransmitPct.Should().BeInRange(0, 100);
        sample.InBps.Should().BeGreaterThanOrEqualTo(0);
        sample.OutBps.Should().BeGreaterThanOrEqualTo(0);
        sample.OtherTrafficBps.Should().BeGreaterThanOrEqualTo(0);
        sample.UdpReceiveDrops.Should().BeGreaterThanOrEqualTo(0);
        sample.UtcTicks.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Sample_NoRoute_CardFieldsEmpty()
    {
        using var source = NewSource();

        var sample = source.Sample(NicFacts.None, 0, 0);

        sample.NicName.Should().BeEmpty();
        sample.InBps.Should().Be(0);
        sample.OtherTrafficBps.Should().Be(0);
    }

    [Fact]
    public void Sample_TwoInterleavedCallers_EachCountsEveryDropOfItsOwnSeconds()
    {
        var clock = new FakeClock();
        var reads = 0u;
        var ip = new IpStatisticsReader(() => new IpStatisticsReader.Counters(10 * ++reads, 0, 0, 0, 0, 0));
        using var source = new WindowsHostMetricsSource(
            clock, clock.Time, new AdapterDuplexReader(NullLogger<AdapterDuplexReader>.Instance), NullLogger<WindowsHostMetricsSource>.Instance, ip);
        NicFacts[] callers = [NicFacts.None with { }, NicFacts.None with { }];
        var drops = new long[2];

        for (var call = 0; call < 7; call++)
        {
            // Ticks 0.6 s apart, alternating: every call re-reads the system counters (10 more drops each read).
            drops[call % 2] += source.Sample(callers[call % 2], 0, 0).UdpReceiveDrops;
            clock.Time.Advance(TimeSpan.FromSeconds(0.6));
        }

        reads.Should().Be(7);
        drops[0].Should().Be(60, "the first caller's reads 1 → 7: all of its seconds' drops, not only those since the other's read");
        drops[1].Should().Be(40, "the second caller's reads 2 → 6");
    }

    [Theory]
    [InlineData(100, 50, 400, 0)]
    [InlineData(500, 500, 400, 600)]
    public void OtherTraffic_InterfaceMinusTestBytes_NeverNegative(long inBps, long outBps, long testBps, long expected)
    {
        WindowsHostMetricsSource.OtherTrafficBps(inBps, outBps, testBps).Should().Be(expected);
    }

    [Fact]
    public void OwnCpuPercent_OfAllCores()
    {
        WindowsHostMetricsSource.OwnCpuPercent(1_000_000_000, 1_000_000_000, 8).Should().BeApproximately(12.5, 1e-9, "G4: one full core of eight");
        WindowsHostMetricsSource.OwnCpuPercent(5, 0, 8).Should().Be(0);
    }

    [Fact]
    public void WtsInfoEx_Layout_MatchesWindows()
    {
        Marshal.SizeOf<HostMetricsNativeMethods.WtsInfoEx>().Should().Be(232);
        Marshal.OffsetOf<HostMetricsNativeMethods.WtsInfoEx>(nameof(HostMetricsNativeMethods.WtsInfoEx.Data)).Should().Be(8, "the union is 8-byte aligned");
        Marshal.OffsetOf<HostMetricsNativeMethods.WtsInfoExLevel1W>(nameof(HostMetricsNativeMethods.WtsInfoExLevel1W.SessionFlags)).Should().Be(8);
    }

    [Fact]
    public void SessionInfo_ThisPc_ReadsThisProcessSessionAndAKnownLockFlag()
    {
        SessionLockState.TryRead(out var info).Should().BeTrue();

        info.SessionId.Should().Be((uint)System.Diagnostics.Process.GetCurrentProcess().SessionId, "the union starts at offset 8");
        info.SessionFlags.Should().BeOneOf([0, 1, -1], "WTS_SESSIONSTATE_LOCK, UNLOCK or UNKNOWN");
    }

    [Fact]
    public void IsSessionLocked_ThisPc_DoesNotThrow()
    {
        var act = () => SessionLockState.IsLocked();

        act.Should().NotThrow();
    }

    [Fact]
    public void PowerPlanName_ThisPc_NotBlank()
    {
        PowerPlanReader.ActivePlanName().Should().NotBeNullOrWhiteSpace();
        PowerPlanReader.KnownName(new Guid("381b4222-f694-41f0-9685-ff5bb260df2e")).Should().Be("Balanced");
        PowerPlanReader.KnownName(Guid.Empty).Should().BeNull();
    }

    [Fact]
    public void MibIfRow2_Layout_MatchesWindows()
    {
        Marshal.SizeOf<HostMetricsNativeMethods.MibIfRow2>().Should().Be(1_352);
        Marshal.OffsetOf<HostMetricsNativeMethods.MibIfRow2>(nameof(HostMetricsNativeMethods.MibIfRow2.Type)).Should().Be(1_128);
        Marshal.OffsetOf<HostMetricsNativeMethods.MibIfRow2>(nameof(HostMetricsNativeMethods.MibIfRow2.OperStatus)).Should().Be(1_156);
        Marshal.OffsetOf<HostMetricsNativeMethods.MibIfRow2>(nameof(HostMetricsNativeMethods.MibIfRow2.TransmitLinkSpeed)).Should().Be(1_192);
        Marshal.OffsetOf<HostMetricsNativeMethods.MibIfRow2>(nameof(HostMetricsNativeMethods.MibIfRow2.InOctets)).Should().Be(1_208);
        Marshal.OffsetOf<HostMetricsNativeMethods.MibIfRow2>(nameof(HostMetricsNativeMethods.MibIfRow2.OutOctets)).Should().Be(1_280);
        Marshal.SizeOf<HostMetricsNativeMethods.MibTcpStats>().Should().Be(60);
        Marshal.SizeOf<HostMetricsNativeMethods.MibUdpStats>().Should().Be(20);
    }

    private static WindowsHostMetricsSource NewSource() => new(
        new TimeProviderMonotonicClock(TimeProvider.System), TimeProvider.System, new AdapterDuplexReader(NullLogger<AdapterDuplexReader>.Instance),
        NullLogger<WindowsHostMetricsSource>.Instance);
}
