using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Logging;
using NetworkTester.Storage.Maintenance;
using NetworkTester.Storage.Stores;

namespace NetworkTester.Storage;

public static class StorageServiceCollectionExtensions
{
    /// <summary>
    /// The context factory, the stores (singletons over short-lived contexts), the disk gate, retention, the
    /// database initializer and the Logs provider. Requires <see cref="IAppPaths"/> and <see cref="TimeProvider"/>
    /// registered by the caller (App composition) and logging from the host.
    /// </summary>
    public static IServiceCollection AddNetworkTesterStorage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddDbContextFactory<NetworkTesterDbContext>((provider, options) =>
            DatabaseInitializer.Configure(options, provider.GetRequiredService<IAppPaths>()));

        services.TryAddSingleton<DatabaseInitializer>();
        services.TryAddSingleton<IDeviceStore, DeviceStore>();
        services.TryAddSingleton<IRunStore, RunStore>();
        services.TryAddSingleton<IRollupStore, RollupStore>();
        services.TryAddSingleton<IGapStore, GapStore>();
        services.TryAddSingleton<IActivityLog, ActivityLog>();
        services.TryAddSingleton<ISettingsStore, SettingsStore>();
        services.TryAddSingleton<ITimelineNoteStore, TimelineNoteStore>();
        services.TryAddSingleton<IClockCheckStore, ClockCheckStore>();

        services.TryAddSingleton<DiskSpaceGuard>();
        services.TryAddSingleton<IRawSampleGate>(provider => provider.GetRequiredService<DiskSpaceGuard>());
        services.TryAddSingleton<RetentionService>();
        services.TryAddSingleton<IStorageMaintenance>(provider => provider.GetRequiredService<RetentionService>());

        services.TryAddSingleton<DbLoggerProvider>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, DbLoggerProvider>(
            provider => provider.GetRequiredService<DbLoggerProvider>()));
        return services;
    }
}
