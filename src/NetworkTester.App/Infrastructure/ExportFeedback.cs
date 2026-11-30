using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Export;

namespace NetworkTester.App.Infrastructure;

/// <summary>
/// Export CSV and Copy summary for one screen (Link detail, Activity, Run detail; PRP 19): asks for the folder once
/// (<see cref="ExportFolder"/>), runs the export off the UI thread with the button showing "Exporting…" (G11), and shows the
/// outcome as the screen's status line (U-8): "Exported 36,000 rows to …" with "Change folder…", "Summary copied to the
/// clipboard.", or the error notice. A cancelled folder dialog shows nothing. Never a MessageBox.
/// </summary>
public sealed partial class ExportFeedback : ObservableObject
{
    public const string CopiedText = "Summary copied to the clipboard.";
    public const string ClipboardBusyText = "Could not copy: another app is using the clipboard. Try again.";

    private readonly ExportFolder _folder;
    private readonly IClipboardService _clipboard;
    private readonly ILogger<ExportFeedback> _logger;
    private Func<string, CancellationToken, Task<ExportResult>>? _lastExport;

    public ExportFeedback(ExportFolder folder, IClipboardService clipboard, ILogger<ExportFeedback> logger)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(logger);
        _folder = folder;
        _clipboard = clipboard;
        _logger = logger;
        ChangeFolderCommand = new AsyncRelayCommand(ChangeFolderAsync);
    }

    /// <summary>The notice text; null hides the line.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial string? Text { get; private set; }

    /// <summary>Green = the status line, Red = the error notice.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsError), nameof(IsSuccess))]
    public partial Level? Level { get; private set; }

    /// <summary>"Change folder…" follows an export notice (success or failure), not a copy.</summary>
    [ObservableProperty]
    public partial bool ShowsChangeFolder { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExportButtonText))]
    public partial bool IsExporting { get; private set; }

    public bool IsShown => Text is not null;

    public bool IsError => Level == Domain.Badges.Level.Red;

    public bool IsSuccess => Level == Domain.Badges.Level.Green;

    /// <summary>"Export CSV", "Exporting…" while one runs.</summary>
    public string ExportButtonText => IsExporting ? "Exporting…" : "Export CSV";

    public string ChangeFolderText { get; } = "Change folder…";

    /// <summary>Re-asks for the folder and repeats the last export there (or only remembers the folder before any export).</summary>
    public IAsyncRelayCommand ChangeFolderCommand { get; }

    /// <summary>Asks for the folder if needed, then writes the file with <paramref name="export"/> on a background thread.</summary>
    public Task ExportAsync(Func<string, CancellationToken, Task<ExportResult>> export, CancellationToken ct) =>
        ExportAsync(export, chooseAgain: false, ct);

    /// <summary>Puts the text <paramref name="summary"/> produces on the clipboard and says whether it worked (G1).</summary>
    public async Task CopyAsync(Func<CancellationToken, Task<string>> summary, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(summary);
        try
        {
            var text = await summary(ct).ConfigureAwait(true);
            var copied = await _clipboard.SetTextAsync(text).ConfigureAwait(true);
            Show(copied ? CopiedText : ClipboardBusyText, copied ? Domain.Badges.Level.Green : Domain.Badges.Level.Red, changeFolder: false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            LogCopyFailed(_logger, ex);
            Show("Could not copy: " + ex.Message, Domain.Badges.Level.Red, changeFolder: false);
        }
    }

    /// <summary>Hides the line (a new range or run is shown).</summary>
    public void Clear()
    {
        Text = null;
        Level = null;
        ShowsChangeFolder = false;
    }

    private async Task ExportAsync(Func<string, CancellationToken, Task<ExportResult>> export, bool chooseAgain, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(export);
        var folder = await _folder.GetAsync(chooseAgain, ct).ConfigureAwait(true);
        if (folder is null)
        {
            return;
        }

        _lastExport = export;
        IsExporting = true;
        try
        {
            var result = await Task.Run(() => export(folder, ct), ct).ConfigureAwait(true);
            Show("Exported " + DisplayText.Count(result.Rows) + " rows to " + result.FilePath + (result.Note is null ? string.Empty : " " + result.Note),
                Domain.Badges.Level.Green, changeFolder: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogExportFailed(_logger, ex);
            Show("Could not write to " + folder + ": " + Reason(ex) + ". Choose another folder.", Domain.Badges.Level.Red, changeFolder: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            LogExportFailed(_logger, ex);
            Show("Could not export: " + ex.Message, Domain.Badges.Level.Red, changeFolder: false);
        }
        finally
        {
            IsExporting = false;
        }
    }

    private async Task ChangeFolderAsync(CancellationToken ct)
    {
        if (_lastExport is { } export)
        {
            await ExportAsync(export, chooseAgain: true, ct).ConfigureAwait(true);
            return;
        }

        await _folder.GetAsync(chooseAgain: true, ct).ConfigureAwait(true);
    }

    private void Show(string text, Level level, bool changeFolder)
    {
        Text = text;
        Level = level;
        ShowsChangeFolder = changeFolder;
    }

    /// <summary>The reason in the notice's own words: "access is denied", "the folder no longer exists", or the system's sentence.</summary>
    private static string Reason(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "access is denied",
        DirectoryNotFoundException => "the folder no longer exists",
        _ => ex.Message.TrimEnd('.', ' '),
    };

    // Never the folder or file name: they can name a person or a site (CLAUDE.md placeholders rule).
    [LoggerMessage(Level = LogLevel.Warning, Message = "CSV export failed")]
    private static partial void LogExportFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Copy summary failed")]
    private static partial void LogCopyFailed(ILogger logger, Exception exception);
}
