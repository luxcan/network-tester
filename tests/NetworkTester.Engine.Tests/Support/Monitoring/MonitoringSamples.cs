using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Statistics;

namespace NetworkTester.Engine.Tests.Support.Monitoring;

/// <summary>Hand-built monitoring probes (PRP 14 § 6: pure parts with hand-built sample arrays).</summary>
internal static class MonitoringSamples
{
    public const long NsPerSecond = 1_000_000_000;

    /// <summary>One small probe sent at <paramref name="sendNs"/>: answered after <paramref name="rttMs"/>, or lost.</summary>
    public static EchoSample Probe(uint seq, long sendNs, double? rttMs, EchoStatus? status = null)
    {
        if (rttMs is not { } rtt)
        {
            return new EchoSample(seq, SizeClass.Small, 72, sendNs, null, null, null, status ?? EchoStatus.Lost, isWarmup: false, null);
        }

        var receiveNs = sendNs + (long)(rtt * 1_000_000);
        return new EchoSample(seq, SizeClass.Small, 72, sendNs, receiveNs, 0, sendNs + 1_000, status ?? EchoStatus.Received, isWarmup: false, null);
    }

    /// <summary>
    /// <paramref name="count"/> probes at <paramref name="ratePps"/> from send time <paramref name="fromNs"/> and seq
    /// <paramref name="firstSeq"/>; <paramref name="lost"/> picks the unanswered ones by index, RTT is 10 ms + index µs.
    /// </summary>
    public static EchoSample[] Run(int count, int ratePps, long fromNs = 0, uint firstSeq = 1_000, Func<int, bool>? lost = null)
    {
        var interval = NsPerSecond / ratePps;
        return
        [
            .. Enumerable.Range(0, count).Select(i =>
                Probe(unchecked(firstSeq + (uint)i), fromNs + (i * interval), lost?.Invoke(i) == true ? null : 10.0 + (i / 1_000.0))),
        ];
    }

    /// <summary>A minute histogram (µs) of the given RTTs (ms).</summary>
    public static byte[] Histogram(IEnumerable<double> rttMs)
    {
        var histogram = new LogHistogram();
        foreach (var ms in rttMs)
        {
            histogram.Record((long)Math.Round(ms * 1_000));
        }

        return histogram.ToBytes();
    }
}
