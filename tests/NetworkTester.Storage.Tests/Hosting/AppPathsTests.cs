using NetworkTester.Engine.Hosting;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Hosting;

public sealed class AppPathsTests
{
    [Fact]
    public void AppPaths_FromDirectory_ComposesDataPathsInsideIt()
    {
        using var sandbox = new SandboxFolder();

        var paths = new AppPaths(sandbox.AppDirectory + Path.DirectorySeparatorChar);

        paths.AppDirectory.Should().Be(sandbox.AppDirectory, "the trailing separator is trimmed");
        var inside = paths.AppDirectory + Path.DirectorySeparatorChar;
        paths.DataDirectory.Should().Be(inside + "data");
        paths.DatabasePath.Should().Be(Path.Combine(inside + "data", "networktester.db"));
        paths.IdentityKeyPath.Should().Be(Path.Combine(inside + "data", "identity.key"));
        paths.StartupErrorPath.Should().Be(Path.Combine(inside + "data", "startup-error.txt"));
    }

    [Theory]
    [InlineData("app")]
    [InlineData(@"relative\app")]
    [InlineData("")]
    public void AppPaths_RelativeDirectory_Throws(string directory)
    {
        var act = () => new AppPaths(directory);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void EnsureDataDirectory_FreshFolder_CreatesOnlyDataFolder()
    {
        using var sandbox = new SandboxFolder();
        var paths = new AppPaths(sandbox.AppDirectory);

        paths.EnsureDataDirectory();

        Directory.Exists(paths.DataDirectory).Should().BeTrue();
        Directory.GetFileSystemEntries(sandbox.AppDirectory).Should().Equal(paths.DataDirectory);
    }
}
