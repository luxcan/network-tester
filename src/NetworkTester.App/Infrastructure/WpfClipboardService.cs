using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Extensions.Logging;

namespace NetworkTester.App.Infrastructure;

/// <summary>
/// <see cref="IClipboardService"/> over <see cref="Clipboard.SetDataObject(object, bool)"/> on the UI thread. A busy
/// clipboard (CLIPBRD_E_CANT_OPEN) is retried 5 times, 50 ms apart (G6). Sensitive text carries the three formats that
/// keep it out of clipboard history, cloud sync and clipboard monitors (G5). The text itself is never logged.
/// </summary>
public sealed partial class WpfClipboardService : IClipboardService
{
    internal const string CanIncludeInClipboardHistory = "CanIncludeInClipboardHistory";
    internal const string CanUploadToCloudClipboard = "CanUploadToCloudClipboard";
    internal const string ExcludeClipboardContentFromMonitorProcessing = "ExcludeClipboardContentFromMonitorProcessing";

    private const int ClipboardCantOpen = unchecked((int)0x800401D0);
    private const int MaxAttempts = 5;
    private static readonly TimeSpan s_retryDelay = TimeSpan.FromMilliseconds(50);

    private readonly IUiDispatcher _ui;
    private readonly ILogger<WpfClipboardService> _logger;

    public WpfClipboardService(IUiDispatcher ui, ILogger<WpfClipboardService> logger)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(logger);
        _ui = ui;
        _logger = logger;
    }

    public Task<bool> SetTextAsync(string text) => SetAsync(text, sensitive: false);

    public Task<bool> SetSensitiveTextAsync(string text) => SetAsync(text, sensitive: true);

    /// <summary>The clipboard payload: Unicode text, plus a DWORD 0 for each exclusion format when sensitive.</summary>
    internal static DataObject CreateDataObject(string text, bool sensitive)
    {
        ArgumentNullException.ThrowIfNull(text);
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text);
        if (sensitive)
        {
            data.SetData(CanIncludeInClipboardHistory, DwordZero());
            data.SetData(CanUploadToCloudClipboard, DwordZero());
            data.SetData(ExcludeClipboardContentFromMonitorProcessing, DwordZero());
        }

        return data;
    }

    private static MemoryStream DwordZero() => new(BitConverter.GetBytes(0));

    private async Task<bool> SetAsync(string text, bool sensitive)
    {
        ArgumentNullException.ThrowIfNull(text);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _ui.InvokeAsync(() => Clipboard.SetDataObject(CreateDataObject(text, sensitive), copy: true)).ConfigureAwait(true);
                return true;
            }
            catch (COMException ex) when (ex.HResult == ClipboardCantOpen)
            {
                if (attempt == MaxAttempts)
                {
                    LogClipboardBusy(_logger, ex.HResult, attempt);
                    return false;
                }
            }

            await Task.Delay(s_retryDelay).ConfigureAwait(true);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not copy: the clipboard stayed busy (HRESULT {HResult:X8}) after {Attempts} attempts")]
    private static partial void LogClipboardBusy(ILogger logger, int hResult, int attempts);
}
