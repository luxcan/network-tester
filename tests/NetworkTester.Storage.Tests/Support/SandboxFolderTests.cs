using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Support;

public sealed class SandboxFolderTests
{
    [Fact]
    public void Dispose_RemovesRootAfterCleanups()
    {
        var sandbox = new SandboxFolder();
        var file = Path.Combine(sandbox.AppDirectory, "data", "held.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var stream = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
        var cleanupSawFolder = false;
        sandbox.RegisterCleanup(() =>
        {
            cleanupSawFolder = Directory.Exists(sandbox.Root);
            stream.Dispose();
        });

        sandbox.Dispose();

        cleanupSawFolder.Should().BeTrue("cleanups run before the folder is deleted");
        Directory.Exists(sandbox.Root).Should().BeFalse();
    }

    [Fact]
    public void AppDirectory_IsUnderTestBinaries_NotTemp()
    {
        using var sandbox = new SandboxFolder();
        var temp = Environment.GetEnvironmentVariable("TEMP");

        sandbox.AppDirectory.Should().StartWith(AppContext.BaseDirectory);
        Directory.Exists(sandbox.AppDirectory).Should().BeTrue();
        if (!string.IsNullOrEmpty(temp))
        {
            sandbox.AppDirectory.Should().NotStartWith(Path.GetFullPath(temp));
        }
    }

    [Fact]
    public void FilesOutsideAppDirectory_FileWrittenBesideApp_IsReported()
    {
        using var sandbox = new SandboxFolder();
        File.WriteAllText(Path.Combine(sandbox.Root, "stray.txt"), "x");
        Directory.CreateDirectory(Path.Combine(sandbox.AppDirectory, "data"));
        File.WriteAllText(Path.Combine(sandbox.AppDirectory, "data", "inside.txt"), "x");

        sandbox.FilesOutsideAppDirectory().Should().Equal("stray.txt");
        sandbox.AllFiles().Should().Equal(Path.Combine("data", "inside.txt"));
    }

    [Fact]
    public void Dispose_CleanupThrows_StillDeletesAndRethrows()
    {
        var sandbox = new SandboxFolder();
        sandbox.RegisterCleanup(() => throw new InvalidOperationException("cleanup failed"));

        var act = sandbox.Dispose;

        act.Should().Throw<AggregateException>().WithInnerException<InvalidOperationException>();
        Directory.Exists(sandbox.Root).Should().BeFalse();
    }
}
