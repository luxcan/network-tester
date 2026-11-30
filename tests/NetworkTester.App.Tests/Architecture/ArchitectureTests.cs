using System.Reflection;
using System.Xml.Linq;
using NetworkTester.Domain;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Architecture;

/// <summary>
/// Keeps the locked dependency direction (CLAUDE.md § Solution layout) true. Assembly metadata elides unused
/// references (PRP 00 G10), so metadata proves only the negative directions; the .csproj text proves the graph.
/// </summary>
public class ArchitectureTests
{
    private const string Domain = "NetworkTester.Domain";
    private const string Protocol = "NetworkTester.Protocol";
    private const string Engine = "NetworkTester.Engine";
    private const string PlatformWindows = "NetworkTester.Platform.Windows";
    private const string Storage = "NetworkTester.Storage";
    private const string App = "NetworkTester.App";
    private const string AppAssembly = "NetworkTester";

    private static readonly string[] s_wpf = ["PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml"];

    private static readonly string[] s_projectFolders = ["src", "spike", "tests"];

    private static readonly Dictionary<string, string[]> s_lockedProjectReferences = new()
    {
        [Domain] = [],
        [Protocol] = [Domain],
        [Engine] = [Protocol, Domain],
        [PlatformWindows] = [Engine],
        [Storage] = [Engine, Domain],
        [App] = [Domain, Protocol, Engine, PlatformWindows, Storage],
    };

    [Fact]
    public void Domain_ReferencesNoProjectOrPackage()
    {
        var names = typeof(AssemblyMarker).Assembly.GetReferencedAssemblies().Select(r => r.Name!).ToList();

        names.Should().NotBeEmpty();
        names.Should().OnlyContain(n => n.StartsWith("System", StringComparison.Ordinal) || n == "netstandard");
        names.Should().NotContain(n => n.StartsWith("NetworkTester.", StringComparison.Ordinal)
            || n.StartsWith("Microsoft.", StringComparison.Ordinal));

        var project = LoadSourceProject(Domain);
        project.Descendants("PackageReference").Should().BeEmpty();
        project.Descendants("ProjectReference").Should().BeEmpty();
    }

    [Fact]
    public void Protocol_DoesNotReferenceEngineStoragePlatformOrApp()
    {
        ReferencedNamesOf(Protocol).Should().NotIntersectWith([Engine, Storage, PlatformWindows, AppAssembly]);
    }

    [Fact]
    public void ProtocolAssembly_ReferencesOnlyDomainAndBcl()
    {
        var names = ReferencedNamesOf(Protocol);

        names.Should().Contain(Domain);
        names.Should().OnlyContain(n => n == Domain || n.StartsWith("System", StringComparison.Ordinal) || n == "netstandard");

        var project = LoadSourceProject(Protocol);
        project.Descendants("PackageReference").Should().BeEmpty("Protocol is BCL-only (PRP 06)");
        ProjectReferenceNamesOf(project).Should().Equal(Domain);
    }

    [Fact]
    public void Engine_HasNoWpfEfCoreOrRegistryReference()
    {
        var names = ReferencedNamesOf(Engine);

        names.Should().NotIntersectWith(s_wpf);
        names.Should().NotContain(n => n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        names.Should().NotContain("Microsoft.Win32.Registry");
    }

    [Fact]
    public void Engine_DoesNotReferenceStoragePlatformOrApp()
    {
        ReferencedNamesOf(Engine).Should().NotIntersectWith([Storage, PlatformWindows, AppAssembly]);
    }

    [Fact]
    public void StorageAndPlatform_DoNotReferenceEachOtherOrApp()
    {
        var storage = ReferencedNamesOf(Storage);
        storage.Should().NotIntersectWith([PlatformWindows, AppAssembly]);
        storage.Should().NotIntersectWith(s_wpf);

        var platform = ReferencedNamesOf(PlatformWindows);
        platform.Should().NotIntersectWith([Storage, AppAssembly]);
        platform.Should().NotIntersectWith(s_wpf);
    }

    [Fact]
    public void ProjectReferences_MatchLockedDirection()
    {
        foreach (var (project, expected) in s_lockedProjectReferences)
        {
            ProjectReferenceNamesOf(LoadSourceProject(project))
                .Should().BeEquivalentTo(expected, because: "{0} must reference exactly the locked set", project);
        }
    }

    [Fact]
    public void EngineProject_IsPlainNet10WithoutWpfOrEfPackages()
    {
        var engine = LoadSourceProject(Engine);

        engine.Descendants("TargetFramework").Select(e => e.Value.Trim()).Should().Equal("net10.0");
        engine.Descendants("UseWPF").Should().BeEmpty();
        PackageReferencesOf(engine).Should()
            .NotContain(p => p.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public void NoProjectFile_HasPackageVersionAttribute()
    {
        var offenders = AllProjectFiles()
            .SelectMany(path => XDocument.Load(path).Descendants("PackageReference")
                .Where(p => p.Attribute("Version") is not null || p.Element("Version") is not null)
                .Select(p => Path.GetFileName(path) + ": " + (string?)p.Attribute("Include")))
            .ToList();

        offenders.Should().BeEmpty("versions live in Directory.Packages.props only (NU1008)");
    }

    [Fact]
    public void NoProject_ReferencesTheSpike()
    {
        var offenders = AllProjectFiles()
            .Where(path => ProjectReferenceNamesOf(XDocument.Load(path)).Contains("NetworkTester.Spike"))
            .Select(Path.GetFileName)
            .ToList();

        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Spike_ReferencesNoSourceProject()
    {
        var spike = XDocument.Load(
            Path.Combine(RepositoryRootLocator.Path, "spike", "NetworkTester.Spike", "NetworkTester.Spike.csproj"));

        spike.Descendants("ProjectReference").Should().BeEmpty("the Spike proves platform facts on its own");
    }

    private static List<string> ReferencedNamesOf(string assemblyName) =>
        [.. Assembly.Load(new AssemblyName(assemblyName)).GetReferencedAssemblies().Select(r => r.Name!)];

    private static XDocument LoadSourceProject(string project) =>
        XDocument.Load(Path.Combine(RepositoryRootLocator.Path, "src", project, project + ".csproj"));

    private static List<string> ProjectReferenceNamesOf(XDocument project) =>
        [.. project.Descendants("ProjectReference")
            .Select(p => Path.GetFileNameWithoutExtension(((string?)p.Attribute("Include") ?? string.Empty).Replace('\\', '/')))];

    private static List<string> PackageReferencesOf(XDocument project) =>
        [.. project.Descendants("PackageReference").Select(p => (string?)p.Attribute("Include") ?? string.Empty)];

    private static List<string> AllProjectFiles() =>
        [.. s_projectFolders
            .Select(folder => Path.Combine(RepositoryRootLocator.Path, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories))];
}
