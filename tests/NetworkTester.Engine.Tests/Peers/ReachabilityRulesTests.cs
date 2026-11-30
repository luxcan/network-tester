using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Peers;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Peers;

/// <summary>The Reachable column (FEATURES 2.2, P-5, P-13): Up / Degraded 60 s / Unreachable 2 min / Not running / Revoked.</summary>
public sealed class ReachabilityRulesTests
{
    private static readonly DateTimeOffset s_start = TestTimes.Start;

    [Fact]
    public void ReachabilityRules_PingsArriving_Up() =>
        Evaluate(Facts(lastFrame: Now(-10)), echo: null).Should().Be(Reachability.Up);

    [Fact]
    public void ReachabilityRules_HeartbeatSilent60s_Degraded() =>
        Evaluate(Facts(lastFrame: Now(-60)), echo: null).Should().Be(Reachability.Degraded);

    [Fact]
    public void ReachabilityRules_EchoSilent60sPingsFine_Degraded()
    {
        var echo = new EchoActivity(Now(-300), LastEchoUtc: Now(-61));

        Evaluate(Facts(lastFrame: Now(-5)), echo).Should().Be(Reachability.Degraded, "the data path is blocked while control works (§8 Q6)");
        Evaluate(Facts(lastFrame: Now(-5)), echo with { LastEchoUtc = Now(-1) }).Should().Be(Reachability.Up);
        Evaluate(Facts(lastFrame: Now(-5)), new EchoActivity(Now(-30), null)).Should().Be(Reachability.Up, "monitoring started 30 s ago");
    }

    [Fact]
    public void ReachabilityRules_HeartbeatSilent2Min_Unreachable() =>
        Evaluate(Facts(lastFrame: Now(-120)), echo: null).Should().Be(Reachability.Unreachable);

    [Fact]
    public void ReachabilityRules_ByeAppClosing_NotRunning() =>
        Evaluate(Facts(lastFrame: Now(-200)) with { LastByeReason = PeerLinkFacts.AppClosing, ByeUtc = Now(-200), Connected = false }, null)
            .Should().Be(Reachability.NotRunning, "a closed app is never red (FEATURES 2.2), however long ago");

    [Fact]
    public void ReachabilityRules_DialRefused_NotRunning() =>
        Evaluate(Facts(lastFrame: Now(-200)) with { Connected = false, LastDialFailure = DialFailure.Refused, LastDialUtc = Now(-3) }, null)
            .Should().Be(Reachability.NotRunning);

    [Fact]
    public void ReachabilityRules_FrameAfterBye_UpAgain() =>
        Evaluate(Facts(lastFrame: Now(-2)) with { LastByeReason = PeerLinkFacts.AppClosing, ByeUtc = Now(-50) }, null)
            .Should().Be(Reachability.Up);

    [Fact]
    public void ReachabilityRules_Revoked_Revoked() =>
        ReachabilityRules.Evaluate(Peer(DialDirections.Both) with { RevokedUtc = Now(-5) }, Facts(Now(-1)), Now(0), s_start, null)
            .Should().Be(Reachability.Revoked);

    [Fact]
    public void ReachabilityRules_NeverHeard_UnknownThenUnreachableUnlessThisSideCannotDial()
    {
        var none = PeerLinkFacts.None(Peer(DialDirections.Both).Id);

        ReachabilityRules.Evaluate(Peer(DialDirections.Both), none, s_start.AddSeconds(119), s_start, null).Should().Be(Reachability.Unknown);
        ReachabilityRules.Evaluate(Peer(DialDirections.Both), none, s_start.AddSeconds(120), s_start, null).Should().Be(Reachability.Unreachable);
        ReachabilityRules.Evaluate(Peer(DialDirections.PeerToThis), none, s_start.AddHours(1), s_start, null)
            .Should().Be(Reachability.Unknown, "this side cannot tell closed from cut (§8 Q4)");
    }

    private static DateTimeOffset Now(double seconds) => s_start.AddMinutes(10).AddSeconds(seconds);

    private static Reachability Evaluate(PeerLinkFacts facts, EchoActivity? echo) =>
        ReachabilityRules.Evaluate(Peer(DialDirections.Both), facts, Now(0), s_start, echo);

    private static PeerLinkFacts Facts(DateTimeOffset lastFrame) =>
        PeerLinkFacts.None(Peer(DialDirections.Both).Id) with { Connected = true, LastFrameUtc = lastFrame };

    private static PeerDevice Peer(DialDirections directions) => new(
        new DeviceId(Guid.Parse("55555555-5555-5555-5555-555555555555")), "Branch-02", "branch02.example.lan", "10.20.0.5", null,
        Fingerprint.FromCertificateDer([7, 7, 7]), "1.0.0", 1, s_start, "a.lee", directions, false, null, null, null);
}
