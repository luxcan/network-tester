using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Engine.Hosting;

namespace NetworkTester.Storage.Logging;

/// <summary>
/// <c>Microsoft.Extensions.Logging</c> into the capped <c>Logs</c> table (CLAUDE.md § Portability: no text log
/// files). EF Core's own categories below Warning are off, so a logged INSERT never logs itself (G8). PRP 08 sets
/// <see cref="MinLevel"/> and <see cref="MaxRows"/> from the settings once they are read.
/// </summary>
public sealed class DbLoggerProvider : ILoggerProvider, IAsyncDisposable
{
    private const string EfCoreCategoryPrefix = "Microsoft.EntityFrameworkCore";

    private readonly ConcurrentDictionary<string, DbLogger> _loggers = new(StringComparer.Ordinal);
    private readonly LogWriterQueue _queue;
    private readonly TimeProvider _time;
    private volatile int _minLevel = (int)LogLevel.Information;

    public DbLoggerProvider(IAppPaths paths, TimeProvider time)
        : this(new LogWriterQueue(DatabaseInitializer.ConnectionString(paths), paths.DatabasePath, time), time)
    {
    }

    internal DbLoggerProvider(LogWriterQueue queue, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(time);
        _queue = queue;
        _time = time;
    }

    /// <summary>The lowest level written; Information by default (<c>Logging.MinLevel</c>).</summary>
    public LogLevel MinLevel
    {
        get => (LogLevel)_minLevel;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown log level.");
            }

            _minLevel = (int)value;
        }
    }

    /// <summary>The row cap of the Logs table; <see cref="NetworkTesterDefaults.LogMaxRows"/> by default (<c>Logging.MaxRows</c>).</summary>
    public int MaxRows
    {
        get => _queue.MaxRows;
        set => _queue.MaxRows = value;
    }

    public ILogger CreateLogger(string categoryName)
    {
        ArgumentNullException.ThrowIfNull(categoryName);
        return _loggers.GetOrAdd(categoryName, name => new DbLogger(name, this));
    }

    public void Dispose() => _queue.Dispose();

    public ValueTask DisposeAsync() => _queue.DisposeAsync();

    internal bool IsEnabled(string category, LogLevel level)
    {
        if (level == LogLevel.None || level < MinLevel)
        {
            return false;
        }

        return level >= LogLevel.Warning || !category.StartsWith(EfCoreCategoryPrefix, StringComparison.Ordinal);
    }

    internal long NowUtcTicks() => _time.GetUtcNow().UtcTicks;

    internal void Enqueue(in LogRow row) => _queue.Enqueue(row);
}
