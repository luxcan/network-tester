using System.Diagnostics;
using NetworkTester.Domain;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Verdicts;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Impairment;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Runners;

/// <summary>
/// The echo runner and responder end to end on loopback through the PRP 22 impairment proxy (seeded): correctness comes
/// from what the proxy did, never from wall-clock bounds.
/// </summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class UdpEchoLoopbackTests
{
    private static readonly TimeSpan s_twoSeconds = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_threeSeconds = TimeSpan.FromSeconds(3);

    [Fact]
    public async Task RunAsync_CleanPath_AllProbesReceivedNoLoss()
    {
        await using var echo = await EchoLoopback.StartAsync();

        var run = await echo.RunAsync(EchoLoopback.Spec(s_twoSeconds));

        var samples = run.Output.Samples;
        samples.Should().HaveCount(100, "2 s at 50 pps");
        samples.Should().AllSatisfy(s => s.Status.Should().Be(EchoStatus.Received));
        run.Report.Received.Should().Be(100);
        var latency = Analyse(run);
        latency.SmallLoss.Lost.Should().Be(0);
        latency.SmallLoss.LostForward.Should().Be(0);
        latency.NoEchoes.Should().BeFalse();
        echo.Proxy!.Stats.InternalDrops.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_ProxyDropsSeeded10PercentForward_LossMatchesAndBitmapSaysForward()
    {
        await using var echo = await EchoLoopback.StartAsync(forward: new ImpairmentProfile { DropProbability = 0.1 }, seed: 1234);

        var run = await echo.RunAsync(EchoLoopback.Spec(s_twoSeconds));

        var dropped = echo.Proxy!.Stats.ForwardDropped;
        dropped.Should().NotBeEmpty();
        var lost = run.Output.Samples.Select((s, i) => (s, i)).Where(x => x.s.Status == EchoStatus.Lost).Select(x => x.i).ToList();
        lost.Should().Equal(dropped, "exactly the probes the proxy dropped are lost");
        var raw = run.Output.ToRaw(run.Report);
        foreach (var index in dropped)
        {
            ResultEncoding.IsReceived(raw.ReceivedBitmap.Span, index).Should().BeFalse("bit i of the re-based bitmap is probe i");
        }

        var latency = Analyse(run);
        var warmupDropped = dropped.Count(i => i < 5);
        (latency.SmallLoss.LostForward + latency.LargeLoss!.LostForward).Should().Be(dropped.Count - warmupDropped, "lost A → B (M-5)");
        (latency.SmallLoss.LostReverse + latency.LargeLoss.LostReverse).Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_ProxyDropsEchoesOnly_LossIsReverse()
    {
        var dropped = new HashSet<int> { 10, 11, 12, 40, 77 };
        await using var echo = await EchoLoopback.StartAsync(reverse: new ImpairmentProfile { DropIndexes = dropped });

        var run = await echo.RunAsync(EchoLoopback.Spec(s_twoSeconds));

        run.Report.Received.Should().Be(100, "every probe reached the responder");
        var latency = Analyse(run);
        (latency.SmallLoss.LostReverse + latency.LargeLoss!.LostReverse).Should().Be(dropped.Count, "in the bitmap but no echo: lost B → A");
        (latency.SmallLoss.LostForward + latency.LargeLoss.LostForward).Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_ProxyReorders_ReceiveOrderDiffersFromSeqOrder()
    {
        await using var echo = await EchoLoopback.StartAsync(forward: new ImpairmentProfile { ReorderProbability = 0.15 }, seed: 77);
        var spec = EchoLoopback.Spec(s_twoSeconds) with { LargeEvery = 0, WarmupProbes = 0 };

        var run = await echo.RunAsync(spec);

        var swaps = echo.Proxy!.Stats.Reordered;
        swaps.Should().BeGreaterThan(0);
        run.Output.Samples.Should().AllSatisfy(s => s.ReceiveNs.Should().NotBeNull(), "raw samples keep their receive times");
        var latency = Analyse(run);
        latency.SmallLoss.Reordered.Should().Be(swaps, "each held-and-released probe arrives after a higher seq (RFC 4737)");
        latency.SmallLoss.Lost.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_ProxyDuplicates_FirstCopyWinsDuplicateCounted()
    {
        await using var echo = await EchoLoopback.StartAsync(forward: new ImpairmentProfile { DuplicateProbability = 0.2 }, seed: 5);

        var run = await echo.RunAsync(EchoLoopback.Spec(s_twoSeconds));

        var duplicated = echo.Proxy!.Stats.Duplicated;
        duplicated.Should().BeGreaterThan(0);
        run.Output.Samples.Select(s => s.Seq).Should().OnlyHaveUniqueItems("one sample per seq");
        run.Output.Duplicates.Should().HaveCount(duplicated, "every extra copy is echoed and counted, never fed into RTT");
        run.Report.Received.Should().Be(100, "the responder counts distinct seqs");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task RunAsync_ProxyDelays3500msOnFiveProbes_RecordedLateNotLost()
    {
        var delayed = new[] { 20, 30, 40, 50, 60 };
        await using var echo = await EchoLoopback.StartAsync(
            reverse: new ImpairmentProfile { DelayIndexes = delayed.ToDictionary(i => i, _ => TimeSpan.FromMilliseconds(3_500)) });
        // 3 s of sending: probe 60 (sent at 1.2 s) echoes at about 4.7 s, well inside last send + 3 s (about 6 s).
        var spec = EchoLoopback.Spec(s_threeSeconds, late: NetworkTesterDefaults.EchoLateThreshold) with { LargeEvery = 0 };
        var watch = Stopwatch.StartNew();

        var run = await echo.RunAsync(spec);

        watch.Elapsed.Should().BeGreaterThan(TimeSpan.FromSeconds(4.5), "a normal end waits the 3 s late threshold after the last send");
        foreach (var index in delayed)
        {
            var sample = run.Output.Samples[index];
            sample.ReceiveNs.Should().NotBeNull("the late echo's receive time is kept");
            sample.Status.Should().Be(EchoStatus.Late);
        }

        var latency = Analyse(run);
        latency.SmallLoss.Late.Should().Be(delayed.Length);
        latency.SmallLoss.Lost.Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task RunAsync_StopAtOneSecond_InFlightMarkedAndReturnsWithinOneSecond()
    {
        await using var echo = await EchoLoopback.StartAsync(reverse: new ImpairmentProfile { Delay = TimeSpan.FromMilliseconds(300) });
        var spec = EchoLoopback.Spec(TimeSpan.FromSeconds(30), late: NetworkTesterDefaults.EchoLateThreshold);
        var watch = Stopwatch.StartNew();

        var run = await echo.RunAsync(spec, stopAfter: TimeSpan.FromSeconds(1));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2), "Stop ends the runner within 1 s of the 1 s mark");
        run.Output.Samples.Length.Should().BeInRange(40, 60);
        run.Output.Samples.Should().Contain(s => s.Status == EchoStatus.InFlightAtStop, "echoes held 300 ms by the proxy were still out");
        run.Output.Samples.Should().NotContain(s => s.Status == EchoStatus.Lost, "nothing older than the late threshold was outstanding");
    }

    [Fact]
    public async Task RunAsync_ResponderSilent_OutputSaysUnreachable()
    {
        await using var echo = await EchoLoopback.StartAsync(forward: new ImpairmentProfile { DropProbability = 1 });

        var run = await echo.RunAsync(EchoLoopback.Spec(TimeSpan.FromSeconds(1)));

        var latency = Analyse(run);
        latency.NoEchoes.Should().BeTrue();
        latency.ReturnPathBlocked.Should().BeFalse("the responder received nothing either");
        var findings = FindingsEngine.Evaluate(FindingsFor(latency, dataPort: 47201));
        findings.Should().Contain(f => f.Text == "Responder unreachable on UDP 47201 (firewall?).");
        findings.Should().NotContain(f => f.Text.Contains("100", StringComparison.Ordinal), "never \"100 % loss\" (M-5)");
    }

    [Fact]
    public async Task RunAsync_ReturnPathBlocked_StatedInsteadOfUnreachable()
    {
        await using var echo = await EchoLoopback.StartAsync(reverse: new ImpairmentProfile { DropProbability = 1 });

        var run = await echo.RunAsync(EchoLoopback.Spec(TimeSpan.FromSeconds(1)));

        var latency = Analyse(run);
        latency.NoEchoes.Should().BeTrue();
        latency.ReturnPathBlocked.Should().BeTrue("the bitmap shows every probe arrived");
    }

    [Fact]
    public async Task RunAsync_EveryTenthProbe_IsLargeWithLargeFlag()
    {
        await using var echo = await EchoLoopback.StartAsync(capture: true);

        var run = await echo.RunAsync(EchoLoopback.Spec(s_twoSeconds));

        var probes = echo.Proxy!.Captured.Where(d => d.Direction == ImpairmentDirection.Forward).OrderBy(d => d.Index).ToList();
        probes.Should().HaveCount(100);
        foreach (var probe in probes)
        {
            var large = probe.Index % 10 == 9;
            probe.Bytes.Length.Should().Be(large ? 1_300 : 72);
            ProbeCodec.TryRead(probe.Bytes, out var header).Should().BeTrue();
            header.Flags.HasFlag(ProbeFlags.Large).Should().Be(large);
        }

        run.Output.Samples.Where(s => s.SizeClass == SizeClass.Large).Should().HaveCount(10);
    }

    [Theory]
    [InlineData(System.Net.Sockets.AddressFamily.InterNetwork, 1_472)]
    [InlineData(System.Net.Sockets.AddressFamily.InterNetworkV6, 1_452)]
    public void RunAsync_LargeSizeOnIPv6_ClampedTo1452(System.Net.Sockets.AddressFamily family, int expected)
    {
        var spec = EchoLoopback.Spec(s_twoSeconds) with { LargePayloadBytes = 1_500 };

        Engine.Runners.UdpEcho.UdpEchoRunner.LargeProbeBytes(spec, family).Should().Be(expected);
        Engine.Runners.UdpEcho.UdpEchoRunner.LargeProbeBytes(EchoLoopback.Spec(s_twoSeconds), family).Should().Be(1_300);
    }

    [Fact]
    public async Task RunAsync_FirstFiveProbes_FlaggedWarmup()
    {
        await using var echo = await EchoLoopback.StartAsync(capture: true);

        var run = await echo.RunAsync(EchoLoopback.Spec(TimeSpan.FromSeconds(1)));

        run.Output.Samples.Select(s => s.IsWarmup).Should().Equal(Enumerable.Range(0, 50).Select(i => i < 5));
        var flags = echo.Proxy!.Captured.Where(d => d.Direction == ImpairmentDirection.Forward).OrderBy(d => d.Index)
            .Select(d => ProbeCodec.TryRead(d.Bytes, out var h) && h.Flags.HasFlag(ProbeFlags.Warmup)).ToList();
        flags.Should().Equal(Enumerable.Range(0, 50).Select(i => i < 5));
    }

    [Fact]
    public async Task RunAsync_Padding_DiffersBetweenProbes()
    {
        await using var echo = await EchoLoopback.StartAsync(capture: true);

        await echo.RunAsync(EchoLoopback.Spec(s_twoSeconds) with { SmallPayloadBytes = 172, LargeEvery = 0 });

        var paddings = echo.Proxy!.Captured.Where(d => d.Direction == ImpairmentDirection.Forward).Take(100)
            .Select(d => Convert.ToHexString(d.Bytes, ProbeCodec.OffsetPadding, d.Bytes.Length - ProbeCodec.OffsetPadding)).ToList();
        paddings.Should().HaveCount(100).And.OnlyHaveUniqueItems("fresh random padding per probe (review M1)");
        paddings.Should().NotContain(p => p.All(c => c == '0'));
    }

    [Fact]
    public async Task RunAsync_EchoWithTamperedTurnaround_DroppedAsBadMac()
    {
        var tampered = new HashSet<int> { 7, 8, 30, 31, 32 };
        await using var echo = await EchoLoopback.StartAsync(reverse: new ImpairmentProfile
        {
            Mutate = (index, bytes) =>
            {
                if (tampered.Contains(index))
                {
                    bytes[ProbeCodec.OffsetTurnaroundNs + 3] ^= 0x40;
                }

                return bytes;
            },
        });

        var run = await echo.RunAsync(EchoLoopback.Spec(s_twoSeconds));

        run.Output.BadMacs.Should().Be(tampered.Count, "a changed turnaround fails the echo MAC (droppedBadMac)");
        foreach (var index in tampered)
        {
            run.Output.Samples[index].ReceiveNs.Should().BeNull("a failing echo is never recorded");
        }
    }

    [Fact]
    public async Task RunAsync_ProgressOncePerSecond_EchoSecondsAndBatchesCoverEveryProbe()
    {
        await using var echo = await EchoLoopback.StartAsync();

        var run = await echo.RunAsync(EchoLoopback.Spec(TimeSpan.FromSeconds(3)));

        var seconds = run.Progress.Samples.OfType<RunSample.EchoSecond>().ToList();
        seconds.Select(s => s.Interval.Second).Should().Equal(0, 1, 2);
        seconds.Sum(s => s.Interval.Sent).Should().Be(145, "150 sent, the 5 warm-up probes are left out of the per-second counts (M-11)");
        var batched = run.Progress.Samples.OfType<RunSample.EchoBatch>().SelectMany(b => b.Samples).ToList();
        batched.Select(s => s.Seq).Should().Equal(run.Output.Samples.Select(s => s.Seq), "every probe reaches the stored chunks once, in order");
        run.ResponderSession.Progress.Should().NotBeEmpty("the responder sends Progress once a second");
    }

    private static LatencySummary Analyse(EchoLoopback.EchoRun run) =>
        run.Output.ApplyTo(EmptySummary(), run.Report).Latency ?? throw new InvalidOperationException("No latency summary.");

    private static RunSummary EmptySummary() => RunSummary.Empty;

    private static FindingsInput FindingsFor(LatencySummary latency, int dataPort) => new()
    {
        Profile = ProfileKind.QuickCheck,
        LocalName = "HQ",
        PeerName = "Branch-02",
        Summary = EmptySummary() with { Latency = latency },
        Badges = Array.Empty<TrustBadge>(),
        MeasuringSpans = [],
        CompletedPhases = [PhaseKind.Latency],
        Outcome = RunOutcome.Completed,
        Thresholds = CallsThresholds.Provisional,
        DataPort = dataPort,
        TimeZone = TimeZoneInfo.Utc,
        IsFinal = true,
    };
}
