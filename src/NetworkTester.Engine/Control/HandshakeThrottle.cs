using System.Net;
using NetworkTester.Domain;

namespace NetworkTester.Engine.Control;

/// <summary>
/// The control port's guard before TLS (P-2, P-13): at most 5 failed handshakes per source IP per rolling minute
/// (beyond that the IP's new connections are closed before TLS for the rest of that minute), and at most
/// <see cref="NetworkTesterDefaults.MaxPendingHandshakes"/> handshakes in progress at once
/// (<see cref="NetworkTesterDefaults.MaxPendingHandshakesPerSource"/> per IP), because a failure only counts when its
/// 5 s timeout ends. Thread-safe.
/// </summary>
internal sealed class HandshakeThrottle(TimeProvider time)
{
    /// <summary>Past this many tracked IPs, recording a failure first drops every IP whose failures are all older than a minute.</summary>
    internal const int PruneAbove = 256;

    private static readonly TimeSpan s_window = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private readonly Dictionary<IPAddress, Queue<DateTimeOffset>> _failures = [];
    private readonly Dictionary<IPAddress, int> _pending = [];
    private int _pendingTotal;

    /// <summary>The number of source IPs with failures still tracked (tests).</summary>
    internal int TrackedSources
    {
        get
        {
            lock (_lock)
            {
                return _failures.Count;
            }
        }
    }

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
            if (_failures.Count > PruneAbove)
            {
                foreach (var stale in _failures.Keys.ToList())
                {
                    _ = Recent(stale);
                }
            }

            if (Recent(source) is not { } queue)
            {
                queue = new Queue<DateTimeOffset>();
                _failures[source] = queue;
            }

            queue.Enqueue(time.GetUtcNow());
        }
    }

    /// <summary>Claims a handshake slot; false when the port or this IP already has its maximum in progress.</summary>
    public bool TryBeginHandshake(IPAddress source)
    {
        lock (_lock)
        {
            var fromSource = _pending.GetValueOrDefault(source);
            if (_pendingTotal >= NetworkTesterDefaults.MaxPendingHandshakes || fromSource >= NetworkTesterDefaults.MaxPendingHandshakesPerSource)
            {
                return false;
            }

            _pending[source] = fromSource + 1;
            _pendingTotal++;
            return true;
        }
    }

    /// <summary>Releases the slot of a <see cref="TryBeginHandshake"/> that returned true.</summary>
    public void EndHandshake(IPAddress source)
    {
        lock (_lock)
        {
            if (!_pending.TryGetValue(source, out var fromSource))
            {
                return;
            }

            if (fromSource <= 1)
            {
                _pending.Remove(source);
            }
            else
            {
                _pending[source] = fromSource - 1;
            }

            _pendingTotal--;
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
