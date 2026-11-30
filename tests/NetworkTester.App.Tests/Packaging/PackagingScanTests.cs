using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NetworkTester.Platform.Windows.Firewall;
using NetworkTester.Platform.Windows.Security;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Packaging;

/// <summary>
/// Text scans of the portable package (PRP 21 § 6, PRP 22 stage B "Packaging text scans"): <c>packaging/Remove.cmd</c>,
/// <c>scripts/*.ps1</c>, the App project's publish settings and <c>docs/deploy.md</c>. Remove.cmd is never executed here.
/// </summary>
public sealed partial class PackagingScanTests
{
    private const string RemoveCmdPath = "packaging/Remove.cmd";
    private const string PackageScriptPath = "scripts/package.ps1";
    private const string AppProjectPath = "src/NetworkTester.App/NetworkTester.App.csproj";
    private const string BuildPropsPath = "Directory.Build.props";
    private const string DeployDocPath = "docs/deploy.md";
    private const string RemoveReportTextPath = "src/NetworkTester.Engine/Maintenance/RemoveReportText.cs";
    private const string ExePathVariable = "%NT_EXE%";

    private static readonly byte[] s_utf8Bom = [0xEF, 0xBB, 0xBF];

    [Fact]
    public void RemoveCmd_IsAsciiWithCrlf()
    {
        var bytes = File.ReadAllBytes(RepoFile(RemoveCmdPath));

        bytes.Should().NotBeEmpty();
        bytes.Take(3).Should().NotEqual(s_utf8Bom, "cmd.exe runs a BOM as part of the first command (G5)");
        bytes.Where(b => b >= 0x80).Should().BeEmpty("non-ASCII text prints as mojibake in the console code page (G5)");
        LoneLineFeeds(bytes).Should().Be(0, "cmd.exe mis-parses labels and goto in a file with LF line endings (G5)");
    }

    [Fact]
    public void RemoveCmd_OnlyDeletes_NeverAddsOrChangesRules()
    {
        var text = File.ReadAllText(RepoFile(RemoveCmdPath));
        string[] forbidden =
        [
            "add rule", "set rule", "set allprofiles", "set currentprofile", "New-NetFirewallRule", "Set-NetFirewall",
            "Enable-NetFirewall", "Disable-NetFirewall", "Copy-NetFirewall", "Rename-NetFirewall", "Remove-NetFirewallRule",
        ];

        forbidden.Where(command => text.Contains(command, StringComparison.OrdinalIgnoreCase))
            .Should().BeEmpty("Remove.cmd never adds, enables, disables or changes a rule, and deletes only through netsh by program (RS-1, RS-2)");
    }

    [Fact]
    public void RemoveCmd_DerivesExePathFromItsOwnFolder()
    {
        var text = File.ReadAllText(RepoFile(RemoveCmdPath));

        text.Should().Contain("set \"NT_EXE=%~dp0NetworkTester.exe\"", "the exe path comes from the script's own folder");
        DriveLetterPath().Matches(text).Select(m => m.Value).Should().BeEmpty("no drive-letter path is hard-coded");
        UncPath().Matches(text).Select(m => m.Value).Should().BeEmpty("no network path is hard-coded");
    }

    [Fact]
    public void RemoveCmd_SystemDriveLiteral_IsEscaped()
    {
        var text = File.ReadAllText(RepoFile(RemoveCmdPath));
        var occurrences = SystemDriveWord().Matches(text).ToList();

        occurrences.Should().NotBeEmpty("the rule count expands the %SystemDrive% that Windows stores in some rules' program paths (G9)");
        occurrences.Where(m => !IsEscapedSystemDrive(text, m.Index)).Select(m => LineAt(text, m.Index))
            .Should().BeEmpty("cmd expands a single %SystemDrive% before PowerShell sees it; write %%SystemDrive%% or $env:SystemDrive");
    }

    [Fact]
    public void RemoveCmd_NeverExpandsExePathInsideParenthesisedBlock()
    {
        var code = CommandLines(RemoveCmdPath).ToList();

        code.Should().Contain(line => line.Contains(ExePathVariable, StringComparison.Ordinal), "the scan must see the exe path in use");
        code.Where(line => OutsideQuotes(line).IndexOfAny(['(', ')']) >= 0)
            .Should().BeEmpty("a folder path with ')' closes a parenthesised if/for block early, so Remove.cmd has none and its texts use none (G6)");
    }

    [Fact]
    public void RemoveCmd_UsesNoDotNetMethodCalls()
    {
        var powerShellLines = CommandLines(RemoveCmdPath).Where(line => line.Contains("powershell.exe", StringComparison.OrdinalIgnoreCase)).ToList();

        powerShellLines.Should().NotBeEmpty();
        powerShellLines.Where(line => StaticMethodCall().IsMatch(line))
            .Should().BeEmpty("Constrained Language Mode blocks [Type]::Method() calls; use cmdlets, operators and $env: only (G12)");
    }

    [Fact]
    public void RemoveCmd_DeleteArguments_MatchPlatformRemover()
    {
        var code = CommandLines(RemoveCmdPath).ToList();
        var netshLines = code.Where(line => line.Contains("netsh", StringComparison.OrdinalIgnoreCase)).ToList();

        netshLines.Should().ContainSingle("Remove.cmd runs exactly one netsh command");
        var match = NetshArguments().Match(netshLines[0]);
        match.Success.Should().BeTrue("the netsh line is '{0}'", netshLines[0]);
        var arguments = match.Groups["arguments"].Value.Replace(ExePathVariable, "{0}", StringComparison.Ordinal);
        arguments.Should().Be(NetshFirewallRuleRemover.DeleteRuleArgumentsFormat, "Remove.cmd and the in-app remover delete the same rule set (RS-1)");

        code.Where(line => line.Contains("delete rule", StringComparison.OrdinalIgnoreCase))
            .Should().OnlyContain(line => line.Contains("program=\"" + ExePathVariable + "\"", StringComparison.Ordinal), "every delete is filtered by this exe");
        code.Where(line => line.Contains("name=all", StringComparison.OrdinalIgnoreCase))
            .Should().OnlyContain(line => line.Contains("program=", StringComparison.OrdinalIgnoreCase), "name=all never goes without program=");
        code.Where(line => line.Contains("program=", StringComparison.OrdinalIgnoreCase))
            .Should().OnlyContain(line => line.Contains("program=\"" + ExePathVariable + "\"", StringComparison.Ordinal), "no other program path");
    }

    [Fact]
    public void RemoveCmd_CngFallback_DeletesOnlyNetworkTesterKeys()
    {
        var code = CommandLines(RemoveCmdPath).ToList();
        var keyLines = code.Where(line => line.Contains("-delkey", StringComparison.OrdinalIgnoreCase)).ToList();

        keyLines.Should().ContainSingle("one step deletes leftover keys (spike report 3, strategy e')");
        var keyLine = keyLines[0];
        keyLine.Should().Contain("'^" + WindowsCertificateLoader.KeyNamePrefix + "[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$'", "only keys named NetworkTester-<device id> are deleted");
        keyLine.Should().Contain("-user -csp $ksp -delkey $k", "the key is deleted through the key storage provider by name, in this user's store");
        keyLine.Should().Contain("$ksp = 'Microsoft Software Key Storage Provider'");
        keyLine.Should().Contain("Get-Process -Name NetworkTester", "a running app's key is left to the app");
        code.Where(line => KeyFolderDeletion().IsMatch(line)).Should().BeEmpty("nothing under Crypto\\Keys is deleted as a file");

        var keyIndex = code.IndexOf(keyLine);
        var elevationIndex = code.FindIndex(line => line.Contains("-Verb RunAs", StringComparison.Ordinal));
        elevationIndex.Should().BeGreaterThan(keyIndex, "the key is deleted as the signed-in user, before elevation");
    }

    [Fact]
    public void RemoveCmd_FinalMessage_MatchesInAppWording()
    {
        var text = File.ReadAllText(RepoFile(RemoveCmdPath));
        var inApp = InAppFinalLine().Match(File.ReadAllText(RepoFile(RemoveReportTextPath)));
        inApp.Success.Should().BeTrue("RemoveReportText.Final is the in-app wording (PRP 20)");
        var firstSentence = inApp.Groups["text"].Value.Split(". ")[0] + ".";

        firstSentence.Should().Be("Nothing of Network Tester remains outside this folder.");
        text.Should().Contain("echo " + firstSentence + " You can now delete the folder.", "the script states the same fact, adapted for a script (FEATURES 2.7.7)");
        text.Should().Contain("echo Administrator approval was not given. Nothing was removed.", "G8");
    }

    [Fact]
    public void PackageScript_NeverWritesVersion()
    {
        var text = string.Join("\n", PowerShellCode(PackageScriptPath));

        text.Should().Contain("-getProperty:Version", "the version is read from the project");
        VersionWrite().Matches(text).Select(m => m.Value).Should().BeEmpty("the version is the user's; packaging never sets or writes it");
        PropsOrProjectWrite().Matches(text).Select(m => m.Value).Should().BeEmpty("packaging never writes a .props or .csproj file");
    }

    [Fact]
    public void PackageScript_UsesPortablePublishFlags()
    {
        var code = PowerShellCode(PackageScriptPath).ToList();
        var publishLines = code.Where(line => line.TrimStart().StartsWith("dotnet publish", StringComparison.Ordinal)).ToList();

        publishLines.Should().ContainSingle("one project is published");
        publishLines[0].Should().Contain("dotnet publish $proj ")
            .And.Contain("-r win-x64")
            .And.Contain("--self-contained true")
            .And.Contain("-p:PublishSingleFile=false")
            .And.Contain("-p:PublishTrimmed=false");
        code.Should().ContainSingle(line => line.Contains("$proj ", StringComparison.Ordinal) && line.Contains("= Join-Path", StringComparison.Ordinal))
            .Which.Should().Contain("'" + AppProjectPath + "'", "only the App project is published");
    }

    [Fact]
    public void AppProject_DoesNotEnableSingleFileOrTrimming()
    {
        string[] selfExtracting = ["PublishSingleFile", "PublishTrimmed", "IncludeNativeLibrariesForSelfExtract", "IncludeAllContentForSelfExtract"];
        var properties = new[] { AppProjectPath, BuildPropsPath }
            .SelectMany(path => XDocument.Load(RepoFile(path)).Descendants().Select(element => (Path: path, Element: element)))
            .ToList();

        properties.Where(p => selfExtracting.Contains(p.Element.Name.LocalName) && p.Element.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
            .Select(p => $"{p.Path}: {p.Element.Name.LocalName}")
            .Should().BeEmpty("single-file publish unpacks into %TEMP%\\.net and WPF cannot be trimmed (G1, G2)");
        properties.Where(p => p.Element.Name.LocalName is "Version" && p.Path == AppProjectPath).Should().BeEmpty("the App project never sets its own version");
        foreach (var name in new[] { "PublishDocumentationFile", "PublishReferencesDocumentationFiles" })
        {
            properties.Should().ContainSingle(p => p.Path == AppProjectPath && p.Element.Name.LocalName == name)
                .Which.Element.Value.Should().Be("false", "no XML doc file lands in the portable folder (G4)");
        }
    }

    [Fact]
    public void Scripts_AreAscii()
    {
        var files = Directory.GetFiles(RepoFile("scripts"), "*.ps1")
            .Concat(Directory.GetFiles(RepoFile("packaging")))
            .ToList();

        files.Should().Contain(path => path.EndsWith("package.ps1", StringComparison.Ordinal))
            .And.Contain(path => path.EndsWith("verify-portable.ps1", StringComparison.Ordinal))
            .And.Contain(path => path.EndsWith("Remove.cmd", StringComparison.Ordinal));
        files.Where(path => File.ReadAllBytes(path).Any(b => b >= 0x80)).Select(System.IO.Path.GetFileName)
            .Should().BeEmpty("Windows PowerShell 5.1 reads BOM-less UTF-8 as the ANSI code page (G11)");
        files.Where(path => LoneLineFeeds(File.ReadAllBytes(path)) > 0).Select(System.IO.Path.GetFileName)
            .Should().BeEmpty(".editorconfig: .cmd and .ps1 files are CRLF");
    }

    [Fact]
    public void DeployDoc_UsesPlaceholdersOnly()
    {
        var text = File.ReadAllText(RepoFile(DeployDocPath));

        text.Should().Contain(@"C:\Tools\NetworkTester").And.Contain("HQ").And.Contain("Branch-02").And.Contain("10.20.0.5");
        Ipv4Literal().Matches(text).Select(m => m.Value).Where(ip => !IsDocumentationAddress(ip))
            .Should().BeEmpty("addresses are 10.x, 127.x or the documentation ranges (CLAUDE.md § Conventions)");
        HostName().Matches(text).Select(m => m.Value)
            .Where(host => !host.EndsWith(".example.lan", StringComparison.OrdinalIgnoreCase) && !host.EndsWith(".example", StringComparison.OrdinalIgnoreCase))
            .Should().BeEmpty("host names end in .example.lan or .example");
        NumberedDeviceName().Matches(text).Select(m => m.Value).Where(name => !BranchName().IsMatch(name))
            .Should().BeEmpty("device names are HQ, Branch-NN or DR-Site");
    }

    private static string RepoFile(string relativePath) => System.IO.Path.Combine(RepositoryRootLocator.Path, relativePath);

    /// <summary>The non-comment lines of a .cmd file.</summary>
    private static IEnumerable<string> CommandLines(string relativePath) =>
        File.ReadAllLines(RepoFile(relativePath))
            .Where(line => line.Trim().Length > 0 && !line.TrimStart().StartsWith("rem ", StringComparison.OrdinalIgnoreCase) && !line.TrimStart().StartsWith("::", StringComparison.Ordinal));

    /// <summary>The lines of a .ps1 file outside its comment-based help block and # comment lines.</summary>
    private static IEnumerable<string> PowerShellCode(string relativePath)
    {
        var inHelp = false;
        foreach (var line in File.ReadAllLines(RepoFile(relativePath)))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("<#", StringComparison.Ordinal))
            {
                inHelp = true;
            }

            if (!inHelp && !trimmed.StartsWith('#'))
            {
                yield return line;
            }

            if (trimmed.EndsWith("#>", StringComparison.Ordinal))
            {
                inHelp = false;
            }
        }
    }

    private static string OutsideQuotes(string line) => QuotedSpan().Replace(line, string.Empty);

    private static int LoneLineFeeds(byte[] bytes) => bytes.Where((b, i) => b == (byte)'\n' && (i == 0 || bytes[i - 1] != (byte)'\r')).Count();

    private static bool IsEscapedSystemDrive(string text, int index)
    {
        const string word = "SystemDrive";
        var doubled = index >= 2 && text.AsSpan(index - 2, 2).SequenceEqual("%%") && text.AsSpan(index + word.Length).StartsWith("%%");
        var variable = index >= 5 && text.AsSpan(index - 5, 5).SequenceEqual("$env:");
        return doubled || variable;
    }

    private static string LineAt(string text, int index)
    {
        var start = text.LastIndexOf('\n', index) + 1;
        var end = text.IndexOf('\r', index);
        return text[start..(end < 0 ? text.Length : end)];
    }

    private static bool IsDocumentationAddress(string text)
    {
        if (!IPAddress.TryParse(text, out var address))
        {
            return true;
        }

        var b = address.GetAddressBytes();
        return b[0] is 10 or 127
            || (b[0] == 192 && b[1] == 0 && b[2] == 2)
            || (b[0] == 198 && b[1] == 51 && b[2] == 100)
            || (b[0] == 203 && b[1] == 0 && b[2] == 113)
            || text.Equals(IPAddress.Any.ToString(), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"[A-Za-z]:\\")]
    private static partial Regex DriveLetterPath();

    [GeneratedRegex(@"\\\\[A-Za-z0-9][A-Za-z0-9.-]*\\")]
    private static partial Regex UncPath();

    [GeneratedRegex("SystemDrive")]
    private static partial Regex SystemDriveWord();

    [GeneratedRegex("\"[^\"]*\"")]
    private static partial Regex QuotedSpan();

    [GeneratedRegex(@"\[[A-Za-z_][A-Za-z0-9_.]*\]::")]
    private static partial Regex StaticMethodCall();

    [GeneratedRegex("^netsh (?<arguments>advfirewall .*?program=\"[^\"]*\")")]
    private static partial Regex NetshArguments();

    [GeneratedRegex(@"(Remove-Item|\bdel\b|\berase\b|\brd\b|\brmdir\b).*Crypto", RegexOptions.IgnoreCase)]
    private static partial Regex KeyFolderDeletion();

    [GeneratedRegex("public const string Final = \"(?<text>[^\"]*)\";")]
    private static partial Regex InAppFinalLine();

    [GeneratedRegex(@"[-/]p:Version|<Version>|Set-Content[^\r\n]*\$props|Out-File[^\r\n]*\$props", RegexOptions.IgnoreCase)]
    private static partial Regex VersionWrite();

    [GeneratedRegex(@"(Set-Content|Out-File|Add-Content|WriteAllText)[^\r\n]*\.(props|csproj)", RegexOptions.IgnoreCase)]
    private static partial Regex PropsOrProjectWrite();

    [GeneratedRegex(@"\b\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}\b")]
    private static partial Regex Ipv4Literal();

    [GeneratedRegex(@"\b(?:[A-Za-z0-9-]+\.)+(?:lan|local|corp|internal|intranet|com|net|org|example)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HostName();

    [GeneratedRegex(@"\b[A-Z][a-z]+-\d{2,}\b")]
    private static partial Regex NumberedDeviceName();

    [GeneratedRegex(@"^Branch-\d{2,}$")]
    private static partial Regex BranchName();
}
