namespace NetworkTester.App.Dialogs;

/// <summary>The in-window modal host's state (ui-conventions U-7): one modal at a time, never a second Window, never a MessageBox.</summary>
public interface IDialogService
{
    ModalViewModel? Current { get; }

    /// <summary>Raised on the UI thread when a modal opens or closes.</summary>
    event EventHandler? CurrentChanged;

    /// <summary>Shows <paramref name="modal"/> and completes with its result. Throws <see cref="InvalidOperationException"/> while another modal is open.</summary>
    Task<TResult> ShowAsync<TResult>(ModalViewModel<TResult> modal, CancellationToken ct = default);

    /// <summary>For navigation, which does not need the result.</summary>
    Task ShowAsync(ModalViewModel modal, CancellationToken ct = default);

    /// <summary>Esc / window close: cancels the open modal; false when none is open or it is blocked.</summary>
    bool TryCancelCurrent();
}
