using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Tests.Runs;

public class RunIdTests
{
    [Fact]
    public void ToString_IsUpperCaseD_AndParsesBack()
    {
        var id = RunId.Parse("9c1107d2-a4e8-4b1f-8a3e-0123456789ab");

        id.ToString().Should().Be("9C1107D2-A4E8-4B1F-8A3E-0123456789AB");
        RunId.Parse(id.ToString()).Should().Be(id);
        RunId.New().Should().NotBe(RunId.New());
    }
}
