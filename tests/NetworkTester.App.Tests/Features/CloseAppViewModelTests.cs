using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.CloseApp;

namespace NetworkTester.App.Tests.Features;

public sealed class CloseAppViewModelTests
{
    [Fact]
    public void Initialize_ThreePeers_FirstLineMatchesMockup()
    {
        var modal = Create();

        modal.Initialize(["Branch-02", "Branch-03", "Branch-04"], "HQ");

        modal.Title.Should().Be("Close Network Tester?");
        modal.FirstLine.Should().Be("Branch-02, Branch-03 and Branch-04 can no longer test this device while Network Tester is closed. "
            + "Continuous monitoring to and from HQ pauses.");
    }

    [Fact]
    public void Initialize_AnyPeers_SecondAndLastLinesMatchMockup()
    {
        var modal = Create();

        modal.Initialize(["Branch-02"], "HQ");

        (modal.SecondLineBefore + modal.SecondLineBold + modal.SecondLineAfter)
            .Should().Be("They will see HQ as Not running (app closed), not as a broken link, so no alerts are raised.");
        modal.SecondLineBold.Should().Be("Not running (app closed)");
        modal.LastLine.Should().Be("On a device that other devices test often, leave Network Tester open.");
    }

    [Fact]
    public void Initialize_NoPeers_Throws()
    {
        var initialize = () => Create().Initialize([], "HQ");

        initialize.Should().Throw<ArgumentOutOfRangeException>("with no peers the app closes without asking");
    }

    [Fact]
    public async Task Cancel_Esc_CompletesWithFalse()
    {
        var modal = Create();

        modal.Cancel();

        (await modal.Completion).Should().BeFalse();
    }

    [Fact]
    public async Task CloseAnyway_CompletesWithTrue()
    {
        var modal = Create();

        modal.CloseAnywayCommand.Execute(null);

        (await modal.Completion).Should().BeTrue();
    }

    [Fact]
    public async Task KeepOpen_CompletesWithFalse()
    {
        var modal = Create();

        modal.KeepOpenCommand.Execute(null);
        modal.CloseAnywayCommand.Execute(null);

        (await modal.Completion).Should().BeFalse("the first answer wins");
    }

    private static CloseAppViewModel Create() => new(NullLogger<CloseAppViewModel>.Instance);
}
