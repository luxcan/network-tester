using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.HostMetrics;

public sealed class HostMetricsSamplerTests
{
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Start_FakeSource_SamplesOncePerSecondUntilDisposed()
    {
        var harness = new Harness();
        var sampling = harness.Start();
        await harness.WaitDescribedAsync();

        for (var second = 1; second <= 5; second++)
        {
            harness.Clock.Time.Advance(TimeSpan.FromSeconds(1));
            await harness.WaitForAsync(second);
        }

        await sampling.DisposeAsync();
        harness.Clock.Time.Advance(TimeSpan.FromSeconds(3));
        await Task.Delay(100);

        harness.Samples.Should().HaveCount(5, "one sample a second for five seconds, none after Dispose");
        harness.Source.Described.Should().Equal(IPAddress.Parse("10.20.0.5"));
        harness.Source.Samples.Should().Be(6, "one priming read, then one a second");
    }

    [Fact]
    public async Task Start_DescribeOutlastsATick_FirstTickAfterPrimingSkipped()
    {
        var harness = new Harness();
        harness.Source.OnDescribe = () => harness.Clock.Time.Advance(TimeSpan.FromSeconds(1.2));
        await using var sampling = harness.Start();
        await harness.WaitDescribedAsync();
        await Task.Delay(100);

        harness.Samples.Should().BeEmpty("G11: the tick that fell due during the WMI read would divide by a few ms");

        harness.Clock.Time.Advance(TimeSpan.FromSeconds(1));
        await harness.WaitForAsync(1);
        harness.Source.Samples.Should().Be(2, "the priming read, then the first full second");
    }

    [Fact]
    public async Task OtherTraffic_InterfaceMinusTestBytes_NeverNegative()
    {
        var harness = new Harness();
        harness.Source.CardBytesPerSecond = 1_000;
        await using var sampling = harness.Start();
        await harness.WaitDescribedAsync();

        harness.Traffic.AddOut(5_000);
        harness.Clock.Time.Advance(TimeSpan.FromSeconds(1));
        await harness.WaitForAsync(1);

        harness.Samples.Single().OtherTrafficBps.Should().Be(0, "test bytes above the card's are floored at 0");
    }

    [Fact]
    public async Task ClockText_CopiedFromClockStatusEachSecond()
    {
        var harness = new Harness();
        harness.CurrentClock = new ClockStatus(ClockStatusKind.Synced, 0.8, null);
        await using var sampling = harness.Start();
        await harness.WaitDescribedAsync();

        harness.Clock.Time.Advance(TimeSpan.FromSeconds(1));
        await harness.WaitForAsync(1);
        harness.CurrentClock = ClockStatus.Unknown;
        harness.Clock.Time.Advance(TimeSpan.FromSeconds(1));
        await harness.WaitForAsync(2);

        harness.Samples.Select(s => s.ClockText).Should().Equal(new ClockStatus(ClockStatusKind.Synced, 0.8, null).DisplayText, ClockStatus.Unknown.DisplayText);
    }

    [Fact]
    public async Task Sample_PacingAndLock_FilledBySampler()
    {
        var harness = new Harness();
        harness.Source.Locked = true;
        await using var sampling = harness.Start();
        await harness.WaitDescribedAsync();

        harness.Clock.Time.Advance(TimeSpan.FromSeconds(1));
        await harness.WaitForAsync(1);

        harness.Samples.Single().PacingCpuPct.Should().Be(0, "no pacing thread reported");
        harness.Interactive.WasMinimisedOrLockedSince(0, out _, out var locked).Should().BeTrue();
        locked.Should().BeTrue();
    }

    private sealed class Harness
    {
        public Harness()
        {
            Clock = new FakeClock();
            Source = new FakeHostMetricsSource(Clock.Time);
            Interactive = new InteractiveStateTracker(Clock);
            Sampler = new HostMetricsSampler(
                Source, new PacingCpuMeter(new FixedThreadCpuTime(), Clock), Interactive, Clock.Time, Clock, NullLogger<HostMetricsSampler>.Instance);
        }

        public FakeClock Clock { get; }

        public FakeHostMetricsSource Source { get; }

        public InteractiveStateTracker Interactive { get; }

        public HostMetricsSampler Sampler { get; }

        public TestTrafficMeter Traffic { get; } = new();

        public ConcurrentQueue<HostMetricsSample> Samples { get; } = new();

        public ClockStatus CurrentClock { get; set; } = ClockStatus.Unknown;

        public IAsyncDisposable Start() =>
            Sampler.Start(RunId.New(), IPAddress.Parse("10.20.0.5"), Traffic, () => CurrentClock, Samples.Enqueue);

        /// <summary>The loop has described the route and primed its deltas, so a tick from now on is sampled.</summary>
        public Task WaitDescribedAsync() => AsyncAssert.CompletesAsync(Until(() => Source.Samples >= 1), s_wait);

        public Task WaitForAsync(int count) => AsyncAssert.CompletesAsync(Until(() => Samples.Count >= count), s_wait);

        private static async Task Until(Func<bool> condition)
        {
            while (!condition())
            {
                await Task.Delay(5);
            }
        }
    }

    private sealed class FixedThreadCpuTime : IThreadCpuTime
    {
        public long CurrentThreadCpuNs() => 0;
    }
}
