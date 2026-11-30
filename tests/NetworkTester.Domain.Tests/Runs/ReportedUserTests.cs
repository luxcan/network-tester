using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Tests.Runs;

public class ReportedUserTests
{
    [Fact]
    public void OnText_And_ReportedByText()
    {
        var user = new ReportedUser("a.lee", "HQ");

        user.OnText.Should().Be("a.lee on HQ");
        user.ReportedByText.Should().Be("a.lee (reported by HQ)");
    }
}
