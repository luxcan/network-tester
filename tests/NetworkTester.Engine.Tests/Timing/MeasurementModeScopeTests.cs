using System.Runtime;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Tests.Timing;

[Collection(MeasurementModeCollection.Name)]
public sealed class MeasurementModeScopeTests
{
    [Fact]
    public void Enter_OverlappingScopes_FirstSetsLastRestores()
    {
        var timing = new FakeProcessTimingPolicy();
        var awake = new FakeKeepAwake();
        var factory = new MeasurementModeScope.Factory(timing, awake);
        var before = GCSettings.LatencyMode;

        var first = factory.Enter();
        var second = factory.Enter();
        GCSettings.LatencyMode.Should().Be(GCLatencyMode.SustainedLowLatency);
        first.Dispose();
        GCSettings.LatencyMode.Should().Be(GCLatencyMode.SustainedLowLatency, "the other run still measures (G13)");
        awake.Held.Should().Be(1);
        second.Dispose();
        second.Dispose();

        GCSettings.LatencyMode.Should().Be(before);
        awake.Held.Should().Be(0);
        awake.Acquired.Should().Be(1, "keep-awake is taken once for overlapping runs");
        timing.ProcessOptOuts.Should().Be(1);
        factory.ActiveCount.Should().Be(0);
    }
}
