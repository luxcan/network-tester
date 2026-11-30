using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Tests.Devices;

public class LinkSettingsTests
{
    [Fact]
    public void DefaultFor_MatchesFeatureDefaults()
    {
        var peer = DeviceId.New();

        var link = LinkSettings.DefaultFor(peer);

        link.PeerId.Should().Be(peer);
        link.LinkSpeedMbps.Should().BeNull();
        link.MonitoringEnabled.Should().BeTrue();
        link.AllowThroughputFromPeer.Should().BeTrue();
        link.Metered.Should().BeFalse();
        link.MeteredReportedByWindows.Should().BeFalse();
        link.LastLightProfile.Should().BeNull();
        link.EffectiveLinkSpeedMbps.Should().Be(100);
    }

    [Theory]
    [InlineData(null, 50)]
    [InlineData(800, 400)]
    [InlineData(25, 13)]
    [InlineData(1, 1)]
    public void DefaultRate_Blank_Is50_800_Is400_25_Is13_1_Is1(int? speed, int expected)
    {
        var link = new LinkSettings(DeviceId.New(), speed, true, true, false, false, null);

        link.DefaultRateMbps.Should().Be(expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Constructor_NonPositiveLinkSpeed_Throws(int speed)
    {
        var create = () => new LinkSettings(DeviceId.New(), speed, true, true, false, false, null);

        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void With_NonPositiveSpeed_Throws(int speed)
    {
        var edit = () => LinkSettings.DefaultFor(DeviceId.New()) with { LinkSpeedMbps = speed };

        edit.Should().Throw<ArgumentOutOfRangeException>();
        (LinkSettings.DefaultFor(DeviceId.New()) with { LinkSpeedMbps = 800 }).EffectiveLinkSpeedMbps.Should().Be(800);
    }
}
