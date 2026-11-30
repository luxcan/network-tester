using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Navigation;

namespace NetworkTester.App.Shell;

/// <summary>
/// Every screen and modal view model: busy flag, an error line the view shows as an inline notice, the breadcrumb, and
/// the load / unload hooks navigation calls.
/// </summary>
public abstract partial class ViewModelBase : ObservableObject
{
    protected ViewModelBase(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        Logger = logger;
    }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>Shown by the view as an Error <c>InlineNotice</c>; null hides it.</summary>
    [ObservableProperty]
    public partial string? ErrorText { get; set; }

    /// <summary>Empty = the tab strip shows no breadcrumb.</summary>
    public virtual IReadOnlyList<BreadcrumbPart> Breadcrumb => [];

    protected ILogger Logger { get; }

    /// <summary>Called each time navigation shows this view model for <paramref name="target"/>.</summary>
    public virtual Task LoadAsync(NavTarget target, CancellationToken ct) => Task.CompletedTask;

    /// <summary>Called when navigation leaves this screen for another one: unsubscribe engine events here.</summary>
    public virtual void Unload()
    {
    }

    /// <summary>
    /// Runs <paramref name="work"/> with <see cref="IsBusy"/> set; on failure logs it and sets <see cref="ErrorText"/> to
    /// "<paramref name="failureText"/>: &lt;message&gt;". Only a cancellation of <paramref name="ct"/> goes unreported.
    /// </summary>
    protected async Task RunSafeAsync(Func<CancellationToken, Task> work, string failureText, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(failureText);
        IsBusy = true;
        ErrorText = null;
        try
        {
            await work(ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The caller cancelled: nothing failed.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogWorkFailed(Logger, failureText, ex);
            ErrorText = failureText + ": " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{FailureText}")]
    private static partial void LogWorkFailed(ILogger logger, string failureText, Exception exception);
}
