using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Tests.Support;

namespace NetworkTester.Protocol.Tests.Probes;

public sealed class SessionTokenTests
{
    [Fact]
    public void SessionToken_EqualsAndHash_ByValue_ToStringRedacted()
    {
        var a = SessionToken.FromBytes(GoldenValues.TokenBytes);
        var b = SessionToken.FromBytes(GoldenValues.TokenBytes);
        var other = GoldenValues.TokenBytes;
        other[15] ^= 1;
        var c = SessionToken.FromBytes(other);

        a.Equals(b).Should().BeTrue();
        (a == b).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
        a.Equals(c).Should().BeFalse();
        (a != c).Should().BeTrue();
        a.ToString().Should().Be("SessionToken(redacted)");
        a.ToArray().Should().Equal(GoldenValues.TokenBytes);
        a.IsEmpty.Should().BeFalse();
        default(SessionToken).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void SessionToken_NewRandom_IsNotEmptyAndDiffers()
    {
        var first = SessionToken.NewRandom();
        var second = SessionToken.NewRandom();

        first.IsEmpty.Should().BeFalse();
        first.Should().NotBe(second);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(17)]
    public void SessionToken_FromBytesWrongLength_Throws(int length)
    {
        var act = () => SessionToken.FromBytes(new byte[length]);

        act.Should().Throw<ArgumentException>();
    }
}
