using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Samples;
using NetworkTester.Engine.Clock;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Tests.Clock;

public sealed class ClockOffsetSampleBuilderTests
{
    private const long Second = 1_000_000_000;
    private const long Wall = 1_772_442_000_000_000_000;

    [Fact]
    public void ClockOffsetSampleBuilder_NearestAnchorsPerSide_ConvertsToWall()
    {
        // The local clock's wall runs 1 ms ahead of its monotonic clock per anchor second (anchors every second); the
        // peer's anchors put its monotonic 0 at wall + 40 ms, and a later anchor shows its crystal 100 µs fast.
        ClockAnchorDto[] local = [new(Wall, 0), new(Wall + Second + 1_000_000, Second), new(Wall + (2 * Second) + 2_000_000, 2 * Second)];
        ClockAnchorDto[] peer = [new(Wall + 40_000_000, 500_000_000), new(Wall + 40_000_000 + Second + 100_000, Second + 500_000_000)];
        var sample = new EchoSample(1, SizeClass.Small, 72, 1_900_000_000, 1_920_000_000, 50_000, 1_410_000_000, EchoStatus.Received, isWarmup: false, null);

        var built = ClockOffsetSampleBuilder.Build([sample], local, peer).Should().ContainSingle().Subject;

        // Send 1.9 s is nearest the 2 s local anchor; the peer's receive at 1.41 s is nearest its 1.5 s anchor.
        built.Should().Be(new ClockOffsetSample(
            Wall + (2 * Second) + 2_000_000 - 100_000_000,
            Wall + 40_000_000 + Second + 100_000 - 90_000_000,
            Wall + 40_000_000 + Second + 100_000 - 90_000_000 + 50_000,
            Wall + (2 * Second) + 2_000_000 - 80_000_000));
    }

    [Fact]
    public void ClockOffsetSampleBuilder_NoPeerAnchor_NoSamples()
    {
        var sample = new EchoSample(1, SizeClass.Small, 72, 100, 200, 10, 150, EchoStatus.Received, isWarmup: false, null);

        ClockOffsetSampleBuilder.Build([sample], [new ClockAnchorDto(Wall, 0)], []).Should().BeEmpty();
    }

    [Fact]
    public void ClockOffsetSampleBuilder_SkipsWarmupLargeLostAndUntimedProbes()
    {
        EchoSample[] samples =
        [
            new(1, SizeClass.Small, 72, 100, 200, 10, 150, EchoStatus.Received, isWarmup: true, null),
            new(2, SizeClass.Large, 1300, 100, 200, 10, 150, EchoStatus.Received, isWarmup: false, null),
            new(3, SizeClass.Small, 72, 100, null, null, 150, EchoStatus.Lost, isWarmup: false, null),
            new(4, SizeClass.Small, 72, 100, 200, 10, null, EchoStatus.Received, isWarmup: false, null),
            new(5, SizeClass.Small, 72, 100, 200, 10, 150, EchoStatus.Received, isWarmup: false, null),
        ];

        ClockOffsetSampleBuilder.Build(samples, [new ClockAnchorDto(Wall, 0)], [new ClockAnchorDto(Wall, 0)]).Should().ContainSingle();
    }
}
