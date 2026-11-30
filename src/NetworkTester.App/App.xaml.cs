using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.App.Composition;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Shell;
using NetworkTester.Engine.Hosting;

namespace NetworkTester.App;

/// <summary>
/// Composition root and the startup order of ui-conventions U-2: one copy per PC, the folder check, the database, the
/// host (which starts the engine once, G2), then the window on Devices — or on Settings with the reason. Holds the
/// codebase's only MessageBox, the last resort before any window exists.
/// </summary>
public partial class App : Application
{
    private static readonly TimeSpan s_hostStopTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_sessionEndBudget = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_sessionEndWait = TimeSpan.FromSeconds(1.5);

    private SingleInstanceGuard? _guard;
    private IHost? _host;
    private ILogger<App>? _logger;

    /// <summary>
    /// An EMPTY host (G1): no appsettings.json, no environment configuration, no Console/Debug/EventLog logging providers.
    /// Everything the app needs comes from data\networktester.db (FEATURES 2.8 Config); the Logs table provider comes
    /// from AddNetworkTesterStorage. <paramref name="paths"/> and <paramref name="time"/> are registered here, once.
    /// </summary>
    internal static HostApplicationBuilder CreateHostBuilder(IAppPaths paths, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(time);
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ApplicationName = "NetworkTester",
            ContentRootPath = paths.AppDirectory,
        });
        builder.Services.AddLogging();
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton(time);
        builder.Services.AddNetworkTesterApp();
        return builder;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var time = TimeProvider.System;

        // U-2 step 1.
        var guard = SingleInstanceGuard.Create();
        switch (guard.State)
        {
            case SingleInstanceState.RunningHere:
                guard.SignalFirstInstance();
                guard.Dispose();
                Shutdown(0);
                return;
            case SingleInstanceState.RunningForAnotherUser:
                guard.Dispose();
                ShowLastResortMessage("Network Tester is already running for another Windows user on this PC. Only one copy can run per PC.");
                Shutdown(0);
                return;
        }

        _guard = guard;
        var paths = AppPaths.FromBaseDirectory();
        try
        {
            // U-2 step 2: a refused folder opens the window with the reason, and nothing is written there.
            var location = StartupServices.CreateLocationCheck().Check(paths.AppDirectory);
            var builder = CreateHostBuilder(paths, time);
            builder.Services.AddSingleton<IUiDispatcher>(sp => new WpfUiDispatcher(Dispatcher, sp.GetRequiredService<ILogger<WpfUiDispatcher>>()));
            _host = builder.Build();
            _logger = _host.Services.GetRequiredService<ILogger<App>>();
            HookUnhandledExceptions();

            ResponderStatus? responder = null;
            string? optionsProblem = null;
            if (location.IsOk)
            {
                paths.EnsureDataDirectory();
                if (!await TryOpenDatabaseAsync(paths, time).ConfigureAwait(true))
                {
                    return;
                }

                try
                {
                    await _host.StartAsync().ConfigureAwait(true);
                }
                catch (OptionsValidationException ex)
                {
                    optionsProblem = "Settings in the database are not valid: " + string.Join(" ", ex.Failures);
                    LogEngineNotStarted(_logger, ex);
                }

                responder = _host.Services.GetRequiredService<IEngineHost>().Responder;
            }

            var shell = _host.Services.GetRequiredService<ShellViewModel>();
            var window = _host.Services.GetRequiredService<MainWindow>();
            guard.ListenForActivation(() => Dispatcher.BeginInvoke(window.BringToFront));
            SessionEnding += OnSessionEnding;
            await shell.InitializeAsync(new StartupOutcome(location, responder, optionsProblem), CancellationToken.None).ConfigureAwait(true);
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // G21: nothing above may crash the process before a window exists.
            if (_logger is not null)
            {
                LogStartupFailed(_logger, ex);
            }

            var written = StartupErrorWriter.TryWrite(paths, ex, time);
            ShowLastResortMessage("Network Tester could not start: " + ex.Message + DetailsSentence(written));
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // The close prompt (U-13) already ran IEngineHost.StopAsync(AppClosing); the engine's hosted stop is then a no-op.
        if (_host is not null)
        {
            try
            {
                _host.StopAsync(s_hostStopTimeout).GetAwaiter().GetResult();
            }
            finally
            {
                _host.Dispose();
            }
        }

        _guard?.Dispose();
        base.OnExit(e);
    }

    /// <summary>U-2 step 3: false (and the app is exiting with code 1) when the database cannot be opened at all.</summary>
    private async Task<bool> TryOpenDatabaseAsync(IAppPaths paths, TimeProvider time)
    {
        try
        {
            await StartupServices.InitializeDatabaseAsync(_host!.Services, CancellationToken.None).ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var written = StartupErrorWriter.TryWrite(paths, ex, time);
            ShowLastResortMessage("Network Tester could not open its database (data\\networktester.db): " + ex.Message + DetailsSentence(written));
            Shutdown(1);
            return false;
        }
    }

    /// <summary>
    /// G3: a logoff or shutdown raises SessionEnding, not Window.Closing. No prompt; peers must still get Bye so they show
    /// "Not running", so this is the one bounded synchronous wait in the app (the session is ending).
    /// </summary>
    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        if (_host?.Services.GetService<IEngineHost>() is not { } engine)
        {
            return;
        }

        using var budget = new CancellationTokenSource(s_sessionEndBudget);
        try
        {
            if (!engine.StopAsync(EngineStopReason.AppClosing, budget.Token).Wait(s_sessionEndWait) && _logger is not null)
            {
                LogSessionEndStopTimedOut(_logger);
            }
        }
        catch (AggregateException ex) when (_logger is not null)
        {
            LogSessionEndStopFailed(_logger, ex);
        }
    }

    private void HookUnhandledExceptions()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    /// <summary>A UI-thread exception is logged to the Logs table and the app keeps running (no crash dialog, no Event Log entry).</summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (_logger is not null)
        {
            LogUnhandled(_logger, "UI thread", e.Exception);
        }

        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (_logger is not null && e.ExceptionObject is Exception ex)
        {
            LogUnhandled(_logger, "background thread", ex);
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        if (_logger is not null)
        {
            LogUnhandled(_logger, "unobserved task", e.Exception);
        }

        e.SetObserved();
    }

    private static string DetailsSentence(bool written) => written ? " Details are in data\\startup-error.txt." : string.Empty;

    // The ONLY MessageBox in the codebase (Code_NoMessageBox_ExceptStartupCrash): no window exists yet.
    private static void ShowLastResortMessage(string text)
    {
#pragma warning disable RS0030 // last-resort startup crash (ui-conventions U-2)
        MessageBox.Show(text, "Network Tester", MessageBoxButton.OK, MessageBoxImage.Error);
#pragma warning restore RS0030
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "Network Tester could not start")]
    private static partial void LogStartupFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The engine did not start: the stored settings are not valid")]
    private static partial void LogEngineNotStarted(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The engine did not stop within the session-end budget")]
    private static partial void LogSessionEndStopTimedOut(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Stopping the engine at session end failed")]
    private static partial void LogSessionEndStopFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Unhandled exception on the {Where}")]
    private static partial void LogUnhandled(ILogger logger, string where, Exception exception);
}
