using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Domain.Verdicts;

namespace NetworkTester.Domain.Throughput;

/// <summary>
/// Latency under load (M-13.1): idle p50/p95 from the Latency phase, loaded p50/p95 per direction (omit seconds
/// untagged), increase = loaded p50 − idle p50, its bufferbloat grade, and probe loss under load (likely tail drop).
/// <see cref="Dscp"/> names the queue measured (best effort, 0).
/// </summary>
public sealed record LoadedLatencySummary(
    double? IdleP50Ms,
    PercentileValue IdleP95Ms,
    double? ForwardLoadedP50Ms,
    PercentileValue ForwardLoadedP95Ms,
    double? ForwardIncreaseMs,
    BufferbloatGrade? ForwardGrade,
    LossSummary? ForwardLoss,
    double? ReverseLoadedP50Ms,
    PercentileValue ReverseLoadedP95Ms,
    double? ReverseIncreaseMs,
    BufferbloatGrade? ReverseGrade,
    LossSummary? ReverseLoss,
    double? AfterLoadP50Ms,
    int Dscp)
{
    public const double FairFromMs = 30;
    public const double PoorAboveMs = 200;

    private const int BitsPerByte = 8;
    private static readonly LatencyAnalyzer s_analyzer = new();

    /// <summary>M-13.1: under 30 ms Good; 30 to 200 ms Fair; over 200 ms Poor.</summary>
    public static BufferbloatGrade Grade(double increaseMs) => increaseMs switch
    {
        < FairFromMs => BufferbloatGrade.Good,
        <= PoorAboveMs => BufferbloatGrade.Fair,
        _ => BufferbloatGrade.Poor,
    };

    /// <summary>
    /// M-13.1. Each loaded raw is analysed over its probes tagged with that direction's
    /// <see cref="EchoSample.LoadDirection"/>. The warm-up (omit) seconds are excluded by construction: the engine marks a
    /// direction loaded only from its omit boundary on (PRP 10 G12), so no probe of the warm-up carries the tag.
    /// </summary>
    public static LoadedLatencySummary Compute(
        LatencySummary idle,
        LatencyRaw? loadedForward,
        LatencyRaw? loadedReverse,
        LatencySummary? afterLoad)
    {
        ArgumentNullException.ThrowIfNull(idle);
        var forward = Loaded(loadedForward, TestDirection.InitiatorToResponder);
        var reverse = Loaded(loadedReverse, TestDirection.ResponderToInitiator);
        var idleP50 = idle.Small.P50Ms;
        var forwardIncrease = forward?.Small.P50Ms - idleP50;
        var reverseIncrease = reverse?.Small.P50Ms - idleP50;
        return new LoadedLatencySummary(
            idleP50,
            idle.Small.P95Ms,
            forward?.Small.P50Ms,
            forward?.Small.P95Ms ?? PercentileValue.None,
            forwardIncrease,
            forwardIncrease is { } fi ? Grade(fi) : null,
            forward?.SmallLoss,
            reverse?.Small.P50Ms,
            reverse?.Small.P95Ms ?? PercentileValue.None,
            reverseIncrease,
            reverseIncrease is { } ri ? Grade(ri) : null,
            reverse?.SmallLoss,
            afterLoad?.Small.P50Ms,
            NetworkTesterDefaults.EchoDscp);
    }

    private static LatencySummary? Loaded(LatencyRaw? raw, TestDirection direction)
    {
        if (raw is null)
        {
            return null;
        }

        var samples = raw.Samples.Span;
        var firstLoaded = -1;
        var lastLoaded = -1;
        for (var i = 0; i < samples.Length; i++)
        {
            if (samples[i].LoadDirection == direction)
            {
                firstLoaded = firstLoaded < 0 ? i : firstLoaded;
                lastLoaded = i;
            }
        }

        if (firstLoaded < 0)
        {
            return null;
        }

        return s_analyzer.Analyze(Slice(raw, firstLoaded, lastLoaded + 1));
    }

    /// <summary>The probes [start, end) as a raw of their own: first seq, bitmap bits, duplicates and start label shifted.</summary>
    private static LatencyRaw Slice(LatencyRaw raw, int start, int end)
    {
        var samples = raw.Samples[start..end];
        var firstSeq = samples.Span[0].Seq;
        var bitmap = raw.ReceivedBitmap.Span;
        var sliced = Array.Empty<byte>();
        if (!bitmap.IsEmpty)
        {
            sliced = new byte[(samples.Length + BitsPerByte - 1) / BitsPerByte];
            for (var i = 0; i < samples.Length; i++)
            {
                if (LossAnalyzer.ReceivedByResponder(bitmap, samples.Span[i].Seq, raw.FirstSeq))
                {
                    sliced[i / BitsPerByte] |= (byte)(1 << (i % BitsPerByte));
                }
            }
        }

        var duplicates = raw.Duplicates
            .Where(seq => SequenceArithmetic.IndexOf(seq, firstSeq) < (uint)samples.Length)
            .ToArray();
        var startUtc = raw.StartUtc + TimeSpan.FromTicks((samples.Span[0].SendNs - raw.Samples.Span[0].SendNs) / TimeSpan.NanosecondsPerTick);
        return raw with
        {
            Samples = samples,
            FirstSeq = firstSeq,
            ReceivedBitmap = sliced,
            Duplicates = duplicates,
            StartUtc = startUtc,
        };
    }
}
