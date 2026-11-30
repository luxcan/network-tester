namespace NetworkTester.App.Infrastructure;

/// <summary>
/// The one way engine events reach view-model properties (ui-conventions U-11): engine events arrive on engine threads,
/// view models stay free of <c>Dispatcher</c>. Tests use an inline implementation.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>True on the UI thread.</summary>
    bool CheckAccess();

    /// <summary>Queues <paramref name="action"/> on the UI thread; an exception it throws is logged, never swallowed silently.</summary>
    void Post(Action action);

    /// <summary>Queues <paramref name="action"/> on the UI thread and completes when it has run (faulted if it threw).</summary>
    Task InvokeAsync(Action action);
}
