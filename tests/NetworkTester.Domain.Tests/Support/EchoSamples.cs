using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Tests.Support;

/// <summary>
/// Hand-built echo runs for the statistics tests. Never touches a clock: probe i is sent at
/// <see cref="BaseSendNs"/> + i × interval; the RTT splits evenly into forward and reverse legs plus any extra delay.
/// </summary>
internal sealed class EchoSamples
{
    public const long BaseSendNs = 5_000_000_000;
    public const long TurnaroundNs = 50_000;
    public static readonly DateTimeOffset StartUtc = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    private readonly Probe[] _probes;
    private readonly long _intervalNs;
    private readonly uint _firstSeq;
    private readonly List<uint> _duplicates = [];
    private readonly List<long> _timeSteps = [];
    private bool _withBitmap;
    private (long OffsetNs, double DriftPpm)? _responderClock;
    private int? _localPmtuCacheBytes;

    private EchoSamples(int count, double rttMs, long intervalNs, uint firstSeq)
    {
        _probes = Enumerable.Range(0, count).Select(_ => new Probe { RttMs = rttMs }).ToArray();
        _intervalNs = intervalNs;
        _firstSeq = firstSeq;
    }

    public long IntervalNs => _intervalNs;

    public static EchoSamples Steady(int count, double rttMs, long intervalNs = 20_000_000, uint firstSeq = 1000) =>
        new(count, rttMs, intervalNs, firstSeq);

    public static long SendNsOf(int index, long intervalNs = 20_000_000) => BaseSendNs + (index * intervalNs);

    public EchoSamples Rtt(Func<int, double> rttMsAt)
    {
        for (var i = 0; i < _probes.Length; i++)
        {
            _probes[i].RttMs = rttMsAt(i);
        }

        return this;
    }

    /// <summary>Lost on the way out (the responder never saw them).</summary>
    public EchoSamples Lose(params int[] indexes) => Set(indexes, p => { p.Status = EchoStatus.Lost; p.ReachedResponder = false; });

    /// <summary>Lost on the way back (the responder's bitmap has them).</summary>
    public EchoSamples LoseReverse(params int[] indexes) => Set(indexes, p => { p.Status = EchoStatus.Lost; p.ReachedResponder = true; });

    public EchoSamples Late(params int[] indexes) => Set(indexes, p => p.Status = EchoStatus.Late);

    public EchoSamples InFlight(params int[] indexes) => Set(indexes, p => p.Status = EchoStatus.InFlightAtStop);

    public EchoSamples SendFailed(params int[] indexes) => Set(indexes, p => p.Status = EchoStatus.SendFailedMessageSize);

    public EchoSamples Large(int every = 10, double extraMs = 0)
    {
        for (var i = 0; i < _probes.Length; i++)
        {
            if (i % every == every - 1)
            {
                _probes[i].Large = true;
                _probes[i].RttMs += extraMs;
            }
        }

        return this;
    }

    public EchoSamples Warmup(int count = 5) => Set(Enumerable.Range(0, count).ToArray(), p => p.Warmup = true);

    public EchoSamples WithResponderTimes(long offsetNs, double driftPpm)
    {
        _responderClock = (offsetNs, driftPpm);
        return this;
    }

    public EchoSamples ForwardDelay(Func<int, double> extraMsAt) => Each((p, i) => p.ForwardExtraMs = extraMsAt(i));

    public EchoSamples ReverseDelay(Func<int, double> extraMsAt) => Each((p, i) => p.ReverseExtraMs = extraMsAt(i));

    /// <summary>Steps the responder's clock by <paramref name="stepMs"/> from probe <paramref name="fromIndex"/>.</summary>
    public EchoSamples ResponderClockStep(int fromIndex, double stepMs) => Each((p, i) => p.ResponderStepMs = i >= fromIndex ? stepMs : 0);

    public EchoSamples TimeStepAt(long sendNs)
    {
        _timeSteps.Add(sendNs);
        return this;
    }

    public EchoSamples Loaded(TestDirection direction, int from, int to) =>
        Set(Enumerable.Range(from, to - from).ToArray(), p => p.Load = direction);

    public EchoSamples Duplicate(params int[] indexes)
    {
        foreach (var index in indexes)
        {
            _duplicates.Add(unchecked(_firstSeq + (uint)index));
        }

        return this;
    }

    /// <summary>Arrival delay so probes can arrive out of order (the RTT stays what was set).</summary>
    public EchoSamples ArriveAt(int index, long receiveNs) => Set([index], p => p.ReceiveOverrideNs = receiveNs);

    public EchoSamples WithBitmap()
    {
        _withBitmap = true;
        return this;
    }

    public EchoSamples WithLocalPmtuCache(int bytes)
    {
        _localPmtuCacheBytes = bytes;
        return this;
    }

    public EchoSample[] BuildSamples()
    {
        var samples = new EchoSample[_probes.Length];
        for (var i = 0; i < _probes.Length; i++)
        {
            var p = _probes[i];
            var sendNs = SendNsOf(i, _intervalNs);
            var forwardNs = (long)Math.Round(((p.RttMs / 2) + p.ForwardExtraMs) * 1_000_000);
            var reverseNs = (long)Math.Round(((p.RttMs / 2) + p.ReverseExtraMs) * 1_000_000);
            long? receiveNs = p.Status switch
            {
                EchoStatus.Received => p.ReceiveOverrideNs ?? (sendNs + forwardNs + TurnaroundNs + reverseNs),
                EchoStatus.Late => sendNs + 3_500_000_000,
                _ => null,
            };
            long? turnaround = receiveNs is null ? null : TurnaroundNs;
            long? responderReceive = null;
            if (_responderClock is { } clock && receiveNs is not null)
            {
                var stepNs = (long)Math.Round(p.ResponderStepMs * 1_000_000);
                responderReceive = clock.OffsetNs + (long)Math.Round((sendNs + forwardNs) * (1 + (clock.DriftPpm / 1e6))) + stepNs;
            }

            samples[i] = new EchoSample(
                unchecked(_firstSeq + (uint)i),
                p.Large ? SizeClass.Large : SizeClass.Small,
                p.Large ? 1300 : 72,
                sendNs,
                receiveNs,
                turnaround,
                responderReceive,
                p.Status,
                p.Warmup,
                p.Load);
        }

        return samples;
    }

    public LatencyRaw Build()
    {
        var bitmap = Array.Empty<byte>();
        if (_withBitmap)
        {
            bitmap = new byte[(_probes.Length + 7) / 8];
            for (var i = 0; i < _probes.Length; i++)
            {
                if (_probes[i].ReachedResponder)
                {
                    bitmap[i / 8] |= (byte)(1 << (i % 8));
                }
            }
        }

        return new LatencyRaw(
            BuildSamples(),
            _firstSeq,
            bitmap,
            _duplicates.ToArray(),
            StartUtc,
            _intervalNs,
            3_000_000_000,
            _timeSteps.ToArray(),
            _localPmtuCacheBytes);
    }

    private EchoSamples Set(int[] indexes, Action<Probe> change)
    {
        foreach (var index in indexes)
        {
            change(_probes[index]);
        }

        return this;
    }

    private EchoSamples Each(Action<Probe, int> change)
    {
        for (var i = 0; i < _probes.Length; i++)
        {
            change(_probes[i], i);
        }

        return this;
    }

    private sealed class Probe
    {
        public double RttMs { get; set; }

        public EchoStatus Status { get; set; } = EchoStatus.Received;

        public bool ReachedResponder { get; set; } = true;

        public bool Large { get; set; }

        public bool Warmup { get; set; }

        public double ForwardExtraMs { get; set; }

        public double ReverseExtraMs { get; set; }

        public double ResponderStepMs { get; set; }

        public long? ReceiveOverrideNs { get; set; }

        public TestDirection? Load { get; set; }
    }
}
