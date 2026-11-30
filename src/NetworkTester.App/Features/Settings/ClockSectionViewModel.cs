using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Clock;

namespace NetworkTester.App.Features.Settings;

/// <summary>
/// Settings › Clock (Settings.dc.html card 3, FEATURES 2.3.11): PRP 12's status and details, the time server to check
/// against (blank = Windows' own, shown as the placeholder "time.example.lan (from Windows)"), and Check now, which runs a
/// check and updates the card in place.
/// </summary>
public sealed partial class ClockSectionViewModel : ObservableObject
{
    private readonly IClockCheckService _clock;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly Action _edited;
    private bool _applying;

    internal ClockSectionViewModel(IClockCheckService clock, TimeProvider time, ILogger logger, Action edited)
    {
        _clock = clock;
        _time = time;
        _logger = logger;
        _edited = edited;
        _applying = true;
        StatusText = string.Empty;
        WindowsSourceText = DisplayText.Dash;
        LastSyncText = DisplayText.Dash;
        OwnCheckText = DisplayText.Dash;
        CrossCheckText = DisplayText.Dash;
        TimeServerText = string.Empty;
        TimeServerPlaceholder = string.Empty;
        _applying = false;
    }

    public string Heading { get; } = "Clock";

    public string WindowsSourceLabel { get; } = "Windows source";

    public string LastSyncLabel { get; } = "Last sync";

    public string OwnCheckLabel { get; } = "App's own check";

    public string CrossCheckLabel { get; } = "Cross-check with peers";

    public string TimeServerLabel { get; } = "Time server to check against";

    public string CheckNowLabel { get; } = "Check now";

    /// <summary>"Synced ±0.8 ms".</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; }

    [ObservableProperty]
    public partial ClockStatusKind StatusKind { get; private set; }

    [ObservableProperty]
    public partial string WindowsSourceText { get; private set; }

    /// <summary>"09:31 (6 min ago)".</summary>
    [ObservableProperty]
    public partial string LastSyncText { get; private set; }

    /// <summary>"+0.3 ms ±0.5 ms at 09:30", or why the check failed.</summary>
    [ObservableProperty]
    public partial string OwnCheckText { get; private set; }

    [ObservableProperty]
    public partial string CrossCheckText { get; private set; }

    /// <summary>The override as typed; blank = Windows' server.</summary>
    [ObservableProperty]
    public partial string TimeServerText { get; set; }

    /// <summary>"time.example.lan (from Windows)".</summary>
    [ObservableProperty]
    public partial string TimeServerPlaceholder { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTimeServerInvalid))]
    public partial string? TimeServerError { get; private set; }

    public bool IsTimeServerInvalid => TimeServerError is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckNowCommand))]
    public partial bool IsChecking { get; private set; }

    internal void ApplyServer(string timeServerOverride)
    {
        _applying = true;
        try
        {
            TimeServerText = timeServerOverride;
        }
        finally
        {
            _applying = false;
        }
    }

    internal void ShowError(string? error) => TimeServerError = error;

    internal void Refresh()
    {
        var details = _clock.Details;
        var now = _time.GetUtcNow();
        var zone = _time.LocalTimeZone;
        StatusText = details.Status.DisplayText;
        StatusKind = details.Status.Kind;
        WindowsSourceText = details.Windows.Source is { Length: > 0 } source ? source : DisplayText.Dash;
        LastSyncText = details.Windows.LastSyncUtc is { } synced
            ? DisplayText.TimeOfDay(synced, zone) + " (" + DisplayText.Age(now - synced) + ")"
            : DisplayText.Dash;
        OwnCheckText = details.OwnCheck is { } check
            ? DisplayText.SignedMs(check.OffsetMs) + " ±" + DisplayText.Ms(check.BoundMs) + " at " + DisplayText.TimeOfDay(check.AtUtc, zone)
            : details.OwnCheckFailureText ?? DisplayText.Dash;
        CrossCheckText = details.CrossCheck.Text;
        var windowsServer = details.TimeServerFromWindows && details.TimeServer.Length > 0
            ? details.TimeServer
            : details.Windows.Source;
        TimeServerPlaceholder = windowsServer is { Length: > 0 } server ? server + " (from Windows)" : "Windows' time server";
    }

    [RelayCommand(CanExecute = nameof(CanCheckNow))]
    private async Task CheckNowAsync()
    {
        IsChecking = true;
        string? failure = null;
        try
        {
            await _clock.CheckNowAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogCheckFailed(_logger, ex);
            failure = "Could not check now: " + ex.Message;
        }
        finally
        {
            IsChecking = false;
        }

        Refresh();
        if (failure is not null)
        {
            OwnCheckText = failure;
        }
    }

    private bool CanCheckNow() => !IsChecking;

    partial void OnTimeServerTextChanged(string value)
    {
        if (!_applying)
        {
            _edited();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Settings › Clock: Check now failed")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}
