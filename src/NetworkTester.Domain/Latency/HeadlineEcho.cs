using NetworkTester.Domain.Samples;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// Which echoes feed RTT statistics (M-1, M-4, M-9): received (not late), not warm-up, of the class, and with a
/// non-negative network RTT (a negative one is discarded and counted, M-1). Public so the echo runner's live jitter
/// uses the same rule as the stored statistics (PRP 09).
/// </summary>
public static class HeadlineEcho
{
    public static bool IsUsable(in EchoSample sample, SizeClass sizeClass) =>
        sample.SizeClass == sizeClass
        && !sample.IsWarmup
        && sample.Status == EchoStatus.Received
        && sample.NetworkRttNs is >= 0;

    public static bool IsDiscarded(in EchoSample sample) =>
        !sample.IsWarmup && sample.Status == EchoStatus.Received && sample.NetworkRttNs is < 0;

    /// <summary>Network RTTs (ms) of the usable echoes of the class, in send order, with their send times.</summary>
    public static (long[] SendNs, double[] ValuesMs) InSendOrder(ReadOnlySpan<EchoSample> samples, SizeClass sizeClass)
    {
        var count = 0;
        foreach (var sample in samples)
        {
            if (IsUsable(sample, sizeClass))
            {
                count++;
            }
        }

        var sendNs = new long[count];
        var valuesMs = new double[count];
        var next = 0;
        foreach (var sample in samples)
        {
            if (IsUsable(sample, sizeClass))
            {
                sendNs[next] = sample.SendNs;
                valuesMs[next] = Nanoseconds.ToMs(sample.NetworkRttNs!.Value);
                next++;
            }
        }

        return (sendNs, valuesMs);
    }
}
