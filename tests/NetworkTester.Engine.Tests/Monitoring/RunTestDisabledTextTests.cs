using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Peers;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Monitoring;

/// <summary>Why Run test is greyed: Main.dc.html's tooltips and FEATURES 2.1, word for word.</summary>
public sealed class RunTestDisabledTextTests
{
    public static TheoryData<string, string, Reachability, DialDirections, bool, DialFailure?, TimeSpan, string?> Conditions => new()
    {
        { "revoked", "Branch-06", Reachability.Revoked, DialDirections.Both, true, null, TimeSpan.Zero, "Branch-06 was revoked on 15 Jan." },
        { "app closed", "DR-Site", Reachability.NotRunning, DialDirections.Both, false, null, TimeSpan.Zero, "DR-Site's app is closed" },
        { "silent", "Branch-04", Reachability.Unreachable, DialDirections.Both, false, null, TimeSpan.FromSeconds(125), "Branch-04 has not answered for 2 min" },
        { "peer dials only", "Branch-02", Reachability.Up, DialDirections.PeerToThis, false, null, TimeSpan.Zero, "Tests run from Branch-02 only" },
        { "identity", "Branch-02", Reachability.Unknown, DialDirections.Both, false, DialFailure.IdentityChanged, TimeSpan.Zero, "Branch-02's identity changed - re-pair." },
        { "up", "Branch-02", Reachability.Up, DialDirections.Both, false, null, TimeSpan.Zero, null },
        { "degraded", "Branch-02", Reachability.Degraded, DialDirections.Both, false, null, TimeSpan.FromSeconds(70), null },
        { "unknown", "Branch-02", Reachability.Unknown, DialDirections.Both, false, null, TimeSpan.Zero, null },
    };

    [Theory]
    [MemberData(nameof(Conditions))]
    public void RunTestDisabledText_EveryCondition_MatchesMockupWording(
        string condition, string name, Reachability reachability, DialDirections directions, bool revoked, DialFailure? failure, TimeSpan silent, string? expected)
    {
        var peer = new PeerDevice(
            DeviceId.New(), name, "site.example.lan", "10.20.0.5", null, Fingerprint.FromCertificateDer([1, 2, 3]), "1.0.0", 1, TestTimes.Start, "a.lee",
            directions, false, null, null, revoked ? TestTimes.Start.AddHours(-2) : null);
        var facts = PeerLinkFacts.None(peer.Id) with { LastDialFailure = failure };

        var text = RunTestDisabledText.For(peer, reachability, facts, silent, TestTimes.Start, TimeZoneInfo.Utc);

        text.Should().Be(expected, condition);
    }
}
