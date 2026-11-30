using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Export;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Maintenance;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Runners.TcpThroughput;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.SelfTest;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol;

namespace NetworkTester.Engine.Hosting;

/// <summary>
/// Registers the Engine's services (contracts.md § 5.3; PRP 07 creates it, 08–14, 19, 20 add their registrations
/// here). Needs the platform ports, the stores, <see cref="IAppPaths"/> and logging from the caller.
/// </summary>
public static class EngineServiceCollectionExtensions
{
    public static IServiceCollection AddNetworkTesterEngine(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);

        // PRP 07 — identity, TLS control channel, pairing.
        services.AddSingleton<IdentityProvider>();
        services.AddSingleton<PinnedCertificateValidator>();
        services.AddSingleton(_ =>
        {
            var capabilities = new LocalCapabilities();
            capabilities.Add(Capabilities.PeerLink);
            capabilities.Add(Capabilities.UdpEcho);
            capabilities.Add(Capabilities.TcpConnect);
            capabilities.Add(Capabilities.TcpThroughput);
            capabilities.Add(Capabilities.PathMtu);
            capabilities.Add(Capabilities.HostMetrics);
            capabilities.Add(Capabilities.Reachability);
            return capabilities;
        });
        services.AddSingleton(sp =>
        {
            var features = new LocalOsFeatures();
            if (sp.GetRequiredService<IPreciseWaiterFactory>().HighResolution)
            {
                features.Add(OsFeatures.HiresTimer);
            }

            // PRP 10: sender-side TCP statistics only when a probe read works on this OS (G10).
            if (TcpInfoProbe.Works(sp.GetRequiredService<ITcpInfoReader>()))
            {
                features.Add(OsFeatures.TcpInfoV1);
            }

            return features;
        });
        AddClock(services);
        services.AddSingleton<LocalHelloFactory>();
        services.AddSingleton<ConnectionRegistry>();
        services.AddSingleton<RefusedConnectionAggregator>();
        services.AddSingleton<ISocketConnector, SocketConnector>();
        services.AddSingleton<PairingWindow>();
        services.AddSingleton(sp => new ControlDialer(
            sp.GetRequiredService<IdentityProvider>(),
            sp.GetRequiredService<PinnedCertificateValidator>(),
            sp.GetRequiredService<LocalHelloFactory>(),
            sp.GetRequiredService<IClockCheckService>(),
            sp.GetRequiredService<ConnectionRegistry>(),
            sp.GetRequiredService<ISocketConnector>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ControlDialer>>()));
        services.AddSingleton<IControlDialer>(sp => sp.GetRequiredService<ControlDialer>());
        services.AddSingleton<PairingClient>();
        services.AddSingleton<IControlConnectionHandler, PairingServerHandler>();
        services.AddSingleton<IControlConnectionHandler, ReachabilityDialBackHandler>();
        services.AddSingleton(sp => new ControlListener(
            sp.GetRequiredService<IdentityProvider>(),
            sp.GetRequiredService<PinnedCertificateValidator>(),
            sp.GetServices<IControlConnectionHandler>(),
            sp.GetRequiredService<LocalHelloFactory>(),
            sp.GetRequiredService<ConnectionRegistry>(),
            sp.GetRequiredService<RefusedConnectionAggregator>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ControlListener>>()));
        services.AddSingleton(sp => new PairingService(
            sp.GetRequiredService<PairingWindow>(),
            sp.GetRequiredService<PairingClient>(),
            sp.GetRequiredService<LocalHelloFactory>(),
            sp.GetRequiredService<ILocalSystemInfo>()));
        services.AddSingleton<IPairingService>(sp => sp.GetRequiredService<PairingService>());

        AddEngineHost(services);
        return services;
    }

    /// <summary>PRP 08: options, responder sessions, runs, peer links and the host itself.</summary>
    private static void AddEngineHost(IServiceCollection services)
    {
        services.AddOptions();
        services.AddSingleton<IValidateOptions<EngineOptions>, EngineOptionsValidator>();
        services.AddSingleton<EngineOptionsChangeTokenSource>();
        services.AddSingleton<IOptionsChangeTokenSource<EngineOptions>>(sp => sp.GetRequiredService<EngineOptionsChangeTokenSource>());
        services.AddSingleton<EngineSettingsCache>();
        services.AddSingleton<IOptionsFactory<EngineOptions>, EngineOptionsFactory>();
        services.AddSingleton<PortAvailability>();

        services.AddSingleton<IMonotonicClock>(sp => new TimeProviderMonotonicClock(sp.GetRequiredService<TimeProvider>()));

        services.AddSingleton<SessionTable>();
        services.AddSingleton<HeavyLease>();
        services.AddSingleton<HeavyTestCounter>();
        services.AddSingleton<RunRegistry>();
        services.AddSingleton<ResponderRunRecorder>();
        services.AddSingleton(sp => new ResponderSessionHost(
            sp.GetRequiredService<SessionTable>(),
            sp.GetRequiredService<HeavyLease>(),
            sp.GetRequiredService<HeavyTestCounter>(),
            sp.GetRequiredService<RunRegistry>(),
            sp.GetRequiredService<IDeviceStore>(),
            sp.GetRequiredService<IOptionsMonitor<EngineOptions>>(),
            sp,
            sp.GetRequiredService<ResponderRunRecorder>(),
            sp.GetRequiredService<IMonotonicClock>(),
            sp.GetRequiredService<LocalHelloFactory>(),
            sp.GetRequiredService<HostMetricsSampler>(),
            sp.GetRequiredService<TestTrafficMeter>(),
            sp.GetRequiredService<IClockCheckService>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ResponderSessionHost>>()));
        services.AddSingleton<IControlConnectionHandler, TestConnectionHandler>();
        AddMeasurement(services);

        services.AddSingleton(sp => new PeerLinkManager(
            sp.GetRequiredService<IDeviceStore>(),
            sp.GetRequiredService<IControlDialer>(),
            sp.GetRequiredService<IActivityLog>(),
            sp.GetRequiredService<HeavyLease>(),
            sp.GetRequiredService<IClockCheckService>(),
            sp.GetServices<IPeerLinkMessageHandler>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<PeerLinkManager>>()));
        services.AddSingleton<IEngineComponent>(sp => sp.GetRequiredService<PeerLinkManager>());
        services.AddSingleton<IControlConnectionHandler, PeerLinkConnectionHandler>();
        services.AddSingleton<LiveLinkBoard>();
        services.AddSingleton(sp => new PeerDirectory(
            sp.GetRequiredService<IDeviceStore>(),
            sp.GetRequiredService<PeerLinkManager>(),
            sp.GetRequiredService<PinnedCertificateValidator>(),
            sp.GetRequiredService<ConnectionRegistry>(),
            sp.GetRequiredService<ResponderSessionHost>(),
            sp.GetRequiredService<IActivityLog>(),
            sp.GetRequiredService<IClockCheckService>(),
            sp.GetRequiredService<LiveLinkBoard>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<PeerDirectory>>()));
        services.AddSingleton<IPeerDirectory>(sp => sp.GetRequiredService<PeerDirectory>());
        services.AddSingleton<IEngineComponent>(sp => sp.GetRequiredService<PeerDirectory>());

        services.AddSingleton(sp =>
        {
            var directory = sp.GetRequiredService<PeerDirectory>();
            var coordinator = new RunCoordinator(
                sp.GetRequiredService<IDeviceStore>(),
                sp.GetRequiredService<IRunStore>(),
                sp.GetRequiredService<IActivityLog>(),
                sp.GetRequiredService<IControlDialer>(),
                sp.GetRequiredService<LocalHelloFactory>(),
                sp.GetRequiredService<HeavyLease>(),
                sp.GetRequiredService<ResponderSessionHost>(),
                sp.GetRequiredService<RunRegistry>(),
                directory,
                sp,
                sp.GetRequiredService<IOptionsMonitor<EngineOptions>>(),
                sp.GetRequiredService<IMonotonicClock>(),
                sp.GetRequiredService<IClockCheckService>(),
                sp.GetRequiredService<HostMetricsSampler>(),
                sp.GetRequiredService<TestTrafficMeter>(),
                sp.GetRequiredService<InteractiveStateTracker>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<RunCoordinator>>());
            directory.PeerRevoked += (_, peer) => coordinator.CancelRunsWith(peer);
            return coordinator;
        });
        services.AddSingleton<IRunCoordinator>(sp => sp.GetRequiredService<RunCoordinator>());
        services.AddSingleton<RunQueries>();
        services.AddSingleton<IRunQueries>(sp => sp.GetRequiredService<RunQueries>());
        services.AddSingleton<IRunExporter, CsvRunExporter>();
        services.AddSingleton<SummaryTextBuilder>();
        AddMonitoring(services);
        AddSettings(services);
        services.AddSingleton<OrphanRunRecovery>();
        services.AddSingleton<RetentionTimer>();
        services.AddSingleton<IEngineComponent>(sp => sp.GetRequiredService<RetentionTimer>());

        // ONE instance, as IEngineHost and as the hosted service.
        services.AddSingleton(sp => new EngineHost(
            sp.GetRequiredService<EngineSettingsCache>(),
            sp.GetRequiredService<IAppPaths>(),
            sp.GetRequiredService<IdentityProvider>(),
            sp.GetRequiredService<PinnedCertificateValidator>(),
            sp.GetRequiredService<OrphanRunRecovery>(),
            sp.GetRequiredService<HeavyTestCounter>(),
            sp.GetRequiredService<IRunStore>(),
            sp.GetRequiredService<IDeviceStore>(),
            sp.GetRequiredService<ControlListener>(),
            sp.GetRequiredService<PortAvailability>(),
            sp.GetServices<IEngineComponent>(),
            sp.GetRequiredService<RunCoordinator>(),
            sp.GetRequiredService<ResponderSessionHost>(),
            sp.GetRequiredService<RunRegistry>(),
            sp.GetRequiredService<PeerLinkManager>(),
            sp.GetRequiredService<UdpDataPort>(),
            sp.GetRequiredService<TcpDataPort>(),
            sp.GetRequiredService<ILocalSystemInfo>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<EngineHost>>()));
        services.AddSingleton<IEngineHost>(sp => sp.GetRequiredService<EngineHost>());
        services.AddHostedService(sp => sp.GetRequiredService<EngineHost>());
    }

    /// <summary>
    /// PRP 14: continuous monitoring (engine component 500) and its peer-link frames (TestRequest / Start / Stop / Result
    /// of the monitoring segments, MonitoringMinute).
    /// </summary>
    private static void AddMonitoring(IServiceCollection services)
    {
        services.AddSingleton(sp => new MonitoringPeerLinkHandler(
            sp.GetRequiredService<ResponderSessionHost>(),
            sp.GetRequiredService<IDeviceStore>(),
            sp.GetRequiredService<IRollupStore>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<MonitoringPeerLinkHandler>>()));
        services.AddSingleton<IPeerLinkMessageHandler>(sp => sp.GetRequiredService<MonitoringPeerLinkHandler>());
        services.AddSingleton(sp => new MonitoringService(
            sp.GetRequiredService<PeerLinkManager>(),
            sp.GetRequiredService<PeerDirectory>(),
            sp.GetRequiredService<IDeviceStore>(),
            sp.GetRequiredService<IRunCoordinator>(),
            sp.GetRequiredService<RunRegistry>(),
            sp.GetRequiredService<ResponderSessionHost>(),
            sp.GetRequiredService<IRollupStore>(),
            sp.GetRequiredService<IGapStore>(),
            sp.GetRequiredService<IRunStore>(),
            sp.GetRequiredService<IRawSampleGate>(),
            sp.GetRequiredService<IPowerEventsSource>(),
            sp.GetRequiredService<INetworkCostInfo>(),
            sp,
            sp.GetRequiredService<IClockCheckService>(),
            sp.GetRequiredService<LiveLinkBoard>(),
            sp.GetRequiredService<MonitoringPeerLinkHandler>(),
            sp.GetRequiredService<IMonotonicClock>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<MonitoringService>>()));
        services.AddSingleton<IMonitoringService>(sp => sp.GetRequiredService<MonitoringService>());
        services.AddSingleton<IEngineComponent>(sp => sp.GetRequiredService<MonitoringService>());
    }

    /// <summary>
    /// PRP 20: Settings › This device and Limits (saved through the engine host), "Reachable" / "Check reachability" with
    /// the peer-link handler that answers a peer's check, and "Remove from this PC".
    /// </summary>
    private static void AddSettings(IServiceCollection services)
    {
        services.AddSingleton<IPeerLinkMessageHandler>(sp => new ReachabilityRequestHandler(
            sp.GetRequiredService<IControlDialer>(),
            sp.GetRequiredService<IDeviceStore>(),
            sp,
            sp.GetRequiredService<IOptionsMonitor<EngineOptions>>(),
            sp.GetRequiredService<IMonotonicClock>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ReachabilityRequestHandler>>()));
        services.AddSingleton(sp => new ReachabilityService(
            sp.GetRequiredService<ControlListener>(),
            sp.GetRequiredService<SessionTable>(),
            sp.GetRequiredService<PeerLinkManager>(),
            sp.GetRequiredService<IPeerDirectory>(),
            sp.GetRequiredService<IOptionsMonitor<EngineOptions>>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ReachabilityService>>()));
        services.AddSingleton<IReachabilityService>(sp => sp.GetRequiredService<ReachabilityService>());
        services.AddSingleton<IEngineComponent>(sp => sp.GetRequiredService<ReachabilityService>());
        services.AddSingleton(sp => new LocalDeviceSettings(
            sp.GetRequiredService<ISettingsStore>(),
            sp.GetRequiredService<IDeviceStore>(),
            sp.GetRequiredService<ILocalSystemInfo>(),
            sp.GetRequiredService<IEngineHost>(),
            sp.GetRequiredService<IActivityLog>(),
            sp.GetRequiredService<PortAvailability>(),
            sp.GetRequiredService<IOptionsMonitor<EngineOptions>>(),
            sp.GetRequiredService<IAppPaths>(),
            sp.GetRequiredService<TimeProvider>(),
            LocalDeviceSettings.SystemDomainName));
        services.AddSingleton<ILocalDeviceSettings>(sp => sp.GetRequiredService<LocalDeviceSettings>());
        services.AddSingleton<RemoveFromPcService>();
        services.AddSingleton<IRemoveFromPcService>(sp => sp.GetRequiredService<RemoveFromPcService>());
    }

    /// <summary>
    /// PRP 12: the clock check (engine component 400) over the SNTP client, which a test may replace by registering its
    /// own <see cref="ISntpQuery"/> first.
    /// </summary>
    private static void AddClock(IServiceCollection services)
    {
        services.TryAddSingleton<ISntpQuery>(sp => new SntpClient(sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IMonotonicClock>()));
        services.AddSingleton(sp => new ClockCheckService(
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<IMonotonicClock>(),
            sp.GetRequiredService<ITimeSyncStatusSource>(),
            sp.GetRequiredService<ISntpQuery>(),
            sp.GetRequiredService<IClockCheckStore>(),
            sp.GetRequiredService<ISettingsStore>(),
            sp.GetRequiredService<IDeviceStore>(),
            sp.GetRequiredService<ILogger<ClockCheckService>>()));
        services.AddSingleton<IClockCheckService>(sp => sp.GetRequiredService<ClockCheckService>());
        services.AddSingleton<IEngineComponent>(sp => sp.GetRequiredService<ClockCheckService>());
    }

    /// <summary>
    /// PRP 13: host sampling on both ends of every run, the pacing threads' CPU, the minimised / locked tracker, and the
    /// loopback self-test (also engine component 600: it runs by itself after start when it is due).
    /// </summary>
    private static void AddHostMetrics(IServiceCollection services)
    {
        services.AddSingleton<PacingCpuMeter>();
        services.AddSingleton<InteractiveStateTracker>();
        services.AddSingleton<HostMetricsSampler>();
        services.AddSingleton<SelfTestService>();
        services.AddSingleton<ISelfTestService>(sp => sp.GetRequiredService<SelfTestService>());
        services.AddSingleton<IEngineComponent>(sp => sp.GetRequiredService<SelfTestService>());
    }

    /// <summary>
    /// PRP 09: the shared data ports and the UDP echo and TCP connect plug-ins (keyed by test kind); PRP 10: throughput
    /// and the test-traffic meter; PRP 11: Find MTU. <see cref="PayloadGenerator"/> is per stream, never registered.
    /// </summary>
    private static void AddMeasurement(IServiceCollection services)
    {
        services.AddSingleton<MeasurementModeScope.Factory>();
        services.AddSingleton<UdpDataPort>();
        services.AddSingleton<TcpDataPort>();
        services.AddKeyedSingleton<ITestRunner, UdpEchoRunner>(TestKind.UdpEcho);
        services.AddKeyedSingleton<ITestResponder, UdpEchoResponder>(TestKind.UdpEcho);
        services.AddKeyedSingleton<ITestRunner, TcpConnectRunner>(TestKind.TcpConnect);
        services.AddKeyedSingleton<ITestResponder, TcpConnectResponder>(TestKind.TcpConnect);
        services.AddSingleton<TestTrafficMeter>();
        AddHostMetrics(services);
        services.AddKeyedSingleton<ITestRunner, TcpThroughputRunner>(TestKind.TcpThroughput);
        services.AddKeyedSingleton<ITestResponder, TcpThroughputResponder>(TestKind.TcpThroughput);
        services.AddKeyedSingleton<ITestRunner, PathMtuRunner>(TestKind.PathMtu);
        services.AddKeyedSingleton<ITestResponder, PathMtuResponder>(TestKind.PathMtu);
    }
}
