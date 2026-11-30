using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.SelfTest;

namespace NetworkTester.App.Features.Settings;

/// <summary>
/// Settings › Self-test and storage (Settings.dc.html card 6): the instrument floor and "This PC can send" from the last
/// self-test (PRP 13), its date and verdict or its progress, where the data lives, the disk used of the budget (PRP 05),
/// Run self-test / Stop self-test, and the "Remove from this PC…" panel, last on the page.
/// </summary>
public sealed partial class SelfTestStorageSectionViewModel : ObservableObject
{
    /// <summary>About how long a self-test takes: the echo, then the TCP part, plus a second to settle (PRP 13).</summary>
    internal static readonly TimeSpan ExpectedDuration =
        NetworkTesterDefaults.SelfTestEchoDuration + NetworkTesterDefaults.SelfTestThroughputDuration + TimeSpan.FromSeconds(1);

    private readonly ISelfTestService _selfTest;
    private readonly Func<string> _userName;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private CancellationTokenSource? _ownRun;
    private DateTimeOffset? _runningSinceUtc;

    internal SelfTestStorageSectionViewModel(ISelfTestService selfTest, RemoveFromPcPanelViewModel remove, Func<string> userName, TimeProvider time, ILogger logger)
    {
        _selfTest = selfTest;
        Remove = remove;
        _userName = userName;
        _time = time;
        _logger = logger;
        FloorText = DisplayText.Dash;
        CanSendText = DisplayText.Dash;
        LastSelfTestText = NotRunText;
        DiskText = DisplayText.Dash;
        RunButtonText = RunLabel;
    }

    public string Heading { get; } = "Self-test and storage";

    public string FloorLabel { get; } = "Instrument floor";

    public string CanSendLabel { get; } = "This PC can send";

    public string LastSelfTestLabel { get; } = "Last self-test";

    public string DataLabel { get; } = "Data";

    public string DataText { get; } = "data\\networktester.db, next to the app";

    public string DiskLabel { get; } = "Disk used";

    public string Caption { get; } =
        "Remove from this PC deletes any Windows Firewall rules that point at this NetworkTester.exe, including ones Windows created "
        + "from its own prompt (asks for administrator approval once). After that, deleting this folder leaves nothing behind.";

    public RemoveFromPcPanelViewModel Remove { get; }

    /// <summary>"RTT ±0.05 ms · scheduling p99 0.08 ms".</summary>
    [ObservableProperty]
    public partial string FloorText { get; private set; }

    /// <summary>"2.3 Gbit/s (upper bound)".</summary>
    [ObservableProperty]
    public partial string CanSendText { get; private set; }

    /// <summary>"Today 08:03 · all green", "Not run yet", "Running · 0:07 of about 0:16"; amber or red only for a result with issues.</summary>
    [ObservableProperty]
    public partial string LastSelfTestText { get; private set; }

    [ObservableProperty]
    public partial Level? LastSelfTestLevel { get; private set; }

    /// <summary>"312 MB of 5 GB budget".</summary>
    [ObservableProperty]
    public partial string DiskText { get; private set; }

    /// <summary>"Run self-test", or "Stop self-test" while one started here runs.</summary>
    [ObservableProperty]
    public partial string RunButtonText { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunOrStopCommand))]
    public partial bool IsRunning { get; private set; }

    /// <summary>Why the button is off: a self-test the Devices toolbar started runs and can only be waited for.</summary>
    [ObservableProperty]
    public partial string? RunDisabledReason { get; private set; }

    [ObservableProperty]
    public partial string? RunErrorText { get; private set; }

    private static string NotRunText => "Not run yet";

    private static string RunLabel => "Run self-test";

    internal void Refresh()
    {
        var now = _time.GetUtcNow();
        var running = _selfTest.IsRunning;
        if (running && _runningSinceUtc is null)
        {
            _runningSinceUtc = now;
        }
        else if (!running)
        {
            _runningSinceUtc = null;
        }

        IsRunning = running;
        RunButtonText = running && _ownRun is not null ? "Stop self-test" : RunLabel;
        RunDisabledReason = running && _ownRun is null ? "A self-test is running; it ends within about " + DisplayText.Duration(ExpectedDuration) + "." : null;
        if (_selfTest.Last is { } last)
        {
            FloorText = "RTT ±" + DisplayText.MsFine(last.LoopbackJitterMeanMs) + " · scheduling p99 " + DisplayText.MsFine(last.SchedulingErrorP99Ms);
            CanSendText = DisplayText.LinkSpeed((long)(last.MaxTcpMbps * 1_000_000)) + " (upper bound)";
        }

        if (running)
        {
            var elapsed = now - (_runningSinceUtc ?? now);
            LastSelfTestText = "Running · " + DisplayText.Clock(elapsed, ExpectedDuration, approximate: true);
            LastSelfTestLevel = null;
        }
        else if (_selfTest.Last is { } result)
        {
            var verdict = result.Level == Level.Green || result.Issues.Count == 0 ? "all green" : result.Issues[0];
            LastSelfTestText = DisplayText.WallTime(result.AtUtc, now, _time.LocalTimeZone) + " · " + verdict;
            LastSelfTestLevel = result.Level == Level.Green ? null : result.Level;
        }
        else
        {
            LastSelfTestText = NotRunText;
            LastSelfTestLevel = null;
        }
    }

    internal void ShowUsage(StorageUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        DiskText = DisplayText.VolumeShort(usage.UsedBytes) + " of " + DisplayText.VolumeShort(usage.BudgetBytes) + " budget";
    }

    [RelayCommand(CanExecute = nameof(CanRunOrStop), AllowConcurrentExecutions = true)]
    private async Task RunOrStopAsync()
    {
        if (_ownRun is { } own)
        {
            await own.CancelAsync().ConfigureAwait(true);
            return;
        }

        RunErrorText = null;
        using var cancel = new CancellationTokenSource();
        _ownRun = cancel;
        try
        {
            var run = _selfTest.RunAsync(_userName(), cancel.Token);
            Refresh();
            await run.ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // Stop self-test: nothing is stored.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogRunFailed(_logger, ex);
            RunErrorText = "Could not run the self-test: " + ex.Message;
        }
        finally
        {
            _ownRun = null;
            Refresh();
        }
    }

    private bool CanRunOrStop() => !IsRunning || _ownRun is not null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Settings: the self-test failed")]
    private static partial void LogRunFailed(ILogger logger, Exception exception);
}
