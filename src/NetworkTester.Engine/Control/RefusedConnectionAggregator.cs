using System.Net;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Control;

/// <summary>
/// Turns refused connections into ONE "Refused connections" Activity row per source IP per 5 minutes (P-2): the first
/// refusal opens a window, the row is written when it ends, with the count. Rows carry the source IP and never a
/// certificate. PRP 19 only reads the rows.
/// </summary>
public sealed partial class RefusedConnectionAggregator(IActivityLog activity, TimeProvider time, ILogger<RefusedConnectionAggregator> logger) : IAsyncDisposable
{
    private readonly Lock _lock = new();
    private readonly Dictionary<IPAddress, Window> _windows = [];
    private readonly List<Task> _writes = [];
    private bool _disposed;

    /// <summary>Counts one refused connection from <paramref name="source"/>.</summary>
    public void Count(IPAddress source)
    {
        ArgumentNullException.ThrowIfNull(source);
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (_windows.TryGetValue(source, out var window))
            {
                window.Refused++;
                return;
            }

            window = new Window();
            _windows[source] = window;
            window.Timer = time.CreateTimer(_ => Flush(source), null, NetworkTesterDefaults.RefusedConnectionsAggregation, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Writes every open window now (app closing).</summary>
    public async ValueTask DisposeAsync()
    {
        List<IPAddress> open;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            open = [.. _windows.Keys];
        }

        foreach (var source in open)
        {
            Flush(source);
        }

        Task[] pending;
        lock (_lock)
        {
            _disposed = true;
            pending = [.. _writes];
        }

        await Task.WhenAll(pending).ConfigureAwait(false);
    }

    private void Flush(IPAddress source)
    {
        Window? window;
        lock (_lock)
        {
            if (!_windows.Remove(source, out window))
            {
                return;
            }

            window.Timer?.Dispose();
            var write = WriteAsync(source, window.Refused);
            _writes.Add(write);
            _ = write.ContinueWith(done => Forget(done), TaskScheduler.Default);
        }
    }

    private void Forget(Task write)
    {
        lock (_lock)
        {
            _writes.Remove(write);
        }
    }

    private async Task WriteAsync(IPAddress source, int refused)
    {
        try
        {
            await activity.AppendAsync(PairingActivity.RefusedConnections(source, refused, time.GetUtcNow()), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Best effort: any store fault (Engine cannot name the EF Core / SQLite types) is logged, never rethrown.
            LogWriteFailed(logger, source, ex.GetType().Name);
        }
    }

    [LoggerMessage(EventId = 7020, Level = LogLevel.Warning, Message = "Could not record refused connections from {Source}: {Error}")]
    private static partial void LogWriteFailed(ILogger logger, IPAddress source, string error);

    private sealed class Window
    {
        public int Refused { get; set; } = 1;

        public ITimer? Timer { get; set; }
    }
}
