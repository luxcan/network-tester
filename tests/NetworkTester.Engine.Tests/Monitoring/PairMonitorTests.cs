using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Monitoring;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Monitoring;

/// <summary>One pair's monitor with a scripted link, a scripted runner and fake time (PRP 14 § 6: pure parts, fakes).</summary>
public sealed class PairMonitorTests
{
    private static readonly DeviceId s_peer = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    [Fact]
    public async Task PairMonitor_Segments_RequestedAheadAndStartedOnTheBoundary()
    {
        await using var rig = await Rig.StartAsync(firstStart: TimeSpan.FromSeconds(10), segment: TimeSpan.FromSeconds(40));
        var first = await rig.WaitForRequestAsync(1);

        first.Request.Profile.Should().Be(ProfileKind.Monitoring);
        first.Request.RunStartedUtc.Should().Be(TestTimes.Start.AddSeconds(10));
        var spec = (UdpEchoSpec)first.Request.Spec;
        spec.RatePps.Should().Be(10);
        spec.Duration.Should().Be(TimeSpan.FromSeconds(40));
        spec.WarmupProbes.Should().Be(NetworkTesterDefaults.EchoWarmupProbes);

        await rig.AdvanceToAsync(TestTimes.Start.AddSeconds(9));
        await Eventually(() => rig.Link.Sent.Any(f => f.Type == MessageTypes.Start && f.Segment == first.Segment), "Start goes 1 s before the boundary");
        rig.Specs.Should().BeEmpty("the echo itself starts on the boundary");
        await rig.AdvanceToAsync(TestTimes.Start.AddSeconds(10));
        await Eventually(() => !rig.Specs.IsEmpty, "the first segment's echo starts");

        await rig.AdvanceToAsync(TestTimes.Start.AddSeconds(35));
        var second = await rig.WaitForRequestAsync(2);
        second.Request.RunStartedUtc.Should().Be(TestTimes.Start.AddSeconds(50), "segment n + 1 starts where n ends, requested 15 s ahead");
        ((UdpEchoSpec)second.Request.Spec).WarmupProbes.Should().Be(0);
        rig.Monitor.LastGrant!.RatePps.Should().Be(10);
    }

    [Fact]
    public async Task PairMonitor_PeerRefuses_EndsWithItsReason()
    {
        await using var rig = await Rig.StartAsync(refuse: (TestRejectReason.Disabled, "Branch-02 has turned monitoring off for this pair"));

        await AsyncAssert.CompletesAsync(rig.Monitor.Completion);

        rig.Monitor.Refusal.Should().Be("Branch-02 has turned monitoring off for this pair");
        rig.Specs.Should().BeEmpty("no segment runs");
    }

    [Fact]
    public async Task MonitoringService_RawGateClosed_RollupsContinueChunksStop()
    {
        await using var rig = await Rig.StartAsync();
        rig.Gate.KeepRawSamples = false;
        var segment = rig.Monitor.StartSegmentForTest();

        rig.Monitor.OnBatch(segment, TestTimes.Start, 0, MonitoringSamples.Run(600, 10));
        rig.Monitor.Tick(TestTimes.Start.AddMinutes(1).AddSeconds(15));
        await Eventually(() => rig.Minutes.Count == 1, "the minute is written while raw samples are paused");
        rig.Gate.KeepRawSamples = true;
        rig.Monitor.OnBatch(segment, TestTimes.Start, 0, MonitoringSamples.Run(600, 10, fromNs: 60 * MonitoringSamples.NsPerSecond, firstSeq: 2_000));
        await rig.Monitor.StopAsync("monitoring turned off");

        rig.Runs.Chunks.Should().ContainSingle("only the second minute's raw samples were kept").Which.Count.Should().Be(600);
        var chunk = rig.Runs.Chunks[0];
        chunk.RunId.Should().Be(MonitoringPseudoRun.IdFor(s_peer), "raw samples hang on the pair's pseudo-run (G8)");
        chunk.ChunkIndex.Should().Be(MonitoringPseudoRun.HourlyChunkIndex(TestTimes.Start), "chunk index = hours since the epoch");
        (await rig.Rollups.ListAsync(s_peer, TestTimes.Start, TestTimes.Start.AddHours(1), CancellationToken.None)).Should().HaveCount(2);
    }

    [Fact]
    public async Task MonitoringService_ThroughputOnPair_TagsMinutesUnderLoad()
    {
        await using var rig = await Rig.StartAsync();
        var segment = rig.Monitor.StartSegmentForTest();

        rig.Monitor.MarkUnderLoad(TestTimes.Start.AddSeconds(65));
        rig.Monitor.EndUnderLoad(TestTimes.Start.AddSeconds(100));
        rig.Monitor.OnBatch(segment, TestTimes.Start, 0, MonitoringSamples.Run(1_800, 10));
        rig.Monitor.Tick(TestTimes.Start.AddMinutes(3).AddSeconds(15));
        await Eventually(() => rig.Minutes.Count == 3, "three minutes written");

        rig.Minutes.OrderBy(m => m.MinuteUtc).Select(m => m.UnderLoad).Should().Equal(false, true, false);
    }

    [Fact]
    public async Task MonitoringService_PeerUnreachableWithoutBye_OutageNotAppClosed()
    {
        await using var rig = await Rig.StartAsync();
        var segment = rig.Monitor.StartSegmentForTest();

        // The path dies at 20 s and comes back at 40 s; the peer link never said Bye.
        rig.Monitor.OnBatch(segment, TestTimes.Start, 0, MonitoringSamples.Run(600, 10, lost: i => i is >= 200 and < 400));
        await Eventually(() => rig.GapList().Any(g => g.EndUtc is not null), "the outage closes at the first answered probe");

        var gap = rig.GapList().Should().ContainSingle().Subject;
        gap.Kind.Should().Be(GapKind.Outage, "lost probes without a Bye are an outage, never 'app closed'");
        gap.StartUtc.Should().Be(TestTimes.Start.AddSeconds(20));
        gap.EndUtc.Should().Be(TestTimes.Start.AddSeconds(40));
        gap.PeerId.Should().Be(s_peer);
    }

    [Fact]
    public async Task PairMonitor_ResponderChunks_SplitTheMinuteByDirection()
    {
        await using var rig = await Rig.StartAsync();
        var segment = rig.Monitor.StartSegmentForTest();
        rig.Monitor.OnBatch(segment, TestTimes.Start, 0, MonitoringSamples.Run(600, 10, lost: i => i is 1 or 2 or 3 or 500));

        // Chunk 0 of the segment: everything arrived but seqs 1,001-1,003.
        var bitmap = new byte[ResultEncoding.BitmapLength(600)];
        for (var i = 0; i < 600; i++)
        {
            if (i is not (1 or 2 or 3))
            {
                ResultEncoding.SetReceived(bitmap, i);
            }
        }

        rig.Monitor.OnResponderChunk(segment, new ResultBody(TestKind.UdpEcho, new ResultResponderDto(597, bitmap, [], 1_000), [], Chunk: 0, Last: false), TestTimes.Start);
        rig.Monitor.Tick(TestTimes.Start.AddMinutes(1).AddSeconds(4));
        await Eventually(() => rig.Minutes.Count == 1, "the minute is placed as soon as its chunk is in");

        rig.Minutes.Single().LostForward.Should().Be(3);
        rig.Minutes.Single().LostReverse.Should().Be(1);
    }

    private static async Task Eventually(Func<bool> condition, string because)
    {
        var until = DateTime.UtcNow + AsyncAssert.DefaultTimeout;
        while (!condition())
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException("Not reached: " + because);
            }

            await Task.Delay(10);
        }
    }

    private sealed class Rig : IAsyncDisposable
    {
        private Rig(FakeTimeProvider time, FakeMonitoringLink link)
        {
            Time = time;
            Link = link;
            Runs = new InMemoryRunStore(Gate);
            Recorder = new GapRecorder(Gaps, NullLogger.Instance);
            var context = new PairMonitorContext(
                link, RunAsync, new FakeClock(time), time, Rollups, Runs, Gate, Recorder, new LiveLinkBoard(), NullLogger.Instance);
            Context = context;
        }

        public FakeTimeProvider Time { get; }

        public FakeMonitoringLink Link { get; }

        public InMemoryRawSampleGate Gate { get; } = new();

        public InMemoryRunStore Runs { get; }

        public InMemoryRollupStore Rollups { get; } = new();

        public InMemoryGapStore Gaps { get; } = new();

        public GapRecorder Recorder { get; }

        public PairMonitorContext Context { get; private set; }

        public PairMonitor Monitor { get; private set; } = null!;

        public ConcurrentQueue<UdpEchoSpec> Specs { get; } = new();

        public ConcurrentBag<MinuteRollup> Minutes { get; } = [];

        public static Task<Rig> StartAsync(TimeSpan? firstStart = null, TimeSpan? segment = null, (TestRejectReason, string)? refuse = null)
        {
            var rig = new Rig(TestTimes.NewFakeTime(), new FakeMonitoringLink { Refuse = refuse });
            rig.Context = rig.Context with { FirstStartDelay = firstStart ?? TimeSpan.FromHours(10), SegmentLength = segment };
            rig.Monitor = new PairMonitor(rig.Context, s_peer, "HQ", "Branch-02", 10, rollup =>
            {
                rig.Minutes.Add(rollup);
                return Task.CompletedTask;
            });
            rig.Monitor.Start();
            return Task.FromResult(rig);
        }

        public IReadOnlyList<Gap> GapList() =>
            Gaps.ListAsync(s_peer, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None).GetAwaiter().GetResult();

        public async Task<(RunId Segment, TestRequestBody Request)> WaitForRequestAsync(int count)
        {
            await Eventually(() => Link.Requests.Count >= count, $"request {count}");
            return Link.Requests.ElementAt(count - 1);
        }

        /// <summary>Moves fake time on in 1 s steps, giving the monitor's continuations a moment after each.</summary>
        public async Task AdvanceToAsync(DateTimeOffset target)
        {
            while (Time.GetUtcNow() < target)
            {
                var step = target - Time.GetUtcNow();
                Time.Advance(step < TimeSpan.FromSeconds(1) ? step : TimeSpan.FromSeconds(1));
                await Task.Delay(20);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await Monitor.DisposeAsync();
            Recorder.Dispose();
        }

        private async Task<TestRunnerOutput> RunAsync(UdpEchoSpec spec, ITestSession session, IProgress<RunSample> progress, CancellationToken ct)
        {
            Specs.Enqueue(spec);
            await Task.Delay(spec.Duration, Time, ct);
            return new Output();
        }

        private sealed record Output : TestRunnerOutput
        {
            public override TestKind Kind => TestKind.UdpEcho;

            public override RunSummary ApplyTo(RunSummary summary, ResponderReport? peer) => summary;
        }
    }
}
