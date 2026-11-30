using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Domain.Tests.Latency;

public class MinuteRollupTests
{
    [Fact]
    public void Resolution_FollowsIsHourly()
    {
        var minute = new MinuteRollup(new DeviceId(Guid.NewGuid()), TestTimes.Start, 1, 1, 0, 0, 1, [], null, 0, false, null, IsHourly: false);

        minute.Resolution.Should().Be(RollupResolution.Minute);
        (minute with { IsHourly = true }).Resolution.Should().Be(RollupResolution.Hour);
    }
}
