using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;

namespace NetworkTester.App.Features.LinkDetail;

/// <summary>
/// "Timeline note" — ONE modal for the concept (U-7, PRP 19 § 8 Q2): <see cref="Initialize(DeviceId, DateTimeOffset)"/> adds a
/// note (Save → <see cref="ITimelineNoteStore.AddAsync"/>); <see cref="Initialize(TimelineNote)"/> edits a stored one (Save →
/// <see cref="ITimelineNoteStore.UpdateAsync"/>, keeping its id) and offers Delete… with an inline confirmation (→
/// <see cref="ITimelineNoteStore.DeleteAsync"/>). True = the notes changed.
/// </summary>
public sealed partial class TimelineNoteViewModel : ModalViewModel<bool>
{
    public const string NoteError = "Enter a note of up to 500 characters.";

    private readonly ITimelineNoteStore _notes;
    private readonly ILocalSystemInfo _system;
    private readonly TimeProvider _time;
    private TimelineNote? _existing;
    private DeviceId _peerId;

    public TimelineNoteViewModel(ITimelineNoteStore notes, ILocalSystemInfo system, TimeProvider time, ILogger<TimelineNoteViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(time);
        _notes = notes;
        _system = system;
        _time = time;
        FromText = string.Empty;
        UntilText = string.Empty;
        NoteText = string.Empty;
    }

    public override string Title => "Timeline note";

    public string FromLabel { get; } = "From";

    public string UntilLabel { get; } = "Until (optional)";

    public string NoteLabel { get; } = "Note";

    public string CancelLabel { get; } = "Cancel";

    public string SaveLabel { get; } = "Save note";

    public string DeleteLabel { get; } = "Delete…";

    public string DeleteConfirmText { get; } = "Delete this note? This cannot be undone.";

    public string KeepLabel { get; } = "Keep note";

    public string ConfirmDeleteLabel { get; } = "Delete note";

    /// <summary>Edit mode: opened on a stored note.</summary>
    [ObservableProperty]
    public partial bool IsEditing { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FromError), nameof(UntilError), nameof(IsFromInvalid), nameof(IsUntilInvalid))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string FromText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UntilError), nameof(IsUntilInvalid))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string UntilText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoteTextError), nameof(IsNoteInvalid))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string NoteText { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(ConfirmDeleteCommand))]
    public partial bool IsDeleteConfirmOpen { get; private set; }

    public string? FromError => Validate().FromError;

    public string? UntilError => Validate().UntilError;

    /// <summary>An empty new note is not shown as an error (Save is just off); too long is.</summary>
    public string? NoteTextError => NoteText.Trim().Length > TimelineNote.MaxTextLength ? NoteError : null;

    public bool IsFromInvalid => FromError is not null;

    public bool IsUntilInvalid => UntilError is not null;

    public bool IsNoteInvalid => NoteTextError is not null;

    protected override bool CancelResult => false;

    /// <summary>Add mode: a note at <paramref name="atUtc"/> on <paramref name="peerId"/>'s timeline.</summary>
    public void Initialize(DeviceId peerId, DateTimeOffset atUtc)
    {
        _peerId = peerId;
        _existing = null;
        IsEditing = false;
        FromText = LocalTimeField.Text(atUtc, _time.LocalTimeZone);
        UntilText = string.Empty;
        NoteText = string.Empty;
    }

    /// <summary>Edit mode: the same modal on a stored note (its id is kept; Delete… is offered).</summary>
    public void Initialize(TimelineNote existing)
    {
        ArgumentNullException.ThrowIfNull(existing);
        _existing = existing;
        _peerId = existing.PeerId;
        IsEditing = true;
        FromText = LocalTimeField.Text(existing.AtUtc, _time.LocalTimeZone);
        UntilText = existing.EndUtc is { } end ? LocalTimeField.Text(end, _time.LocalTimeZone) : string.Empty;
        NoteText = existing.Text;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync(CancellationToken ct)
    {
        if (Validate() is not { From: { } from } valid)
        {
            return;
        }

        await RunSafeAsync(
            async token =>
            {
                var text = NoteText.Trim();
                if (_existing is { } existing)
                {
                    await _notes.UpdateAsync(existing with { AtUtc = from, EndUtc = valid.Until, Text = text }, token).ConfigureAwait(true);
                }
                else
                {
                    await _notes.AddAsync(new TimelineNote(0, _peerId, from, valid.Until, text, _system.UserName), token).ConfigureAwait(true);
                }

                Close(true);
            },
            "Could not save the note",
            ct).ConfigureAwait(true);
    }

    [RelayCommand]
    private void CancelNote() => Cancel();

    [RelayCommand]
    private void StartDelete() => IsDeleteConfirmOpen = _existing is not null;

    [RelayCommand]
    private void KeepNote() => IsDeleteConfirmOpen = false;

    [RelayCommand(CanExecute = nameof(IsDeleteConfirmOpen))]
    private async Task ConfirmDeleteAsync(CancellationToken ct)
    {
        if (_existing is not { } existing)
        {
            return;
        }

        await RunSafeAsync(
            async token =>
            {
                await _notes.DeleteAsync(existing.Id, token).ConfigureAwait(true);
                Close(true);
            },
            "Could not delete the note",
            ct).ConfigureAwait(true);
    }

    private bool CanSave() => !IsDeleteConfirmOpen && Validate().From is not null;

    private (string? FromError, string? UntilError, DateTimeOffset? From, DateTimeOffset? Until) Validate()
    {
        var zone = _time.LocalTimeZone;
        var fromOk = LocalTimeField.TryParse(FromText, zone, out var from);
        DateTimeOffset? until = null;
        string? untilError = null;
        if (!string.IsNullOrWhiteSpace(UntilText))
        {
            if (!LocalTimeField.TryParse(UntilText, zone, out var end))
            {
                untilError = LocalTimeField.FormatError;
            }
            else if (fromOk && end <= from)
            {
                untilError = CustomRangeViewModel.StartAfterEndError;
            }
            else
            {
                until = end;
            }
        }

        var fromError = fromOk ? null : LocalTimeField.FormatError;
        var noteOk = NoteText.Trim().Length is > 0 and <= TimelineNote.MaxTextLength;
        return (fromError, untilError, fromError is null && untilError is null && noteOk ? from : null, until);
    }
}
