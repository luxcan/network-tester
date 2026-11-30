using Microsoft.Extensions.DependencyInjection;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Files;
using NetworkTester.Storage;

namespace NetworkTester.App.Composition;

/// <summary>
/// The pre-host steps of ui-conventions U-2, here so <c>App.xaml.cs</c> names no concrete Storage or Platform.Windows
/// type (CLAUDE.md § Solution layout).
/// </summary>
public static class StartupServices
{
    /// <summary>U-2 step 2: before the host exists.</summary>
    public static IPortableLocationCheck CreateLocationCheck() => new PortableLocationCheck();

    /// <summary>U-2 step 3: open and migrate <c>data\networktester.db</c> after the host is built and before it starts.</summary>
    public static Task InitializeDatabaseAsync(IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<DatabaseInitializer>().InitializeAsync(ct);
    }
}
