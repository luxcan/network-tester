using System.Diagnostics;
using System.Globalization;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;

namespace NetworkTester.Storage.Logging;

/// <summary>
/// The bounded queue between <see cref="DbLogger"/> and the <c>Logs</c> table: a caller never waits on SQLite. One
/// reader writes batches through its OWN connection with a prepared INSERT (no EF, no ILogger: G8), trims the table
/// to <see cref="MaxRows"/> after every batch, and records how many rows a full queue dropped (G9).
/// </summary>
internal sealed class LogWriterQueue : IAsyncDisposable, IDisposable
{
    internal const int DefaultCapacity = 10_000;
    internal const int MaxBatchRows = 500;
    internal const string DroppedCategory = "NetworkTester.Storage.Logging";

    private static readonly TimeSpan s_drainTimeout = TimeSpan.FromSeconds(1);

    private readonly Channel<LogRow> _channel;
    private readonly string _connectionString;
    private readonly string _databasePath;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _stop = new();
    private Task? _reader;
    private long _dropped;
    private int _maxRows = NetworkTesterDefaults.LogMaxRows;
    private bool _disposed;

    public LogWriterQueue(string connectionString, string databasePath, TimeProvider time)
        : this(connectionString, databasePath, time, DefaultCapacity, start: true)
    {
    }

    /// <summary>Tests choose the capacity and when the reader starts.</summary>
    internal LogWriterQueue(string connectionString, string databasePath, TimeProvider time, int capacity, bool start)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _connectionString = connectionString;
        _databasePath = databasePath;
        _time = time;
        _channel = Channel.CreateBounded<LogRow>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true },
            _ => Interlocked.Increment(ref _dropped));
        if (start)
        {
            Start();
        }
    }

    public int MaxRows
    {
        get => Volatile.Read(ref _maxRows);
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            Volatile.Write(ref _maxRows, value);
        }
    }


    /// <summary>Never awaits and never blocks: a full queue drops the row and counts it.</summary>
    public void Enqueue(in LogRow row) => _channel.Writer.TryWrite(row);

    internal void Start() => _reader ??= Task.Run(ReadLoopAsync);

    public async ValueTask DisposeAsync()
    {
        if (!BeginDispose())
        {
            return;
        }

        if (_reader is { } reader)
        {
            try
            {
                await reader.WaitAsync(s_drainTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // The reader may still hold the token: cancel it and leave the source to the finaliser.
                await _stop.CancelAsync().ConfigureAwait(false);
                return;
            }
        }

        _stop.Dispose();
    }

    public void Dispose()
    {
        if (!BeginDispose())
        {
            return;
        }

        if (_reader is { } reader && !reader.Wait(s_drainTimeout))
        {
            // The reader may still hold the token: cancel it and leave the source to the finaliser.
            _stop.Cancel();
            return;
        }

        _stop.Dispose();
    }

    private bool BeginDispose()
    {
        if (_disposed)
        {
            return false;
        }

        _disposed = true;
        _channel.Writer.TryComplete();
        return true;
    }

    private async Task ReadLoopAsync()
    {
        var reader = _channel.Reader;
        var batch = new List<LogRow>(MaxBatchRows);
        try
        {
            while (await reader.WaitToReadAsync(_stop.Token).ConfigureAwait(false))
            {
                while (batch.Count < MaxBatchRows && reader.TryRead(out var row))
                {
                    batch.Add(row);
                }

                WriteBatch(batch);
                batch.Clear();
            }

            if (Interlocked.Read(ref _dropped) > 0)
            {
                WriteBatch(batch);
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Debug.WriteLine("Log writer stopped with rows still queued.");
        }
    }

    private void WriteBatch(List<LogRow> batch)
    {
        var dropped = Interlocked.Exchange(ref _dropped, 0);
        if (dropped > 0)
        {
            batch.Add(new LogRow(
                _time.GetUtcNow().UtcTicks,
                (int)LogLevel.Warning,
                DroppedCategory,
                0,
                dropped.ToString("#,0", CultureInfo.InvariantCulture) + " log entries were dropped",
                null));
        }

        if (batch.Count == 0)
        {
            return;
        }

        // Only an initialised database is written: the logger never creates data\ or the file (PRP 05 § 1).
        if (!File.Exists(_databasePath))
        {
            Debug.WriteLine($"Log batch of {batch.Count} dropped: the database does not exist yet.");
            Interlocked.Add(ref _dropped, dropped);
            return;
        }

        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using (var pragmas = connection.CreateCommand())
            {
                pragmas.CommandText = SqlitePragmaInterceptor.PerConnectionPragmas;
                pragmas.ExecuteNonQuery();
            }

            using var transaction = connection.BeginTransaction();
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText =
                "INSERT INTO \"Logs\" (\"UtcTicks\", \"Level\", \"Category\", \"EventId\", \"Message\", \"Exception\") " +
                "VALUES ($utcTicks, $level, $category, $eventId, $message, $exception)";
            var utcTicks = insert.Parameters.Add("$utcTicks", SqliteType.Integer);
            var level = insert.Parameters.Add("$level", SqliteType.Integer);
            var category = insert.Parameters.Add("$category", SqliteType.Text);
            var eventId = insert.Parameters.Add("$eventId", SqliteType.Integer);
            var message = insert.Parameters.Add("$message", SqliteType.Text);
            var exception = insert.Parameters.Add("$exception", SqliteType.Text);
            insert.Prepare();
            foreach (var row in batch)
            {
                utcTicks.Value = row.UtcTicks;
                level.Value = row.Level;
                category.Value = row.Category;
                eventId.Value = row.EventId;
                message.Value = row.Message;
                exception.Value = (object?)row.Exception ?? DBNull.Value;
                insert.ExecuteNonQuery();
            }

            using var trim = connection.CreateCommand();
            trim.Transaction = transaction;
            trim.CommandText = "DELETE FROM \"Logs\" WHERE \"Id\" <= (SELECT MAX(\"Id\") FROM \"Logs\") - $maxRows";
            trim.Parameters.AddWithValue("$maxRows", MaxRows);
            trim.ExecuteNonQuery();
            transaction.Commit();
        }
        catch (SqliteException ex)
        {
            // Never through ILogger: that would queue a row about failing to write rows (G8).
            Debug.WriteLine($"Log batch of {batch.Count} dropped: {ex.Message}");
            Interlocked.Add(ref _dropped, dropped);
        }
    }
}
