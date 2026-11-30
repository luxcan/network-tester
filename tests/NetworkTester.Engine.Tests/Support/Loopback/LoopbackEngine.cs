using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.SelfTest;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Logging;
using NetworkTester.Engine.Tests.Support.Net;
using NetworkTester.Platform.Windows;
using NetworkTester.Protocol;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Loopback;

/// <summary>
/// One engine of a <see cref="LoopbackPair"/>: its own container (<c>AddNetworkTesterEngine()</c>, the real Windows
/// DPAPI / KSP ports, in-memory stores, a fake <see cref="ILocalSystemInfo"/>, a capturing logger), its own throwaway
/// data folder, a control port and a data port (free for TCP and UDP, PRP 09) on 127.0.0.1.
/// </summary>
internal sealed class LoopbackEngine : IAsyncDisposable
{
    private readonly SandboxFolder _sandbox;
    private readonly ServiceProvider _services;
    private PortReservation? _reservation;
    private PortReservation? _dataReservation;

    private LoopbackEngine(string name, SandboxFolder sandbox, ServiceProvider services, PortReservation reservation, PortReservation dataReservation)
    {
        Name = name;
        _sandbox = sandbox;
        _services = services;
        _reservation = reservation;
        _dataReservation = dataReservation;
        ControlPort = reservation.Port;
        DataPort = dataReservation.Port;
    }

    public string Name { get; }

    public int ControlPort { get; }

    public int DataPort { get; }

    public string Address => "127.0.0.1:" + ControlPort.ToString(CultureInfo.InvariantCulture);

    public DeviceId Id => Identity.Id;

    public DeviceIdentity Identity => Get<IdentityProvider>().Current;

    public FakeDeviceStore Devices => Get<FakeDeviceStore>();

    public FakeActivityLog Activity => Get<FakeActivityLog>();

    public InMemoryRunStore Runs => Get<InMemoryRunStore>();

    public InMemorySettingsStore Settings => Get<InMemorySettingsStore>();

    public FakeLocalSystemInfo System => Get<FakeLocalSystemInfo>();

    public CapturingLoggerProvider Logs => Get<CapturingLoggerProvider>();

    public EngineHost Host => Get<EngineHost>();

    public RunCoordinator Coordinator => Get<RunCoordinator>();

    public IRunQueries Queries => Get<IRunQueries>();

    public ResponderSessionHost Responder => Get<ResponderSessionHost>();

    public SessionTable Sessions => Get<SessionTable>();

    public HeavyLease Lease => Get<HeavyLease>();

    public PeerLinkManager Links => Get<PeerLinkManager>();

    public PeerDirectory Directory => Get<PeerDirectory>();

    public ControlListener Listener => Get<ControlListener>();

    public IControlDialer Dialer => Get<IControlDialer>();

    public PinnedCertificateValidator Pins => Get<PinnedCertificateValidator>();

    public ClockCheckService Clock => Get<ClockCheckService>();

    public FakeSntpQuery Sntp => Get<FakeSntpQuery>();

    public FakeTimeSyncStatusSource TimeSync => Get<FakeTimeSyncStatusSource>();

    public InMemoryClockCheckStore ClockChecks => Get<InMemoryClockCheckStore>();

    public FakeHostMetricsSource HostMetrics => Get<FakeHostMetricsSource>();

    public SelfTestService SelfTest => Get<SelfTestService>();

    public MonitoringService Monitoring => Get<MonitoringService>();

    public InMemoryRollupStore Rollups => (InMemoryRollupStore)Get<IRollupStore>();

    public InMemoryGapStore Gaps => (InMemoryGapStore)Get<IGapStore>();

    public static async Task<LoopbackEngine> CreateAsync(string name, LoopbackOptions options, IReadOnlyDictionary<string, string> settings)
    {
        var sandbox = new SandboxFolder();
        var reservation = PortReservation.ReserveTcp();
        var dataReservation = PortReservation.ReserveTcpAndUdp();
        var services = new ServiceCollection();
        var logs = new CapturingLoggerProvider();
        services.AddSingleton(options.Time);
        services.AddSingleton<IAppPaths>(new AppPaths(sandbox.AppDirectory));
        services.AddSingleton(new FakeDeviceStore());
        services.AddSingleton<IDeviceStore>(sp => sp.GetRequiredService<FakeDeviceStore>());
        services.AddSingleton(new FakeActivityLog());
        services.AddSingleton<IActivityLog>(sp => sp.GetRequiredService<FakeActivityLog>());
        services.AddSingleton(new InMemoryRawSampleGate());
        services.AddSingleton<IRawSampleGate>(sp => sp.GetRequiredService<InMemoryRawSampleGate>());
        services.AddSingleton(sp => new InMemoryRunStore(sp.GetRequiredService<IRawSampleGate>()));
        services.AddSingleton<IRunStore>(sp => sp.GetRequiredService<InMemoryRunStore>());
        services.AddSingleton(new InMemorySettingsStore());
        services.AddSingleton<ISettingsStore>(sp => sp.GetRequiredService<InMemorySettingsStore>());
        services.AddSingleton<IRollupStore, InMemoryRollupStore>();
        services.AddSingleton<IGapStore, InMemoryGapStore>();
        services.AddSingleton<ITimelineNoteStore, InMemoryTimelineNoteStore>();
        services.AddSingleton<IStorageMaintenance>(new InMemoryStorageMaintenance(options.Time));
        services.AddSingleton(new FakeLocalSystemInfo { Hostname = name.ToLowerInvariant() + ".example.lan", UserName = "a.lee" });
        services.AddSingleton<ILocalSystemInfo>(sp => sp.GetRequiredService<FakeLocalSystemInfo>());
        services.AddSingleton(logs);
        services.AddSingleton<ILoggerFactory>(logs);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));

        // PRP 12: no test sends a real SNTP query or reads this PC's Windows time status.
        services.AddSingleton(new FakeSntpQuery(options.Time));
        services.AddSingleton<ISntpQuery>(sp => sp.GetRequiredService<FakeSntpQuery>());
        services.AddSingleton(new FakeTimeSyncStatusSource(options.Time));
        services.AddSingleton<ITimeSyncStatusSource>(sp => sp.GetRequiredService<FakeTimeSyncStatusSource>());
        services.AddSingleton(new InMemoryClockCheckStore());
        services.AddSingleton<IClockCheckStore>(sp => sp.GetRequiredService<InMemoryClockCheckStore>());
        services.AddNetworkTesterWindowsPlatform();

        // PRP 13: scripted host samples, so a busy test PC never raises a CPU badge in another test's run.
        services.AddSingleton(new FakeHostMetricsSource(options.Time));
        services.AddSingleton<IHostMetricsSource>(sp => sp.GetRequiredService<FakeHostMetricsSource>());
        if (options.Power is { } power)
        {
            services.AddSingleton(power);
        }

        services.AddNetworkTesterEngine();
        foreach (var runner in options.Runners)
        {
            services.AddKeyedSingleton(runner.Kind, runner);
        }

        foreach (var responder in options.Responders)
        {
            services.AddKeyedSingleton(responder.Kind, responder);
        }

        var provider = services.BuildServiceProvider();
        var engine = new LoopbackEngine(name, sandbox, provider, reservation, dataReservation);
        try
        {
            foreach (var kind in options.Responders.Select(r => r.Kind).Distinct())
            {
                engine.Get<LocalCapabilities>().Add(Capabilities.For(kind));
            }

            // PRP 13: no self-test starts by itself in a test; a test runs one through SelfTest.RunAsync.
            engine.SelfTest.SettleDelay = options.SelfTestSettleDelay;

            // PRP 14: monitoring starts by itself only in the tests about it; the others see no extra peer-link frames.
            engine.Monitoring.AutoStart = options.Monitoring;
            engine.Monitoring.FirstStartDelay = options.MonitoringFirstStartDelay;
            engine.Monitoring.SegmentLength = options.MonitoringSegmentLength;
            if (options.Uptime is { } uptime)
            {
                engine.Monitoring.Uptime = uptime;
            }
            engine.Get<IAppPaths>().EnsureDataDirectory();
            await engine.Get<IdentityProvider>().LoadOrCreateAsync(CancellationToken.None);
            engine.Settings.Set(SettingKeys.DeviceName, name);
            engine.Settings.Set(SettingKeys.DeviceInterfaceAddress, "127.0.0.1");
            engine.Settings.Set(SettingKeys.DeviceAdvertisedAddress, engine.Address);
            engine.Settings.Set(SettingKeys.PortsControl, engine.ControlPort.ToString(CultureInfo.InvariantCulture));
            engine.Settings.Set(SettingKeys.PortsData, engine.DataPort.ToString(CultureInfo.InvariantCulture));
            foreach (var (key, value) in settings)
            {
                engine.Settings.Set(key, value);
            }

            return engine;
        }
        catch
        {
            await engine.DisposeAsync();
            throw;
        }
    }

    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    /// <summary>This engine as the other side stores it after pairing.</summary>
    public PeerDevice AsPeer(DialDirections directions, DateTimeOffset pairedUtc) => new(
        Id, Name, System.Hostname, Address, "127.0.0.1", Identity.Fingerprint, "1.0.0", 1, pairedUtc, "a.lee", directions, false, null, null, null);

    /// <summary>Releases the held port just before the engine binds it.</summary>
    public async Task StartAsync()
    {
        ReleasePort();
        await AsyncAssert.CompletesAsync(Host.StartAsync(CancellationToken.None));
    }

    /// <summary>Frees the control and data ports without starting: a dial to it is then refused ("not running there").</summary>
    public void ReleasePort()
    {
        _reservation?.Release();
        _reservation = null;
        _dataReservation?.Release();
        _dataReservation = null;
    }

    /// <summary>A raw <c>test</c> connection from this engine to <paramref name="responder"/>, for frame-level tests.</summary>
    public async Task<ControlConnection> DialTestAsync(LoopbackEngine responder)
    {
        var outcome = await AsyncAssert.CompletesAsync(Dialer.DialAsync(
            new DialRequest("127.0.0.1", responder.ControlPort, ControlPurposes.Test, responder.Id, responder.Name), CancellationToken.None));
        return outcome.Connection ?? throw new InvalidOperationException("Dial failed: " + outcome.FailureText);
    }

    public async ValueTask DisposeAsync()
    {
        _reservation?.Release();
        _dataReservation?.Release();
        try
        {
            await Host.StopAsync(EngineStopReason.AppClosing, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            await _services.DisposeAsync();
            _sandbox.Dispose();
        }
    }
}
