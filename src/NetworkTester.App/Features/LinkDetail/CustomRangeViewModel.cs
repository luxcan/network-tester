using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;

namespace NetworkTester.App.Features.LinkDetail;

/// <summary>
/// "Custom range" (PRP 19 § 5): From and To in the viewer's local time, "yyyy-MM-dd HH:mm"; Show is off until both parse,
/// the start is before the end and the start is no more than 2 years back (the per-second / gap retention). Answers the
/// range, or null for Cancel / Esc.
/// </summary>
public sealed partial class CustomRangeViewModel : ModalViewModel<HistoryWindow?>
{
    public const string StartAfterEndError = "The start must be before the end.";
    public const string TooOldError = "History goes back 2 years.";

    private static readonly TimeSpan s_historyKept = TimeSpan.FromDays(730);
    private readonly TimeProvider _time;

    public CustomRangeViewModel(TimeProvider time, ILogger<CustomRangeViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
        FromText = string.Empty;
        ToText = string.Empty;
    }

    public override string Title => "Custom range";

    public string FromLabel { get; } = "From";

    public string ToLabel { get; } = "To";

    public string CancelLabel { get; } = "Cancel";

    public string ShowLabel { get; } = "Show";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FromError), nameof(ToError), nameof(IsFromInvalid), nameof(IsToInvalid))]
    [NotifyCanExecuteChangedFor(nameof(ShowCommand))]
    public partial string FromText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FromError), nameof(ToError), nameof(IsFromInvalid), nameof(IsToInvalid))]
    [NotifyCanExecuteChangedFor(nameof(ShowCommand))]
    public partial string ToText { get; set; }

    public string? FromError => Validate().FromError;

    public string? ToError => Validate().ToError;

    public bool IsFromInvalid => FromError is not null;

    public bool IsToInvalid => ToError is not null;

    protected override HistoryWindow? CancelResult => null;

    /// <summary>Fills the fields with the range now shown.</summary>
    public void Initialize(DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        FromText = LocalTimeField.Text(fromUtc, _time.LocalTimeZone);
        ToText = LocalTimeField.Text(toUtc, _time.LocalTimeZone);
    }

    [RelayCommand(CanExecute = nameof(CanShow))]
    private void Show()
    {
        if (Validate() is { Window: { } window })
        {
            Close(window);
        }
    }

    [RelayCommand]
    private void CancelRange() => Cancel();

    private bool CanShow() => Validate().Window is not null;

    private (string? FromError, string? ToError, HistoryWindow? Window) Validate()
    {
        var zone = _time.LocalTimeZone;
        var fromOk = LocalTimeField.TryParse(FromText, zone, out var from);
        var toOk = LocalTimeField.TryParse(ToText, zone, out var to);
        string? fromError = !fromOk ? LocalTimeField.FormatError : from < _time.GetUtcNow() - s_historyKept ? TooOldError : null;
        string? toError = !toOk ? LocalTimeField.FormatError : fromOk && from >= to ? StartAfterEndError : null;
        return (fromError, toError, fromError is null && toError is null ? new HistoryWindow(from, to) : null);
    }
}
