using System.Globalization;
using System.Reflection;
using NetworkTester.Platform.Windows.Firewall;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.PlatformWindows.Firewall;

public sealed class FirewallRulePathMatcherTests : IDisposable
{
    private const string Exe = @"C:\Tools\NetworkTester\NetworkTester.exe";

    private readonly SandboxFolder _sandbox = new();

    public void Dispose() => _sandbox.Dispose();

    [Theory]
    [InlineData(@"C:\Tools\Other\Other.exe")]
    [InlineData(@"C:\Tools\NetworkTester2\NetworkTester.exe")]
    [InlineData(@"C:\Tools\NetworkTester\NetworkTester.exe.bak")]
    [InlineData(@"C:\Tools\NetworkTester")]
    [InlineData("")]
    [InlineData(null)]
    public void FirewallRulePathMatcher_OtherExeSiblingFolderOrPrefix_DoesNotMatch(string? ruleProgram)
    {
        FirewallRulePathMatcher.Matches(ruleProgram, Exe).Should().BeFalse();
    }

    [Theory]
    [InlineData(@"c:\tools\networktester\NETWORKTESTER.EXE")]
    [InlineData(@"C:\Tools\NetworkTester\..\NetworkTester\NetworkTester.exe")]
    [InlineData(@"""C:\Tools\NetworkTester\NetworkTester.exe""")]
    public void FirewallRulePathMatcher_CaseDotsAndQuotes_Match(string ruleProgram)
    {
        FirewallRulePathMatcher.Matches(ruleProgram, Exe).Should().BeTrue();
    }

    [Fact]
    public void FirewallRulePathMatcher_EnvVarsCaseAndShortNames_Match()
    {
        var folder = Path.Combine(_sandbox.AppDirectory, "Network Tester Portable Copy");
        Directory.CreateDirectory(folder);
        var exe = Path.Combine(folder, "NetworkTester.exe");
        File.WriteAllBytes(exe, [0]);
        var variable = Environment.GetEnvironmentVariable("SystemDrive");
        variable.Should().NotBeNullOrEmpty();
        var withVariable = "%SystemDrive%" + exe[variable!.Length..];
        var shortPath = ShortPathOf(exe);

        FirewallRulePathMatcher.Matches(withVariable.ToUpperInvariant(), exe).Should().Be(exe.StartsWith(variable, StringComparison.OrdinalIgnoreCase));
        FirewallRulePathMatcher.Matches(shortPath, exe).Should().BeTrue("a rule stored with the 8.3 name ({0}) is the same program", shortPath);
        FirewallRulePathMatcher.Matches(exe, shortPath).Should().BeTrue();
    }

    [Fact]
    public void NetshCommand_PathWithSpaces_QuotedOnce()
    {
        var arguments = NetshCommand.DeleteRuleArguments(@"C:\Site Tools\A&B %X%\NetworkTester.exe");

        arguments.Should().Be(@"advfirewall firewall delete rule name=all program=""C:\Site Tools\A&B %X%\NetworkTester.exe""");
    }

    [Theory]
    [InlineData(@"C:\Tools\Net""Tester.exe")]
    [InlineData(@"NetworkTester.exe")]
    public void NetshCommand_PathWithQuote_Rejected(string path)
    {
        var build = () => NetshCommand.DeleteRuleArguments(path);

        build.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0x041000u, true)]
    [InlineData(0x060100u, false)]
    [InlineData(0x061000u, true)]
    [InlineData(0x040000u, false)]
    [InlineData(0x042000u, true)]
    public void ProductStateDecoder_SpikeRecordedValues_DecodeOnOff(uint state, bool on)
    {
        ProductStateDecoder.IsOn(state).Should().Be(on);
    }

    /// <summary>The 8.3 form Windows keeps for the file (Scripting.FileSystemObject, read-only); the long path when 8.3 names are off.</summary>
    private static string ShortPathOf(string path)
    {
        var type = Type.GetTypeFromProgID("Scripting.FileSystemObject", throwOnError: true)!;
        var fso = Activator.CreateInstance(type)!;
        var file = type.InvokeMember("GetFile", BindingFlags.InvokeMethod, null, fso, [path], CultureInfo.InvariantCulture)!;
        return (string)file.GetType().InvokeMember("ShortPath", BindingFlags.GetProperty, null, file, null, CultureInfo.InvariantCulture)!;
    }
}
