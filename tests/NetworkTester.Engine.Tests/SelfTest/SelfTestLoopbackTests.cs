using NetworkTester.Domain.Activity;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Engine.Tests.Timing;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.SelfTest;

/// <summary>The real echo and throughput runners against this engine's own responders on 127.0.0.1 (M-21, about 16 s).</summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class SelfTestLoopbackTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Timing")]
    public async Task RunAsync_RealRunners_CompletesWithPositiveThroughputAndPps()
    {
        var options = new LoopbackOptions { Runners = [], Responders = [] };
        await using var engine = await LoopbackEngine.CreateAsync("HQ", options, new Dictionary<string, string>());
        await engine.StartAsync();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = await engine.SelfTest.RunAsync("a.lee", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(40));
        output.WriteLine($"{watch.Elapsed.TotalSeconds:F1} s: {result}");

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(25), "10 s of echo, 1 + 5 s of TCP and the settling in between");
        result.Should().NotBeNull();
        result!.Target.Should().Be("127.0.0.1");
        result.FloorMs.Should().BeGreaterThan(0);
        result.LoopbackRttP99Ms.Should().BeGreaterThan(0);
        result.MaxTcpMbps.Should().BeGreaterThan(0);
        result.UdpPpsAchieved.Should().BeGreaterThan(900);
        engine.Settings.Values.Should().ContainKey(SettingKeys.SelfTestLastJson);
        engine.Activity.Entries.Should().ContainSingle(e => e.Kind == ActivityKind.SelfTest);
        engine.Sessions.Count.Should().Be(0);
        engine.Lease.Holder.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task EngineStart_NoPreviousResult_SelfTestRunsByItselfAfterTheSettleDelay()
    {
        var options = new LoopbackOptions { SelfTestSettleDelay = TimeSpan.FromMilliseconds(200) };
        await using var engine = await LoopbackEngine.CreateAsync("HQ", options, new Dictionary<string, string>());

        await engine.StartAsync();
        var row = await engine.Activity.WaitForAsync(e => e.Kind == ActivityKind.SelfTest).WaitAsync(TimeSpan.FromSeconds(40));

        row.StartedByText.Should().Be("Network Tester");
        engine.Settings.Values.Should().ContainKeys(SettingKeys.SelfTestLastJson, SettingKeys.SelfTestLastAppVersion, SettingKeys.SelfTestLastOsBuild);
        engine.SelfTest.Last.Should().NotBeNull();
    }
}
