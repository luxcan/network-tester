using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Echo;

/// <summary>
/// Hand-built echo runner outputs (PRP 13): <c>count</c> small probes at <c>ratePps</c>, every
/// one echoed after a fixed RTT (jitter 0) or alternating RTT ± <c>swingNs</c>, with the given drift, and
/// the matching responder report (every probe received).
/// </summary>
internal static class EchoOutputs
{
    private const long Ms = 1_000_000;

    public static UdpEchoRunnerOutput Steady(
        int count, int ratePps = 1_000, long rttNs = Ms / 20, long swingNs = 0, ScheduleDriftStats? drift = null, int lost = 0)
    {
        var interval = 1_000_000_000L / ratePps;
        var spec = new UdpEchoSpec(ratePps, 72, 1_300, 0, TimeSpan.FromSeconds(count / (double)ratePps), 0, TimeSpan.FromMilliseconds(500), ProbeSchedule.Fixed, 0, false);
        var samples = new EchoSample[count];
        for (var i = 0; i < count; i++)
        {
            var send = i * interval;
            var rtt = rttNs + (i % 2 == 0 ? swingNs : -swingNs);
            samples[i] = i < count - lost
                ? new EchoSample((uint)i, SizeClass.Small, 72, send, send + rtt, 1_000, send + (rtt / 2), EchoStatus.Received, isWarmup: false, null)
                : new EchoSample((uint)i, SizeClass.Small, 72, send, null, null, null, EchoStatus.Lost, isWarmup: false, null);
        }

        return new UdpEchoRunnerOutput(spec, samples, 0, [], TestTimes.Start, interval, drift ?? new ScheduleDriftStats(count, 0, Ms, 20_000, 40_000), 0);
    }

    public static ResponderReport Report(UdpEchoRunnerOutput output)
    {
        var received = output.Samples.Where(s => s.Status == EchoStatus.Received).ToList();
        var bitmap = new byte[ResultEncoding.BitmapLength(output.Samples.Length)];
        foreach (var sample in received)
        {
            ResultEncoding.SetReceived(bitmap, (int)sample.Seq);
        }

        return new ResponderReport(TestKind.UdpEcho, received.Count, bitmap, [.. received.Select(s => s.ResponderReceiveNs ?? 0)], 0, null, null, [], null, [], null);
    }
}
