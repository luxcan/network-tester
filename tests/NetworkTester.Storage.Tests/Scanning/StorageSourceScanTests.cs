using System.Text.RegularExpressions;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Scanning;

/// <summary>Storage and AppPaths compose every path from IAppPaths: no known folder, %TEMP% or registry (CLAUDE.md § Portability).</summary>
public sealed partial class StorageSourceScanTests
{
    [Fact]
    public void StorageSource_UsesNoKnownFolderTempOrRegistryApis()
    {
        var files = SourceScanner.Files("NetworkTester.Storage")
            .Append("src/NetworkTester.Engine/Hosting/AppPaths.cs")
            .ToList();
        files.Should().Contain(file => file.EndsWith("DatabaseInitializer.cs", StringComparison.Ordinal), "the scan must visit Storage (G10)");

        var offenders = SourceScanner.Find(files, KnownFolderTempOrRegistry()).Select(match => match.ToString()).ToList();

        offenders.Should().BeEmpty();
    }

    [GeneratedRegex(@"\bGetFolderPath\b|\bSpecialFolder\b|\bGetTempPath\b|\bGetTempFileName\b|\bRegistry\b", RegexOptions.CultureInvariant)]
    private static partial Regex KnownFolderTempOrRegistry();
}
