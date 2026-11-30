using System.Text.RegularExpressions;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Domain.Tests;

public partial class DefaultsTests
{
    private const string DomainProject = "NetworkTester.Domain";
    private const string DefaultsFile = "src/NetworkTester.Domain/NetworkTesterDefaults.cs";

    [Fact]
    public void Ports_AreControl47200_Data47201()
    {
        NetworkTesterDefaults.ControlPort.Should().Be(47200);
        NetworkTesterDefaults.DataPort.Should().Be(47201);
    }

    [Fact]
    public void NoNumericDefaultLiteral_OutsideDefaults()
    {
        var files = SourceScanner.Files(DomainProject).Where(file => file != DefaultsFile).ToList();
        files.Should().NotBeEmpty();
        SourceScanner.Files(DomainProject).Should().Contain(DefaultsFile, "the scan must exclude exactly the defaults file");

        SourceScanner.Find(files, DefaultLiteral()).Should().BeEmpty();
    }

    [Fact]
    public void NoNumericDefaultLiteral_ScannerFindsAPlantedLiteral()
    {
        const string planted = "namespace X;\r\ninternal static class Y\r\n{\r\n    public const int Port = 47200;\r\n}\r\n";

        SourceScanner.FindInText("src/X.cs", planted, DefaultLiteral()).Should().ContainSingle();
    }

    [GeneratedRegex(@"(?<![\w.])(47200|47201|1300|1472|1452|548|1232|8972|8952|256_?000)(?![\w.])", RegexOptions.CultureInvariant)]
    private static partial Regex DefaultLiteral();
}
