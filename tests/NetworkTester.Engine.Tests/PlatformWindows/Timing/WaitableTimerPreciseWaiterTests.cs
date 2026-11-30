using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Timing;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.PlatformWindows.Timing;

[Collection(MeasurementModeCollection.Name)]
public sealed class WaitableTimerPreciseWaiterTests(ITestOutputHelper output)
{
    private const long Ms = 1_000_000;

    [Fact]
    [Trait("Category", "Timing")]
    public void WaitUntil_1000WaitsAt20ms_P99ErrorBelowOneMillisecond()
    {
        var clock = new TimeProviderMonotonicClock(TimeProvider.System);
        var factory = new WaitableTimerPreciseWaiterFactory(clock, NullLogger<WaitableTimerPreciseWaiterFactory>.Instance);
        var errors = new long[1_000];
        var thread = new Thread(() =>
        {
            using var waiter = factory.Create(Ms);
            var target = clock.NowNs() + (20 * Ms);
            for (var i = 0; i < errors.Length; i++)
            {
                waiter.WaitUntil(target, CancellationToken.None);
                errors[i] = clock.NowNs() - target;
                target += 20 * Ms;
            }
        })
        { Priority = ThreadPriority.Highest, IsBackground = true, Name = "waiter-test" };

        thread.Start();
        thread.Join();

        Array.Sort(errors);
        var p99 = errors[989];
        output.WriteLine($"high resolution {factory.HighResolution}; error p50 {errors[499] / 1_000} µs, p99 {p99 / 1_000} µs, max {errors[^1] / 1_000} µs");
        errors[0].Should().BeGreaterThanOrEqualTo(0, "the waiter never returns before its target");
        p99.Should().BeLessThan(Ms, "the Spike measured ≤ 0.13 ms p99 at 50 pps with a 1 ms spin (generous bound, PRP 22)");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public void WaitUntil_Cancelled_ReturnsWithin60ms()
    {
        var clock = new TimeProviderMonotonicClock(TimeProvider.System);
        var factory = new WaitableTimerPreciseWaiterFactory(clock, NullLogger<WaitableTimerPreciseWaiterFactory>.Instance);
        using var cancel = new CancellationTokenSource();
        var returned = TimeSpan.Zero;
        var thread = new Thread(() =>
        {
            using var waiter = factory.Create(Ms);
            var watch = Stopwatch.StartNew();
            waiter.WaitUntil(clock.NowNs() + (10_000 * Ms), cancel.Token);
            returned = watch.Elapsed;
        })
        { IsBackground = true, Name = "waiter-cancel-test" };

        thread.Start();
        Thread.Sleep(100);
        cancel.Cancel();
        thread.Join(TimeSpan.FromSeconds(5)).Should().BeTrue();

        returned.Should().BeLessThan(TimeSpan.FromMilliseconds(100 + 60 + 40), "a timer wait is at most 50 ms, so the token is noticed within that (+40 ms slack)");
    }

    [Fact]
    public void HighResolution_ThisBuild_IsAvailable()
    {
        var factory = new WaitableTimerPreciseWaiterFactory(new TimeProviderMonotonicClock(TimeProvider.System), NullLogger<WaitableTimerPreciseWaiterFactory>.Instance);

        factory.HighResolution.Should().BeTrue("Windows 10 1803+ has CREATE_WAITABLE_TIMER_HIGH_RESOLUTION (G10)");
    }
}
