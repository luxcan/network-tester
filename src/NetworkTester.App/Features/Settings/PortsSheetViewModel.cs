using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Infrastructure;
using NetworkTester.Engine.Maintenance;

namespace NetworkTester.App.Features.Settings;

/// <summary>
/// "Ports to open (for IT)" (PRP 20 § 5): a read-only, centred modal with this exe's real path and the configured ports,
/// for the operator to send to IT. Copy puts the same text on the clipboard; no rule is ever made from it.
/// </summary>
public sealed partial class PortsSheetViewModel : ModalViewModel<bool>
{
    private readonly ILocalDeviceSettings _settings;
    private readonly IClipboardService _clipboard;
    private PortsSheet? _sheet;

    public PortsSheetViewModel(ILocalDeviceSettings settings, IClipboardService clipboard, ILogger<PortsSheetViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(clipboard);
        _settings = settings;
        _clipboard = clipboard;
        Heading = string.Empty;
        Lines = [];
    }

    public override string Title => "Ports to open (for IT)";

    public string CopyLabel { get; } = "Copy";

    public string CloseLabel { get; } = "Close";

    /// <summary>"Network Tester on HQ (hq.example.lan)".</summary>
    [ObservableProperty]
    public partial string Heading { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<PortsSheetLine> Lines { get; private set; }

    /// <summary>"Copied." or why not; null before Copy.</summary>
    [ObservableProperty]
    public partial string? CopyText { get; private set; }

    protected override bool CancelResult => false;

    /// <summary>Builds the sheet from the saved settings (the dialog service does not call LoadAsync on a modal shown directly).</summary>
    public async Task InitializeAsync(CancellationToken ct)
    {
        _sheet = await _settings.PortsSheetAsync(ct).ConfigureAwait(true);
        Heading = _sheet.Heading;
        Lines = _sheet.Lines;
    }

    [RelayCommand]
    private async Task CopyAsync()
    {
        if (_sheet is null)
        {
            return;
        }

        CopyText = await _clipboard.SetTextAsync(_sheet.Text).ConfigureAwait(true)
            ? "Copied."
            : "Could not copy: another program is using the clipboard. Try again.";
    }

    [RelayCommand]
    private void CloseSheet() => Close(true);
}
