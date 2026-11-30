namespace NetworkTester.Spike.Proofs.CPace;

/// <summary>
/// Test vectors of draft-irtf-cfrg-cpace-21 (23 April 2026), Appendix A.1-A.3 (string utilities) and B.1
/// (CPACE-X25519-SHA512), copied as data with attribution: Copyright (c) 2026 IETF Trust and the persons identified
/// as the document authors (M. Abdalla, B. Haase, J. Hesse). Code components of IETF documents are under the
/// Revised BSD License. Hex strings are transcribed from the draft text; every one is compared byte for byte.
/// </summary>
internal static class CPaceVectors
{
    public const string DraftRevision = "draft-irtf-cfrg-cpace-21";

    // A.1.2 prepend_len
    public const string PrependLenEmpty = "00";
    public const string PrependLen1234 = "0431323334";
    public const string PrependLenRange127Prefix = "7f";
    public const string PrependLenRange128Prefix = "8001";

    // A.1.4 lv_cat(b"1234", b"5", b"", b"678")
    public const string LvCat = "043132333401350003363738";

    // A.3.3 o_cat
    public const string OCatAbcdBcd = "6f6342434441424344";
    public const string OCatBcdAbcde = "6f634243444142434445";

    // A.3.5 / A.3.7 transcripts
    public const string TranscriptIr1 = "03313233065061727479410332333406506172747942";
    public const string TranscriptIr2 = "043334353606506172747941043233343506506172747942";
    public const string TranscriptOc1 = "6f6303323334065061727479420331323306506172747941";
    public const string TranscriptOc2 = "6f63043334353606506172747941043233343506506172747942";

    // B.1.1 calculate_generator
    public const string Prs = "50617373776f7264"; // b'Password'
    public const int ZpadLength = 109;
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

    public const string GeneratorHash = "03998087bdb1a2617bbe25ef5a7c18cd4f84f902328701790958755ee4aed1d3";
    public const string DecodedFieldElement = "03998087bdb1a2617bbe25ef5a7c18cd4f84f902328701790958755ee4aed153";
    public const string Generator = "d04bf6d41f6a289632a2e929fa29bebd51092512a7829fdde7d314b62f05a73f";

    // B.1.2 / B.1.3 messages
    public const string ADa = "414461"; // b'ADa'
    public const string Ya = "21b4f4bd9e64ed355c3eb676a28ebedaf6d8f17bdc365995b319097153044080";
    public const string YaPublic = "1d13c89278cdadd826f6d8d7f887701430f8380ddc17611cdd6dc989ce0c9f32";
    public const string ADb = "414462"; // b'ADb'
    public const string Yb = "848b0779ff415f0af4ea14df9dd1d3c29ac41d836c7808896c4eba19c51ac40a";
    public const string YbPublic = "248cccf6d5cdc3646f0ad593f9e6cef4e69d4945f8372e623512ecea32185623";

    // B.1.4 K
    public const string K = "5b067effbdc0b2a0e1d907b21ebb25cfedb96a852179a847c37e43ee71322c6b";

    // B.1.5 initiator/responder
    public const string TranscriptIrYaYb =
        "201d13c89278cdadd826f6d8d7f887701430f8380ddc17611cdd6dc9" +
        "89ce0c9f320341446120248cccf6d5cdc3646f0ad593f9e6cef4e69d" +
        "4945f8372e623512ecea3218562303414462";

    public const string IskInputIr =
        "0c43506163653235355f49534b107e4b4791d6a8ef019b936c79fb7f" +
        "2c57205b067effbdc0b2a0e1d907b21ebb25cfedb96a852179a847c3" +
        "7e43ee71322c6b201d13c89278cdadd826f6d8d7f887701430f8380d" +
        "dc17611cdd6dc989ce0c9f320341446120248cccf6d5cdc3646f0ad5" +
        "93f9e6cef4e69d4945f8372e623512ecea3218562303414462";

    public const string IskIr =
        "6e19b875f7a561d6b3ca3dbb9ef42ac55de3e717881018204b8922b4" +
        "d5e53bb2aa82c300bea7b65d2b671da71922ddf6472301b79bc270ad" +
        "fa8bf413285f2263";

    // B.1.6 parallel (ordered concatenation)
    public const string TranscriptOcYaYb =
        "6f6320248cccf6d5cdc3646f0ad593f9e6cef4e69d4945f8372e6235" +
        "12ecea3218562303414462201d13c89278cdadd826f6d8d7f8877014" +
        "30f8380ddc17611cdd6dc989ce0c9f3203414461";

    public const string IskOc =
        "eef745e2f6e7ae2b1a1e53da340e777167a07fe150436648c51fb199" +
        "c11f3cbabfc683a2b48e1af5881940dc398d375c95e6b4ae9948a45b" +
        "8770de0656382be4";

    // B.1.7 sid_output
    public const string SidOutputIr =
        "cbc73f62589bbc96ab6a95ec2363df621e93bc3b0cea83ba6b9571d0" +
        "05fa8f5d2d08f7165622777fa484c02a9e6b20a84ee2dbebae8c53be" +
        "757dcfc0eebdeb5f";

    public const string SidOutputOc =
        "3a504e9c7f1f7fa7314861e2c487d13f28566f3043f0ca760d22c491" +
        "1aca0dd8b1f12a7ad0862eb92d08a76120140412ae6b8322e99d75cf" +
        "1d20d8cfde2b40fe";

    // B.1.10 scalar_mult_vfy low-order points
    public const string LowOrderScalar = "af46e36bf0527c9d3b16154b82465edd62144c0ac1fc5a18506a2244ba449aff";

    /// <summary>(name, u, expected q, must abort in a message from A or B).</summary>
    public static readonly (string Name, string U, string Q, bool MustAbort)[] LowOrder =
    [
        ("u0", "0000000000000000000000000000000000000000000000000000000000000000", Zero, true),
        ("u1", "0100000000000000000000000000000000000000000000000000000000000000", Zero, true),
        ("u2", "ecffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f", Zero, true),
        ("u3", "e0eb7a7c3b41b8ae1656e3faf19fc46ada098deb9c32b1fd866205165f49b800", Zero, true),
        ("u4", "5f9c95bca3508c24b1d0b1559c83ef5b04445cc4581c8e86d8224eddd09f1157", Zero, true),
        ("u5", "edffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f", Zero, true),
        ("u6", "daffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff", "d8e2c776bbacd510d09fd9278b7edcd25fc5ae9adfba3b6e040e8d3b71b21806", false),
        ("u7", "eeffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f", Zero, true),
        ("u8", "dbffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff", "c85c655ebe8be44ba9c0ffde69f2fe10194458d137f09bbff725ce58803cdb38", false),
        ("u9", "d9ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff", "db64dafa9b8fdd136914e61461935fe92aa372cb056314e1231bc4ec12417456", false),
        ("ua", "cdeb7a7c3b41b8ae1656e3faf19fc46ada098deb9c32b1fd866205165f49b880", "e062dcd5376d58297be2618c7498f55baa07d7e03184e8aada20bca28888bf7a", false),
        ("ub", "4c9c95bca3508c24b1d0b1559c83ef5b04445cc4581c8e86d8224eddd09f11d7", "993c6ad11c4c29da9a56f7691fd0ff8d732e49de6250b6c2e80003ff4629a175", false),
    ];

    // RFC 7748 section 6.1 (X25519 Diffie-Hellman), used to probe each candidate's byte order.
    public const string Rfc7748AlicePrivate = "77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a";
    public const string Rfc7748AlicePublic = "8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a";
    public const string Rfc7748Base = "0900000000000000000000000000000000000000000000000000000000000000";

    private const string Zero = "0000000000000000000000000000000000000000000000000000000000000000";
}
