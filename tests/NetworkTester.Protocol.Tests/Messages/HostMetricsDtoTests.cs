using System.Text.Json.Nodes;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Protocol.Tests.Support;

namespace NetworkTester.Protocol.Tests.Messages;

/// <summary><c>HostMetricsDto</c> mirrors <c>HostMetricsSample</c> (P-4.1); PRP 13 adds <c>pacingCpuPct</c>, optional on the wire.</summary>
public sealed class HostMetricsDtoTests
{
    [Fact]
    public void HostMetricsDto_MirrorsHostMetricsSample_TypeForType()
    {
        var dto = typeof(HostMetricsDto).GetConstructors().Single().GetParameters().Select(p => (p.Name, p.ParameterType)).ToList();
        var sample = typeof(HostMetricsSample).GetConstructors().Single().GetParameters().Select(p => (p.Name, p.ParameterType)).ToList();

        dto.Should().Equal(sample);
    }

    [Fact]
    public void Progress_PacingNull_OmittedAndReadBackAsNull()
    {
        var progress = (ProgressBody)GoldenFrames.Named("Progress").Body;
        var withoutPacing = progress with { Host = progress.Host! with { PacingCpuPct = null } };
        var envelope = MessageSerializer.Wrap(MessageTypes.Progress, withoutPacing, null, 1);

        FrameBytes.BodyText(envelope).Should().NotContain("pacingCpuPct", "an older peer reads the frame as before");
        MessageSerializer.Unwrap<ProgressBody>(envelope).Host!.PacingCpuPct.Should().BeNull("absent means unknown, never 0");
    }

    [Fact]
    public void Progress_PacingSet_RoundTrips()
    {
        var progress = (ProgressBody)GoldenFrames.Named("Progress").Body;
        var envelope = MessageSerializer.Wrap(MessageTypes.Progress, progress with { Host = progress.Host! with { PacingCpuPct = 96.5 } }, null, 1);

        FrameBytes.BodyText(envelope).Should().Contain("\"pacingCpuPct\":96.5");
        MessageSerializer.Unwrap<ProgressBody>(envelope).Host!.PacingCpuPct.Should().Be(96.5);
    }

    [Fact]
    public void Progress_FromOlderPeerWithoutPacing_Reads()
    {
        var envelope = FrameBytes.WithBody(
            MessageSerializer.Wrap(MessageTypes.Progress, (ProgressBody)GoldenFrames.Named("Progress").Body, null, 1),
            body => ((JsonObject)body["host"]!).Remove("pacingCpuPct"));

        MessageSerializer.Unwrap<ProgressBody>(envelope).Host!.PacingCpuPct.Should().BeNull();
    }
}
