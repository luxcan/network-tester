using System.Windows.Threading;
using Microsoft.Extensions.Logging;

namespace NetworkTester.App.Infrastructure;

/// <summary><see cref="IUiDispatcher"/> over the WPF dispatcher of the UI thread (built in <c>App.OnStartup</c>).</summary>
public sealed partial class WpfUiDispatcher : IUiDispatcher
{
    private readonly Dispatcher _dispatcher;
    private readonly ILogger<WpfUiDispatcher> _logger;

    public WpfUiDispatcher(Dispatcher dispatcher, ILogger<WpfUiDispatcher> logger)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(logger);
        _dispatcher = dispatcher;
        _logger = logger;
    }

    public bool CheckAccess() => _dispatcher.CheckAccess();

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
        {
            try
            {
                action();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A posted action has no caller left to tell; the log is where it goes (and the UI thread survives).
                LogPostedActionFailed(_logger, ex);
            }
        });
    }

    public Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return _dispatcher.InvokeAsync(action, DispatcherPriority.Normal).Task;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A UI update posted from an engine thread failed")]
    private static partial void LogPostedActionFailed(ILogger logger, Exception exception);
}
