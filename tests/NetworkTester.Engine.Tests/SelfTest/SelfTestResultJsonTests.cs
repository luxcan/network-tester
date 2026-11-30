using NetworkTester.Domain.Badges;
using NetworkTester.Engine.SelfTest;

namespace NetworkTester.Engine.Tests.SelfTest;

/// <summary>G15: <c>SelfTest.LastJson</c> is read back by a later build, so its member names are frozen here.</summary>
public sealed class SelfTestResultJsonTests
{
    private const string Frozen =
        """{"atUtc":"2026-11-29T09:12:00+00:00","appVersion":"1.0.0","osBuild":"10.0.26300.0","target":"127.0.0.1","loopbackRttP99Ms":0.07,"loopbackJitterMeanMs":0.01,"schedulingErrorP99Ms":0.08,"floorMs":0.08,"maxTcpMbps":2300.5,"udpPpsAchieved":1000,"udpLost":0,"powerPlan":"Balanced","autoTuningLevel":"normal","nicSpeeds":[{"name":"Ethernet","speedBps":1000000000},{"name":"Wi-Fi","speedBps":0}],"level":"Amber","issues":["UDP reached 940 of 1,000 pps"],"peerSessionsDuringTest":1}""";

    private static readonly SelfTestResult s_sample = new(
        new DateTimeOffset(2026, 11, 29, 9, 12, 0, TimeSpan.Zero), "1.0.0", "10.0.26300.0", "127.0.0.1", 0.07, 0.01, 0.08, 0.08, 2300.5, 1_000, 0,
        "Balanced", "normal", [new NicSpeed("Ethernet", 1_000_000_000), new NicSpeed("Wi-Fi", 0)], Level.Amber, ["UDP reached 940 of 1,000 pps"], 1);

    [Fact]
    public void RoundTrip_FrozenSample_EqualAfterDeserialise()
    {
        SelfTestService.ToJson(s_sample).Should().Be(Frozen, "a renamed member would silently lose the stored value");
        SelfTestService.FromJson(Frozen).Should().BeEquivalentTo(s_sample, o => o.WithStrictOrdering());
    }

    [Fact]
    public void FromJson_UnknownMember_Ignored()
    {
        var later = Frozen.Replace("\"peerSessionsDuringTest\":1", "\"peerSessionsDuringTest\":1,\"addedLater\":true", StringComparison.Ordinal);

        SelfTestService.FromJson(later).Should().BeEquivalentTo(s_sample);
    }
}
