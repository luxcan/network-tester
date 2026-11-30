using Microsoft.Extensions.Logging;

namespace NetworkTester.Storage.Logging;

/// <summary>One category's logger: formats, truncates, stamps and enqueues. Never awaits (PRP 05 § 7).</summary>
public sealed class DbLogger : ILogger
{
    internal const int MaxMessageLength = 4_000;
    internal const int MaxExceptionLength = 16_000;

    private readonly string _category;
    private readonly DbLoggerProvider _provider;

    internal DbLogger(string category, DbLoggerProvider provider)
    {
        _category = category;
        _provider = provider;
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => _provider.IsEnabled(_category, logLevel);

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        if (!IsEnabled(logLevel))
        {
            return;
        }

        _provider.Enqueue(new LogRow(
            _provider.NowUtcTicks(),
            (int)logLevel,
            _category,
            eventId.Id,
            Truncate(formatter(state, exception), MaxMessageLength),
            exception is null ? null : Truncate(exception.ToString(), MaxExceptionLength)));
    }

    private static string Truncate(string text, int maxLength) => text.Length <= maxLength ? text : text[..maxLength];
}
