using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;

namespace NetworkTester.Domain.Tests.Profiles;

public class LoadBoxBuilderTests
{
    private const string Local = "HQ";
    private const string Peer = "Branch-02";
    private const string AmberWarning =
        "Users on this link may notice it while it runs. Half of the link or less leaves room for them.";

    private static readonly LinkSettings s_link800 = new(DeviceId.New(), 800, true, true, false, false, null);

    private static LoadBox Build(int rate, TimeSpan perDirection, LinkSettings? link = null) =>
        LoadBoxBuilder.Build(rate, perDirection, link ?? s_link800, Local, Peer);

    [Fact]
    public void Amber_400Of800_TextsWordForWord()
    {
        var box = Build(400, TimeSpan.FromSeconds(10));

        box.IsRed.Should().BeFalse();
        box.Percent.Should().Be(50);
        box.RateText.Should().Be("400 Mbit/s (50 %)");
        box.RateNote.Should().Be("50 % of the 800 Mbit/s link speed");
        box.LoadLine1.Should().Be("10 s HQ → Branch-02,");
        box.LoadLine2.Should().Be("then 10 s Branch-02 → HQ");
        box.VolumeText.Should().Be("about 1.0 GB");
        box.WarningText.Should().Be(AmberWarning);
        box.TickText.Should().Be("I understand this loads the production link for about 20 s");
        box.LongLoadText.Should().BeNull();
        box.MeteredText.Should().BeNull();
        box.LoadDuration.Should().Be(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void Red_600Of800_TextsWordForWord()
    {
        var box = Build(600, TimeSpan.FromSeconds(10));

        box.IsRed.Should().BeTrue();
        box.RateNote.Should().Be("75 % of the 800 Mbit/s link speed · above half");
        box.RateText.Should().Be("600 Mbit/s (75 %)");
        box.WarningText.Should().Be(
            "Above half of the link. 600 of 800 Mbit/s leaves little room for real users: calls and applications on this link will likely slow down or drop for about 20 s. Use a quiet time.");
        box.TickText.Should().Be("I understand this uses 75 % of the production link and will affect users for about 20 s");
    }

    [Fact]
    public void Red_401Of800_IsRed_PercentText50()
    {
        var box = Build(401, TimeSpan.FromSeconds(10));

        box.IsRed.Should().BeTrue();
        box.Percent.Should().Be(50);
        box.RateText.Should().Be("401 Mbit/s (50 %)");
        box.RateNote.Should().Be("50 % of the 800 Mbit/s link speed · above half");
    }

    [Fact]
    public void LongLoad_6MinutesPerDirection_AddsLine_5Minutes_DoesNot()
    {
        Build(400, TimeSpan.FromMinutes(6)).LongLoadText.Should().Be(
            "Long load: Branch-02 can refuse a duration above its own limit, and Stop ends it at any time.");
        Build(400, TimeSpan.FromMinutes(5)).LongLoadText.Should().BeNull();
    }

    [Fact]
    public void MockupCase_Rate600EachDirection6Minutes_MatchesTestModalTexts()
    {
        var box = Build(600, TimeSpan.FromMinutes(6));

        box.RateNote.Should().Be("75 % of the 800 Mbit/s link speed · above half");
        box.RateText.Should().Be("600 Mbit/s (75 %)");
        box.LoadLine1.Should().Be("6 min HQ → Branch-02,");
        box.LoadLine2.Should().Be("then 6 min Branch-02 → HQ");
        box.VolumeText.Should().Be("about 54 GB");
        box.WarningText.Should().Be(
            "Above half of the link. 600 of 800 Mbit/s leaves little room for real users: calls and applications on this link will likely slow down or drop for about 12 min. Use a quiet time.");
        box.TickText.Should().Be("I understand this uses 75 % of the production link and will affect users for about 12 min");
        box.LongLoadText.Should().Be("Long load: Branch-02 can refuse a duration above its own limit, and Stop ends it at any time.");
    }

    [Fact]
    public void Metered_AddsMeteredLine()
    {
        var box = Build(400, TimeSpan.FromSeconds(10), s_link800 with { Metered = true });

        box.MeteredText.Should().Be("Branch-02 is a metered link: about 1.0 GB counts against its data allowance.");
    }

    [Fact]
    public void VolumeBytes_400MbpsFor10sEachWay_Is1000MB()
    {
        LoadBoxBuilder.VolumeBytes(400, TimeSpan.FromSeconds(10)).Should().Be(1_000_000_000);
    }

    [Fact]
    public void RateNote_InvalidOrBlankLink_Wording()
    {
        var blank = LinkSettings.DefaultFor(DeviceId.New());

        LoadBoxBuilder.RateNote(null, s_link800).Should().Be("link speed 800 Mbit/s");
        LoadBoxBuilder.RateNote(801, s_link800).Should().Be("link speed 800 Mbit/s");
        LoadBoxBuilder.RateNote(null, blank).Should().Be("cap 100 Mbit/s (no link speed set)");
        LoadBoxBuilder.RateNote(50, blank).Should().Be("50 % of the 100 Mbit/s cap (no link speed set)");
        LoadBoxBuilder.RateNote(60, blank).Should().Be("60 % of the 100 Mbit/s cap (no link speed set) · above half");
    }

    [Fact]
    public void Build_RateBelowOne_Throws()
    {
        var build = () => Build(0, TimeSpan.FromSeconds(10));

        build.Should().Throw<ArgumentOutOfRangeException>();
    }
}
