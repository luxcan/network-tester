using System.Security.Cryptography;

namespace NetworkTester.Spike.Proofs.CPace;

/// <summary>
/// A two-party CPace run with the protocol.md P-7 inputs: PRS = the 8 code digits as ASCII,
/// CI = "NetworkTester-pair-v1" ‖ lv(fpInit) ‖ lv(fpResp), sid = nonceClient ‖ nonceServer,
/// ADa = lv(deviceIdInit) ‖ lv(fpInit), ADb = lv(deviceIdResp) ‖ lv(fpResp), initiator-responder transcript and the
/// section 10.4 tags. Initiator = the side that entered the code (A), responder = the side showing it (B).
/// </summary>
internal sealed class Exchange(CPaceX25519Sha512 cpace)
{
    private readonly byte[] _fpInit = RandomNumberGenerator.GetBytes(32);
    private readonly byte[] _fpResp = RandomNumberGenerator.GetBytes(32);
    private readonly byte[] _fpAttacker = RandomNumberGenerator.GetBytes(32);
    private readonly byte[] _deviceInit = Guid.NewGuid().ToByteArray();
    private readonly byte[] _deviceResp = Guid.NewGuid().ToByteArray();

    public ExchangeOutcome Run(string codeInitiator, string codeResponder, bool tamperFingerprint, byte[]? lowOrderShare)
    {
        var sid = RandomNumberGenerator.GetBytes(32);

        // Each side builds CI from the fingerprints IT observed in the TLS session. A man in the middle terminating
        // TLS makes the responder observe the attacker's certificate instead of the initiator's.
        var fpInitSeenByResponder = tamperFingerprint ? _fpAttacker : _fpInit;
        var ciA = ChannelIdentifier(_fpInit, _fpResp);
        var ciB = ChannelIdentifier(fpInitSeenByResponder, _fpResp);
        var adA = Lv1(_deviceInit, _fpInit);
        var adB = Lv1(_deviceResp, _fpResp);

        // A: PairStart { ya, adA }
        var gA = cpace.CalculateGenerator(CPaceX25519Sha512.Ascii(codeInitiator), ciA, sid);
        var ya = RandomNumberGenerator.GetBytes(32);
        var yaPublic = cpace.PublicShare(ya, gA);

        // B: PairChallenge { yb, adB, tagB }
        var gB = cpace.CalculateGenerator(CPaceX25519Sha512.Ascii(codeResponder), ciB, sid);
        var yb = RandomNumberGenerator.GetBytes(32);
        var ybPublic = lowOrderShare ?? cpace.PublicShare(yb, gB);
        var kB = cpace.ScalarMultVerify(yb, yaPublic);
        if (kB is null)
        {
            return new ExchangeOutcome(false, false, false, false, "responder aborted (K = I)");
        }

        var iskB = SHA512.HashData(CPaceX25519Sha512.IskInputIr(sid, kB, yaPublic, adA, ybPublic, adB));
        var macKeyB = CPaceX25519Sha512.MacKey(sid, iskB);
        var tagB = CPaceX25519Sha512.Tag(macKeyB, ybPublic, adB);

        // A: verify tagB, then PairConfirm { tagA }
        var kA = cpace.ScalarMultVerify(ya, ybPublic);
        if (kA is null)
        {
            return new ExchangeOutcome(true, false, false, false, "initiator aborted on Yb (K = I)");
        }

        var iskA = SHA512.HashData(CPaceX25519Sha512.IskInputIr(sid, kA, yaPublic, adA, ybPublic, adB));
        var macKeyA = CPaceX25519Sha512.MacKey(sid, iskA);
        var tagBVerified = CryptographicOperations.FixedTimeEquals(tagB, CPaceX25519Sha512.Tag(macKeyA, ybPublic, adB));
        var tagA = CPaceX25519Sha512.Tag(macKeyA, yaPublic, adA);
        var tagAVerified = CryptographicOperations.FixedTimeEquals(tagA, CPaceX25519Sha512.Tag(macKeyB, yaPublic, adA));
        var sameIsk = CryptographicOperations.FixedTimeEquals(iskA, iskB);

        CryptographicOperations.ZeroMemory(ya);
        CryptographicOperations.ZeroMemory(yb);
        CryptographicOperations.ZeroMemory(iskA);
        CryptographicOperations.ZeroMemory(iskB);
        return new ExchangeOutcome(false, tagBVerified, tagAVerified, sameIsk,
            $"tagB {(tagBVerified ? "verified" : "rejected")}, tagA {(tagAVerified ? "verified" : "rejected")}, ISK {(sameIsk ? "equal" : "different")}");
    }

    private static byte[] ChannelIdentifier(byte[] fpInit, byte[] fpResp) =>
        [.. "NetworkTester-pair-v1"u8, .. Lv1(fpInit), .. Lv1(fpResp)];

    /// <summary>protocol.md P-7 lv(): a 1-byte length prefix per part.</summary>
    private static byte[] Lv1(params byte[][] parts) => [.. parts.SelectMany(p => (byte[])[checked((byte)p.Length), .. p])];
}
