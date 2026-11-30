using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;

namespace NetworkTester.Domain.Tests.Clock;

public class ClockStatusTests
{
    [Theory]
    [InlineData(ClockStatusKind.Synced, 1.2, "Synced ±1.2 ms", "±1.2 ms", Level.Green)]
    [InlineData(ClockStatusKind.Unverified, null, "Unverified", "Unverified", Level.Amber)]
    [InlineData(ClockStatusKind.OutOfSync, 25.0, "Out of sync", "Out of sync", Level.Red)]
    [InlineData(ClockStatusKind.Unknown, null, "Unknown", "—", Level.Amber)]
    public void DisplayAndShortText_EveryKind(ClockStatusKind kind, double? bound, string display, string shortText, Level level)
    {
        var status = new ClockStatus(kind, bound, null);

        status.DisplayText.Should().Be(display);
        status.ShortText.Should().Be(shortText);
        status.Level.Should().Be(level);
    }

    [Fact]
    public void Unknown_IsUnknownKind()
    {
        ClockStatus.Unknown.Kind.Should().Be(ClockStatusKind.Unknown);
        ClockStatus.Unknown.ShortText.Should().Be("—");
    }

    [Theory]
    [InlineData(ClockStatusKind.Synced, 0.8, "±0.8 ms", "Clock: synced ±0.8 ms")]
    [InlineData(ClockStatusKind.Unverified, null, "Unverified", "Clock: unverified")]
    [InlineData(ClockStatusKind.OutOfSync, null, "Out of sync", "Clock: out of sync")]
    [InlineData(ClockStatusKind.Unknown, null, "—", "Clock: not checked yet")]
    public void ClockStatus_ShortAndStripTexts_PerKind(ClockStatusKind kind, double? bound, string shortText, string stripText)
    {
        var status = new ClockStatus(kind, bound, null);

        status.ShortText.Should().Be(shortText);
        status.StripText.Should().Be(stripText);
    }

    [Fact]
    public void ClockStatus_OwnCheck_IsPartOfEquality()
    {
        var own = new SntpMeasurement("time.example.lan", 0.3, 0.5, new DateTimeOffset(2026, 3, 2, 9, 30, 0, TimeSpan.Zero));
        var status = new ClockStatus(ClockStatusKind.Synced, 0.5, null) { OwnCheck = own };

        status.Should().NotBe(new ClockStatus(ClockStatusKind.Synced, 0.5, null));
        status.Should().Be(new ClockStatus(ClockStatusKind.Synced, 0.5, null) { OwnCheck = own });
    }
}
