using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Security;

namespace NetworkTester.Engine.Tests.Security;

public sealed class IdentityBlobTests
{
    private static readonly DeviceId s_id = new(Guid.Parse("11111111-2222-3333-4444-555555555555"));

    [Fact]
    public void IdentityBlob_RoundTrip_PreservesIdKeyAndCertificate()
    {
        byte[] pkcs8 = [1, 2, 3, 4, 5];
        byte[] der = [9, 8, 7];

        var blob = IdentityBlob.Write(s_id, pkcs8, der);
        var (id, parsedKey, parsedDer) = IdentityBlob.Parse(blob);

        id.Should().Be(s_id);
        parsedKey.Should().Equal(pkcs8);
        parsedDer.Should().Equal(der);
        blob[0].Should().Be(IdentityBlob.Version);
        blob.AsSpan(1, 16).ToArray().Should().Equal(Convert.FromHexString("11111111222233334444555555555555"), "the device id is big-endian");
    }

    [Theory]
    [InlineData("truncated")]
    [InlineData("bad key length")]
    [InlineData("trailing bytes")]
    [InlineData("wrong version")]
    [InlineData("empty id")]
    public void IdentityBlob_Malformed_ThrowsFormatException(string damage)
    {
        var blob = IdentityBlob.Write(s_id, [1, 2, 3], [4, 5]);
        var damaged = damage switch
        {
            "truncated" => blob[..^1],
            "bad key length" => Patch(blob, 17, 0xFF),
            "trailing bytes" => [.. blob, 0],
            "wrong version" => Patch(blob, 0, 2),
            _ => IdentityBlob.Write(new DeviceId(Guid.Empty), [1], [2]),
        };

        var parse = () => IdentityBlob.Parse(damaged);

        parse.Should().Throw<FormatException>(damage);
    }

    private static byte[] Patch(byte[] blob, int index, byte value)
    {
        var copy = (byte[])blob.Clone();
        copy[index] = value;
        return copy;
    }
}
