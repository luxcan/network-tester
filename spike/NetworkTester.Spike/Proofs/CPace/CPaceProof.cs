using System.Diagnostics;
using System.Security.Cryptography;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs.CPace;

/// <summary>
/// cpace: every CPACE-X25519-SHA512 vector of the draft through each candidate, then full two-party exchanges with
/// the protocol.md P-7 input layout (right code, wrong code, low-order shares, a man in the middle in CI).
/// </summary>
internal sealed class CPaceProof : IProof
{
    private const int TimingRuns = 200;

    public string Name => "cpace";

    public bool Interactive => false;

    public Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        result.Measure("Draft revision", CPaceVectors.DraftRevision);
        result.Check("StringUtilities_AppendixA_Match", StringUtilitiesMatch(out var detail), detail);

        var cng = new CngX25519();
        result.Note($"Candidate B byte-order probe: {cng.Probe()}");
        IX25519Candidate[] candidates = [new BouncyCastleX25519(), cng];
        string? chosen = null;
        foreach (var candidate in candidates)
        {
            var passed = RunCandidate(candidate, result);
            if (passed && chosen is null)
            {
                chosen = candidate.Name;
            }
        }

        result.Note("Candidate C (libsodium wrapper, native libsodium.dll, ISC) and D (own managed field) were not evaluated: A passed everything with fewer moving parts (PRP 01 §5 'pick the first that passes everything').");
        result.Note("The draft publishes no vectors for the section 10.4 key-confirmation tags; they are checked by the two-party exchanges only.");
        result.Measure("Chosen", chosen ?? "none");
        result.Decide(
            chosen is not null,
            chosen is not null
                ? $"{chosen} passes every {CPaceVectors.DraftRevision} CPACE-X25519-SHA512 vector, rejects every low-order share and fails a wrong code and a changed fingerprint."
                : "No candidate passed every vector: PRP 07 is blocked (contracts.md § 8).");
        return Task.FromResult(result);
    }

    private static bool StringUtilitiesMatch(out string detail)
    {
        var range127 = Enumerable.Range(0, 127).Select(i => (byte)i).ToArray();
        var range128 = Enumerable.Range(0, 128).Select(i => (byte)i).ToArray();
        var failures = new List<string>();
        void Expect(string name, byte[] actual, string expected)
        {
            if (!actual.AsSpan().SequenceEqual(Convert.FromHexString(expected)))
            {
                failures.Add(name);
            }
        }

        Expect("prepend_len(b\"\")", CPaceX25519Sha512.PrependLen([]), CPaceVectors.PrependLenEmpty);
        Expect("prepend_len(b\"1234\")", CPaceX25519Sha512.PrependLen("1234"u8), CPaceVectors.PrependLen1234);
        Expect("prepend_len(range(127))", CPaceX25519Sha512.PrependLen(range127), CPaceVectors.PrependLenRange127Prefix + Convert.ToHexStringLower(range127));
        Expect("prepend_len(range(128))", CPaceX25519Sha512.PrependLen(range128), CPaceVectors.PrependLenRange128Prefix + Convert.ToHexStringLower(range128));
        Expect("lv_cat", CPaceX25519Sha512.LvCat("1234"u8.ToArray(), "5"u8.ToArray(), [], "678"u8.ToArray()), CPaceVectors.LvCat);
        Expect("o_cat(ABCD,BCD)", CPaceX25519Sha512.OCat("ABCD"u8.ToArray(), "BCD"u8.ToArray()), CPaceVectors.OCatAbcdBcd);
        Expect("o_cat(BCD,ABCDE)", CPaceX25519Sha512.OCat("BCD"u8.ToArray(), "ABCDE"u8.ToArray()), CPaceVectors.OCatBcdAbcde);
        Expect("transcript_ir 1", CPaceX25519Sha512.TranscriptIr("123"u8.ToArray(), "PartyA"u8.ToArray(), "234"u8.ToArray(), "PartyB"u8.ToArray()), CPaceVectors.TranscriptIr1);
        Expect("transcript_ir 2", CPaceX25519Sha512.TranscriptIr("3456"u8.ToArray(), "PartyA"u8.ToArray(), "2345"u8.ToArray(), "PartyB"u8.ToArray()), CPaceVectors.TranscriptIr2);
        Expect("transcript_oc 1", CPaceX25519Sha512.TranscriptOc("123"u8.ToArray(), "PartyA"u8.ToArray(), "234"u8.ToArray(), "PartyB"u8.ToArray()), CPaceVectors.TranscriptOc1);
        Expect("transcript_oc 2", CPaceX25519Sha512.TranscriptOc("3456"u8.ToArray(), "PartyA"u8.ToArray(), "2345"u8.ToArray(), "PartyB"u8.ToArray()), CPaceVectors.TranscriptOc2);

        (byte[] A, byte[] B, bool Larger)[] ordering =
        [
            ([0], [0, 0], false), ([1], [0, 0], true), ([0, 0], [0], true),
            ([0, 0], [1], false), ([0, 1], [1], false), ("ABCD"u8.ToArray(), "BCD"u8.ToArray(), false),
        ];
        foreach (var (a, b, larger) in ordering)
        {
            if (CPaceX25519Sha512.LexicographicallyLarger(a, b) != larger)
            {
                failures.Add($"lexiographically_larger({Convert.ToHexStringLower(a)},{Convert.ToHexStringLower(b)})");
            }
        }

        detail = failures.Count == 0 ? "17 of 17 Appendix A vectors match" : "mismatch: " + string.Join(", ", failures);
        return failures.Count == 0;
    }

    private static bool RunCandidate(IX25519Candidate candidate, ProofResult result)
    {
        var prefix = candidate.Name[..1];
        result.Measure($"{prefix} candidate", candidate.Name);
        result.Measure($"{prefix} licence", candidate.Licence);
        result.Measure($"{prefix} maintenance", candidate.Maintenance);
        result.Measure($"{prefix} native files", candidate.NativeFiles);
        result.Measure($"{prefix} constant-time", candidate.ConstantTime);
        try
        {
            var vectors = Vectors(candidate, out var vectorDetail);
            result.Check($"{prefix}: Vectors_AllCPaceX25519Sha512_Match", vectors, vectorDetail);
            var lowOrder = LowOrderVectors(candidate, out var lowDetail);
            result.Check($"{prefix}: LowOrderVectors_B110_Match", lowOrder, lowDetail);
            var exchange = new Exchange(new CPaceX25519Sha512(candidate));
            var good = exchange.Run("48291375", "48291375", tamperFingerprint: false, lowOrderShare: null);
            result.Check($"{prefix}: Exchange_RightCode_SameIskAndTags", good.TagsVerified && good.SameIsk, good.Detail);
            var wrong = exchange.Run("48291375", "48291376", tamperFingerprint: false, lowOrderShare: null);
            result.Check($"{prefix}: Exchange_WrongCode_BothTagsFail", !wrong.TagAVerified && !wrong.TagBVerified && !wrong.SameIsk, wrong.Detail);
            var mitm = exchange.Run("48291375", "48291375", tamperFingerprint: true, lowOrderShare: null);
            result.Check($"{prefix}: Exchange_DifferentFingerprintsInCI_Fails", !mitm.TagAVerified && !mitm.TagBVerified, mitm.Detail);
            var aborted = CPaceVectors.LowOrder.Where(v => v.MustAbort)
                .Select(v => (v.Name, Outcome: exchange.Run("48291375", "48291375", false, Convert.FromHexString(v.U))))
                .ToList();
            var allAborted = aborted.All(a => a.Outcome.InitiatorAborted);
            result.Check($"{prefix}: Exchange_LowOrderPoint_Aborts", allAborted,
                string.Join(", ", aborted.Select(a => $"{a.Name}:{(a.Outcome.InitiatorAborted ? "abort" : "ACCEPTED")}")));

            var stopwatch = Stopwatch.StartNew();
            for (var i = 0; i < TimingRuns; i++)
            {
                exchange.Run("48291375", "48291375", false, null);
            }

            result.Measure($"{prefix} µs per exchange (both sides)", stopwatch.Elapsed.TotalMicroseconds / TimingRuns, "0");
            return vectors && lowOrder && good.TagsVerified && good.SameIsk && !wrong.TagAVerified && !wrong.TagBVerified
                && !mitm.TagAVerified && !mitm.TagBVerified && allAborted;
        }
        catch (CryptographicException ex)
        {
            result.Check($"{prefix}: Vectors_AllCPaceX25519Sha512_Match", false, $"{ex.GetType().Name}: {ex.Message}");
            return false;
        }
        catch (InvalidOperationException ex)
        {
            result.Check($"{prefix}: Vectors_AllCPaceX25519Sha512_Match", false, $"{ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static bool Vectors(IX25519Candidate candidate, out string detail)
    {
        var cpace = new CPaceX25519Sha512(candidate);
        var prs = Convert.FromHexString(CPaceVectors.Prs);
        var ci = Convert.FromHexString(CPaceVectors.Ci);
        var sid = Convert.FromHexString(CPaceVectors.Sid);
        var adA = Convert.FromHexString(CPaceVectors.ADa);
        var adB = Convert.FromHexString(CPaceVectors.ADb);
        var ya = Convert.FromHexString(CPaceVectors.Ya);
        var yb = Convert.FromHexString(CPaceVectors.Yb);
        var checks = new List<(string Name, byte[] Actual, string Expected)>();

        var generatorString = CPaceX25519Sha512.GeneratorString(prs, ci, sid);
        var hash = CPaceX25519Sha512.GeneratorHash(generatorString);
        var decoded = CPaceX25519Sha512.DecodeUCoordinate(hash);
        var g = cpace.CalculateGenerator(prs, ci, sid);
        checks.Add(("generator_string", generatorString, CPaceVectors.GeneratorString));
        checks.Add(("hash generator string", hash, CPaceVectors.GeneratorHash));
        checks.Add(("decoded field element", decoded, CPaceVectors.DecodedFieldElement));
        checks.Add(("generator g", g, CPaceVectors.Generator));
        checks.Add(("generator g (reference Elligator2)", ReferenceElligator2.Map(decoded), CPaceVectors.Generator));

        var yaPublic = cpace.PublicShare(ya, g);
        var ybPublic = cpace.PublicShare(yb, g);
        checks.Add(("Ya", yaPublic, CPaceVectors.YaPublic));
        checks.Add(("Yb", ybPublic, CPaceVectors.YbPublic));
        var kA = cpace.ScalarMultVerify(ya, ybPublic) ?? [];
        var kB = cpace.ScalarMultVerify(yb, yaPublic) ?? [];
        checks.Add(("scalar_mult_vfy(ya,Yb)", kA, CPaceVectors.K));
        checks.Add(("scalar_mult_vfy(yb,Ya)", kB, CPaceVectors.K));

        checks.Add(("transcript_ir(Ya,ADa,Yb,ADb)", CPaceX25519Sha512.TranscriptIr(yaPublic, adA, ybPublic, adB), CPaceVectors.TranscriptIrYaYb));
        var iskInputIr = CPaceX25519Sha512.IskInputIr(sid, kA, yaPublic, adA, ybPublic, adB);
        checks.Add(("lv_cat(DSI,sid,K)||transcript_ir", iskInputIr, CPaceVectors.IskInputIr));
        checks.Add(("ISK initiator/responder", SHA512.HashData(iskInputIr), CPaceVectors.IskIr));
        checks.Add(("transcript_oc(Ya,ADa,Yb,ADb)", CPaceX25519Sha512.TranscriptOc(yaPublic, adA, ybPublic, adB), CPaceVectors.TranscriptOcYaYb));
        checks.Add(("ISK parallel", SHA512.HashData(CPaceX25519Sha512.IskInputOc(sid, kA, yaPublic, adA, ybPublic, adB)), CPaceVectors.IskOc));
        checks.Add(("sid_output ir", CPaceX25519Sha512.SidOutput(CPaceX25519Sha512.TranscriptIr(yaPublic, adA, ybPublic, adB)), CPaceVectors.SidOutputIr));
        checks.Add(("sid_output oc", CPaceX25519Sha512.SidOutput(CPaceX25519Sha512.TranscriptOc(yaPublic, adA, ybPublic, adB)), CPaceVectors.SidOutputOc));

        var zpadOk = CPaceX25519Sha512.ZeroPadLength(prs) == CPaceVectors.ZpadLength;
        var failed = checks.Where(c => !c.Actual.AsSpan().SequenceEqual(Convert.FromHexString(c.Expected))).Select(c => c.Name).ToList();
        if (!zpadOk)
        {
            failed.Add("ZPAD length");
        }

        detail = failed.Count == 0
            ? $"{checks.Count + 1} of {checks.Count + 1} B.1.1-B.1.7 values match (ZPAD 109, g, Ya, Yb, K, ISK ir/oc, sid_output ir/oc)"
            : "mismatch: " + string.Join(", ", failed);
        return failed.Count == 0;
    }

    private static bool LowOrderVectors(IX25519Candidate candidate, out string detail)
    {
        var scalar = Convert.FromHexString(CPaceVectors.LowOrderScalar);
        var failures = new List<string>();
        foreach (var (name, u, q, _) in CPaceVectors.LowOrder)
        {
            try
            {
                var actual = candidate.ScalarMult(scalar, Convert.FromHexString(u));
                if (!actual.AsSpan().SequenceEqual(Convert.FromHexString(q)))
                {
                    failures.Add($"{name}={Convert.ToHexStringLower(actual)}");
                }
            }
            catch (CryptographicException ex)
            {
                failures.Add($"{name} threw {ex.Message}");
            }
        }

        detail = failures.Count == 0 ? $"q0..qb: {CPaceVectors.LowOrder.Length} of {CPaceVectors.LowOrder.Length} match" : "mismatch: " + string.Join("; ", failures);
        return failures.Count == 0;
    }
}
