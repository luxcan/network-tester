using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Composition;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Features.CloseApp;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Storage.Logging;
using NetworkTester.Storage.Maintenance;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Composition;

public sealed class CompositionTests : IDisposable
{
    private readonly SandboxFolder _sandbox = new();

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public void AddNetworkTesterApp_RegistersShellAndWindow_AsSingletons()
    {
        var services = new ServiceCollection().AddNetworkTesterApp();

        services.Should().ContainSingle(d => d.ServiceType == typeof(ShellViewModel))
            .Which.Lifetime.Should().Be(ServiceLifetime.Singleton);
        services.Should().ContainSingle(d => d.ServiceType == typeof(MainWindow))
            .Which.Lifetime.Should().Be(ServiceLifetime.Singleton);
        services.Should().ContainSingle(d => d.ServiceType == typeof(INavigationService))
            .Which.Lifetime.Should().Be(ServiceLifetime.Singleton);
        services.Should().ContainSingle(d => d.ServiceType == typeof(IDialogService))
            .Which.Lifetime.Should().Be(ServiceLifetime.Singleton);
        services.Should().ContainSingle(d => d.ServiceType == typeof(CloseAppViewModel))
            .Which.Lifetime.Should().Be(ServiceLifetime.Transient);
    }

    [Fact]
    public void AddNetworkTesterApp_TabScreensAreKeyedSingletons_DetailScreensTransient()
    {
        var services = new ServiceCollection().AddNetworkTesterApp();

        LifetimeOf(services, typeof(NavTarget.Devices)).Should().Be(ServiceLifetime.Singleton);
        LifetimeOf(services, typeof(NavTarget.Activity)).Should().Be(ServiceLifetime.Singleton);
        LifetimeOf(services, typeof(NavTarget.Settings)).Should().Be(ServiceLifetime.Singleton);
        LifetimeOf(services, typeof(NavTarget.LinkDetail)).Should().Be(ServiceLifetime.Transient);
        LifetimeOf(services, typeof(NavTarget.RunDetail)).Should().Be(ServiceLifetime.Transient);
        LifetimeOf(services, typeof(NavTarget.EditDevice)).Should().Be(ServiceLifetime.Transient, "modals are transient (U-11)");
        LifetimeOf(services, typeof(NavTarget.RunTest)).Should().Be(ServiceLifetime.Transient, "modals are transient (U-11)");
    }

    [Fact]
    public void CreateHostBuilder_RunTargets_ResolveTheModalAndTheScreen()
    {
        var builder = App.CreateHostBuilder(new AppPaths(_sandbox.AppDirectory), TimeProvider.System);
        builder.Services.AddSingleton<IUiDispatcher, ImmediateUiDispatcher>(); // App.OnStartup registers the real one (contracts § 7)
        using var host = builder.Build();

        host.Services.GetRequiredKeyedService<ViewModelBase>(typeof(NavTarget.RunTest))
            .Should().BeOfType<NetworkTester.App.Features.RunTest.RunTestViewModel>();
        host.Services.GetRequiredKeyedService<ViewModelBase>(typeof(NavTarget.RunDetail))
            .Should().BeOfType<NetworkTester.App.Features.RunDetail.RunDetailViewModel>();
    }

    [Fact]
    public void CreateHostBuilder_LinkDetailAndActivity_ResolveTheScreensAndModals()
    {
        var builder = App.CreateHostBuilder(new AppPaths(_sandbox.AppDirectory), TimeProvider.System);
        builder.Services.AddSingleton<IUiDispatcher, ImmediateUiDispatcher>();
        using var host = builder.Build();

        host.Services.GetRequiredKeyedService<ViewModelBase>(typeof(NavTarget.LinkDetail))
            .Should().BeOfType<NetworkTester.App.Features.LinkDetail.LinkDetailViewModel>();
        host.Services.GetRequiredKeyedService<ViewModelBase>(typeof(NavTarget.Activity))
            .Should().BeOfType<NetworkTester.App.Features.Activity.ActivityViewModel>();
        host.Services.GetRequiredService<Func<NetworkTester.App.Features.LinkDetail.CustomRangeViewModel>>()().Should().NotBeNull();
        host.Services.GetRequiredService<Func<NetworkTester.App.Features.LinkDetail.TimelineNoteViewModel>>()().Should().NotBeNull();
        host.Services.GetRequiredService<NetworkTester.Engine.Export.IRunExporter>().Should().BeOfType<NetworkTester.Engine.Export.CsvRunExporter>();
    }

    [Fact]
    public void CreateHostBuilder_EditDeviceTarget_ResolvesTheModal()
    {
        using var host = BuildHost();

        host.Services.GetRequiredKeyedService<ViewModelBase>(typeof(NavTarget.EditDevice))
            .Should().BeOfType<NetworkTester.App.Features.EditDevice.EditDeviceViewModel>();
    }

    [Fact]
    public void AddNetworkTesterApp_DoesNotRegisterPathsTimeOrDispatcher()
    {
        var services = new ServiceCollection().AddNetworkTesterApp();

        services.Should().NotContain(d => d.ServiceType == typeof(IAppPaths), "App.OnStartup registers the paths it built, once");
        services.Should().NotContain(d => d.ServiceType == typeof(IUiDispatcher));
    }

    [Fact]
    public void HostBuilder_HasNoEventLogLoggerProvider()
    {
        using var host = BuildHost();

        var providers = host.Services.GetServices<ILoggerProvider>().Select(p => p.GetType().FullName ?? p.GetType().Name).ToList();

        providers.Should().NotContain(name => name.Contains("EventLog", StringComparison.Ordinal)
            || name.Contains("Console", StringComparison.Ordinal) || name.Contains("Debug", StringComparison.Ordinal));
    }

    [Fact]
    public void CreateHostBuilder_Default_HasOnlyTheLogsTableProvider()
    {
        using var host = BuildHost();

        host.Services.GetServices<ILoggerProvider>().Should().ContainSingle()
            .Which.Should().BeOfType<DbLoggerProvider>("logs go to the capped Logs table only (FEATURES 2.8)");
    }

    [Fact]
    public void CreateHostBuilder_RegistersThePathsAndTimeItWasGiven()
    {
        var paths = new AppPaths(_sandbox.AppDirectory);
        var time = TestTimes.NewFakeTime();
        using var host = App.CreateHostBuilder(paths, time).Build();

        host.Services.GetRequiredService<IAppPaths>().Should().BeSameAs(paths);
        host.Services.GetRequiredService<TimeProvider>().Should().BeSameAs(time);
        host.Services.GetRequiredService<IHostEnvironment>().ContentRootPath.Should().Be(paths.AppDirectory);
    }

    [Fact]
    public void AddNetworkTesterApp_ResolvesEveryStoreAndPlatformPort()
    {
        using var host = BuildHost();

        host.Services.GetRequiredService<IRunStore>().Should().NotBeNull();
        host.Services.GetRequiredService<IDeviceStore>().Should().NotBeNull();
        host.Services.GetRequiredService<IRawSampleGate>().Should().BeSameAs(host.Services.GetRequiredService<DiskSpaceGuard>());
        host.Services.GetRequiredService<IStorageMaintenance>().Should().NotBeNull();
        host.Services.GetRequiredService<IPortableLocationCheck>().Should().NotBeNull();
        host.Services.GetRequiredService<ILocalSystemInfo>().Should().NotBeNull();
        host.Services.GetRequiredService<IClockCheckStore>().Should().NotBeNull();
        host.Services.GetRequiredService<ITimeSyncStatusSource>().Should().NotBeNull();
        host.Services.GetRequiredService<IClockCheckService>().Should().NotBeNull();
    }

    [Fact]
    public void AddNetworkTesterApp_HostedServices_HaveNoDatabaseStartup()
    {
        using var host = BuildHost();

        host.Services.GetServices<IHostedService>().Select(s => s.GetType().Name)
            .Should().NotContain("DatabaseStartup", "the database opens before the host starts (U-2 step 3)");
    }

    [Fact]
    public void StartupServices_CreateLocationCheck_AcceptsASandboxFolder()
    {
        StartupServices.CreateLocationCheck().Check(_sandbox.AppDirectory).IsOk.Should().BeTrue();
    }

    private static ServiceLifetime LifetimeOf(IServiceCollection services, Type key) =>
        services.Single(d => d.ServiceType == typeof(ViewModelBase) && Equals(d.ServiceKey, key)).Lifetime;

    private IHost BuildHost() => App.CreateHostBuilder(new AppPaths(_sandbox.AppDirectory), TimeProvider.System).Build();
}
