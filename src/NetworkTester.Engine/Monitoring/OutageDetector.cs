using NetworkTester.Domain.Samples;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// M-22 Outage: a run of consecutive probes, by send order, that all went unanswered and together span at least 3 s of
/// SENT probes (count × interval: 30 at 10 pps, 3 at 1 pps). Probes that were never sent - the host was suspended -
/// are not loss, so a send gap never lengthens a run (FEATURES 2.4). The outage starts at the first lost probe's send
/// time and ends at the first answered probe's send time. Warm-up, in-flight-at-stop and send-failed probes are skipped.
/// </summary>
internal sealed class OutageDetector
{
    private readonly long _intervalNs;
    private readonly long _minimumNs;
    private long _lostRun;
    private DateTimeOffset _firstLostUtc;
    private DateTimeOffset _lastLostUtc;

    public OutageDetector(int ratePps, TimeSpan minimum)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ratePps);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(minimum, TimeSpan.Zero);
        _intervalNs = 1_000_000_000L / ratePps;
        _minimumNs = minimum.Ticks * TimeSpan.NanosecondsPerTick;
    }

    public bool IsOpen { get; private set; }

    /// <summary>One finalised probe, in send order; an event when an outage opens or closes.</summary>
    public OutageEvent? Feed(in EchoSample sample, DateTimeOffset sendUtc)
    {
        if (sample.IsWarmup || sample.Status is EchoStatus.InFlightAtStop or EchoStatus.SendFailedMessageSize)
        {
            return null;
        }

        if (sample.Status == EchoStatus.Received)
        {
            _lostRun = 0;
            if (!IsOpen)
            {
                return null;
            }

            IsOpen = false;
            return new OutageEvent(Opened: false, sendUtc);
        }

        if (_lostRun == 0)
        {
            _firstLostUtc = sendUtc;
        }

        _lostRun++;
        _lastLostUtc = sendUtc;
        if (IsOpen || _lostRun * _intervalNs < _minimumNs)
        {
            return null;
        }

        IsOpen = true;
        return new OutageEvent(Opened: true, _firstLostUtc);
    }

    /// <summary>Monitoring stops during an outage: it ends one interval after the last unanswered probe.</summary>
    public OutageEvent? Close()
    {
        _lostRun = 0;
        if (!IsOpen)
        {
            return null;
        }

        IsOpen = false;
        return new OutageEvent(Opened: false, _lastLostUtc.AddTicks(_intervalNs / TimeSpan.NanosecondsPerTick));
    }

    /// <summary>An outage opened (at its first lost probe's send time) or closed (at the first answered one's).</summary>
    internal readonly record struct OutageEvent(bool Opened, DateTimeOffset AtUtc);
}
