namespace NetworkTester.Engine.Timing;

/// <summary>
/// A unit-agnostic token bucket on the monotonic clock: packets for the P-12.2 per-session rate limit (PRP 09), bytes
/// for throughput pacing (PRP 10). Starts full; refills at <c>tokensPerSecond</c>, never above the depth; exact
/// (sub-token remainders carry over). NOT thread-safe: one owner thread. Allocation-free.
/// </summary>
public sealed class TokenBucket
{
    private const long NanosecondsPerSecond = 1_000_000_000;

    private readonly IMonotonicClock _clock;
    private readonly long _rate;
    private readonly long _depth;
    private long _available;
    private long _remainder;
    private long _lastNs;

    public TokenBucket(IMonotonicClock clock, long tokensPerSecond, long depthTokens)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tokensPerSecond);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(depthTokens);
        _clock = clock;
        _rate = tokensPerSecond;
        _depth = depthTokens;
        _available = depthTokens;
        _lastNs = clock.NowNs();
    }

    public long Available
    {
        get
        {
            Refill();
            return _available;
        }
    }

    /// <summary>Takes <paramref name="tokens"/> when that many are there; otherwise takes nothing.</summary>
    public bool TryTake(long tokens)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tokens);
        Refill();
        if (_available < tokens)
        {
            return false;
        }

        _available -= tokens;
        return true;
    }

    /// <summary>0 when <paramref name="tokens"/> are there now; else the nanoseconds until they will be (for a pacer).</summary>
    public long NanosUntilAvailable(long tokens)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tokens);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tokens, _depth);
        Refill();
        if (_available >= tokens)
        {
            return 0;
        }

        var missing = ((Int128)(tokens - _available) * NanosecondsPerSecond) - _remainder;
        return (long)((missing + _rate - 1) / _rate);
    }

    private void Refill()
    {
        var now = _clock.NowNs();
        var elapsed = now - _lastNs;
        if (elapsed <= 0)
        {
            return;
        }

        _lastNs = now;
        if (_available >= _depth)
        {
            _remainder = 0;
            return;
        }

        var accumulated = ((Int128)elapsed * _rate) + _remainder;
        var added = accumulated / NanosecondsPerSecond;
        if (added >= _depth - _available)
        {
            _available = _depth;
            _remainder = 0;
            return;
        }

        _available += (long)added;
        _remainder = (long)(accumulated % NanosecondsPerSecond);
    }
}
