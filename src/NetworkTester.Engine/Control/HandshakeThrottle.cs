using System.Net;
using NetworkTester.Domain;

namespace NetworkTester.Engine.Control;

/// <summary>
/// At most 5 failed handshakes per source IP per rolling minute (P-2, P-13); beyond that the IP's new connections
/// are closed before TLS for the rest of that minute. Thread-safe.
/// </summary>
internal sealed class HandshakeThrottle(TimeProvider time)
{
    private static readonly TimeSpan s_window = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private readonly Dictionary<IPAddress, Queue<DateTimeOffset>> _failures = [];

    public bool IsBlocked(IPAddress source)
    {
        lock (_lock)
        {
            return Recent(source)?.Count >= NetworkTesterDefaults.HandshakeFailuresPerMinute;
        }
    }

    public void RecordFailure(IPAddress source)
    {
        lock (_lock)
        {
            if (Recent(source) is not { } queue)
            {
                queue = new Queue<DateTimeOffset>();
                _failures[source] = queue;
            }

            queue.Enqueue(time.GetUtcNow());
        }
    }

    private Queue<DateTimeOffset>? Recent(IPAddress source)
    {
        if (!_failures.TryGetValue(source, out var queue))
        {
            return null;
        }

        var cutoff = time.GetUtcNow() - s_window;
        while (queue.Count > 0 && queue.Peek() <= cutoff)
        {
            queue.Dequeue();
        }

        if (queue.Count == 0)
        {
            _failures.Remove(source);
            return null;
        }

        return queue;
    }
}
