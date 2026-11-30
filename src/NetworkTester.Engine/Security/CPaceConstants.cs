namespace NetworkTester.Engine.Security;

/// <summary>Every constant of CPACE-X25519-SHA512, draft-irtf-cfrg-cpace-21 (docs/spike-report.md § 7), in one place.</summary>
internal static class CPaceConstants
{
    public const string DraftRevision = "draft-irtf-cfrg-cpace-21";

    /// <summary>SHA-512 input block size (s_in_bytes), which sets the zero padding of the generator string.</summary>
    public const int HashBlockBytes = 128;

    /// <summary>Field element, scalar and point size of X25519.</summary>
    public const int FieldBytes = 32;

    /// <summary>ISK, mac_key and key-confirmation tag size (SHA-512 / HMAC-SHA512).</summary>
    public const int HashBytes = 64;

    /// <summary>Montgomery A of Curve25519 and A / 2 (Elligator2).</summary>
    public const int CurveA = 486_662;
    public const int CurveAHalf = 243_331;

    /// <summary>Domain separation identifier "CPace255".</summary>
    public static ReadOnlySpan<byte> Dsi => "CPace255"u8;

    /// <summary>DSI ‖ "_ISK", the first element of the ISK input.</summary>
    public static ReadOnlySpan<byte> DsiIsk => "CPace255_ISK"u8;

    /// <summary>Section 10.4: mac_key = H("CPaceMac" ‖ sid ‖ ISK).</summary>
    public static ReadOnlySpan<byte> MacKeyLabel => "CPaceMac"u8;
}
