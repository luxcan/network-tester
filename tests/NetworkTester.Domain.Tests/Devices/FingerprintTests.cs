using System.Text;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Tests.Devices;

public class FingerprintTests
{
    private static byte[] Sample()
    {
        var bytes = new byte[Fingerprint.Length];
        byte[] start = [0x9C, 0x11, 0x07, 0xD2, 0xA4, 0xE8];
        start.CopyTo(bytes, 0);
        for (var i = start.Length; i < bytes.Length; i++)
        {
            bytes[i] = (byte)i;
        }

        return bytes;
    }

    [Fact]
    public void ShortForm_FirstSixBytesGroupsOfFour()
    {
        var fingerprint = new Fingerprint(Sample());

        fingerprint.ShortForm.Should().Be("9C11-07D2-A4E8");
        fingerprint.ToString().Should().Be("9C11-07D2-A4E8");
    }

    [Fact]
    public void Equals_SameBytesDifferentArrays_AreEqual()
    {
        var first = new Fingerprint(Sample());
        var second = new Fingerprint(Sample());

        first.Should().Be(second);
        (first == second).Should().BeTrue();
        first.GetHashCode().Should().Be(second.GetHashCode());
    }

    [Fact]
    public void Equals_DifferentBytes_AreNotEqual()
    {
        var other = Sample();
        other[^1] ^= 0xFF;

        new Fingerprint(Sample()).Should().NotBe(new Fingerprint(other));
        new Fingerprint(Sample()).Should().NotBe(default(Fingerprint));
    }

    [Fact]
    public void FromCertificateDer_IsSha256OfDer()
    {
        var fingerprint = Fingerprint.FromCertificateDer(Encoding.ASCII.GetBytes("abc"));

        fingerprint.ToHex().Should().Be("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD");
    }

    [Fact]
    public void FromHex_LowerCase_RoundTripsToUpperHex()
    {
        const string hex = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

        Fingerprint.FromHex(hex).ToHex().Should().Be(hex.ToUpperInvariant());
    }

    [Fact]
    public void FromHex_WrongLength_Throws()
    {
        var parse = () => Fingerprint.FromHex(new string('A', 63));

        parse.Should().Throw<FormatException>();
    }

    [Fact]
    public void FromHex_NotHex_Throws()
    {
        var parse = () => Fingerprint.FromHex(new string('G', 64));

        parse.Should().Throw<FormatException>();
    }

    [Fact]
    public void Constructor_WrongLength_Throws()
    {
        var create = () => new Fingerprint(new byte[31]);

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Default_IsEmpty()
    {
        var empty = default(Fingerprint);

        empty.IsEmpty.Should().BeTrue();
        empty.ToHex().Should().BeEmpty();
        empty.ShortForm.Should().BeEmpty();
        empty.Should().Be(default(Fingerprint));
    }
}
