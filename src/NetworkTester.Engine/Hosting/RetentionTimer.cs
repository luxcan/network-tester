using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Hosting;

/// <summary>FEATURES 2.5 retention, hourly, first 5 min after start; a failed pass is logged and the next one still runs.</summary>
internal sealed partial class RetentionTimer(IStorageMaintenance maintenance, TimeProvider time, ILogger<RetentionTimer> logger)
    : IEngineComponent, IDisposable
{
    internal static readonly TimeSpan FirstRunAfter = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly Lock _lock = new();
    private ITimer? _timer;
    private int _running;

    public int Order => 900;

    public Task StartAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            _timer ??= time.CreateTimer(_ => _ = RunOnceAsync(), null, FirstRunAfter, Interval);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(EngineStopReason reason, CancellationToken ct)
    {
        lock (_lock)
        {
            _timer?.Dispose();
            _timer = null;
        }

        return Task.CompletedTask;
    }

    public void Dispose() => StopAsync(EngineStopReason.AppClosing, CancellationToken.None);

    internal async Task RunOnceAsync()
    {
        if (Interlocked.Exchange(ref _running, 1) != 0)
        {
            return;
        }

        try
        {
            await maintenance.RunRetentionAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Engine cannot name the store's exception types; any failure is logged and the next pass runs.
            var error = ex.GetType().Name;
            LogRetentionFailed(logger, error, ex);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    [LoggerMessage(EventId = 8010, Level = LogLevel.Warning, Message = "Retention failed: {Error}; the next pass runs in an hour")]
    private static partial void LogRetentionFailed(ILogger logger, string error, Exception exception);
}
