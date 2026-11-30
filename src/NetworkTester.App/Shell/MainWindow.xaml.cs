using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.HostMetrics;

namespace NetworkTester.App.Shell;

/// <summary>
/// Window plumbing only (U-11's one exception, no product rule): caption commands, the close hand-off to
/// <see cref="ShellViewModel.RequestCloseAsync"/> (G4), the work-area clamp (G17), focus into and out of the modal host
/// (G19), bringing the window forward for a second launch (G6) and the minimised state for run badges (PRP 13).
/// </summary>
public partial class MainWindow : Window
{
    private readonly ShellViewModel _shell;
    private readonly InteractiveStateTracker _interactive;
    private readonly ILogger<MainWindow> _logger;
    private IInputElement? _focusBeforeModal;
    private bool _closeConfirmed;
    private bool _closeInProgress;

    public MainWindow(ShellViewModel viewModel, InteractiveStateTracker interactive, ILogger<MainWindow> logger)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(interactive);
        ArgumentNullException.ThrowIfNull(logger);
        _shell = viewModel;
        _interactive = interactive;
        _logger = logger;
        InitializeComponent();
        DataContext = viewModel;
        ClampToWorkArea();
        CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.MaximizeWindowCommand, (_, _) => ToggleMaximised()));
        CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => SystemCommands.CloseWindow(this)));
        viewModel.PropertyChanged += OnShellPropertyChanged;
        viewModel.ExitRequested += (_, _) => ExitConfirmed();
    }

    /// <summary>A second launch signalled (G6): restore, activate and take the foreground.</summary>
    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        _interactive.ReportMinimised(WindowState == WindowState.Minimized);
    }

    /// <summary>G4: Closing cannot await, so the close is always cancelled until the shell said yes and the engine stopped.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (_closeConfirmed)
        {
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;
        if (_closeInProgress)
        {
            return;
        }

        _closeInProgress = true;
        try
        {
            _closeConfirmed = await _shell.RequestCloseAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Closing must never trap the user in the app: log it and close.
            LogCloseRequestFailed(_logger, ex);
            _closeConfirmed = true;
        }
        finally
        {
            _closeInProgress = false;
        }

        if (_closeConfirmed)
        {
            Application.Current.Shutdown(0);
        }
    }

    /// <summary>The shell already stopped the engine (PRP 20 § 8 Q3): close without asking again.</summary>
    private void ExitConfirmed()
    {
        _closeConfirmed = true;
        Application.Current.Shutdown(0);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The close request failed; closing without the prompt")]
    private static partial void LogCloseRequestFailed(ILogger logger, Exception exception);

    private void ToggleMaximised()
    {
        if (WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(this);
        }
        else
        {
            SystemCommands.MaximizeWindow(this);
        }
    }

    /// <summary>G17: 1280 x 800 does not fit a 1366 x 768 laptop's work area; never below the minimum size.</summary>
    private void ClampToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(Width, area.Width));
        Height = Math.Max(MinHeight, Math.Min(Height, area.Height));
    }

    private void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ShellViewModel.IsModalOpen))
        {
            return;
        }

        if (_shell.IsModalOpen)
        {
            _focusBeforeModal = Keyboard.FocusedElement;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ModalCard.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));
        }
        else
        {
            var previous = _focusBeforeModal;
            _focusBeforeModal = null;
            previous?.Focus();
        }
    }
}
