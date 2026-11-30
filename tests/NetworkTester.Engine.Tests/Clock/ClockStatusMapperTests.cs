using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Clock;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Clock;

public sealed class ClockStatusMapperTests
{
    [Fact]
    public void ClockStatusMapper_RoundTripsThroughDto()
    {
        var own = new SntpMeasurement("Branch-02", 0.3, 0.5, TestTimes.Start);
        var status = new ClockStatus(ClockStatusKind.Synced, 0.5, null) { OwnCheck = own };

        var dto = ClockStatusMapper.ToDto(status);
        var back = ClockStatusMapper.FromDto(dto, "Branch-02");

        dto.Should().Be(new ClockStatusDto(ClockStatusKind.Synced, 0.5, null, 0.3, 0.5, TestTimes.Start));
        back.Should().Be(status);
    }

    [Fact]
    public void ClockStatusMapper_ReasonAndKind_Travel()
    {
        var status = new ClockStatus(ClockStatusKind.OutOfSync, null, "Windows has no time source for this clock.");

        ClockStatusMapper.FromDto(ClockStatusMapper.ToDto(status), "HQ").Should().Be(status);
    }

    [Theory]
    [InlineData(0.3, -0.5)]
    [InlineData(double.NaN, 0.5)]
    [InlineData(90_000_000.0, 0.5)]
    public void ClockStatusMapper_HostileOwnCheck_LeftOut(double offset, double bound)
    {
        var dto = new ClockStatusDto(ClockStatusKind.Synced, 0.5, null, offset, bound, TestTimes.Start);

        ClockStatusMapper.OwnCheckOf(dto, "Branch-02").Should().BeNull();
        ClockStatusMapper.FromDto(dto, "Branch-02").OwnCheck.Should().BeNull();
    }

    [Fact]
    public void ClockStatusMapper_IncompleteOwnCheck_LeftOut()
    {
        ClockStatusMapper.OwnCheckOf(new ClockStatusDto(ClockStatusKind.Synced, 0.5, null, 0.3, null, TestTimes.Start), "Branch-02").Should().BeNull();
        ClockStatusMapper.OwnCheckOf(new ClockStatusDto(ClockStatusKind.Synced, 0.5, null, 0.3, 0.5, null), "Branch-02").Should().BeNull();
        ClockStatusMapper.FromDto(null, "Branch-02").Should().Be(ClockStatus.Unknown);
    }

    [Fact]
    public void ClockStatusMapper_NegativeBound_Dropped()
    {
        ClockStatusMapper.FromDto(new ClockStatusDto(ClockStatusKind.Synced, -1), "Branch-02").BoundMs.Should().BeNull();
    }
}
