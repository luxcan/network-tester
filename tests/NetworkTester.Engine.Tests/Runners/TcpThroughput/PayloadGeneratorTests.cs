using System.Security.Cryptography;
using NetworkTester.Engine.Runners.TcpThroughput;

namespace NetworkTester.Engine.Tests.Runners.TcpThroughput;

public sealed class PayloadGeneratorTests
{
    private const int WriteBytes = 128 * 1024;

    [Fact]
    public void Fill_TwoConsecutiveWrites_NeverEqual()
    {
        var generator = PayloadGenerator.CreateRandom();
        var buffer = new byte[WriteBytes];
        var digests = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < 1_000; i++)
        {
            generator.Fill(buffer);
            buffer.AsSpan().ContainsAnyExcept((byte)0).Should().BeTrue("never an all-zero block (VPN compression would inflate it)");
            digests.Add(Convert.ToHexString(SHA256.HashData(buffer))).Should().BeTrue($"write {i} repeats an earlier one");
        }
    }

    [Fact]
    public void Fill_SameSeed_Deterministic()
    {
        var first = new byte[4_099];
        var second = new byte[4_099];

        new PayloadGenerator(42).Fill(first);
        new PayloadGenerator(42).Fill(second);

        second.Should().Equal(first);
        new PayloadGenerator(43).Fill(second);
        second.Should().NotEqual(first);
    }
}
