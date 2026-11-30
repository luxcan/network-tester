using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Tests.Devices;

public class DeviceIdTests
{
    [Fact]
    public void CompareTo_MatchesOrdinalOrderOfUpperCaseString()
    {
        var random = new Random(20261128);
        var a = new byte[16];
        var b = new byte[16];
        for (var i = 0; i < 1000; i++)
        {
            random.NextBytes(a);
            random.NextBytes(b);
            var left = new DeviceId(new Guid(a));
            var right = new DeviceId(new Guid(b));

            Math.Sign(left.CompareTo(right)).Should().Be(
                Math.Sign(string.CompareOrdinal(left.ToString(), right.ToString())),
                because: "{0} vs {1}", left, right);
        }
    }

    [Fact]
    public void CompareTo_FirstByteDecides_UnlikeGuidCompareTo()
    {
        var low = DeviceId.Parse("01000000-0000-0000-0000-0000000000FF");
        var high = DeviceId.Parse("02000000-0000-0000-0000-000000000000");

        (low < high).Should().BeTrue();
        (high > low).Should().BeTrue();
        (low <= DeviceId.Parse(low.ToString())).Should().BeTrue();
        (high >= low).Should().BeTrue();
        low.CompareTo(low).Should().Be(0);
    }

    [Fact]
    public void ToString_IsUpperCaseD()
    {
        var id = DeviceId.Parse("9c1107d2-a4e8-4b1f-8a3e-0123456789ab");

        id.ToString().Should().Be("9C1107D2-A4E8-4B1F-8A3E-0123456789AB");
    }

    [Fact]
    public void Parse_RoundTripsToString()
    {
        var id = DeviceId.New();

        DeviceId.Parse(id.ToString()).Should().Be(id);
    }

    [Fact]
    public void Parse_NotAGuid_ThrowsFormatException()
    {
        var parse = () => DeviceId.Parse("HQ");

        parse.Should().Throw<FormatException>();
    }
}
