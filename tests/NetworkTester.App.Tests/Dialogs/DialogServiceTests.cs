using NetworkTester.App.Dialogs;
using NetworkTester.App.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Dialogs;

public sealed class DialogServiceTests
{
    [Fact]
    public async Task ShowAsync_WhileModalOpen_Throws()
    {
        var dialogs = new DialogService();
        _ = dialogs.ShowAsync(new TestModal());

        var second = () => dialogs.ShowAsync(new TestModal());

        await second.Should().ThrowAsync<InvalidOperationException>("one modal at a time (U-7)");
    }

    [Fact]
    public void TryCancelCurrent_Blocked_ReturnsFalseAndKeepsModal()
    {
        var dialogs = new DialogService();
        var modal = new TestModal { IsCloseBlocked = true };
        _ = dialogs.ShowAsync(modal);

        dialogs.TryCancelCurrent().Should().BeFalse();

        dialogs.Current.Should().BeSameAs(modal);
        modal.Completion.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public void TryCancelCurrent_NoModal_ReturnsFalse()
    {
        new DialogService().TryCancelCurrent().Should().BeFalse();
    }

    [Fact]
    public async Task Close_CompletesTaskAndClearsCurrent()
    {
        var dialogs = new DialogService();
        var changes = 0;
        var modal = new TestModal();
        var shown = dialogs.ShowAsync(modal);
        dialogs.CurrentChanged += (_, _) => changes++;

        modal.Complete("ok");

        (await AsyncAssert.CompletesAsync(shown)).Should().Be("ok");
        dialogs.Current.Should().BeNull();
        changes.Should().Be(1);
    }

    [Fact]
    public async Task ShowAsync_TokenCancelled_CancelsTheModal()
    {
        var dialogs = new DialogService();
        using var cts = new CancellationTokenSource();
        var shown = dialogs.ShowAsync(new TestModal(), cts.Token);

        await cts.CancelAsync();

        (await AsyncAssert.CompletesAsync(shown)).Should().Be("cancelled");
        dialogs.Current.Should().BeNull();
    }

    [Fact]
    public async Task ShowAsync_AfterClose_OpensTheNext()
    {
        var dialogs = new DialogService();
        var first = new TestModal();
        _ = dialogs.ShowAsync(first);
        first.Cancel();

        var next = new TestModal();
        _ = dialogs.ShowAsync(next);

        dialogs.Current.Should().BeSameAs(next);
        (await first.Completion).Should().Be("cancelled");
    }
}
