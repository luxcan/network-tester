using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Profiles;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Domain.Tests.Findings;

public class CoverageLineTests
{
    [Fact]
    public void QuickCheck_ResultLine_WordForWord()
    {
        CoverageLine.ResultLine(ProfileKind.QuickCheck, 47201, TimeSpan.FromSeconds(30), TestTimes.Start, TimeZoneInfo.Utc)
            .Should().Be("Idle link, 72 B and 1,300 B best-effort packets (DSCP 0, UDP 47201), 30 s at 09:12. "
                + "Not tested: load (run Commission link), QoS classes, other times of day (see monitoring).");
    }

    [Fact]
    public void Commission_LeavesOutLoad()
    {
        CoverageLine.ResultLine(ProfileKind.CommissionLink, 47201, TimeSpan.FromMinutes(1), TestTimes.Start, TimeZoneInfo.Utc)
            .Should().Be("Idle link, 72 B and 1,300 B best-effort packets (DSCP 0, UDP 47201), 1 min at 09:12. "
                + "Not tested: QoS classes, other times of day (see monitoring).");
    }

    [Fact]
    public void Throughput_NoResultLine()
    {
        CoverageLine.ResultLine(ProfileKind.Throughput, 47201, TimeSpan.FromSeconds(24), TestTimes.Start, TimeZoneInfo.Utc).Should().BeNull();
    }

    [Theory]
    [InlineData(ProfileKind.QuickCheck, "Not tested: load (run Commission link), QoS classes, other times of day (see monitoring).")]
    [InlineData(ProfileKind.Latency, "Not tested: load (run Commission link), QoS classes, other times of day (see monitoring).")]
    [InlineData(ProfileKind.Throughput, "Not tested: QoS classes, other times of day (see monitoring).")]
    [InlineData(ProfileKind.CommissionLink, "Not tested: QoS classes, other times of day (see monitoring).")]
    public void NotTested_PerProfile(ProfileKind profile, string expected)
    {
        CoverageLine.NotTested(profile).Should().Be(expected);
    }

    [Theory]
    [InlineData(ProfileKind.Monitoring)]
    [InlineData(ProfileKind.SelfTest)]
    public void NotTested_NonUserProfile_Throws(ProfileKind profile)
    {
        var act = () => CoverageLine.NotTested(profile);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
