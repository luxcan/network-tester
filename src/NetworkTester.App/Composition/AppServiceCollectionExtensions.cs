using Microsoft.Extensions.DependencyInjection;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Features.Activity;
using NetworkTester.App.Features.CloseApp;
using NetworkTester.App.Features.Devices;
using NetworkTester.App.Features.EditDevice;
using NetworkTester.App.Features.LinkDetail;
using NetworkTester.App.Features.Pairing;
using NetworkTester.App.Features.RunDetail;
using NetworkTester.App.Features.RunTest;
using NetworkTester.App.Features.Settings;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.Engine.Hosting;
using NetworkTester.Platform.Windows;
using NetworkTester.Storage;

namespace NetworkTester.App.Composition;

/// <summary>The ONE place that names concrete Storage and Platform.Windows types (CLAUDE.md § Solution layout).</summary>
public static class AppServiceCollectionExtensions
{
    /// <summary>
    /// <see cref="IAppPaths"/>, <see cref="TimeProvider"/> and <c>IUiDispatcher</c> are NOT registered here: the startup
    /// registers each exactly once, from the instances it built before the host (contracts.md § 7).
    /// </summary>
    public static IServiceCollection AddNetworkTesterApp(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddNetworkTesterWindowsPlatform();
        services.AddNetworkTesterStorage();

        // The database is opened before the host starts (StartupServices.InitializeDatabaseAsync, U-2 step 3); hosted
        // services then start the engine (it loads the settings) and the bridge that hands them to Storage.
        services.AddNetworkTesterEngine();
        services.AddHostedService<StorageSettingsBridge>();

        AddShell(services);
        AddScreens(services);
        return services;
    }

    private static void AddShell(IServiceCollection services)
    {
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<StatusStripViewModel>();
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<IAppExit>(sp => sp.GetRequiredService<ShellViewModel>());
        services.AddSingleton<MainWindow>();
        services.AddTransient<CloseAppViewModel>();
        services.AddSingleton<Func<CloseAppViewModel>>(sp => sp.GetRequiredService<CloseAppViewModel>);
        services.AddSingleton<IClipboardService, WpfClipboardService>();
        services.AddSingleton<IFolderPicker, WpfFolderPicker>();
        services.AddSingleton<ExportFolder>();
        services.AddTransient<ExportFeedback>();
    }

    /// <summary>
    /// Screens keyed by their <see cref="NavTarget"/> type (U-11): tab screens singleton, detail screens transient.
    /// </summary>
    private static void AddScreens(IServiceCollection services)
    {
        services.AddSingleton<DevicesViewModel>();
        services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Devices), (sp, _) => sp.GetRequiredService<DevicesViewModel>());
        services.AddTransient<PairDeviceViewModel>();
        services.AddSingleton<Func<PairDeviceViewModel>>(sp => sp.GetRequiredService<PairDeviceViewModel>);
        services.AddKeyedTransient<ViewModelBase, EditDeviceViewModel>(typeof(NavTarget.EditDevice));
        services.AddKeyedTransient<ViewModelBase, RunTestViewModel>(typeof(NavTarget.RunTest));
        services.AddSingleton<ActivityViewModel>();
        services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Activity), (sp, _) => sp.GetRequiredService<ActivityViewModel>());
        services.AddSingleton<SettingsViewModel>();
        services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Settings), (sp, _) => sp.GetRequiredService<SettingsViewModel>());
        services.AddTransient<PortsSheetViewModel>();
        services.AddSingleton<Func<PortsSheetViewModel>>(sp => sp.GetRequiredService<PortsSheetViewModel>);
        services.AddKeyedTransient<ViewModelBase, LinkDetailViewModel>(typeof(NavTarget.LinkDetail));
        services.AddTransient<CustomRangeViewModel>();
        services.AddSingleton<Func<CustomRangeViewModel>>(sp => sp.GetRequiredService<CustomRangeViewModel>);
        services.AddTransient<TimelineNoteViewModel>();
        services.AddSingleton<Func<TimelineNoteViewModel>>(sp => sp.GetRequiredService<TimelineNoteViewModel>);
        services.AddKeyedTransient<ViewModelBase, RunDetailViewModel>(typeof(NavTarget.RunDetail));
    }
}
