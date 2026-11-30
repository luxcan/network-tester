using Microsoft.Extensions.Logging;

namespace NetworkTester.App.Dialogs;

/// <summary>A modal that completes with a <typeparamref name="TResult"/>; Cancel completes with <see cref="CancelResult"/>.</summary>
public abstract class ModalViewModel<TResult> : ModalViewModel
{
    private readonly TaskCompletionSource<TResult> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected ModalViewModel(ILogger logger)
        : base(logger)
    {
    }

    public Task<TResult> Completion => _completion.Task;

    protected abstract TResult CancelResult { get; }

    public sealed override void Cancel() => Close(CancelResult);

    /// <summary>Completes the modal; later calls do nothing.</summary>
    protected void Close(TResult result)
    {
        if (_completion.TrySetResult(result))
        {
            RaiseClosed();
        }
    }
}
