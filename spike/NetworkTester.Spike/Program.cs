using NetworkTester.Spike;
using NetworkTester.Spike.Proofs;
using NetworkTester.Spike.Proofs.CPace;
using NetworkTester.Spike.Reporting;

Console.OutputEncoding = System.Text.Encoding.UTF8;

IProof[] proofs =
[
    new PacingProof(),
    new TcpStreamProof(),
    new TlsProof(),
    new IdentityKeyProof(),
    new RecvMsgProof(),
    new TcpInfoProof(),
    new TimeSyncProof(),
    new SntpProof(),
    new CPaceProof(),
    new FirewallDetectProof(),
    new LocationProof(),
    new IdentityCopyProof(),
    new FirewallPromptProof(),
    new FirewallRemoveProof(),
];

if (args.Length >= 1 && args[0] == IdentityKeyProof.KillChildCommand)
{
    return IdentityKeyProof.RunKillChild(args);
}

var options = SpikeOptions.Parse(args);
if (options is null || (options.Proof != "all" && options.Proof != "env" && proofs.All(p => p.Name != options.Proof)))
{
    Console.WriteLine("Usage: NetworkTester.Spike <proof> [--label <placeholder>] [--out <dir>] [--seconds <1-3600>] [--target <folder>]");
    Console.WriteLine("Proofs: all (every non-interactive proof), env, " + string.Join(", ", proofs.Select(p => p.Interactive ? p.Name + " (interactive)" : p.Name)));
    return 2;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

var environmentResult = new ProofResult("env", options.Label);
foreach (var (name, value) in EnvironmentInfo.Collect())
{
    environmentResult.Measure(name, value);
}

environmentResult.Decide(null, "Environment of this run (no names or addresses).");
await ResultWriter.WriteAsync(environmentResult, options.OutputDirectory, cancellation.Token);
if (options.Proof == "env")
{
    return 0;
}

var selected = options.Proof == "all" ? proofs.Where(p => !p.Interactive) : proofs.Where(p => p.Name == options.Proof);
var failures = 0;
foreach (var proof in selected)
{
    Console.WriteLine($"== {proof.Name} ==");
    try
    {
        var result = await proof.RunAsync(options, cancellation.Token);
        var path = await ResultWriter.WriteAsync(result, options.OutputDirectory, cancellation.Token);
        Console.WriteLine($"  -> {Redactor.Apply(path)}");
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        failures++;
        var crashed = new ProofResult(proof.Name, options.Label);
        crashed.Decide(false, $"The proof crashed: {ex.GetType().Name}: {ex.Message}");
        crashed.Note(ex.ToString());
        await ResultWriter.WriteAsync(crashed, options.OutputDirectory, cancellation.Token);
    }
}

return failures == 0 ? 0 : 1;
