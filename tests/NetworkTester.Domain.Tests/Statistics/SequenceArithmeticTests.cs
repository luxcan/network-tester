using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Tests.Statistics;

public class SequenceArithmeticTests
{
    [Fact]
    public void IsLess_AcrossWrap()
    {
        SequenceArithmetic.IsLess(0xFFFFFFFF, 0x00000001).Should().BeTrue();
        SequenceArithmetic.IsLess(0x00000001, 0xFFFFFFFF).Should().BeFalse();
        SequenceArithmetic.IsGreater(0x00000001, 0xFFFFFFFF).Should().BeTrue();
        SequenceArithmetic.IsLess(5, 5).Should().BeFalse();
        SequenceArithmetic.Max(0xFFFFFFF0, 0x3).Should().Be(0x3);
    }

    [Fact]
    public void IndexOf_AcrossWrap()
    {
        SequenceArithmetic.IndexOf(0x5, 0xFFFFFFF0).Should().Be(21);
    }
}
