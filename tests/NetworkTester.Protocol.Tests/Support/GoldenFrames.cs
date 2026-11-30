using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;
using static NetworkTester.Protocol.Tests.Support.GoldenValues;

namespace NetworkTester.Protocol.Tests.Support;

/// <summary>The 26 golden messages of PRP 06 § 6, one per message type (four for <c>TestRequest</c>); PRP 14 added MonitoringMinute.</summary>
internal static class GoldenFrames
{
    public static TheoryData<string> Names
    {
        get
        {
            var names = new TheoryData<string>();
            foreach (var frame in All)
            {
                names.Add(frame.Name);
            }

            return names;
        }
    }

    public static GoldenFrame Named(string name) => All.Single(frame => frame.Name == name);

    public static UdpEchoSpec EchoSpec { get; } = new(
        RatePps: 50,
        SmallPayloadBytes: 72,
        LargePayloadBytes: 1_300,
        LargeEvery: 10,
        Duration: TimeSpan.FromSeconds(30),
        WarmupProbes: 20,
        LateThreshold: TimeSpan.FromSeconds(3),
        Schedule: ProbeSchedule.Fixed,
        Dscp: 46,
        MeasureUnderLoad: false);

    public static ClockStatusDto Clock { get; } = new(ClockStatusKind.Synced, 1.2, null, 0.4, 1.2, Time);

    public static HostMetricsDto Host { get; } = new(
        UtcTicks: Time.UtcTicks,
        CpuTotalPct: 12.5,
        BusiestCorePct: 30.25,
        OwnCpuPct: 1.5,
        NicName: "Ethernet",
        NicSpeedBps: 1_000_000_000,
        FullDuplex: true,
        InBps: 120_000,
        OutBps: 118_000,
        OtherTrafficBps: 2_000,
        NicErrors: 0,
        NicDiscards: 0,
        UdpReceiveDrops: 0,
        TcpRetransmitPct: 0.0,
        Connection: ConnectionKind.Wired,
        WifiSignalPct: null,
        VpnAdapterInPath: false,
        ClockText: "Synced ±1.2 ms",
        PacingCpuPct: 3.5);

    public static BusyInfoDto Busy { get; } = new(OtherUserName, ThirdName, Time.AddMinutes(5));

    // Declared after the values it uses: static initialisers run in text order.
    public static IReadOnlyList<GoldenFrame> All { get; } = Build();

    private static List<GoldenFrame> Build()
    {
        var requestedBy = new RequestedByDto(UserName, LocalName);
        return
        [
            GoldenFrame.Of("Hello", MessageTypes.Hello, new HelloBody(
                1, 1, AppVersion, LocalDeviceId, LocalName, LocalHostname, HelloPurpose.Test, LocalNonce, StopwatchFrequency,
                OsBuild, [OsFeatures.Tls13, OsFeatures.IpRecvTtl, OsFeatures.HiresTimer], [.. Capabilities.All], UserName,
                LocalAddress, ControlPort, DataPort, UtcOffsetMinutes), null, 1),
            GoldenFrame.Of("HelloAck", MessageTypes.HelloAck, new HelloAckBody(
                1, AppVersion, PeerDeviceId, PeerName, PeerHostname, PeerNonce, StopwatchFrequency, OsBuild,
                [OsFeatures.Tls13, OsFeatures.IpRecvTtl, OsFeatures.IpRecvTos, OsFeatures.HiresTimer], [.. Capabilities.All],
                NatAddress, Clock, UtcOffsetMinutes), null, 1),
            GoldenFrame.Of("PairStart", MessageTypes.PairStart, new PairStartBody(CPacePoint, Filled(50, 0x66)), null, 2),
            GoldenFrame.Of("PairChallenge", MessageTypes.PairChallenge, new PairChallengeBody(CPacePoint, Filled(50, 0x77), CPaceTag), null, 2),
            GoldenFrame.Of("PairConfirm", MessageTypes.PairConfirm, new PairConfirmBody(CPaceTag), null, 3),
            GoldenFrame.Of("PairIdentity", MessageTypes.PairIdentity, new PairIdentityBody(
                PeerDeviceId, PeerName, PeerHostname, AppVersion, PeerFqdn, ControlPort, DataPort, Certificate), null, 3),
            GoldenFrame.Of("PairResult", MessageTypes.PairResult, new PairResultBody(
                DialBackResult.Ok, PeerAddress, ViaNat: false, PairCanDial.Both), null, 4),
            GoldenFrame.Of("TestRequest_UdpEcho", MessageTypes.TestRequest, new TestRequestBody(
                PhaseKind.Latency, EchoSpec, ProfileKind.QuickCheck, requestedBy, Preflight: false, Time), TestRunId, 2),
            GoldenFrame.Of("TestRequest_TcpConnect", MessageTypes.TestRequest, new TestRequestBody(
                PhaseKind.ConnectTime, new TcpConnectSpec(10, TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(4)),
                ProfileKind.QuickCheck, requestedBy, Preflight: false, Time), TestRunId, 3),
            GoldenFrame.Of("TestRequest_TcpThroughput", MessageTypes.TestRequest, new TestRequestBody(
                PhaseKind.ThroughputForward,
                new TcpThroughputSpec(TestDirection.InitiatorToResponder, 300, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), 4, 131_072, null),
                ProfileKind.CommissionLink, requestedBy, Preflight: true, Time), TestRunId, 4),
            GoldenFrame.Of("TestRequest_PathMtu", MessageTypes.TestRequest, new TestRequestBody(
                PhaseKind.FindMtu,
                new PathMtuSpec(TestDirection.ResponderToInitiator, IpVersion.IPv4, 548, 8_972, 3, TimeSpan.FromMilliseconds(300)),
                ProfileKind.CommissionLink, requestedBy, Preflight: false, Time), TestRunId, 5),
            GoldenFrame.Of("TestAccept", MessageTypes.TestAccept, new TestAcceptBody(
                TokenBytes, MacKey, EchoSpec with { RatePps = 40 },
                ["Branch-02 allows at most 40 probes per second, so the test runs at that"], 40_000, Heavy: false), TestRunId, 2),
            GoldenFrame.Of("TestReject_Busy", MessageTypes.TestReject, new TestRejectBody(
                TestRejectReason.Busy, "Branch-02 is running a throughput test", Busy), TestRunId, 2),
            GoldenFrame.Of("Start", MessageTypes.Start, new StartBody(), TestRunId, 6),
            GoldenFrame.Of("Progress", MessageTypes.Progress, new ProgressBody(
                5,
                new ResponderCountsDto(250, 0x89AB_CDEF, 1, 0, 0, Busy: false, CpuShort: false),
                Host,
                null,
                null,
                new ClockAnchorDto(Time.ToUnixTimeMilliseconds() * 1_000_000, 987_654_321_000)), TestRunId, 7),
            GoldenFrame.Of("Stop", MessageTypes.Stop, new StopBody(StopReason.User, LocalName, UserName), TestRunId, 8),
            GoldenFrame.Of("Result", MessageTypes.Result, new ResultBody(
                TestKind.UdpEcho,
                ResultResponder(),
                [new BadgeDto("cpuBound", Level.Green, "CPU had headroom on both devices")],
                HostSummary: Host,
                Chunk: 0,
                Last: true), TestRunId, 9),
            GoldenFrame.Of("ResultAck", MessageTypes.ResultAck, new ResultAckBody(new OutcomeDto(RunState.Completed, Partial: false)), TestRunId, 10),
            GoldenFrame.Of("Ping", MessageTypes.Ping, new PingBody(Reply: false), null, 5),
            GoldenFrame.Of("Bye", MessageTypes.Bye, new ByeBody(ByeReason.AppClosing), null, 6),
            GoldenFrame.Of("Error_WrongCode", MessageTypes.Error, new ErrorBody(ErrorCodes.WrongCode, "The code did not match.", 4), null, 3),
            GoldenFrame.Of("AddressAnnounce", MessageTypes.AddressAnnounce, new AddressAnnounceBody(PeerAddress), null, 7),
            GoldenFrame.Of("PeerStatus", MessageTypes.PeerStatus, new PeerStatusBody(Clock, AppVersion, Monitoring: true, Busy), null, 8),
            GoldenFrame.Of("ReachabilityRequest", MessageTypes.ReachabilityRequest, new ReachabilityRequestBody(ControlPort, DataPort), null, 9),
            GoldenFrame.Of("ReachabilityReport", MessageTypes.ReachabilityReport, new ReachabilityReportBody(
                ReachabilityResult.Ok, ReachabilityResult.Ok, ReachabilityResult.NoAnswer, Time), null, 10),
            GoldenFrame.Of("MonitoringMinute", MessageTypes.MonitoringMinute, new MonitoringMinuteBody(
                new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero), 600, 595, [0x02, 0x9C, 0x46, 0x90, 0x02, 0xA0, 0x46, 0xC3, 0x02], 300, UnderLoad: false, RatePps: 10,
                LostForward: 3, LostReverse: 2, MinUs: 11_800, JitterMeanUs: 420), null, 11),
        ];
    }

    /// <summary>Ten probes from seq 0x89ABCDE6: the fourth lost, the eighth received before the seventh.</summary>
    private static ResultResponderDto ResultResponder()
    {
        const int probes = 10;
        var bitmap = new byte[ResultEncoding.BitmapLength(probes)];
        var times = new List<long>();
        for (var i = 0; i < probes; i++)
        {
            if (i == 3)
            {
                continue;
            }

            ResultEncoding.SetReceived(bitmap, i);
            times.Add(1_000_000_000 + (i * 20_000_000L) + (i == 6 ? 25_000_000L : 0));
        }

        return new ResultResponderDto(times.Count, bitmap, ResultEncoding.EncodeReceiveTimes([.. times]), 0x89AB_CDE6, TtlSeen: 60, TosSeen: 0xB8);
    }
}
