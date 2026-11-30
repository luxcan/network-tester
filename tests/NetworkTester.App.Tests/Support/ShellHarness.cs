using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Features.Activity;
using NetworkTester.App.Features.CloseApp;
using NetworkTester.App.Features.LinkDetail;
using NetworkTester.App.Features.RunDetail;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Export;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Support;

/// <summary>
/// The real shell view models, navigation and dialog service over fakes: a local device called HQ, no peers, the
/// Responder not started, raw samples kept. Tab screens are <see cref="RecordingScreen"/> singletons, detail screens
/// transient ones.
/// </summary>
internal sealed class ShellHarness : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    private ShellHarness(Action<IServiceCollection>? configure)
    {
        Time = TestTimes.NewFakeTime();
        Time.SetLocalTimeZone(TimeZoneInfo.Utc);
        var services = new ServiceCollection();
        services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Devices), (_, _) => new RecordingScreen());
        services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Activity), (_, _) => new RecordingScreen());
        services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Settings), (_, _) => new RecordingScreen());
        services.AddKeyedTransient<ViewModelBase>(typeof(NavTarget.LinkDetail), (_, _) => new RecordingScreen());
        services.AddKeyedTransient<ViewModelBase>(typeof(NavTarget.RunDetail), (_, _) => new RecordingScreen());
        configure?.Invoke(services);
        _services = services.BuildServiceProvider();
        Navigation = new NavigationService(_services, Dialogs, NullLogger<NavigationService>.Instance);
        StatusStrip = new StatusStripViewModel(Engine, Devices, RawSamples, Ui, Time, Navigation, Clock, Runs);
        Shell = new ShellViewModel(Navigation, Dialogs, StatusStrip, Peers, Engine, Devices, SystemInfo,
            () => new CloseAppViewModel(NullLogger<CloseAppViewModel>.Instance), Time, NullLogger<ShellViewModel>.Instance);
    }

    public FakeTimeProvider Time { get; }

    public FakeEngineHost Engine { get; } = new();

    public FakePeerDirectory Peers { get; } = new();

    public FakeDeviceStore Devices { get; } = new();

    public FakeClockCheckService Clock { get; } = new();

    public FakeRunCoordinator Runs { get; } = new();

    public FakeRunQueries RunQueries { get; } = new();

    public FakeSelfTestService SelfTest { get; } = new();

    public FakeLocalSystemInfo SystemInfo { get; } = new();

    public InMemoryRawSampleGate RawSamples { get; } = new();

    public ImmediateUiDispatcher Ui { get; } = new();

    public DialogService Dialogs { get; } = new();

    public NavigationService Navigation { get; }

    public StatusStripViewModel StatusStrip { get; }

    public ShellViewModel Shell { get; }

    public FakeClipboardService Clipboard { get; } = new();

    public FakeFolderPicker FolderPicker { get; } = new();

    public InMemorySettingsStore Settings { get; } = new();

    public FakeRunExporter Exporter { get; } = new();

    public FakeMonitoringService Monitoring { get; } = new();

    public InMemoryTimelineNoteStore Notes { get; } = new();

    public FakeActivityLog Activity { get; } = new();

    /// <summary>PRP 20: the firewall state (unknown until a test sets it, so the Devices line has no firewall segment).</summary>
    public FakeFirewallInfo Firewall { get; } = new();

    /// <summary>A throwaway app folder: where the first export dialog opens (PRP 19 § 8 Q4).</summary>
    public SandboxFolder Sandbox { get; } = new();

    public AppPaths Paths => new(Sandbox.AppDirectory);

    /// <summary>Export CSV / Copy summary over the fakes above (PRP 19).</summary>
    public ExportFeedback NewFeedback() =>
        new(new ExportFolder(FolderPicker, Settings, Paths), Clipboard, NullLogger<ExportFeedback>.Instance);

    public SummaryTextBuilder NewSummary(IRunStore runs) => new(runs, Devices, Time);

    public LinkDetailViewModel NewLinkDetail(IRunStore? runs = null) => new(Monitoring, RunQueries, Notes, Peers, Devices, Dialogs, Navigation,
        () => new CustomRangeViewModel(Time, NullLogger<CustomRangeViewModel>.Instance),
        () => new TimelineNoteViewModel(Notes, SystemInfo, Time, NullLogger<TimelineNoteViewModel>.Instance),
        Exporter, NewSummary(runs ?? new InMemoryRunStore()), NewFeedback(), Ui, Time, NullLogger<LinkDetailViewModel>.Instance);

    public ActivityViewModel NewActivity() =>
        new(Activity, Peers, Navigation, Exporter, NewFeedback(), Ui, Time, NullLogger<ActivityViewModel>.Instance);

    public RunDetailViewModel NewRunDetail(IRunStore runs, IUiDispatcher? ui = null) => new(Runs, RunQueries, runs, SystemInfo, Navigation, Exporter,
        NewSummary(runs), NewFeedback(), ui ?? Ui, Time, NullLogger<RunDetailViewModel>.Instance);

    public static async Task<ShellHarness> CreateAsync(Action<IServiceCollection>? configure = null, string? localName = "HQ")
    {
        var harness = new ShellHarness(configure);
        if (localName is not null)
        {
            await harness.Devices.SaveLocalAsync(
                new LocalDevice(new DeviceId(Guid.NewGuid()), localName, "hq.example.lan", "10.20.0.5", null, 47200, 47201),
                CancellationToken.None);
        }

        return harness;
    }

    public T Screen<T>(Type targetType)
        where T : ViewModelBase => (T)_services.GetRequiredKeyedService<ViewModelBase>(targetType);

    public async ValueTask DisposeAsync()
    {
        StatusStrip.Dispose();
        await _services.DisposeAsync();
        Sandbox.Dispose();
    }
}
