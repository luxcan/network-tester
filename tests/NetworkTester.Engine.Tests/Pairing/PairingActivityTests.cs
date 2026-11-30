using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Pairing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Pairing;

/// <summary>The Activity wording of Activity.dc.html (PRP 07 § 5 table); the Revoked row is written by PRP 08.</summary>
public sealed class PairingActivityTests
{
    [Fact]
    public void PairingActivity_Revoked_MatchesActivityMockup()
    {
        var peer = DeviceId.New();

        var row = PairingActivity.Revoked("Branch-06", peer, "a.lee", TestTimes.Start);

        row.Should().Be(new ActivityEntry(
            0, TestTimes.Start, ActivityKind.Revoked, "Revoked", "Branch-06", "a.lee", "Identity added to deny list", null, "Revoked", OutcomeTone.Warn, null, peer));
    }

    [Fact]
    public void PairingActivity_RefusedConnections_GroupsTheCount()
    {
        var row = PairingActivity.RefusedConnections(System.Net.IPAddress.Parse("203.0.113.7"), 1_204, TestTimes.Start);

        row.DevicesText.Should().Be("from 203.0.113.7");
        row.OutcomeText.Should().Be("1,204 refused in 5 min, dropped silently");
        row.GrantedText.Should().Be("—");
    }
}
