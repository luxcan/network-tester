using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Tests.Profiles;

public class RunTestValidatorTests
{
    private const string Local = "HQ";
    private const string Peer = "Branch-02";
    private const string LatencyMessage = "Enter 1 minute to 24 hours.";
    private const string DurationMessage = "Enter 5 seconds to 1 hour.";
    private const string Rate800Message = "Enter 1 to 800 Mbit/s (the link speed set in Edit device).";
    private const string FixFooter = "Fix the rate or duration above to start";

    private static readonly LinkSettings s_link800 = new(DeviceId.New(), 800, true, true, false, false, null);
    private static readonly LinkSettings s_blank = LinkSettings.DefaultFor(DeviceId.New());

    private static RunTestInput Input(
        ProfileKind profile,
        string latency = "1",
        DurationUnit latencyUnit = DurationUnit.Minutes,
        string rate = "400",
        string perDirection = "10",
        DurationUnit perDirectionUnit = DurationUnit.Seconds,
        bool ticked = false) =>
        new(profile, latency, latencyUnit, rate, perDirection, perDirectionUnit, ticked);

    private static RunTestValidation Validate(RunTestInput input, LinkSettings? link = null, string? startOff = null) =>
        RunTestValidator.Validate(input, link ?? s_link800, Local, Peer, startOff);

    [Fact]
    public void Latency_0Point5Minutes_ShowsEnter1MinuteTo24Hours()
    {
        var result = Validate(Input(ProfileKind.Latency, latency: "0.5"));

        result.ErrorFor(RunTestValidator.LatencyField).Should().Be(LatencyMessage);
        result.CanStart.Should().BeFalse();
        result.LatencyDuration.Should().BeNull();
    }

    [Theory]
    [InlineData("1", DurationUnit.Minutes, 1)]
    [InlineData("1440", DurationUnit.Minutes, 1440)]
    [InlineData("24", DurationUnit.Hours, 1440)]
    [InlineData("1.4", DurationUnit.Minutes, 1)]
    [InlineData("2.5", DurationUnit.Minutes, 3)]
    public void Latency_24Hours_Valid(string text, DurationUnit unit, int expectedMinutes)
    {
        var result = Validate(Input(ProfileKind.Latency, latency: text, latencyUnit: unit));

        result.Errors.Should().BeEmpty();
        result.LatencyDuration.Should().Be(TimeSpan.FromMinutes(expectedMinutes));
        result.CanStart.Should().BeTrue();
    }

    [Theory]
    [InlineData("25", DurationUnit.Hours)]
    [InlineData("1441", DurationUnit.Minutes)]
    [InlineData("0", DurationUnit.Minutes)]
    [InlineData("-5", DurationUnit.Minutes)]
    [InlineData("", DurationUnit.Minutes)]
    public void Latency_25Hours_Invalid(string text, DurationUnit unit)
    {
        var result = Validate(Input(ProfileKind.Latency, latency: text, latencyUnit: unit));

        result.ErrorFor(RunTestValidator.LatencyField).Should().Be(LatencyMessage);
    }

    [Fact]
    public void Latency_1Comma5Hours_Is90Minutes()
    {
        var result = Validate(Input(ProfileKind.Latency, latency: "1,5", latencyUnit: DurationUnit.Hours));

        result.LatencyDuration.Should().Be(TimeSpan.FromMinutes(90));
        result.FooterHint.Should().Be("Total about 1 h 30 min · Stop ends it within 1 s and keeps what was measured");
    }

    [Theory]
    [InlineData("12abc")]
    [InlineData("1e1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void Latency_TrailingLetters_Invalid(string text)
    {
        Validate(Input(ProfileKind.Latency, latency: text)).ErrorFor(RunTestValidator.LatencyField).Should().Be(LatencyMessage);
    }

    [Fact]
    public void Rate_801OnLink800_ShowsEnter1To800()
    {
        var result = Validate(Input(ProfileKind.Throughput, rate: "801", ticked: true));

        result.ErrorFor(RunTestValidator.RateField).Should().Be(Rate800Message);
        result.RateMbps.Should().BeNull();
        result.LoadBox.Should().BeNull();
        result.CanStart.Should().BeFalse();
    }

    [Fact]
    public void Rate_BlankLink_101Invalid_100Valid_DefaultIs50()
    {
        Validate(Input(ProfileKind.Throughput, rate: "101"), s_blank).ErrorFor(RunTestValidator.RateField)
            .Should().Be("Enter 1 to 100 Mbit/s (no link speed set in Edit device).");
        Validate(Input(ProfileKind.Throughput, rate: "100"), s_blank).RateMbps.Should().Be(100);
        RunTestInput.Default(s_blank).RateText.Should().Be("50");
    }

    [Theory]
    [InlineData("4", DurationUnit.Seconds, null)]
    [InlineData("5", DurationUnit.Seconds, 5)]
    [InlineData("1", DurationUnit.Hours, 3600)]
    [InlineData("60", DurationUnit.Minutes, 3600)]
    [InlineData("61", DurationUnit.Minutes, null)]
    [InlineData("0.1", DurationUnit.Minutes, 6)]
    public void DurationPerDirection_4s_Invalid_5s_Valid_1h_Valid_61min_Invalid(string text, DurationUnit unit, int? expectedSeconds)
    {
        var result = Validate(Input(ProfileKind.Throughput, perDirection: text, perDirectionUnit: unit, ticked: true));

        if (expectedSeconds is { } seconds)
        {
            result.Errors.Should().BeEmpty();
            result.DurationPerDirection.Should().Be(TimeSpan.FromSeconds(seconds));
        }
        else
        {
            result.ErrorFor(RunTestValidator.DurationPerDirectionField).Should().Be(DurationMessage);
            result.DurationPerDirection.Should().BeNull();
        }
    }

    [Fact]
    public void Heavy_NotTicked_FooterSaysTick()
    {
        var result = Validate(Input(ProfileKind.Throughput));

        result.Errors.Should().BeEmpty();
        result.CanStart.Should().BeFalse();
        result.FooterHint.Should().Be("Tick the confirmation above to start");
    }

    [Fact]
    public void Heavy_Ticked_FooterTotalAbout_CanStart()
    {
        var result = Validate(Input(ProfileKind.Throughput, ticked: true));

        result.CanStart.Should().BeTrue();
        result.FooterHint.Should().Be("Total about 24 s · Stop ends it within 1 s and keeps what was measured");
        result.LoadBox.Should().NotBeNull();
        result.RateMbps.Should().Be(400);
    }

    [Fact]
    public void Heavy_BadRate_FooterSaysFix_EvenWhenNotTicked()
    {
        Validate(Input(ProfileKind.CommissionLink, rate: "0")).FooterHint.Should().Be(FixFooter);
        Validate(Input(ProfileKind.CommissionLink, perDirection: "2")).FooterHint.Should().Be(FixFooter);
    }

    [Fact]
    public void Heavy_BadDurationGoodRate_LoadBoxUsesTenSeconds()
    {
        var result = Validate(Input(ProfileKind.Throughput, perDirection: "2"));

        result.LoadBox.Should().NotBeNull();
        result.LoadBox!.LoadDuration.Should().Be(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void Blocked_AppClosed_FooterStartIsOff()
    {
        var closed = Validate(Input(ProfileKind.QuickCheck), startOff: RunTestValidator.AppClosedReason);
        var busy = Validate(Input(ProfileKind.Throughput, rate: "9999", ticked: true), startOff: RunTestValidator.HeavyBusyReason);

        closed.FooterHint.Should().Be("Start is off: the other app is closed");
        closed.CanStart.Should().BeFalse();
        busy.FooterHint.Should().Be("Start is off: the device is busy with a heavy test");
        busy.CanStart.Should().BeFalse();
    }

    [Fact]
    public void Latency_BadDuration_FooterSaysFixRateOrDuration()
    {
        Validate(Input(ProfileKind.Latency, latency: "0")).FooterHint.Should().Be(FixFooter);
        Validate(Input(ProfileKind.CommissionLink, latency: "0", ticked: true)).FooterHint.Should().Be(FixFooter);
    }

    [Fact]
    public void Light_Valid_FooterTotalAbout()
    {
        var result = Validate(Input(ProfileKind.QuickCheck));

        result.CanStart.Should().BeTrue();
        result.FooterHint.Should().Be("Total about 30 s · Stop ends it within 1 s and keeps what was measured");
    }

    [Fact]
    public void QuickCheck_IgnoresBadRateText()
    {
        var result = Validate(Input(ProfileKind.QuickCheck, latency: "x", rate: "abc", perDirection: "y"));

        result.Errors.Should().BeEmpty();
        result.CanStart.Should().BeTrue();
        result.LoadBox.Should().BeNull();
        result.RateMbps.Should().BeNull();
        result.LatencyDuration.Should().BeNull();
    }

    [Fact]
    public void ValidateRequest_SameMessagesAsInput()
    {
        var request = new RunRequest(
            s_link800.PeerId, ProfileKind.CommissionLink, TimeSpan.FromHours(25), 801, TimeSpan.FromSeconds(4), new ReportedUser("a.lee", Local));
        var input = Input(ProfileKind.CommissionLink, latency: "25", latencyUnit: DurationUnit.Hours, rate: "801", perDirection: "4");

        RunTestValidator.Validate(request, s_link800).Should().BeEquivalentTo(
            Validate(input).Errors, options => options.WithStrictOrdering());
        RunTestValidator.Validate(request with { LatencyDuration = null, RateMbps = null, DurationPerDirection = null }, s_link800)
            .Should().BeEmpty();
    }

    [Fact]
    public void Validate_MonitoringProfile_Throws()
    {
        var validate = () => Validate(Input(ProfileKind.Monitoring));

        validate.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void RangeHelpers_MatchTheMessagesAndDefaults()
    {
        NetworkTesterDefaults.LatencyMinDuration.Should().Be(TimeSpan.FromMinutes(1), LatencyMessage);
        NetworkTesterDefaults.LatencyMaxDuration.Should().Be(TimeSpan.FromHours(24), LatencyMessage);
        NetworkTesterDefaults.ThroughputMinDurationPerDirection.Should().Be(TimeSpan.FromSeconds(5), DurationMessage);
        NetworkTesterDefaults.ThroughputMaxDurationPerDirection.Should().Be(TimeSpan.FromHours(1), DurationMessage);

        RunTestValidator.IsLatencyDurationValid(TimeSpan.FromMinutes(1)).Should().BeTrue();
        RunTestValidator.IsLatencyDurationValid(TimeSpan.FromSeconds(59)).Should().BeFalse();
        RunTestValidator.IsDurationPerDirectionValid(TimeSpan.FromHours(1)).Should().BeTrue();
        RunTestValidator.IsDurationPerDirectionValid(TimeSpan.FromSeconds(3601)).Should().BeFalse();
        RunTestValidator.IsRateValid(800, s_link800).Should().BeTrue();
        RunTestValidator.IsRateValid(0, s_link800).Should().BeFalse();
        RunTestValidator.RateRangeMessage(s_link800).Should().Be(Rate800Message);
    }

    [Fact]
    public void Default_UsesLastLightProfile_ElseQuickCheck()
    {
        var input = RunTestInput.Default(s_link800);

        input.Should().Be(new RunTestInput(ProfileKind.QuickCheck, "1", DurationUnit.Minutes, "400", "10", DurationUnit.Seconds, false));
        RunTestInput.Default(s_link800 with { LastLightProfile = ProfileKind.Latency }).Profile.Should().Be(ProfileKind.Latency);
        RunTestInput.Default(s_link800 with { LastLightProfile = ProfileKind.Monitoring }).Profile.Should().Be(ProfileKind.QuickCheck);
        RunTestInput.Default(s_link800 with { LastLightProfile = ProfileKind.Throughput }).Profile.Should().Be(ProfileKind.QuickCheck);
        RunTestInput.Default(s_link800 with { LastLightProfile = ProfileKind.CommissionLink }).Profile.Should().Be(ProfileKind.QuickCheck);
    }

    [Fact]
    public void Rate_CommaIsTheDecimalPoint_So1Comma000Is1()
    {
        var result = Validate(Input(ProfileKind.Throughput, rate: "1,000", ticked: true));

        result.RateMbps.Should().Be(1);
    }
}
