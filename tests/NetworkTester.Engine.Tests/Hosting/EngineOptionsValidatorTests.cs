using NetworkTester.Engine.Hosting;

namespace NetworkTester.Engine.Tests.Hosting;

public sealed class EngineOptionsValidatorTests
{
    private readonly EngineOptionsValidator _validator = new();

    [Fact]
    public void EngineOptionsValidator_Defaults_Succeed() =>
        _validator.Validate(null, new EngineOptions()).Succeeded.Should().BeTrue();

    [Fact]
    public void EngineOptionsValidator_SamePortForControlAndData_Fails()
    {
        var result = _validator.Validate(null, new EngineOptions { ControlPort = 47300, DataPort = 47300 });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("must differ");
    }

    [Theory]
    [InlineData(0, 47201)]
    [InlineData(65536, 47201)]
    [InlineData(47200, -1)]
    public void EngineOptionsValidator_PortOutOfRange_Fails(int control, int data) =>
        _validator.Validate(null, new EngineOptions { ControlPort = control, DataPort = data }).Failed.Should().BeTrue();

    [Fact]
    public void EngineOptionsValidator_InterfaceAddressNotAnIp_Fails() =>
        _validator.Validate(null, new EngineOptions { InterfaceAddress = "branch02.example.lan" }).Failed.Should().BeTrue();
}
