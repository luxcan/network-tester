using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Clock;
using NetworkTester.Platform.Windows.Counters;
using NetworkTester.Platform.Windows.Files;
using NetworkTester.Platform.Windows.Firewall;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Platform.Windows.Power;
using NetworkTester.Platform.Windows.Security;
using NetworkTester.Platform.Windows.Timing;

namespace NetworkTester.Platform.Windows;

/// <summary>Registers every Windows implementation of an Engine platform port (PRP 05 creates; 07, 09–14, 20 add).</summary>
public static class WindowsPlatformServiceCollectionExtensions
{
    /// <summary>Requires <see cref="TimeProvider"/>, logging and (PRP 09) the Engine's <c>IMonotonicClock</c> from the caller.</summary>
    public static IServiceCollection AddNetworkTesterWindowsPlatform(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IPortableLocationCheck, PortableLocationCheck>();
        services.TryAddSingleton<ILocalSystemInfo, LocalSystemInfo>();
        services.TryAddSingleton<IKeyStore, DpapiKeyStore>();
        services.TryAddSingleton<ICertificateLoader, WindowsCertificateLoader>();
        services.TryAddSingleton<IPreciseWaiterFactory, WaitableTimerPreciseWaiterFactory>();
        services.TryAddSingleton<IProcessTimingPolicy, ProcessTimingPolicy>();
        services.TryAddSingleton<IKeepAwake, KeepAwake>();
        services.TryAddSingleton<IUdpSocketOptions, WindowsUdpSocketOptions>();
        services.TryAddSingleton<ITcpSettingsInfo, WindowsTcpSettingsInfo>();
        services.TryAddSingleton<ITcpInfoReader, WindowsTcpInfoReader>();
        services.TryAddSingleton<ITimeSyncStatusSource, WindowsTimeSyncStatusSource>();

        // PRP 13: host metrics on both devices and the pacing threads' own CPU.
        services.TryAddSingleton<AdapterDuplexReader>();
        services.TryAddSingleton<IHostMetricsSource, WindowsHostMetricsSource>();
        services.TryAddSingleton<IThreadCpuTime, ThreadCpuTime>();

        // PRP 14: sleep / resume labels monitoring gaps "measuring host down"; Windows' cost pre-ticks "Metered link".
        services.TryAddSingleton<IPowerEventsSource, PowerEventsSource>();
        services.TryAddSingleton<INetworkCostInfo, NetworkCostInfo>();

        // PRP 20: firewall detection (read-only) and the delete-only "Remove from this PC".
        services.TryAddSingleton<IFirewallInfo, WindowsFirewallInfo>();
        services.TryAddSingleton<IFirewallRuleReader, WindowsFirewallRuleReader>();
        services.TryAddSingleton<IFirewallRuleRemover, NetshFirewallRuleRemover>();
        return services;
    }
}
