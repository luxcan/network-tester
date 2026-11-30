using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.Devices;
using NetworkTester.App.Features.Pairing;
using NetworkTester.App.Features.Settings;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.Engine.Tests.Support.Fakes;

namespace NetworkTester.App.Tests.Support;

/// <summary>
/// The real Settings screen (and the Devices screen whose Pair device modal it opens) over <see cref="ShellHarness"/>'s
/// fakes plus the PRP 20 ones; registered as the Settings tab so a render can navigate to it.
/// </summary>
internal sealed class SettingsRig : IAsyncDisposable
{
    private SettingsRig(ShellHarness shell)
    {
        Shell = shell;
        Pairing = new FakePairingService(shell.Time);
        Storage = new InMemoryStorageMaintenance(shell.Time);
        Devices = new DevicesViewModel(shell.Peers, shell.Devices, shell.Engine, shell.Dialogs, shell.Navigation, NewPairModal, shell.Ui,
            shell.Time, shell.SelfTest, shell.SystemInfo, shell.Firewall, NullLogger<DevicesViewModel>.Instance);
        Screen = new SettingsViewModel(LocalSettings, shell.Engine, Pairing, shell.Clock, shell.SelfTest, Storage, Reachability, shell.Firewall,
            Remove, Exit, shell.Dialogs, Devices, NewPortsSheet, shell.SystemInfo, shell.Ui, shell.Time, NullLogger<SettingsViewModel>.Instance);
    }

    public ShellHarness Shell { get; }

    public FakePairingService Pairing { get; }

    public InMemoryStorageMaintenance Storage { get; }

    public FakeLocalDeviceSettings LocalSettings { get; } = new();

    public FakeReachabilityService Reachability { get; } = new();

    public FakeRemoveFromPcService Remove { get; } = new();

    public FakeAppExit Exit { get; } = new();

    public FakeClipboardService Clipboard { get; } = new();

    public DevicesViewModel Devices { get; }

    public SettingsViewModel Screen { get; }

    public static async Task<SettingsRig> CreateAsync(string localName = "HQ")
    {
        SettingsRig? rig = null;
        var shell = await ShellHarness.CreateAsync(
            services => services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Settings), (_, _) => rig!.Screen),
            localName);
        rig = new SettingsRig(shell);
        return rig;
    }

    public PortsSheetViewModel NewPortsSheet() => new(LocalSettings, Clipboard, NullLogger<PortsSheetViewModel>.Instance);

    public async ValueTask DisposeAsync()
    {
        Screen.Dispose();
        Devices.Dispose();
        await Shell.DisposeAsync();
    }

    private PairDeviceViewModel NewPairModal() => new(Pairing, Shell.Devices, Shell.Engine, new FakeClipboardService(), Shell.Ui, Shell.Time,
        NullLogger<PairDeviceViewModel>.Instance);
}
