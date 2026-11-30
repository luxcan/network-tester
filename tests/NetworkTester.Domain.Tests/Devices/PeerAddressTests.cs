using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Tests.Devices;

public sealed class PeerAddressTests
{
    private const int DefaultPort = 47200;

    [Theory]
    [InlineData("branch05.example.lan", "branch05.example.lan", DefaultPort)]
    [InlineData("  branch05.example.lan  ", "branch05.example.lan", DefaultPort)]
    [InlineData("10.20.0.5:47300", "10.20.0.5", 47300)]
    [InlineData("[fd00::5]:47300", "fd00::5", 47300)]
    [InlineData("[fd00::5]", "fd00::5", DefaultPort)]
    [InlineData("fd00::5", "fd00::5", DefaultPort)]
    [InlineData("hq:1", "hq", 1)]
    [InlineData("hq:65535", "hq", 65535)]
    public void Parse_HostPortForms_Parse(string text, string host, int port)
    {
        PeerAddress.TryParse(text, DefaultPort, out var address).Should().BeTrue();

        address.Should().Be(new PeerAddress(host, port));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData(":0")]
    [InlineData("hq:0")]
    [InlineData("hq:70000")]
    [InlineData("hq:")]
    [InlineData("hq:12a")]
    [InlineData("h q")]
    [InlineData("[fd00::5")]
    [InlineData("[fd00::5]x")]
    [InlineData("hq/path")]
    public void Parse_HostPortForms_Reject(string? text)
    {
        PeerAddress.TryParse(text, DefaultPort, out var address).Should().BeFalse();

        address.Should().BeNull();
    }

    [Fact]
    public void Parse_Invalid_ThrowsFormatException()
    {
        var parse = () => PeerAddress.Parse("hq:0", DefaultPort);

        parse.Should().Throw<FormatException>();
    }

    [Theory]
    [InlineData("hq.example.lan", DefaultPort, "hq.example.lan")]
    [InlineData("hq.example.lan", 47300, "hq.example.lan:47300")]
    [InlineData("fd00::5", 47300, "[fd00::5]:47300")]
    public void ToDisplayText_PortShownOnlyWhenNotDefault(string host, int port, string expected)
    {
        new PeerAddress(host, port).ToDisplayText(DefaultPort).Should().Be(expected);
    }
}
