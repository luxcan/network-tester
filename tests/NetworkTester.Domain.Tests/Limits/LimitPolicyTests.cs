using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Tests.Limits;

public class LimitPolicyTests
{
    private const string Responder = "Branch-02";
    private const string Requester = "HQ";

    private static readonly GrantContext s_free = new(Responder, Requester, HeavyLeaseFree: true, HeavyTestsInLastHour: 0);

    private static LinkSettings Link(int? speedMbps) => new(DeviceId.New(), speedMbps, true, true, false, false, null);

    private static TcpThroughputSpec Throughput(int rateMbps, TimeSpan? perDirection = null, int streams = NetworkTesterDefaults.ThroughputStreams) => new(
        TestDirection.InitiatorToResponder,
        rateMbps,
        perDirection ?? NetworkTesterDefaults.ThroughputDefaultDurationPerDirection,
        NetworkTesterDefaults.ThroughputOmit,
        streams,
        NetworkTesterDefaults.ThroughputWriteBytes,
        WindowOverrideBytes: null);

    private static UdpEchoSpec Large1400At50Pps(TimeSpan duration) =>
        UdpEchoSpec.Default(duration) with { SmallPayloadBytes = 1400, LargeEvery = 0 };

    [Fact]
    public void EchoBitsPerSecond_QuickCheckDefault_Is89120()
    {
        LimitPolicy.EchoBitsPerSecond(UdpEchoSpec.Default(NetworkTesterDefaults.QuickCheckDuration)).Should().Be(89_120);
    }

    [Fact]
    public void EchoBitsPerSecond_Large1400_Is571200_Monitoring100B_Is8000()
    {
        LimitPolicy.EchoBitsPerSecond(Large1400At50Pps(TimeSpan.FromMinutes(1))).Should().Be(571_200);

        var monitoring = UdpEchoSpec.UnderLoad(TimeSpan.FromHours(1)) with { RatePps = 10 };
        LimitPolicy.EchoBitsPerSecond(monitoring).Should().Be(8_000);
    }

    [Fact]
    public void IsHeavy_DefaultLatency_IsLight_OnBlankLink()
    {
        LimitPolicy.IsHeavy(UdpEchoSpec.Default(TimeSpan.FromMinutes(1)), Link(null)).Should().BeFalse();
    }

    [Fact]
    public void IsHeavy_Large1400At50pps_HeavyOn10Mbps_LightOn100Mbps()
    {
        var spec = Large1400At50Pps(TimeSpan.FromMinutes(1));

        LimitPolicy.IsHeavy(spec, Link(10)).Should().BeTrue();
        LimitPolicy.IsHeavy(spec, Link(100)).Should().BeFalse();
    }

    [Fact]
    public void IsHeavy_ThroughputAlways_ConnectAndMtuNever()
    {
        LimitPolicy.IsHeavy(Throughput(1), Link(10_000)).Should().BeTrue();
        LimitPolicy.IsHeavy(TcpConnectSpec.Default(NetworkTesterDefaults.DefaultInitialRto), Link(1)).Should().BeFalse();
        LimitPolicy.IsHeavy(PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, null), Link(1)).Should().BeFalse();
    }

    [Fact]
    public void HeavyThreshold_Is256kOrOnePercent_WhicheverHigher()
    {
        LimitPolicy.HeavyThresholdBitsPerSecond(Link(10)).Should().Be(256_000);
        LimitPolicy.HeavyThresholdBitsPerSecond(Link(800)).Should().Be(8_000_000);
        LimitPolicy.HeavyThresholdBitsPerSecond(Link(null)).Should().Be(1_000_000);
    }

    [Fact]
    public void Grant_ThroughputAboveLink_ClampsWithReasonSentence()
    {
        var decision = LimitPolicy.Grant(Throughput(800), DeviceLimits.Default, Link(600), s_free);

        decision.IsGranted.Should().BeTrue();
        decision.IsHeavy.Should().BeTrue();
        decision.Granted.Should().Be(Throughput(600));
        decision.Reasons.Should().Equal("Branch-02 allows at most 600 Mbit/s, so the test runs at that.");
    }

    [Fact]
    public void Grant_ThroughputBlankLink_ClampsTo100()
    {
        var decision = LimitPolicy.Grant(Throughput(500), DeviceLimits.Default, Link(null), s_free);

        decision.Granted.Should().Be(Throughput(100));
        decision.Reasons.Should().Equal("Branch-02 allows at most 100 Mbit/s, so the test runs at that.");
    }

    [Fact]
    public void Grant_DeviceLimitLowerThanLink_UsesDeviceLimit()
    {
        var limits = DeviceLimits.Default with { MaxThroughputMbps = 200 };

        var decision = LimitPolicy.Grant(Throughput(400), limits, Link(800), s_free);

        decision.Granted.Should().Be(Throughput(200));
        decision.Reasons.Should().Equal("Branch-02 allows at most 200 Mbit/s, so the test runs at that.");
    }

    [Fact]
    public void Grant_DurationAboveDeviceLimit_Clamps()
    {
        var limits = DeviceLimits.Default with { MaxDurationPerDirection = TimeSpan.FromMinutes(30) };

        var decision = LimitPolicy.Grant(Throughput(100, TimeSpan.FromHours(1)), limits, Link(800), s_free);

        decision.Granted.Should().Be(Throughput(100, TimeSpan.FromMinutes(30)));
        decision.Reasons.Should().Equal("Branch-02 allows at most 30 min each way, so each direction runs for that.");
    }

    [Fact]
    public void Grant_StreamsAboveLimit_Clamps()
    {
        var decision = LimitPolicy.Grant(Throughput(100, streams: 16), DeviceLimits.Default, Link(800), s_free);

        decision.Granted.Should().Be(Throughput(100, streams: 4));
        decision.Reasons.Should().Equal("Branch-02 allows at most 4 streams, so the test uses that.");
    }

    [Fact]
    public void Grant_ThroughputNotAllowed_RefusesNotAllowedNamingRequester()
    {
        var link = Link(800) with { AllowThroughputFromPeer = false };

        var decision = LimitPolicy.Grant(Throughput(100), DeviceLimits.Default, link, s_free);

        decision.IsGranted.Should().BeFalse();
        decision.Granted.Should().BeNull();
        decision.Reject.Should().Be(TestRejectReason.NotAllowed);
        decision.Reasons.Should().Equal("Branch-02 does not allow throughput tests from HQ.");
    }

    [Fact]
    public void Grant_HeavyLeaseTaken_RefusesBusy()
    {
        var decision = LimitPolicy.Grant(Throughput(100), DeviceLimits.Default, Link(800), s_free with { HeavyLeaseFree = false });

        decision.Reject.Should().Be(TestRejectReason.Busy);
        decision.IsHeavy.Should().BeTrue();
        decision.Reasons.Should().Equal("Branch-02 is busy with another heavy test; try again when it ends.");
    }

    [Fact]
    public void Grant_SixHeavyTestsThisHour_RefusesLimitExceeded()
    {
        var sixth = LimitPolicy.Grant(Throughput(100), DeviceLimits.Default, Link(800), s_free with { HeavyTestsInLastHour = 5 });
        var seventh = LimitPolicy.Grant(Throughput(100), DeviceLimits.Default, Link(800), s_free with { HeavyTestsInLastHour = 6 });

        sixth.IsGranted.Should().BeTrue();
        seventh.Reject.Should().Be(TestRejectReason.LimitExceeded);
        seventh.Reasons.Should().Equal("Branch-02 allows at most 6 heavy tests per hour; try again later.");
    }

    [Fact]
    public void Grant_LightEchoLeaseTaken_StillGranted()
    {
        var busy = s_free with { HeavyLeaseFree = false, HeavyTestsInLastHour = 99 };
        var echo = UdpEchoSpec.Default(TimeSpan.FromMinutes(1));

        var decision = LimitPolicy.Grant(echo, DeviceLimits.Default, Link(null), busy);

        decision.IsGranted.Should().BeTrue();
        decision.IsHeavy.Should().BeFalse();
        decision.Granted.Should().Be(echo);
    }

    [Fact]
    public void Grant_HeavyEchoLeaseTaken_RefusesBusy()
    {
        var decision = LimitPolicy.Grant(
            Large1400At50Pps(TimeSpan.FromMinutes(1)), DeviceLimits.Default, Link(10), s_free with { HeavyLeaseFree = false });

        decision.Reject.Should().Be(TestRejectReason.Busy);
    }

    [Fact]
    public void Grant_LightLatency25h_ClampsTo24h()
    {
        var decision = LimitPolicy.Grant(UdpEchoSpec.Default(TimeSpan.FromHours(25)), DeviceLimits.Default, Link(null), s_free);

        decision.Granted.Should().Be(UdpEchoSpec.Default(TimeSpan.FromHours(24)));
        decision.Reasons.Should().Equal("Branch-02 allows latency runs of at most 24 h, so the run lasts that.");
    }

    [Fact]
    public void Grant_HeavyLatency2h_ClampsTo1h()
    {
        var decision = LimitPolicy.Grant(Large1400At50Pps(TimeSpan.FromHours(2)), DeviceLimits.Default, Link(10), s_free);

        decision.IsHeavy.Should().BeTrue();
        decision.Granted.Should().Be(Large1400At50Pps(TimeSpan.FromHours(1)));
        decision.Reasons.Should().Equal("Branch-02 allows latency runs of at most 1 h, so the run lasts that.");
    }

    [Fact]
    public void Grant_EchoRateAboveLimit_ClampsWithReason()
    {
        var limits = DeviceLimits.Default with { MaxProbeRatePps = 500 };
        var echo = UdpEchoSpec.UnderLoad(TimeSpan.FromMinutes(1)) with { RatePps = 2000 };

        var decision = LimitPolicy.Grant(echo, limits, Link(10_000), s_free);

        decision.Granted.Should().Be(echo with { RatePps = 500 });
        decision.Reasons.Should().Equal("Branch-02 allows at most 500 probes per second, so the test sends that.");
    }

    [Fact]
    public void Grant_ConnectAboveCaps_ClampsEachWithReason()
    {
        var connect = new TcpConnectSpec(50, TimeSpan.FromMilliseconds(10), TimeSpan.FromMinutes(5));

        var decision = LimitPolicy.Grant(connect, DeviceLimits.Default, Link(null), s_free);

        decision.Granted.Should().Be(new TcpConnectSpec(10, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(60)));
        decision.Reasons.Should().Equal(
            "Branch-02 allows at most 10 connect tries, so the test makes that many.",
            "Branch-02 allows one connect try every 100 ms at most, so the tries are that far apart.",
            "Branch-02 allows a connect timeout of at most 1 min, so the test waits that long.");
        decision.IsHeavy.Should().BeFalse();
    }

    [Fact]
    public void Grant_MtuAboveCaps_ClampsEachWithReason()
    {
        var mtu = PathMtuSpec.Default(TestDirection.ResponderToInitiator, IpVersion.IPv6, null)
            with
        { TriesPerSize = 9, PerTryTimeout = TimeSpan.FromSeconds(30) };

        var decision = LimitPolicy.Grant(mtu, DeviceLimits.Default, Link(null), s_free);

        decision.Granted.Should().Be(mtu with { TriesPerSize = 3, PerTryTimeout = TimeSpan.FromSeconds(10) });
        decision.Reasons.Should().Equal(
            "Branch-02 allows at most 3 tries per size, so the test makes that many.",
            "Branch-02 allows at most 10 s per try, so the test waits that long.");
    }

    [Fact]
    public void Grant_NegativeDuration_RefusesLimitExceeded()
    {
        var echo = UdpEchoSpec.Default(TimeSpan.FromMinutes(1)) with { Duration = TimeSpan.FromSeconds(-1) };
        var throughput = Throughput(100, TimeSpan.FromSeconds(-10));

        foreach (TestSpec spec in new TestSpec[] { echo, throughput })
        {
            var decision = LimitPolicy.Grant(spec, DeviceLimits.Default, Link(800), s_free);

            decision.Reject.Should().Be(TestRejectReason.LimitExceeded);
            decision.Granted.Should().BeNull();
            decision.Reasons.Should().Equal("The request is outside what Network Tester accepts.");
        }
    }

    [Fact]
    public void Grant_ThroughputBelowFiveSecondsEachWay_Refuses_FiveSecondsAccepted()
    {
        var tooShort = LimitPolicy.Grant(Throughput(100, TimeSpan.FromSeconds(4)), DeviceLimits.Default, Link(800), s_free);
        var shortest = LimitPolicy.Grant(Throughput(100, TimeSpan.FromSeconds(5)), DeviceLimits.Default, Link(800), s_free);

        tooShort.Reject.Should().Be(TestRejectReason.LimitExceeded);
        tooShort.Reasons.Should().Equal("The request is outside what Network Tester accepts.");
        shortest.IsGranted.Should().BeTrue();
    }

    [Fact]
    public void Grant_ThroughputOmitWriteOrWindowOutOfBounds_Refuses()
    {
        TcpThroughputSpec[] hostile =
        [
            Throughput(100) with { Omit = TimeSpan.FromDays(3) },
            Throughput(100) with { Omit = NetworkTesterDefaults.ThroughputMinDurationPerDirection },
            Throughput(100) with { Omit = TimeSpan.FromSeconds(1.5) },
            Throughput(100) with { WriteBytes = NetworkTesterDefaults.ThroughputMaxWriteBytes + 1 },
            Throughput(100) with { WindowOverrideBytes = NetworkTesterDefaults.ThroughputMaxWindowOverrideBytes + 1 },
        ];
        foreach (var spec in hostile)
        {
            LimitPolicy.Grant(spec, DeviceLimits.Default, Link(800), s_free).Reject.Should().Be(TestRejectReason.LimitExceeded);
        }

        var largest = Throughput(100) with
        {
            WriteBytes = NetworkTesterDefaults.ThroughputMaxWriteBytes,
            WindowOverrideBytes = NetworkTesterDefaults.ThroughputMaxWindowOverrideBytes,
        };
        LimitPolicy.Grant(largest, DeviceLimits.Default, Link(800), s_free).Granted.Should().Be(largest);
    }

    [Fact]
    public void Grant_ConnectIntervalAboveTenSeconds_Refuses()
    {
        var oneDayApart = new TcpConnectSpec(10, TimeSpan.FromDays(1), TimeSpan.FromSeconds(5));
        var tenSecondsApart = oneDayApart with { Interval = NetworkTesterDefaults.MaxConnectInterval };

        LimitPolicy.Grant(oneDayApart, DeviceLimits.Default, Link(800), s_free).Reject.Should().Be(TestRejectReason.LimitExceeded);
        LimitPolicy.Grant(tenSecondsApart, DeviceLimits.Default, Link(800), s_free).IsGranted.Should().BeTrue();
    }

    [Fact]
    public void EchoBitsPerSecond_ExtremeSpec_SaturatesAndIsHeavy()
    {
        var extreme = UdpEchoSpec.Default(TimeSpan.FromMinutes(1)) with { RatePps = int.MaxValue, LargeEvery = int.MaxValue };

        LimitPolicy.EchoBitsPerSecond(extreme).Should().BeGreaterThan(int.MaxValue);
        LimitPolicy.IsHeavy(extreme, Link(800)).Should().BeTrue();
    }

    [Fact]
    public void DeviceLimits_OutsideAbsoluteCaps_Throw_AlsoThroughWith()
    {
        var invalid = new Func<DeviceLimits>[]
        {
            () => DeviceLimits.Default with { MaxStreams = 0 },
            () => DeviceLimits.Default with { MaxStreams = NetworkTesterDefaults.ThroughputMaxStreamsExpert + 1 },
            () => DeviceLimits.Default with { MaxProbeRatePps = 0 },
            () => DeviceLimits.Default with { MaxProbeRatePps = NetworkTesterDefaults.EchoMaxRatePps + 1 },
            () => DeviceLimits.Default with { MaxThroughputMbps = 0 },
            () => DeviceLimits.Default with { MaxHeavyTestsPerHour = -1 },
            () => DeviceLimits.Default with { MaxHeavyTestsPerHour = NetworkTesterDefaults.MaxHeavyTestsPerHour + 1 },
            () => DeviceLimits.Default with { MaxDurationPerDirection = TimeSpan.FromSeconds(4) },
            () => DeviceLimits.Default with { MaxDurationPerDirection = TimeSpan.FromSeconds(3601) },
            () => DeviceLimits.Default with { MaxLightLatencyDuration = TimeSpan.Zero },
            () => DeviceLimits.Default with { MaxHeavyLatencyDuration = TimeSpan.FromHours(2) },
            () => new DeviceLimits(null, TimeSpan.FromHours(1), 0, 1000, 6, TimeSpan.FromHours(24), TimeSpan.FromHours(1)),
        };
        foreach (var create in invalid)
        {
            create.Should().Throw<ArgumentOutOfRangeException>();
        }

        var expert = DeviceLimits.Default with { MaxStreams = NetworkTesterDefaults.ThroughputMaxStreamsExpert, MaxHeavyTestsPerHour = 0 };
        expert.MaxStreams.Should().Be(16);
        expert.MaxHeavyTestsPerHour.Should().Be(0);
    }

    [Fact]
    public void GrantContext_BlankNameOrNegativeCount_Throws()
    {
        var blank = () => new GrantContext(" ", Requester, true, 0);
        var blankWith = () => s_free with { RequesterName = "" };
        var negative = () => s_free with { HeavyTestsInLastHour = -1 };

        blank.Should().Throw<ArgumentException>();
        blankWith.Should().Throw<ArgumentException>();
        negative.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(71)]
    [InlineData(1473)]
    public void Grant_EchoPayload1473_Refuses(int largePayload)
    {
        var echo = UdpEchoSpec.Default(TimeSpan.FromMinutes(1)) with { LargePayloadBytes = largePayload };

        LimitPolicy.Grant(echo, DeviceLimits.Default, Link(800), s_free).Reject.Should().Be(TestRejectReason.LimitExceeded);
    }

    [Fact]
    public void Grant_EchoPayload1472_Accepted()
    {
        var echo = UdpEchoSpec.Default(TimeSpan.FromMinutes(1)) with { LargePayloadBytes = 1472 };

        LimitPolicy.Grant(echo, DeviceLimits.Default, Link(800), s_free).IsGranted.Should().BeTrue();
    }

    [Theory]
    [InlineData(IpVersion.IPv4, 548, 9000)]
    [InlineData(IpVersion.IPv4, 547, 1472)]
    [InlineData(IpVersion.IPv6, 1231, 1452)]
    [InlineData(IpVersion.IPv6, 1232, 8953)]
    [InlineData(IpVersion.IPv4, 1400, 1300)]
    public void Grant_MtuCeiling9000_Refuses(IpVersion family, int floor, int ceiling)
    {
        var mtu = PathMtuSpec.Default(TestDirection.InitiatorToResponder, family, null) with { FloorBytes = floor, CeilingBytes = ceiling };

        LimitPolicy.Grant(mtu, DeviceLimits.Default, Link(800), s_free).Reject.Should().Be(TestRejectReason.LimitExceeded);
    }

    [Fact]
    public void Grant_MtuAdmissionMaximum_Accepted()
    {
        var mtu = PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, null) with { CeilingBytes = 8972 };

        LimitPolicy.Grant(mtu, DeviceLimits.Default, Link(800), s_free).IsGranted.Should().BeTrue();
    }

    [Fact]
    public void Grant_NothingClamped_ReasonsEmpty_NeverRaises()
    {
        TestSpec[] withinLimits =
        [
            UdpEchoSpec.Default(TimeSpan.FromMinutes(1)),
            TcpConnectSpec.Default(NetworkTesterDefaults.DefaultInitialRto),
            Throughput(400),
            PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, TimeSpan.FromMilliseconds(40)),
        ];
        foreach (var spec in withinLimits)
        {
            var decision = LimitPolicy.Grant(spec, DeviceLimits.Default, Link(800), s_free);

            decision.Reasons.Should().BeEmpty();
            decision.Granted.Should().Be(spec);
        }

        var random = new Random(20261128);
        for (var i = 0; i < 500; i++)
        {
            var requested = Throughput(
                random.Next(1, 2000),
                TimeSpan.FromSeconds(random.Next(5, 7200)),
                random.Next(1, 32));
            var limits = DeviceLimits.Default with
            {
                MaxThroughputMbps = random.Next(2) == 0 ? null : random.Next(1, 1000),
                MaxDurationPerDirection = TimeSpan.FromSeconds(random.Next(5, 3601)),
                MaxStreams = random.Next(1, 16),
            };

            var granted = (TcpThroughputSpec)LimitPolicy.Grant(requested, limits, Link(random.Next(1, 1000)), s_free).Granted!;

            granted.RateMbps.Should().BeLessThanOrEqualTo(requested.RateMbps);
            granted.DurationPerDirection.Should().BeLessThanOrEqualTo(requested.DurationPerDirection);
            granted.Streams.Should().BeLessThanOrEqualTo(requested.Streams);
            var restored = granted with
            {
                RateMbps = requested.RateMbps,
                DurationPerDirection = requested.DurationPerDirection,
                Streams = requested.Streams,
            };
            restored.Should().Be(requested, "only the clamped fields change");
        }
    }

    [Fact]
    public void Grant_NullArguments_Throw()
    {
        var grant = () => LimitPolicy.Grant(null!, DeviceLimits.Default, Link(800), s_free);

        grant.Should().Throw<ArgumentNullException>();
    }
}
