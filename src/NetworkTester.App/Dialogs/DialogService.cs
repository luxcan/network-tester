namespace NetworkTester.App.Dialogs;

/// <summary>
/// One modal at a time (ui-conventions U-7). Called on the UI thread; the window's modal host shows <see cref="Current"/>
/// and moves focus in and back out on <see cref="CurrentChanged"/>.
/// </summary>
public sealed class DialogService : IDialogService
{
    public event EventHandler? CurrentChanged;

    public ModalViewModel? Current { get; private set; }

    public async Task<TResult> ShowAsync<TResult>(ModalViewModel<TResult> modal, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(modal);
        await ShowAsync((ModalViewModel)modal, ct).ConfigureAwait(true);
        return await modal.Completion.ConfigureAwait(true);
    }

    public Task ShowAsync(ModalViewModel modal, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(modal);
        if (Current is not null)
        {
            throw new InvalidOperationException($"A modal is already open ({Current.Title}); one modal at a time (U-7).");
        }

        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationTokenRegistration registration = default;

        void OnClosed(object? sender, EventArgs e)
        {
            modal.Closed -= OnClosed;
            registration.Dispose();
            if (ReferenceEquals(Current, modal))
            {
                Current = null;
                CurrentChanged?.Invoke(this, EventArgs.Empty);
            }

            closed.TrySetResult();
        }

        modal.Closed += OnClosed;
        Current = modal;
        CurrentChanged?.Invoke(this, EventArgs.Empty);
        if (ct.CanBeCanceled)
        {
            registration = ct.Register(modal.Cancel);
        }

        return closed.Task;
    }

    public bool TryCancelCurrent()
    {
        if (Current is not { IsCloseBlocked: false } open)
        {
            return false;
        }

        open.Cancel();
        return true;
    }
}
