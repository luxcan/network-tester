namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// The packetisation-layer path MTU search (RFC 8899 style, M-14), pure and socket-free: the ceiling first (on a healthy
/// path one size answers it), then the floor to verify it, then a binary search on the upper middle of [largest passing,
/// smallest failing − 1] until the two meet. A local "message too large" fails its size at once (G1: the OS's PMTU
/// cache, never loss); a time-out followed later by a local refusal at or below that size means ICMP Fragmentation
/// Needed came back. Sizes are UDP payload bytes.
/// </summary>
internal sealed class MtuSearch
{
    private readonly int _floor;
    private readonly int _ceiling;
    private readonly List<int> _timedOut = [];
    private bool _ceilingTried;
    private bool _floorVerified;
    private int _lo;
    private int _hi;
    private int? _smallestRefused;

    public MtuSearch(int floorBytes, int ceilingBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(floorBytes);
        ArgumentOutOfRangeException.ThrowIfLessThan(ceilingBytes, floorBytes);
        _floor = floorBytes;
        _ceiling = ceilingBytes;
        _lo = floorBytes;
        _hi = ceilingBytes;
    }

    /// <summary>The next size to probe; null when the search is over.</summary>
    public int? NextSize
    {
        get
        {
            if (FloorFailed)
            {
                return null;
            }

            if (!_ceilingTried)
            {
                return _ceiling;
            }

            if (!_floorVerified)
            {
                return _floor;
            }

            return _lo >= _hi ? null : _lo + ((_hi - _lo + 1) / 2);
        }
    }

    /// <summary>
    /// The most sizes still to probe (the ceiling and floor checks not yet done, then ⌈log₂⌉ of the open range): the bound
    /// the passive side of a search waits by (<see cref="MtuSearchMirror"/>).
    /// </summary>
    public int RemainingSizesAtMost
    {
        get
        {
            if (NextSize is null)
            {
                return 0;
            }

            var checks = (_ceilingTried ? 0 : 1) + (_floorVerified ? 0 : 1);
            var open = _hi - _lo;
            return checks + (open <= 0 ? 0 : (int)Math.Ceiling(Math.Log2(open + 1)));
        }
    }

    /// <summary>The largest acknowledged size; null until the floor is verified (and when it failed).</summary>
    public int? LargestPassing => _floorVerified ? _lo : null;

    /// <summary>The largest size this device's PMTU cache lets out, when it refused any (G1); null otherwise.</summary>
    public int? LocalCacheBytes => _smallestRefused - 1;

    /// <summary>A size timed out and a later local refusal came at or below it: ICMP Fragmentation Needed came back (M-14).</summary>
    public bool IcmpSeen { get; private set; }

    /// <summary>Even the floor was not acknowledged: nothing passes, the search stops.</summary>
    public bool FloorFailed { get; private set; }

    /// <summary>The outcome of probing <paramref name="size"/> (every try of it).</summary>
    public void Report(int size, MtuTryOutcome outcome)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, _floor);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, _ceiling);
        if (size == _ceiling)
        {
            _ceilingTried = true;
        }

        switch (outcome)
        {
            case MtuTryOutcome.Acked:
                if (size == _floor)
                {
                    _floorVerified = true;
                }

                _lo = Math.Max(_lo, size);
                _hi = Math.Max(_hi, _lo);
                break;
            case MtuTryOutcome.LocalMessageSize:
                IcmpSeen |= _timedOut.Exists(lost => lost >= size);
                _smallestRefused = _smallestRefused is { } refused ? Math.Min(refused, size) : size;
                Fail(size);
                break;
            case MtuTryOutcome.TimedOut:
                _timedOut.Add(size);
                Fail(size);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown try outcome.");
        }
    }

    private void Fail(int size)
    {
        if (size == _floor && !_floorVerified)
        {
            FloorFailed = true;
            return;
        }

        _hi = Math.Max(_lo, Math.Min(_hi, size - 1));
    }
}
