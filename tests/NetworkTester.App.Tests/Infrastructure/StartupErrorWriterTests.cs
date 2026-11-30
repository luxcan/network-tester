using System.Text.RegularExpressions;
using NetworkTester.App.Infrastructure;
using NetworkTester.Engine.Hosting;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Infrastructure;

public sealed class StartupErrorWriterTests
{
    [Fact]
    public void TryWrite_WritesOneLineInsideDataFolder()
    {
        using var sandbox = new SandboxFolder();
        var paths = new AppPaths(sandbox.AppDirectory);
        var error = new InvalidOperationException("file is not a database\r\nsecond line");

        var written = StartupErrorWriter.TryWrite(paths, error, TestTimes.NewFakeTime());

        written.Should().BeTrue();
        File.Exists(paths.StartupErrorPath).Should().BeTrue();
        Path.GetDirectoryName(paths.StartupErrorPath).Should().Be(paths.DataDirectory);
        sandbox.FilesOutsideAppDirectory().Should().BeEmpty();
        var lines = File.ReadAllLines(paths.StartupErrorPath);
        lines.Should().ContainSingle()
            .Which.Should().Be("2026-01-15T09:12:00Z InvalidOperationException: file is not a database second line");
        Regex.IsMatch(lines[0], @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z ").Should().BeTrue();
    }

    [Fact]
    public void TryWrite_Twice_Overwrites()
    {
        using var sandbox = new SandboxFolder();
        var paths = new AppPaths(sandbox.AppDirectory);
        var time = TestTimes.NewFakeTime();

        StartupErrorWriter.TryWrite(paths, new IOException("first"), time);
        StartupErrorWriter.TryWrite(paths, new IOException("second"), time);

        File.ReadAllLines(paths.StartupErrorPath).Should().ContainSingle().Which.Should().EndWith("IOException: second");
    }
}
