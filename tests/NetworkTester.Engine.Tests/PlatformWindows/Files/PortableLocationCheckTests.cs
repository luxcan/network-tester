using System.Security.AccessControl;
using System.Security.Principal;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Files;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.PlatformWindows.Files;

public sealed class PortableLocationCheckTests
{
    private static readonly Func<string, bool> s_local = _ => false;

    [Fact]
    public void PortableLocationCheck_UnderProgramFiles_ReturnsProgramFiles()
    {
        var probed = false;

        var result = PortableLocationCheck.Classify(
            @"D:\Apps\Programs\NetworkTester", [@"D:\Apps\Programs\", @"D:\Apps\Programs (x86)"], s_local, () => probed = true);

        result.Kind.Should().Be(LocationCheckKind.ProgramFiles);
        result.Text.Should().StartWith("Network Tester cannot run from Program Files:");
        probed.Should().BeFalse("the Program Files test runs before the write probe (G11)");
    }

    [Theory]
    [InlineData(@"D:\Apps\Programs Extra\NetworkTester")]
    [InlineData(@"D:\Apps\NetworkTester")]
    public void PortableLocationCheck_SiblingOfProgramFiles_IsNotProgramFiles(string folder)
    {
        var result = PortableLocationCheck.Classify(folder, [@"D:\Apps\Programs"], s_local, () => true);

        result.Should().Be(LocationCheckResult.Ok);
    }

    [Fact]
    public void PortableLocationCheck_UncPath_ReturnsNetworkShare()
    {
        var result = new PortableLocationCheck().Check(@"\\branch02.example.lan\tools\NetworkTester");

        result.Kind.Should().Be(LocationCheckKind.NetworkShare);
        result.Text.Should().StartWith("Network Tester cannot run from a network share:");
    }

    [Fact]
    public void PortableLocationCheck_DeviceUncPath_ReturnsNetworkShare()
    {
        var result = new PortableLocationCheck().Check(@"\\?\UNC\branch02.example.lan\tools\NetworkTester");

        result.Kind.Should().Be(LocationCheckKind.NetworkShare);
    }

    [Theory]
    [InlineData(@"\\?\C:\Tools\NetworkTester", @"C:\Tools\NetworkTester")]
    [InlineData(@"\\.\C:\Tools\NetworkTester", @"C:\Tools\NetworkTester")]
    [InlineData(@"\\?\UNC\branch02.example.lan\tools", @"\\branch02.example.lan\tools")]
    [InlineData(@"C:\Tools\NetworkTester", @"C:\Tools\NetworkTester")]
    public void PortableLocationCheck_WithoutDevicePrefix_GivesThePlainPath(string path, string expected)
    {
        PortableLocationCheck.WithoutDevicePrefix(path).Should().Be(expected);
    }

    [Fact]
    public void PortableLocationCheck_DeviceLocalPath_IsNotANetworkPath()
    {
        var local = PortableLocationCheck.WithoutDevicePrefix(@"\\?\C:\Tools\NetworkTester");

        PortableLocationCheck.IsNetworkPath(local).Should().BeFalse();
    }

    [Fact]
    public void PortableLocationCheck_ReadOnlyFolder_ReturnsNotWritable()
    {
        using var sandbox = new SandboxFolder();
        var folder = new DirectoryInfo(sandbox.AppDirectory);
        var user = WindowsIdentity.GetCurrent().User!;
        var deny = new FileSystemAccessRule(
            user,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Deny);
        var acl = folder.GetAccessControl();
        acl.AddAccessRule(deny);
        folder.SetAccessControl(acl);
        sandbox.RegisterCleanup(() =>
        {
            var restored = folder.GetAccessControl();
            restored.RemoveAccessRule(deny);
            folder.SetAccessControl(restored);
        });

        var result = new PortableLocationCheck().Check(sandbox.AppDirectory);

        result.Kind.Should().Be(LocationCheckKind.NotWritable);
        result.Text.Should().Be(
            $"Network Tester cannot write to {sandbox.AppDirectory}. It keeps its data in a data folder next to the app. " +
            "Copy the folder to a writable local folder and run it there.");
    }

    [Fact]
    public void PortableLocationCheck_WritableLocalFolder_ReturnsOk_AndLeavesNoProbeFile()
    {
        using var sandbox = new SandboxFolder();

        var result = new PortableLocationCheck().Check(sandbox.AppDirectory);

        result.IsOk.Should().BeTrue();
        result.Text.Should().BeEmpty();
        sandbox.AllFiles().Should().BeEmpty("the .write-test probe is deleted");
        sandbox.FilesOutsideAppDirectory().Should().BeEmpty();
    }
}
