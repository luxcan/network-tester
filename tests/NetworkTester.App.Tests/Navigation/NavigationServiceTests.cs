using Microsoft.Extensions.DependencyInjection;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;

namespace NetworkTester.App.Tests.Navigation;

public sealed class NavigationServiceTests
{
    [Fact]
    public async Task NavigateAsync_RunDetail_HighlightsDevicesTab()
    {
        await using var rig = await ShellHarness.CreateAsync();

        await rig.Navigation.NavigateAsync(new NavTarget.RunDetail(new RunId(Guid.NewGuid())));

        rig.Navigation.Current!.OwningTab.Should().Be(new NavTarget.Devices());
        rig.Shell.IsDevicesSelected.Should().BeTrue();
        rig.Shell.IsSettingsSelected.Should().BeFalse();
    }

    [Fact]
    public async Task NavigateAsync_SettingsSection_HighlightsSettingsTab()
    {
        await using var rig = await ShellHarness.CreateAsync();

        await rig.Navigation.NavigateAsync(new NavTarget.Settings("pairing"));

        rig.Navigation.Current!.OwningTab.Should().Be(new NavTarget.Settings());
        rig.Shell.IsSettingsSelected.Should().BeTrue();
    }

    [Fact]
    public async Task NavigateAsync_SameTabTwice_ReusesSingletonScreen()
    {
        await using var rig = await ShellHarness.CreateAsync();

        await rig.Navigation.NavigateAsync(new NavTarget.Devices());
        var first = rig.Navigation.CurrentScreen;
        await rig.Navigation.NavigateAsync(new NavTarget.Devices());

        rig.Navigation.CurrentScreen.Should().BeSameAs(first);
        var screen = rig.Screen<RecordingScreen>(typeof(NavTarget.Devices));
        screen.LoadCount.Should().Be(2);
        screen.UnloadCount.Should().Be(0, "staying on the same screen is not leaving it");
    }

    [Fact]
    public async Task NavigateAsync_LinkDetailThenRunDetail_UnloadsPrevious()
    {
        await using var rig = await ShellHarness.CreateAsync();

        await rig.Navigation.NavigateAsync(new NavTarget.LinkDetail(new DeviceId(Guid.NewGuid())));
        var linkDetail = (RecordingScreen)rig.Navigation.CurrentScreen!;
        await rig.Navigation.NavigateAsync(new NavTarget.RunDetail(new RunId(Guid.NewGuid())));

        linkDetail.UnloadCount.Should().Be(1);
        rig.Navigation.CurrentScreen.Should().NotBeSameAs(linkDetail, "detail screens are transient");
    }

    [Fact]
    public async Task NavigateAsync_ModalTarget_ShowsThroughDialogServiceAndKeepsScreen()
    {
        var modal = new TestModal();
        await using var rig = await ShellHarness.CreateAsync(services =>
            services.AddKeyedTransient<ViewModelBase>(typeof(TestModalTarget), (_, _) => modal));
        await rig.Navigation.NavigateAsync(new NavTarget.Devices());
        var screen = rig.Navigation.CurrentScreen;

        var shown = rig.Navigation.NavigateAsync(new TestModalTarget());

        rig.Dialogs.Current.Should().BeSameAs(modal);
        rig.Navigation.CurrentScreen.Should().BeSameAs(screen);
        rig.Navigation.Current.Should().Be(new NavTarget.Devices());
        modal.Complete("done");
        await shown;
        rig.Dialogs.Current.Should().BeNull();
    }

    [Fact]
    public async Task NavigateAsync_UnregisteredTarget_LogsWarningAndKeepsCurrent()
    {
        await using var rig = await ShellHarness.CreateAsync();
        await rig.Navigation.NavigateAsync(new NavTarget.Activity());
        var navigated = 0;
        rig.Navigation.Navigated += (_, _) => navigated++;

        await rig.Navigation.NavigateAsync(new TestModalTarget());

        rig.Navigation.Current.Should().Be(new NavTarget.Activity());
        navigated.Should().Be(0);
    }

    private sealed record TestModalTarget : NavTarget
    {
        public override NavTarget OwningTab => new Devices();
    }
}
