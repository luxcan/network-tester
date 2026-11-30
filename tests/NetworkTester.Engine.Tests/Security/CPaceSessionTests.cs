using System.Security.Cryptography;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.Tests.Support.CPace;

namespace NetworkTester.Engine.Tests.Security;

public sealed class CPaceSessionTests
{
    private static readonly byte[] s_code = "48291375"u8.ToArray();
    private static readonly byte[] s_sid = RandomNumberGenerator.GetBytes(32);
    private static readonly byte[] s_adA = [0x10, .. RandomNumberGenerator.GetBytes(16)];
    private static readonly byte[] s_adB = [0x10, .. RandomNumberGenerator.GetBytes(16)];

    [Fact]
    public void CPaceSession_DraftTestVectors_MatchByteForByte()
    {
        var prs = Convert.FromHexString(CPaceDraftVectors.Prs);
        var ci = Convert.FromHexString(CPaceDraftVectors.Ci);
        var sid = Convert.FromHexString(CPaceDraftVectors.Sid);
        var adA = Convert.FromHexString(CPaceDraftVectors.ADa);
        var adB = Convert.FromHexString(CPaceDraftVectors.ADb);

        using var initiator = CPaceSession.CreateForTest(true, Convert.FromHexString(CPaceDraftVectors.ScalarA), prs, ci, sid, adA);
        using var responder = CPaceSession.CreateForTest(false, Convert.FromHexString(CPaceDraftVectors.ScalarB), prs, ci, sid, adB);
        initiator.ReceivePeerShare(responder.OwnShare, adB);
        responder.ReceivePeerShare(initiator.OwnShare, adA);

        Hex(CPaceSession.GeneratorString(prs, ci, sid)).Should().Be(CPaceDraftVectors.GeneratorString, CPaceDraftVectors.DraftRevision + " B.1.1");
        Hex(initiator.Generator).Should().Be(CPaceDraftVectors.Generator);
        Hex(initiator.OwnShare).Should().Be(CPaceDraftVectors.Ya);
        Hex(responder.OwnShare).Should().Be(CPaceDraftVectors.Yb);
        Hex(initiator.KForTest).Should().Be(CPaceDraftVectors.K);
        Hex(responder.KForTest).Should().Be(CPaceDraftVectors.K);
        Hex(CPaceSession.TranscriptIr(initiator.OwnShare.ToArray(), adA, responder.OwnShare.ToArray(), adB)).Should().Be(CPaceDraftVectors.TranscriptIr);
        Hex(initiator.IskForTest).Should().Be(CPaceDraftVectors.IskIr);
        Hex(responder.IskForTest).Should().Be(CPaceDraftVectors.IskIr);

        // The draft publishes no § 10.4 tag vectors: each side must verify the other's tag over the vector ISK.
        var tagA = new byte[64];
        var tagB = new byte[64];
        initiator.WriteOwnTag(tagA);
        responder.WriteOwnTag(tagB);
        responder.VerifyPeerTag(tagA).Should().BeTrue();
        initiator.VerifyPeerTag(tagB).Should().BeTrue();
    }

    [Fact]
    public void CPaceSession_SameCodeBothSides_TagsVerify()
    {
        var (tagAVerified, tagBVerified) = Exchange(s_code, s_code, Ci(1), Ci(1));

        tagAVerified.Should().BeTrue();
        tagBVerified.Should().BeTrue();
    }

    [Fact]
    public void CPaceSession_DifferentCodes_TagVerificationFails()
    {
        var (tagAVerified, tagBVerified) = Exchange(s_code, "48291376"u8.ToArray(), Ci(1), Ci(1));

        tagAVerified.Should().BeFalse();
        tagBVerified.Should().BeFalse();
    }

    [Fact]
    public void CPaceSession_DifferentChannelIdentifier_TagVerificationFails()
    {
        // A man in the middle terminating TLS: the responder saw the attacker's certificate, so its CI differs.
        var (tagAVerified, tagBVerified) = Exchange(s_code, s_code, Ci(1), Ci(2));

        tagAVerified.Should().BeFalse();
        tagBVerified.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(LowOrderPoints))]
    public void CPaceSession_NeutralElementShare_Throws(string name, string point)
    {
        using var session = CPaceSession.CreateResponder(s_code, Ci(1), s_sid, s_adB);

        var receive = () => session.ReceivePeerShare(Convert.FromHexString(point), s_adA);

        receive.Should().Throw<CryptographicException>(name + " is a low-order point (draft B.1.10)");
    }

    [Theory]
    [InlineData(31)]
    [InlineData(33)]
    public void CPaceSession_ShareOfWrongLength_Throws(int length)
    {
        using var session = CPaceSession.CreateResponder(s_code, Ci(1), s_sid, s_adB);

        var receive = () => session.ReceivePeerShare(new byte[length], s_adA);

        receive.Should().Throw<CryptographicException>();
    }

    [Fact]
    public void CPaceSession_Dispose_ZeroesSecrets()
    {
        var initiator = CPaceSession.CreateInitiator(s_code, Ci(1), s_sid, s_adA);
        using var responder = CPaceSession.CreateResponder(s_code, Ci(1), s_sid, s_adB);
        initiator.ReceivePeerShare(responder.OwnShare, s_adB);
        var buffers = initiator.SecretBuffersForTest;
        buffers.Should().OnlyContain(buffer => buffer.Any(b => b != 0), "the scalar, K, ISK and mac_key are set before Dispose");

        initiator.Dispose();

        buffers.Should().OnlyContain(buffer => buffer.All(b => b == 0));
        initiator.ToString().Should().Be("CPaceSession(initiator)");
    }

    public static TheoryData<string, string> LowOrderPoints() => CPaceDraftVectors.LowOrderMustAbort;

    private static byte[] Ci(byte attacker) => [.. "NetworkTester-pair-v1"u8, 32, .. Enumerable.Repeat(attacker, 32), 32, .. Enumerable.Repeat((byte)9, 32)];

    private static (bool TagAVerified, bool TagBVerified) Exchange(byte[] codeA, byte[] codeB, byte[] ciA, byte[] ciB)
    {
        using var initiator = CPaceSession.CreateInitiator(codeA, ciA, s_sid, s_adA);
        using var responder = CPaceSession.CreateResponder(codeB, ciB, s_sid, s_adB);
        responder.ReceivePeerShare(initiator.OwnShare, s_adA);
        initiator.ReceivePeerShare(responder.OwnShare, s_adB);
        var tagA = new byte[64];
        var tagB = new byte[64];
        initiator.WriteOwnTag(tagA);
        responder.WriteOwnTag(tagB);
        return (responder.VerifyPeerTag(tagA), initiator.VerifyPeerTag(tagB));
    }

    private static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(bytes);
}
