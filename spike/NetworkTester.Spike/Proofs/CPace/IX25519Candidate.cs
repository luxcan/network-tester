namespace NetworkTester.Spike.Proofs.CPace;

/// <summary>One CPace candidate: the two group operations the CPace glue needs from a library.</summary>
internal interface IX25519Candidate
{
    string Name { get; }

    string Licence { get; }

    string Maintenance { get; }

    string NativeFiles { get; }

    string ConstantTime { get; }

    /// <summary>RFC 7748 X25519(scalar, u): clamps the scalar, masks bit 255 of u, returns 32 bytes.</summary>
    byte[] ScalarMult(ReadOnlySpan<byte> scalar, ReadOnlySpan<byte> u);

    /// <summary>map_to_curve_elligator2 on Curve25519 (RFC 9380, Z = 2) of a decoded field element; returns u.</summary>
    byte[] Elligator2(ReadOnlySpan<byte> fieldElement);
}
