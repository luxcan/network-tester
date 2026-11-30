using System.Text.RegularExpressions;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Scanning;

/// <summary>
/// "No trace" in shipping code (FEATURES 2.8, CLAUDE.md § Portability): the source half of the rule whose compile-time
/// half is BannedSymbols.txt. A reviewed exception sits between <c>#pragma warning disable RS0030 // reason</c> and its
/// <c>#pragma warning restore RS0030</c> (PRP 00), and only those lines are exempt.
/// </summary>
public sealed partial class PortabilityScanTests
{
    [Fact]
    public void Code_NoKnownFoldersRegistryWritesOrEventLog_InShippingCode()
    {
        var files = ShippingSources();

        var offenders = SourceScanner.Find(files, KnownFolderRegistryOrEventLog(), skipRs0030Regions: true)
            .Select(match => match.ToString())
            .ToList();

        offenders.Should().BeEmpty("every location comes from IAppPaths and nothing is written outside the app folder");
    }

    [Fact]
    public void Code_NoHardcodedAbsolutePath_InShippingCode()
    {
        var offenders = SourceScanner.StringLiterals(ShippingSources())
            .Where(literal => AbsolutePath().IsMatch(literal.Text))
            .Select(literal => literal.ToString())
            .ToList();

        offenders.Should().BeEmpty("no hardcoded path and no fallback path (CLAUDE.md § Portability)");
    }

    [Fact]
    public void Code_NoFirewallRuleAdded_InShippingCode()
    {
        var files = SourceScanner.AllShippingFiles("*.*");
        files.Should().Contain(file => file.EndsWith(".cs", StringComparison.Ordinal));

        var offenders = SourceScanner.FindIncludingStrings(files, FirewallRuleChange())
            .Select(match => match.ToString())
            .ToList();

        offenders.Should().BeEmpty("the firewall is detect-only; the remover only deletes (CLAUDE.md § Security)");
    }

    private static IReadOnlyList<string> ShippingSources()
    {
        var files = SourceScanner.AllShippingFiles();
        files.Should().NotBeEmpty("the shipping projects have C# sources (G10)");
        return files;
    }

    [GeneratedRegex(@"\bEnvironment\s*\.\s*GetFolderPath\b|\bSpecialFolder\s*\.|\bGetTempPath\b|\bGetTempFileName\b|\bCreateTempSubdirectory\b|\bRegistry\s*\.\s*SetValue\b|\.\s*CreateSubKey\s*\(|\.\s*DeleteSubKey|\.\s*DeleteValue\s*\(|\bEventLog\b|\bIsolatedStorage", RegexOptions.CultureInvariant)]
    private static partial Regex KnownFolderRegistryOrEventLog();

    [GeneratedRegex(@"^(?:[A-Za-z]:[\\/]|\\\\)", RegexOptions.CultureInvariant)]
    private static partial Regex AbsolutePath();

    // "set rule" was added here for PRP 20's delete-only remover instead of a second scan.
    [GeneratedRegex(@"\badd\s+rule\b|\bset\s+rule\b|New-NetFirewallRule|INetFwRules\s*\.\s*Add\b|\.\s*Rules\s*\.\s*Add\s*\(", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FirewallRuleChange();
}
