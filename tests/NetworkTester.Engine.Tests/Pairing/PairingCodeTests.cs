using NetworkTester.Engine.Pairing;

namespace NetworkTester.Engine.Tests.Pairing;

/// <summary>The one parser of a typed code (PRP 16 G9), used by PairingClient and the Pair device modal.</summary>
public sealed class PairingCodeTests
{
    [Theory]
    [InlineData("48291375", "48291375")]
    [InlineData("4829 1375", "48291375")]
    [InlineData(" 4829-1375 ", "48291375")]
    [InlineData("4829137", null)]
    [InlineData("482913751", null)]
    [InlineData("4829 137a", null)]
    [InlineData("4829+1375", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalise_TypedForms_DigitsOrNull(string? typed, string? expected)
    {
        PairingCode.Normalise(typed).Should().Be(expected);
    }
}
