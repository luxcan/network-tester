using NetworkTester.Domain;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// The PASSIVE side of a search (the responder in forward, the initiator in reverse) knows when the active side is done
/// without any end message: it replays the same deterministic <see cref="MtuSearch"/> from what ARRIVES. A size that
/// arrives where the mirror expected another means the active side gave up on the expected one (every try lost, which
/// the passive side can never see), so the mirror fails it and moves on. From the last arrival, the active side can
/// still be probing for at most (remaining sizes + 1) × tries × (per-try timeout + spacing) + 1 s:
/// <see cref="QuietWindowNs"/>. Oversized probes that a tunnel blackholes are therefore never taken for the end. An
/// arrival the replay cannot explain (only possible when all of a size's acks were lost) makes the bound unknown:
/// <see cref="Diverged"/>, and the caller falls back to the session's budget.
/// </summary>
internal sealed class MtuSearchMirror
{
    private const int MaxReplaySteps = 64;
    private static readonly long s_extraNs = MtuProber.ToNs(TimeSpan.FromSeconds(1));

    private readonly MtuSearch _search;
    private readonly HashSet<int> _passed = [];
    private readonly bool _fragmentCheck;
    private readonly int _ceiling;
    private readonly long _perSizeNs;
    private bool _noDfSeen;
    private bool _ceilingPassed;

    /// <param name="spec">The search the active side runs (floor, ceiling, tries, per-try timeout).</param>
    /// <param name="fragmentCheck">The active side ends with the non-DF probe when the path is below the ceiling (forward, IPv4).</param>
    public MtuSearchMirror(PathMtuSpec spec, bool fragmentCheck)
    {
        ArgumentNullException.ThrowIfNull(spec);
        _search = new MtuSearch(spec.FloorBytes, spec.CeilingBytes);
        _fragmentCheck = fragmentCheck;
        _ceiling = spec.CeilingBytes;
        _perSizeNs = spec.TriesPerSize * MtuProber.ToNs(spec.PerTryTimeout + NetworkTesterDefaults.MtuProbeSpacing);
    }

    public bool Diverged { get; private set; }

    /// <summary>How long after the last arrival the active side may still be probing; <see cref="long.MaxValue"/> once diverged.</summary>
    public long QuietWindowNs
    {
        get
        {
            if (Diverged)
            {
                return long.MaxValue;
            }

            var fragmentPending = _fragmentCheck && !_noDfSeen && !_ceilingPassed;
            var remaining = (_noDfSeen ? 0 : _search.RemainingSizesAtMost) + (fragmentPending ? 1 : 0);
            return ((remaining + 1) * _perSizeNs) + s_extraNs;
        }
    }

    public void OnArrival(int sizeBytes, bool noDf)
    {
        if (noDf)
        {
            _noDfSeen = true;
            return;
        }

        if (Diverged || _passed.Contains(sizeBytes))
        {
            return;   // a retry of a size already seen: its ack was lost on the way back
        }

        for (var step = 0; step < MaxReplaySteps; step++)
        {
            if (_search.NextSize is not { } expected)
            {
                break;
            }

            if (expected == sizeBytes)
            {
                _search.Report(sizeBytes, MtuTryOutcome.Acked);
                _passed.Add(sizeBytes);
                _ceilingPassed |= sizeBytes == _ceiling;
                return;
            }

            _search.Report(expected, MtuTryOutcome.TimedOut);
        }

        Diverged = true;
    }
}
