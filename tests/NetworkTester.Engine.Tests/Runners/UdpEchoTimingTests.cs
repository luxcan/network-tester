using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Timing;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.Runners;

[Collection(MeasurementModeCollection.Name)]
public sealed class UdpEchoTimingTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Timing")]
    public async Task RunAsync_RealWaiter50Pps10s_DriftBelowOnePercent()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);

        var run = await echo.RunAsync(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));

        var drift = run.Output.Drift;
        output.WriteLine($"sent {drift.Sent}, late {drift.LateCount}, p99 {drift.P99DriftNs / 1_000} µs, max {drift.MaxDriftNs / 1_000} µs");
        drift.Sent.Should().Be(500);
        ((double)drift.LateCount / drift.Sent).Should().BeLessThan(0.01, "the pacer keeps 50 pps within max(2 ms, 1 ms) of every slot (M-16)");
    }
}
