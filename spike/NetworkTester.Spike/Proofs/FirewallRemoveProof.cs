using System.ComponentModel;
using System.Diagnostics;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// firewall-remove (interactive): delete every Windows Firewall rule whose program is this exe through ONE UAC
/// prompt (<c>runas</c>, G9) and through the self-elevating <c>remove-prototype.cmd</c>, then verify without
/// elevation that none remain. The person approves UAC; the spike never does.
/// </summary>
internal sealed class FirewallRemoveProof : IProof
{
    private const int ErrorCancelled = 1223;

    public string Name => "firewall-remove";

    public bool Interactive => true;

    public async Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        var program = Environment.ProcessPath!;
        var before = FirewallRules.ForProgram(program);
        result.Measure("Rules for this exe before (read without elevation)", before.Count == 0 ? "none" : string.Join(" | ", before));
        var folder = Path.GetDirectoryName(program)!;
        var systemDriveForm = program.Replace(Environment.GetEnvironmentVariable("SystemDrive") + "\\", "%SystemDrive%\\", StringComparison.OrdinalIgnoreCase);
        if (!HumanStep.Ask(
            "firewall-remove: G8 test rules, then one UAC prompt",
            "As an admin, add three test rules for THIS exe (upper case, lower case and %SystemDrive% forms):",
            $"  netsh advfirewall firewall add rule name=\"NT Spike upper\" dir=in action=allow program=\"{program.ToUpperInvariant()}\"",
            $"  netsh advfirewall firewall add rule name=\"NT Spike lower\" dir=in action=allow program=\"{program.ToLowerInvariant()}\"",
            $"  netsh advfirewall firewall add rule name=\"NT Spike env\" dir=in action=allow program=\"{systemDriveForm}\"",
            "After Enter the spike asks Windows for ONE UAC prompt to run the deletion: approve it, or press No to record the 'declined' case.",
            $"Afterwards, run {Path.Combine(folder, "remove-prototype.cmd")} once with rules present and once with none, and note its exit codes."))
        {
            result.Decide(null, "Not run: needs a person to add the test rules and approve UAC.");
            return result;
        }

        result.Measure("Rules before deletion", string.Join(" | ", FirewallRules.ForProgram(program)));
        var start = new ProcessStartInfo("netsh.exe", $"advfirewall firewall delete rule name=all program=\"{program}\"")
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync(cancellationToken);
            result.Measure("netsh delete exit code (elevated, output not capturable with runas)", process.ExitCode);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            result.Measure("netsh delete", $"UAC declined: Win32Exception {ex.NativeErrorCode}");
        }

        result.Measure("Time incl. UAC ms", stopwatch.Elapsed.TotalMilliseconds, "0");
        var after = FirewallRules.ForProgram(program);
        result.Measure("Rules for this exe after (read without elevation)", after.Count == 0 ? "none" : string.Join(" | ", after));
        result.Note("Group Policy rules cannot be deleted locally; any left above with a GPO grouping are expected.");
        result.Decide(after.Count == 0, after.Count == 0
            ? "One UAC prompt deleted every local rule for this exe (case and %SystemDrive% forms), verified without elevation."
            : "Rules remain after the deletion: see the list (case / environment-variable forms or GPO).");
        return result;
    }
}
