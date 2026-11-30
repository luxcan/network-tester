using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Infrastructure;
using NetworkTester.Domain.Badges;
using NetworkTester.Engine.Maintenance;

namespace NetworkTester.App.Features.Settings;

/// <summary>
/// The inline danger panel under "Remove from this PC…" (U-7, U-8; PRP 20 § 5): the confirmation (Keep is the default and
/// Esc), the waiting texts while the one administrator approval and the deletion run (the rest of the page stays usable),
/// the result lines, and Close, which stops the engine and ends the app without the close prompt (§ 8 Q3).
/// </summary>
public sealed partial class RemoveFromPcPanelViewModel : ObservableObject
{
    private const string WaitingText = "Waiting for administrator approval…";

    private readonly IRemoveFromPcService _remove;
    private readonly IAppExit _exit;
    private readonly Func<string> _userName;
    private readonly ILogger _logger;

    internal RemoveFromPcPanelViewModel(IRemoveFromPcService remove, IAppExit exit, Func<string> userName, ILogger logger)
    {
        _remove = remove;
        _exit = exit;
        _userName = userName;
        _logger = logger;
    }

    public string StartLabel { get; } = "Remove from this PC…";

    public string Title { get; } = "Remove Network Tester from this PC?";

    public string ConfirmationText => _remove.ConfirmationText;

    public string KeepLabel { get; } = "Keep";

    public string RemoveLabel { get; } = "Remove from this PC";

    public string CloseLabel { get; } = "Close";

    /// <summary>The panel is shown (confirmation, progress or result).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(KeepCommand))]
    public partial bool IsOpen { get; private set; }

    /// <summary>The confirmation and its two buttons are shown (not yet removing, no result yet).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand), nameof(KeepCommand))]
    public partial bool IsConfirming { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(KeepCommand), nameof(CloseAppCommand))]
    public partial bool IsRemoving { get; private set; }

    /// <summary>"Waiting for administrator approval…" while the removal runs; null otherwise.</summary>
    [ObservableProperty]
    public partial string? ProgressText { get; private set; }

    public ObservableCollection<string> ResultLines { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool HasResult { get; private set; }

    [ObservableProperty]
    public partial Level ResultLevel { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CloseAppCommand))]
    public partial bool ShowsClose { get; private set; }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start()
    {
        ResultLines.Clear();
        HasResult = false;
        ShowsClose = false;
        IsOpen = true;
        IsConfirming = true;
    }

    /// <summary>Keep (and Esc): closes the panel; nothing is called.</summary>
    [RelayCommand(CanExecute = nameof(CanKeep))]
    private void Keep()
    {
        IsConfirming = false;
        IsOpen = false;
    }

    [RelayCommand(CanExecute = nameof(IsConfirming))]
    private async Task RemoveAsync()
    {
        IsConfirming = false;
        IsRemoving = true;
        ProgressText = WaitingText;
        try
        {
            Show(await _remove.RemoveAsync(_userName(), CancellationToken.None).ConfigureAwait(true));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogRemoveFailed(_logger, ex);
            ResultLines.Clear();
            ResultLines.Add("Remove from this PC could not run: " + ex.Message);
            ResultLevel = Level.Red;
            HasResult = true;
        }
        finally
        {
            ProgressText = null;
            IsRemoving = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanClose))]
    private Task CloseAppAsync() => _exit.ExitWithoutPromptAsync(CancellationToken.None);

    private void Show(RemoveFromPcResult result)
    {
        ResultLines.Clear();
        foreach (var line in result.Lines)
        {
            ResultLines.Add(line);
        }

        ResultLevel = result.Level;
        ShowsClose = result.ShowClose;
        HasResult = true;
    }

    private bool CanStart() => !IsOpen || (!IsRemoving && HasResult);

    private bool CanKeep() => IsOpen && !IsRemoving;

    private bool CanClose() => ShowsClose && !IsRemoving;

    [LoggerMessage(Level = LogLevel.Error, Message = "Settings: Remove from this PC failed")]
    private static partial void LogRemoveFailed(ILogger logger, Exception exception);
}
