using NetworkTester.Domain.Clock;

namespace NetworkTester.Domain.Tests.Clock;

public class PeerOffsetEstimatorTests
{
    private const long Base = 1_772_442_000_000_000_000; // 2026-03-02 09:00 UTC in ns since 1970
    private const long Ms = 1_000_000;
    private const long Turnaround = 50_000;

    [Fact]
    public void PeerOffsetEstimator_SymmetricPathKnownOffset_RecoversOffsetWithinBound()
    {
        var random = new Random(12);
        var samples = Build(1_500, 20 * Ms, offsetMs: 40, forwardMs: 10, reverseMs: 10, queue: _ => (Exp(random, 2), Exp(random, 2)));

        var estimate = PeerOffsetEstimator.Estimate(samples)!;

        estimate.OffsetMs.Should().BeApproximately(40, 0.5);
        estimate.BoundMs.Should().BeApproximately(10, 0.5);
        estimate.SampleCount.Should().BeGreaterThanOrEqualTo(5);
    }

    [Fact]
    public void PeerOffsetEstimator_AsymmetricPath_BiasedByHalfTheAsymmetry()
    {
        var samples = Build(1_500, 20 * Ms, offsetMs: 40, forwardMs: 30, reverseMs: 15, queue: _ => (0, 0));

        var estimate = PeerOffsetEstimator.Estimate(samples)!;

        estimate.OffsetMs.Should().BeApproximately(47.5, 0.01, "FEATURES 2.3.11 pitfall: an asymmetric path biases the offset by half the asymmetry");
        estimate.BoundMs.Should().BeGreaterThanOrEqualTo(7.5, "the bound always covers that bias");
    }

    [Fact]
    public void PeerOffsetEstimator_FiftyPpmDriftOverOneHour_FitsDrift()
    {
        var random = new Random(7);
        var samples = Build(3_600, 1_000 * Ms, offsetMs: 40, forwardMs: 10, reverseMs: 10, queue: _ => (Exp(random, 1), Exp(random, 1)), driftPpm: 50);

        var estimate = PeerOffsetEstimator.Estimate(samples)!;

        estimate.DriftPpm.Should().BeApproximately(50, 1);
        estimate.OffsetMs.Should().BeApproximately(40 + (50e-6 * 3_599_000), 1, "the offset is the fit's value at the last kept probe");
    }

    [Fact]
    public void PeerOffsetEstimator_QueuedProbesInOneWindow_UsesFastestPerWindow()
    {
        // 120 s at 50 pps: every window but the fourth is queued 10 ms each way, so the fastest 10 % OVERALL would all sit
        // in that one quiet window and give no drift fit (G9). Per window, every window keeps its own fastest 10 %.
        var samples = Build(6_000, 20 * Ms, offsetMs: 40, forwardMs: 10, reverseMs: 10, queue: i => i / 500 == 3 ? (0, 0) : (10, 10), driftPpm: 50);

        var estimate = PeerOffsetEstimator.Estimate(samples)!;

        estimate.SampleCount.Should().Be(12 * 50);
        estimate.DriftPpm.Should().BeApproximately(50, 1);
    }

    [Fact]
    public void PeerOffsetEstimator_TooFewSamples_ReturnsNull()
    {
        PeerOffsetEstimator.Estimate(Build(19, 20 * Ms, 40, 10, 10, _ => (0, 0))).Should().BeNull();
        PeerOffsetEstimator.Estimate(Build(60, 1_000 * Ms, 40, 10, 10, _ => (0, 0))).Should().NotBeNull("60 samples over 6 windows keep 6 probes");
    }

    [Fact]
    public void PeerOffsetEstimator_NegativeRttSamples_Discarded()
    {
        var good = Build(100, 20 * Ms, offsetMs: 40, forwardMs: 10, reverseMs: 10, queue: _ => (0, 0));

        // The peer claims to have held each probe longer than the whole round trip: RTT < 0, and an absurd offset.
        var bad = good.Select(s => s with { T2WallNs = s.T2WallNs - (500 * Ms), T3WallNs = s.T3WallNs + (500 * Ms) }).ToArray();

        var estimate = PeerOffsetEstimator.Estimate([.. good, .. bad])!;

        estimate.OffsetMs.Should().BeApproximately(40, 0.01);
        estimate.BoundMs.Should().BeApproximately(10, 0.1);
    }

    private static ClockOffsetSample[] Build(
        int count, long intervalNs, double offsetMs, double forwardMs, double reverseMs, Func<int, (double Forward, double Reverse)> queue, double driftPpm = 0)
    {
        var samples = new ClockOffsetSample[count];
        for (var i = 0; i < count; i++)
        {
            var t1 = Base + (i * intervalNs);
            var (qf, qr) = queue(i);
            var arrive = t1 + (long)((forwardMs + qf) * Ms);
            var peerOffset = (long)((offsetMs * Ms) + (driftPpm * 1e-6 * (t1 - Base)));
            var t2 = arrive + peerOffset;
            var t3 = t2 + Turnaround;
            var t4 = arrive + Turnaround + (long)((reverseMs + qr) * Ms);
            samples[i] = new ClockOffsetSample(t1, t2, t3, t4);
        }

        return samples;
    }

    private static double Exp(Random random, double meanMs) => -meanMs * Math.Log(1 - random.NextDouble());
}
