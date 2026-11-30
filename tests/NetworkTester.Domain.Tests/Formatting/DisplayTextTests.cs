using System.Globalization;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Tests.Formatting;

public class DisplayTextTests
{
    // A fixed viewer zone (UTC+8, no daylight saving) and "now" = Sat 28 Nov 2026 10:00 local.
    private static readonly TimeZoneInfo s_zone = TimeZoneInfo.CreateCustomTimeZone("Test+8", TimeSpan.FromHours(8), "Test+8", "Test+8");
    private static readonly DateTimeOffset s_now = new(2026, 11, 28, 2, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset Local(int year, int month, int day, int hour, int minute, int second = 0) =>
        new DateTimeOffset(year, month, day, hour, minute, second, TimeSpan.FromHours(8)).ToUniversalTime();

    [Theory]
    [InlineData(12.45, "12.5 ms")]
    [InlineData(12.44, "12.4 ms")]
    [InlineData(12.4, "12.4 ms")]
    [InlineData(0.0, "0.0 ms")]
    [InlineData(-0.04, "0.0 ms")]
    public void Ms_OneDecimal_HalfUp(double value, string expected)
    {
        DisplayText.Ms(value).Should().Be(expected);
    }

    [Fact]
    public void Mbps_HalfUp_2Point5Is3()
    {
        DisplayText.Mbps(2.5).Should().Be("3 Mbit/s");
        DisplayText.Mbps(3.5).Should().Be("4 Mbit/s");
    }

    [Theory]
    [InlineData(11.9, "11.9")]
    [InlineData(12.0, "12.0")]
    [InlineData(18.95, "19.0")]
    public void MsNumber_OneDecimalWithoutUnit(double value, string expected) =>
        DisplayText.MsNumber(value).Should().Be(expected);

    [Fact]
    public void MsShort_IntegerHasNoDecimals()
    {
        DisplayText.MsShort(72).Should().Be("72 ms");
        DisplayText.MsShort(14.1).Should().Be("14.1 ms");
    }

    [Fact]
    public void NumberShort_BareLimit()
    {
        DisplayText.NumberShort(200).Should().Be("200");
        DisplayText.NumberShort(1.5).Should().Be("1.5");
        DisplayText.NumberShort(1_000).Should().Be("1,000");
        DisplayText.NumberShort(0.04).Should().Be("0");
    }

    [Fact]
    public void MsSeries_ThreeValues()
    {
        DisplayText.MsSeries(12.4, 14.1, 18.9).Should().Be("12.4 / 14.1 / 18.9 ms");
        DisplayText.MsSeries(0.9, 2.4).Should().Be("0.9 / 2.4 ms");
    }

    [Fact]
    public void MsSeries_GatedValue_ReadsDash()
    {
        DisplayText.MsSeries(12.4, 14.1, (double?)null).Should().Be("12.4 / 14.1 / — ms");
        DisplayText.MsSeries((double?)0.9, 2.4).Should().Be("0.9 / 2.4 ms");
        DisplayText.MsSeries((double?)null, null).Should().Be("—");
    }

    public static TheoryData<RunOutcome, string> RunStateHeaders => new()
    {
        { RunOutcome.Running, "Running" },
        { RunOutcome.Completed, "Completed" },
        { RunOutcome.StoppedByUser("a.lee", TimeSpan.FromSeconds(14)), "Stopped by a.lee · partial" },
        { RunOutcome.StoppedAppClosed("Branch-02"), "Stopped: app closed at Branch-02 · partial" },
        { RunOutcome.Failed("app closed at Branch-02"), "Failed: app closed at Branch-02" },
    };

    [Theory]
    [MemberData(nameof(RunStateHeaders))]
    public void RunStateHeader_EachOutcome_MatchesRunDetailMockup(RunOutcome outcome, string expected) =>
        DisplayText.RunStateHeader(outcome).Should().Be(expected);

    [Fact]
    public void LossPercent_TwoDecimals_AndZeroDenominatorIsDash()
    {
        DisplayText.LossPercent(3, 600).Should().Be("0.50 %");
        DisplayText.LossPercent(0, 0).Should().Be("—");
        DisplayText.Percent(50).Should().Be("50 %");
        DisplayText.Percent(0.01, 2).Should().Be("0.01 %");
        DisplayText.PercentShort(1.4).Should().Be("1.4 %");
        DisplayText.PercentShort(0.42).Should().Be("0.42 %");
        DisplayText.PercentShort(1).Should().Be("1 %");
    }

    [Fact]
    public void CountOf_ThousandsSeparator()
    {
        DisplayText.CountOf(1, 2900).Should().Be("1 of 2,900");
        DisplayText.Count(1_234_567).Should().Be("1,234,567");
        DisplayText.Bytes(1400).Should().Be("1,400 B");
    }

    [Fact]
    public void Mbps_And_LinkSpeed()
    {
        DisplayText.Mbps(399.4).Should().Be("399 Mbit/s");
        DisplayText.MbpsPair(482.3, 470.6).Should().Be("482 / 471 Mbit/s");
        DisplayText.LinkSpeed(1_000_000_000).Should().Be("1 Gbit/s");
        DisplayText.LinkSpeed(2_500_000_000).Should().Be("2.5 Gbit/s");
        DisplayText.LinkSpeed(100_000_000).Should().Be("100 Mbit/s");
        DisplayText.LinkSpeed(999_960_000).Should().Be("1 Gbit/s");
        DisplayText.LinkSpeed(999_940_000).Should().Be("999.9 Mbit/s");
        DisplayText.LinkSpeed(999_960).Should().Be("1 Mbit/s");
    }

    [Theory]
    [InlineData(10, "10 s")]
    [InlineData(65, "1 min 5 s")]
    [InlineData(300, "5 min")]
    [InlineData(3600, "1 h")]
    [InlineData(3601, "1 h")]
    [InlineData(5400, "1 h 30 min")]
    [InlineData(7170, "2 h")]
    [InlineData(86400, "24 h")]
    [InlineData(59.5, "1 min")]
    [InlineData(0, "0 s")]
    public void Duration_MockupFmtCases(double seconds, string expected)
    {
        DisplayText.Duration(TimeSpan.FromSeconds(seconds)).Should().Be(expected);
    }

    [Fact]
    public void Clock_ShortAndLongForms()
    {
        DisplayText.Clock(TimeSpan.FromSeconds(78), TimeSpan.FromSeconds(105), approximate: true).Should().Be("1:18 of about 1:45");
        DisplayText.Clock(TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(24), approximate: false).Should().Be("0:09 of 0:24");
        DisplayText.Clock(new TimeSpan(0, 42, 10), TimeSpan.FromHours(1), approximate: false).Should().Be("0:42:10 of 1:00:00");
        DisplayText.Clock(new TimeSpan(0, 24, 10), null, approximate: false).Should().Be("24:10");
        DisplayText.Elapsed(TimeSpan.FromSeconds(14.9), longForm: false).Should().Be("0:14");
    }

    [Fact]
    public void Volume_MockupCases()
    {
        DisplayText.Volume(1_000_000_000).Should().Be("about 1.0 GB");
        DisplayText.Volume(250_000_000).Should().Be("about 250 MB");
        DisplayText.Volume(12_000_000_000).Should().Be("about 12 GB");
        DisplayText.VolumeExact(1_000_000_000).Should().Be("1.0 GB");
        DisplayText.VolumeExact(100_000).Should().Be("0.1 MB");
        DisplayText.VolumeExact(250_000_000).Should().Be("250 MB");
        DisplayText.VolumeExact(999_600_000).Should().Be("1.0 GB");
        DisplayText.VolumeExact(999_400_000).Should().Be("999 MB");
        DisplayText.VolumeExact(9_999_600_000).Should().Be("10 GB");
        DisplayText.VolumeExact(10_000_000_000).Should().Be("10 GB");
        DisplayText.VolumeExact(9_960_000).Should().Be("10 MB");
    }

    [Theory]
    [InlineData(5_184_000_000, "about 5 GB")]
    [InlineData(518_400_000, "about 520 MB")]
    [InlineData(996_000_000, "about 1 GB")]
    [InlineData(1_000_000_000, "about 1 GB")]
    [InlineData(12_600_000_000, "about 13 GB")]
    [InlineData(7_400_000, "about 7 MB")]
    [InlineData(0, "about 0 MB")]
    public void VolumeRounded_WholeGigabytesOrTensOfMegabytes(long bytes, string expected)
    {
        DisplayText.VolumeRounded(bytes).Should().Be(expected);
    }

    [Fact]
    public void VolumeRounded_Negative_Throws()
    {
        var act = () => DisplayText.VolumeRounded(-1);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void WallTime_TodayYesterdayThisYearOlder()
    {
        DisplayText.WallTime(Local(2026, 11, 28, 9, 12), s_now, s_zone).Should().Be("Today 09:12");
        DisplayText.WallTime(Local(2026, 11, 27, 17, 40), s_now, s_zone).Should().Be("Yesterday 17:40");
        DisplayText.WallTime(Local(2026, 11, 12, 8, 0), s_now, s_zone).Should().Be("12 Nov");
        DisplayText.WallTime(Local(2025, 11, 12, 8, 0), s_now, s_zone).Should().Be("12 Nov 2025");
        DisplayText.WallTimeInline(Local(2026, 11, 28, 9, 12), s_now, s_zone).Should().Be("today 09:12");
        DisplayText.WallTimeInline(Local(2026, 11, 27, 17, 40), s_now, s_zone).Should().Be("yesterday 17:40");
    }

    [Fact]
    public void WallTime_AcrossMidnightInViewerZone()
    {
        var now = Local(2026, 11, 28, 0, 30);
        var lateYesterday = Local(2026, 11, 27, 23, 50);
        var justAfterMidnight = Local(2026, 11, 28, 0, 10);

        lateYesterday.Day.Should().Be(now.Day, "both fall on the same UTC date");
        DisplayText.WallTime(lateYesterday, now, s_zone).Should().Be("Yesterday 23:50");
        DisplayText.WallTime(justAfterMidnight, now, s_zone).Should().Be("Today 00:10");
    }

    [Fact]
    public void WallTimeRecent_TodayYesterdayDaysAgoOlder()
    {
        DisplayText.WallTimeRecent(Local(2026, 11, 28, 9, 12), s_now, s_zone).Should().Be("today 09:12");
        DisplayText.WallTimeRecent(Local(2026, 11, 27, 9, 12), s_now, s_zone).Should().Be("yesterday");
        DisplayText.WallTimeRecent(Local(2026, 11, 25, 9, 12), s_now, s_zone).Should().Be("3 days ago");
        DisplayText.WallTimeRecent(Local(2026, 11, 22, 9, 12), s_now, s_zone).Should().Be("6 days ago");
        DisplayText.WallTimeRecent(Local(2026, 11, 18, 9, 12), s_now, s_zone).Should().Be("18 Nov");
    }

    [Fact]
    public void TimeOfDay_InViewerZone()
    {
        DisplayText.TimeOfDay(Local(2026, 11, 28, 9, 12), s_zone).Should().Be("09:12");
        DisplayText.TimeOfDaySeconds(Local(2026, 11, 28, 9, 14, 20), s_zone).Should().Be("09:14:20");
    }

    [Fact]
    public void Age_And_Span_Thresholds()
    {
        DisplayText.Age(TimeSpan.FromSeconds(4)).Should().Be("4 s ago");
        DisplayText.Age(TimeSpan.FromSeconds(120)).Should().Be("2 min ago");
        DisplayText.Age(TimeSpan.FromHours(3.5)).Should().Be("3 h ago");
        DisplayText.Age(TimeSpan.FromHours(30)).Should().Be("1 day ago");
        DisplayText.Age(TimeSpan.FromDays(3)).Should().Be("3 days ago");
        DisplayText.Age(TimeSpan.FromSeconds(-2)).Should().Be("0 s ago");
        DisplayText.Span(TimeSpan.FromMinutes(2)).Should().Be("2 min");
        DisplayText.Span(TimeSpan.FromSeconds(59.9)).Should().Be("59 s");
        DisplayText.Span(TimeSpan.FromSeconds(60)).Should().Be("1 min");
        DisplayText.Span(TimeSpan.FromDays(3)).Should().Be("3 days");
    }

    [Fact]
    public void RelativeTime_UpFourSecondsAgo()
    {
        DisplayText.RelativeTime("Up", TimeSpan.FromSeconds(4)).Should().Be("Up · 4 s ago");
    }

    [Fact]
    public void PairAndDirection_UseArrowCodePoints()
    {
        DisplayText.Pair("HQ", "Branch-02").Should().Be("HQ ↔ Branch-02");
        DisplayText.Direction("HQ", "Branch-02").Should().Be("HQ → Branch-02");
    }

    [Fact]
    public void PairingCode_And_PortRange()
    {
        DisplayText.PairingCode("48291375").Should().Be("4829 1375");
        DisplayText.PortRange(47200, 47201).Should().Be("47200–47201");
        DisplayText.PortRange(47200, 47200).Should().Be("47200");

        var badCode = () => DisplayText.PairingCode("4829137");
        badCode.Should().Throw<ArgumentException>();
        var letters = () => DisplayText.PairingCode("4829137A");
        letters.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("A", "A")]
    [InlineData("A|B", "A and B")]
    [InlineData("A|B|C", "A, B and C")]
    [InlineData("A|B|C|D", "A, B, C and D")]
    public void NameList_ZeroOneTwoThree_JoinsWithCommasAndAnd(string joined, string expected)
    {
        var names = joined.Length == 0 ? [] : joined.Split('|');

        DisplayText.NameList(names).Should().Be(expected);
    }

    [Theory]
    [InlineData(DialDirections.Both, "Both devices")]
    [InlineData(DialDirections.ThisToPeer, "HQ only")]
    [InlineData(DialDirections.PeerToThis, "Branch-05 only")]
    [InlineData(DialDirections.None, "Neither device (no direction can dial)")]
    public void WhoCanStartTests_EachDirection_MatchesWording(DialDirections directions, string expected)
    {
        DisplayText.WhoCanStartTests(directions, "HQ", "Branch-05").Should().Be(expected);
    }

    [Fact]
    public void WhoCanStartTests_BlankName_Throws()
    {
        var format = () => DisplayText.WhoCanStartTests(DialDirections.Both, " ", "Branch-05");

        format.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Ms_NotFinite_Throws()
    {
        var format = () => DisplayText.Ms(double.NaN);

        format.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AllFormats_UnderGermanCulture_Unchanged()
    {
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");

            DisplayText.Ms(12.45).Should().Be("12.5 ms");
            DisplayText.MsSeries(0.9, 2.4).Should().Be("0.9 / 2.4 ms");
            DisplayText.LossPercent(3, 600).Should().Be("0.50 %");
            DisplayText.CountOf(1, 2900).Should().Be("1 of 2,900");
            DisplayText.LinkSpeed(2_500_000_000).Should().Be("2.5 Gbit/s");
            DisplayText.Duration(TimeSpan.FromSeconds(5400)).Should().Be("1 h 30 min");
            DisplayText.Clock(new TimeSpan(0, 42, 10), TimeSpan.FromHours(1), approximate: false).Should().Be("0:42:10 of 1:00:00");
            DisplayText.Volume(1_000_000_000).Should().Be("about 1.0 GB");
            DisplayText.WallTime(Local(2026, 11, 12, 8, 0), s_now, s_zone).Should().Be("12 Nov");
            DisplayText.PercentShort(0.42).Should().Be("0.42 %");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    [Theory]
    [InlineData(0.3, "+0.3 ms")]
    [InlineData(-1.2, "-1.2 ms")]
    [InlineData(-0.04, "0.0 ms")]
    [InlineData(0, "0.0 ms")]
    [InlineData(25.05, "+25.1 ms")]
    public void DisplayText_SignedMs_FormatsSign(double ms, string expected)
    {
        DisplayText.SignedMs(ms).Should().Be(expected);
    }

    [Theory]
    [InlineData(250, "250 ms")]
    [InlineData(-250, "250 ms")]
    [InlineData(2000, "2.0 s")]
    [InlineData(-1500, "1.5 s")]
    [InlineData(999.6, "1.0 s")]
    public void DisplayText_StepSize_SecondsFromOneSecond(double ms, string expected)
    {
        DisplayText.StepSize(ms).Should().Be(expected);
    }

    [Theory]
    [InlineData(39.6, "40 ms")]
    [InlineData(40.4, "40 ms")]
    [InlineData(1234, "1,234 ms")]
    public void DisplayText_MsWhole_RoundsToWholeMilliseconds(double ms, string expected)
    {
        DisplayText.MsWhole(ms).Should().Be(expected);
    }
}
