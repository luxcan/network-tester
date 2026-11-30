namespace NetworkTester.Engine.Tests.Support.CPace;

/// <summary>
/// Test vectors of draft-irtf-cfrg-cpace-21 (23 April 2026), Appendix B.1 (CPACE-X25519-SHA512), copied as data with
/// attribution: Copyright (c) 2026 IETF Trust and the persons identified as the document authors (M. Abdalla,
/// B. Haase, J. Hesse). Code components of IETF documents are under the Revised BSD License. The same values the
/// Spike checked (docs/spike-report.md § 7).
/// </summary>
internal static class CPaceDraftVectors
{
    public const string DraftRevision = "draft-irtf-cfrg-cpace-21";

    // B.1.1 calculate_generator
    public const string Prs = "50617373776f7264"; // b'Password'
    public const string Ci = "0b415f696e69746961746f720b425f726573706f6e646572";
    public const string Sid = "7e4b4791d6a8ef019b936c79fb7f2c57";

    public const string GeneratorString =
        "0843506163653235350850617373776f72646d000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000180b415f696e69746961746f" +
        "720b425f726573706f6e646572107e4b4791d6a8ef019b936c79fb7f" +
        "2c57";

    public const string Generator = "d04bf6d41f6a289632a2e929fa29bebd51092512a7829fdde7d314b62f05a73f";

    // B.1.2 / B.1.3 messages: scalars ya / yb and shares Ya / Yb
    public const string ADa = "414461"; // b'ADa'
    public const string ScalarA = "21b4f4bd9e64ed355c3eb676a28ebedaf6d8f17bdc365995b319097153044080";
    public const string Ya = "1d13c89278cdadd826f6d8d7f887701430f8380ddc17611cdd6dc989ce0c9f32";
    public const string ADb = "414462"; // b'ADb'
    public const string ScalarB = "848b0779ff415f0af4ea14df9dd1d3c29ac41d836c7808896c4eba19c51ac40a";
    public const string Yb = "248cccf6d5cdc3646f0ad593f9e6cef4e69d4945f8372e623512ecea32185623";

    // B.1.4 K
    public const string K = "5b067effbdc0b2a0e1d907b21ebb25cfedb96a852179a847c37e43ee71322c6b";

    // B.1.5 initiator/responder
    public const string TranscriptIr =
        "201d13c89278cdadd826f6d8d7f887701430f8380ddc17611cdd6dc9" +
        "89ce0c9f320341446120248cccf6d5cdc3646f0ad593f9e6cef4e69d" +
        "4945f8372e623512ecea3218562303414462";

    public const string IskIr =
        "6e19b875f7a561d6b3ca3dbb9ef42ac55de3e717881018204b8922b4" +
        "d5e53bb2aa82c300bea7b65d2b671da71922ddf6472301b79bc270ad" +
        "fa8bf413285f2263";

    // B.1.10 scalar_mult_vfy: the low-order points that MUST abort.
    public static TheoryData<string, string> LowOrderMustAbort { get; } = new()
    {
        { "u0", "0000000000000000000000000000000000000000000000000000000000000000" },
        { "u1", "0100000000000000000000000000000000000000000000000000000000000000" },
        { "u2", "ecffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f" },
        { "u3", "e0eb7a7c3b41b8ae1656e3faf19fc46ada098deb9c32b1fd866205165f49b800" },
        { "u4", "5f9c95bca3508c24b1d0b1559c83ef5b04445cc4581c8e86d8224eddd09f1157" },
        { "u5", "edffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f" },
        { "u7", "eeffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f" },
    };
}
