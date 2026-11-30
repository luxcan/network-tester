using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Tests.Runs;

public class RunOutcomeTests
{
    public static TheoryData<RunOutcome, string, string, Level> Rows => new()
    {
        { RunOutcome.Pending, "Pending", "Pending", Level.Amber },
        { RunOutcome.Running, "Running", "Running", Level.Green },
        { RunOutcome.Completed, "Completed", "Completed", Level.Green },
        { RunOutcome.StoppedByUser("a.lee", TimeSpan.FromSeconds(14)), "Stopped by a.lee at 0:14 · partial", "Stopped by a.lee · partial", Level.Amber },
        { RunOutcome.StoppedAppClosed("Branch-02"), "Stopped: app closed at Branch-02 · partial", "Stopped: app closed at Branch-02 · partial", Level.Amber },
        { RunOutcome.Failed("app closed at Branch-02"), "Failed: app closed at Branch-02", "Failed: app closed at Branch-02", Level.Red },
        { RunOutcome.Failed("PC restarted at 09:14"), "Failed: PC restarted at 09:14", "Failed: PC restarted at 09:14", Level.Red },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Texts_EveryRowOfTable(RunOutcome outcome, string display, string header, Level level)
    {
        outcome.DisplayText.Should().Be(display);
        outcome.HeaderText.Should().Be(header);
        outcome.Level.Should().Be(level);
    }

    [Fact]
    public void StoppedByUser_AfterAnHour_UsesLongElapsed()
    {
        RunOutcome.StoppedByUser("r.singh", TimeSpan.FromMinutes(75)).DisplayText
            .Should().Be("Stopped by r.singh at 1:15:00 · partial");
    }

    [Fact]
    public void StoppedByUser_IsPartialAndStopped()
    {
        var outcome = RunOutcome.StoppedByUser("a.lee", TimeSpan.FromSeconds(14));

        outcome.State.Should().Be(RunState.Stopped);
        outcome.IsPartial.Should().BeTrue();
        outcome.StoppedBy.Should().Be("a.lee");
    }
}
