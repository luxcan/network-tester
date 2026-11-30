using System.Numerics;
using System.Security.Cryptography;
using Org.BouncyCastle.Math.EC.Rfc7748;

namespace NetworkTester.Engine.Security;

/// <summary>
/// One side of CPACE-X25519-SHA512 (draft-irtf-cfrg-cpace-21, initiator/responder mode) with the explicit key
/// confirmation of its § 10.4 (protocol.md P-7). X25519 comes from BouncyCastle.Cryptography (MIT); Elligator2 is
/// written here over its constant-time <see cref="X25519Field"/>, exactly as the Spike proved it against the
/// draft's vectors. Inputs per P-7: PRS = the 8 code digits as ASCII, CI = "NetworkTester-pair-v1" ‖ lv(fpInit) ‖
/// lv(fpResp), sid = nonceClient ‖ nonceServer, AD = lv(deviceId) ‖ lv(own fingerprint). Secrets (scalar, K, ISK,
/// mac_key, and the PRS-derived generator) are zeroed by <see cref="Dispose"/> and never printed.
/// </summary>
public sealed class CPaceSession : IDisposable
{
    // (p - 1) / 2 for p = 2^255 - 19: a public exponent, so branching on its bits leaks nothing.
    private static readonly BigInteger s_legendreExponent = ((BigInteger.One << 255) - 19 - 1) / 2;

    private readonly bool _initiator;
    private readonly byte[] _scalar;
    private readonly byte[] _sid;
    private readonly byte[] _ownAd;
    private readonly byte[] _ownShare;
    private readonly byte[] _generator;
    private readonly byte[] _k = new byte[CPaceConstants.FieldBytes];
    private readonly byte[] _isk = new byte[CPaceConstants.HashBytes];
    private readonly byte[] _macKey = new byte[CPaceConstants.HashBytes];
    private byte[]? _peerShare;
    private byte[]? _peerAd;
    private bool _disposed;

    private CPaceSession(bool initiator, ReadOnlySpan<byte> scalar, ReadOnlySpan<byte> prs, ReadOnlySpan<byte> ci, ReadOnlySpan<byte> sid, ReadOnlySpan<byte> ad)
    {
        if (scalar.Length != CPaceConstants.FieldBytes)
        {
            throw new ArgumentException("A scalar is 32 bytes.", nameof(scalar));
        }

        if (prs.IsEmpty || sid.IsEmpty || ad.IsEmpty)
        {
            throw new ArgumentException("PRS, sid and AD are required.");
        }

        _initiator = initiator;
        _scalar = scalar.ToArray();
        _sid = sid.ToArray();
        _ownAd = ad.ToArray();
        _generator = CalculateGenerator(prs, ci, sid);
        _ownShare = new byte[CPaceConstants.FieldBytes];
        X25519.ScalarMult(_scalar, _generator, _ownShare);
    }

    /// <summary>Ya or Yb, 32 bytes.</summary>
    public ReadOnlySpan<byte> OwnShare => _ownShare;

    /// <summary>The generator g (vectors and golden transcripts only).</summary>
    internal ReadOnlySpan<byte> Generator => _generator;

    /// <summary>K and ISK (vectors only).</summary>
    internal ReadOnlySpan<byte> KForTest => _k;

    internal ReadOnlySpan<byte> IskForTest => _isk;

    /// <summary>The buffers <see cref="Dispose"/> must zero (CPaceSession_Dispose_ZeroesSecrets).</summary>
    internal IReadOnlyList<byte[]> SecretBuffersForTest => [_scalar, _generator, _k, _isk, _macKey];

    /// <summary>The side that entered the code (client, A).</summary>
    public static CPaceSession CreateInitiator(ReadOnlySpan<byte> prs, ReadOnlySpan<byte> ci, ReadOnlySpan<byte> sid, ReadOnlySpan<byte> ad) =>
        CreateWithRandomScalar(initiator: true, prs, ci, sid, ad);

    /// <summary>The side that shows the code (server, B).</summary>
    public static CPaceSession CreateResponder(ReadOnlySpan<byte> prs, ReadOnlySpan<byte> ci, ReadOnlySpan<byte> sid, ReadOnlySpan<byte> ad) =>
        CreateWithRandomScalar(initiator: false, prs, ci, sid, ad);

    /// <summary>A fixed scalar: draft vectors and golden pairing frames only.</summary>
    internal static CPaceSession CreateForTest(bool initiator, ReadOnlySpan<byte> fixedScalar, ReadOnlySpan<byte> prs, ReadOnlySpan<byte> ci, ReadOnlySpan<byte> sid, ReadOnlySpan<byte> ad) =>
        new(initiator, fixedScalar, prs, ci, sid, ad);

    /// <summary>
    /// Derives K = scalar_mult_vfy(scalar, peer share) and ISK over the initiator/responder transcript.
    /// <see cref="CryptographicException"/> for a share that is not 32 bytes or that yields the neutral element.
    /// </summary>
    public void ReceivePeerShare(ReadOnlySpan<byte> peerShare, ReadOnlySpan<byte> peerAd)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_peerShare is not null)
        {
            throw new InvalidOperationException("The peer share was already received.");
        }

        if (peerShare.Length != CPaceConstants.FieldBytes || peerAd.IsEmpty)
        {
            throw new CryptographicException("The peer's CPace message is malformed.");
        }

        X25519.ScalarMult(_scalar, peerShare, _k);
        if (CryptographicOperations.FixedTimeEquals(_k, new byte[CPaceConstants.FieldBytes]))
        {
            CryptographicOperations.ZeroMemory(_k);
            throw new CryptographicException("The peer's CPace share is a low-order point.");
        }

        _peerShare = peerShare.ToArray();
        _peerAd = peerAd.ToArray();
        var (ya, adA, yb, adB) = _initiator ? (_ownShare, _ownAd, _peerShare, _peerAd) : (_peerShare, _peerAd, _ownShare, _ownAd);
        var keyPart = LvCat(CPaceConstants.DsiIsk.ToArray(), _sid, _k);
        var iskInput = Concat(keyPart, TranscriptIr(ya, adA, yb, adB));
        try
        {
            SHA512.HashData(iskInput, _isk);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyPart);
            CryptographicOperations.ZeroMemory(iskInput);
        }

        var macInput = Concat(CPaceConstants.MacKeyLabel, _sid, _isk);
        try
        {
            SHA512.HashData(macInput, _macKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(macInput);
        }
    }

    /// <summary>Own key-confirmation tag T = HMAC-SHA512(mac_key, lv_cat(own share, own AD)), 64 bytes.</summary>
    public void WriteOwnTag(Span<byte> destination64)
    {
        RequireKey();
        if (destination64.Length != CPaceConstants.HashBytes)
        {
            throw new ArgumentException("A tag is 64 bytes.", nameof(destination64));
        }

        HMACSHA512.HashData(_macKey, LvCat(_ownShare, _ownAd), destination64);
    }

    /// <summary>Constant-time check of the peer's tag over its share and AD.</summary>
    public bool VerifyPeerTag(ReadOnlySpan<byte> tag64)
    {
        RequireKey();
        Span<byte> expected = stackalloc byte[CPaceConstants.HashBytes];
        HMACSHA512.HashData(_macKey, LvCat(_peerShare!, _peerAd!), expected);
        var match = tag64.Length == CPaceConstants.HashBytes && CryptographicOperations.FixedTimeEquals(expected, tag64);
        CryptographicOperations.ZeroMemory(expected);
        return match;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CryptographicOperations.ZeroMemory(_scalar);
        CryptographicOperations.ZeroMemory(_generator);
        CryptographicOperations.ZeroMemory(_k);
        CryptographicOperations.ZeroMemory(_isk);
        CryptographicOperations.ZeroMemory(_macKey);
    }

    public override string ToString() => _initiator ? "CPaceSession(initiator)" : "CPaceSession(responder)";

    /// <summary>prepend_len (LEB128) of draft Appendix A.1.</summary>
    internal static byte[] PrependLen(ReadOnlySpan<byte> data)
    {
        var output = new byte[PrefixedLength(data.Length)];
        WritePrefixed(data, output);
        return output;
    }

    /// <summary>One exactly-sized buffer and no intermediate copies, so a caller can zero every copy of K it builds.</summary>
    internal static byte[] LvCat(params ReadOnlySpan<byte[]> parts)
    {
        var total = 0;
        foreach (var part in parts)
        {
            total += PrefixedLength(part.Length);
        }

        var output = new byte[total];
        var offset = 0;
        foreach (var part in parts)
        {
            offset += WritePrefixed(part, output.AsSpan(offset));
        }

        return output;
    }

    private static int PrefixedLength(int length)
    {
        var prefix = 1;
        for (var rest = length >> 7; rest != 0; rest >>= 7)
        {
            prefix++;
        }

        return prefix + length;
    }

    /// <summary>Writes LEB128(length) then the data; returns the bytes written.</summary>
    private static int WritePrefixed(ReadOnlySpan<byte> data, Span<byte> destination)
    {
        var written = 0;
        var length = data.Length;
        do
        {
            destination[written++] = length < 128 ? (byte)length : (byte)((length & 0x7F) | 0x80);
            length >>= 7;
        }
        while (length != 0);

        data.CopyTo(destination[written..]);
        return written + data.Length;
    }

    internal static byte[] TranscriptIr(byte[] ya, byte[] adA, byte[] yb, byte[] adB) => Concat(LvCat(ya, adA), LvCat(yb, adB));

    /// <summary>generator_string(DSI, PRS, CI, sid, s_in_bytes) of draft § 7.2.</summary>
    internal static byte[] GeneratorString(ReadOnlySpan<byte> prs, ReadOnlySpan<byte> ci, ReadOnlySpan<byte> sid)
    {
        var zeroPad = Math.Max(0, CPaceConstants.HashBlockBytes - 1 - PrependLen(prs).Length - PrependLen(CPaceConstants.Dsi).Length);
        return LvCat(CPaceConstants.Dsi.ToArray(), prs.ToArray(), new byte[zeroPad], ci.ToArray(), sid.ToArray());
    }

    /// <summary>calculate_generator: Elligator2 of the first 32 bytes of SHA-512(generator string), bit 255 cleared.</summary>
    internal static byte[] CalculateGenerator(ReadOnlySpan<byte> prs, ReadOnlySpan<byte> ci, ReadOnlySpan<byte> sid)
    {
        var generatorString = GeneratorString(prs, ci, sid);
        Span<byte> hash = stackalloc byte[CPaceConstants.HashBytes];
        SHA512.HashData(generatorString, hash);
        CryptographicOperations.ZeroMemory(generatorString);
        var fieldElement = hash[..CPaceConstants.FieldBytes].ToArray();
        CryptographicOperations.ZeroMemory(hash);
        fieldElement[^1] &= 0x7F;
        var generator = Elligator2(fieldElement);
        CryptographicOperations.ZeroMemory(fieldElement);
        return generator;
    }

    /// <summary>map_to_curve_elligator2 on Curve25519 (RFC 9380, Z = 2); returns the u coordinate.</summary>
    internal static byte[] Elligator2(ReadOnlySpan<byte> fieldElement)
    {
        Span<byte> masked = stackalloc byte[CPaceConstants.FieldBytes];
        fieldElement.CopyTo(masked);
        masked[^1] &= 0x7F;
        var r = X25519Field.Create();
        X25519Field.Decode(masked, r);

        // v = -A / (1 + Z r^2); the inverse of 0 is 0 (inv0 of RFC 9380).
        var t = X25519Field.Create();
        X25519Field.Sqr(r, t);
        X25519Field.Mul(t, 2, t);
        X25519Field.AddOne(t);
        X25519Field.Carry(t);
        var v = X25519Field.Create();
        X25519Field.Inv(t, v);
        X25519Field.Mul(v, CPaceConstants.CurveA, v);
        X25519Field.Negate(v, v);
        X25519Field.Carry(v);

        // epsilon = (v (v^2 + A v + 1))^((p - 1) / 2): 1 when v^3 + A v^2 + v is a square, else -1.
        var s = X25519Field.Create();
        var av = X25519Field.Create();
        X25519Field.Sqr(v, s);
        X25519Field.Mul(v, CPaceConstants.CurveA, av);
        X25519Field.Add(s, av, s);
        X25519Field.AddOne(s);
        X25519Field.Carry(s);
        X25519Field.Mul(s, v, s);
        var epsilon = Pow(s, s_legendreExponent);

        // x = epsilon v - (1 - epsilon) A / 2
        var x = X25519Field.Create();
        X25519Field.Mul(epsilon, v, x);
        var oneMinusEpsilon = X25519Field.Create();
        X25519Field.One(oneMinusEpsilon);
        X25519Field.Sub(oneMinusEpsilon, epsilon, oneMinusEpsilon);
        X25519Field.Carry(oneMinusEpsilon);
        X25519Field.Mul(oneMinusEpsilon, CPaceConstants.CurveAHalf, oneMinusEpsilon);
        X25519Field.Sub(x, oneMinusEpsilon, x);
        X25519Field.Carry(x);
        X25519Field.Normalize(x);

        var encoded = new byte[CPaceConstants.FieldBytes];
        X25519Field.Encode(x, encoded);

        // The temporaries are PRS-derived: an attacker holding them could test every code offline.
        CryptographicOperations.ZeroMemory(masked);
        foreach (var temporary in new[] { r, t, v, s, av, epsilon, x, oneMinusEpsilon })
        {
            Array.Clear(temporary);
        }

        return encoded;
    }

    private static CPaceSession CreateWithRandomScalar(bool initiator, ReadOnlySpan<byte> prs, ReadOnlySpan<byte> ci, ReadOnlySpan<byte> sid, ReadOnlySpan<byte> ad)
    {
        Span<byte> scalar = stackalloc byte[CPaceConstants.FieldBytes];
        RandomNumberGenerator.Fill(scalar);
        try
        {
            return new CPaceSession(initiator, scalar, prs, ci, sid, ad);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(scalar);
        }
    }

    private static int[] Pow(int[] value, BigInteger exponent)
    {
        var result = X25519Field.Create();
        X25519Field.One(result);
        for (var bit = (int)exponent.GetBitLength() - 1; bit >= 0; bit--)
        {
            X25519Field.Sqr(result, result);
            if (!(exponent >> bit).IsEven)
            {
                X25519Field.Mul(result, value, result);
            }
        }

        return result;
    }

    private static byte[] Concat(params ReadOnlySpan<byte[]> parts)
    {
        var total = 0;
        foreach (var part in parts)
        {
            total += part.Length;
        }

        var output = new byte[total];
        var offset = 0;
        foreach (var part in parts)
        {
            part.CopyTo(output, offset);
            offset += part.Length;
        }

        return output;
    }

    private static byte[] Concat(ReadOnlySpan<byte> label, byte[] sid, byte[] isk) => Concat(label.ToArray(), sid, isk);

    private void RequireKey()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_peerShare is null)
        {
            throw new InvalidOperationException("Receive the peer's share first.");
        }
    }
}
