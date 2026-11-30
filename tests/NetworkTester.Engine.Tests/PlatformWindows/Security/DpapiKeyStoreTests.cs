using System.Security.Cryptography;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Security;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.PlatformWindows.Security;

[Trait("Category", "Platform")]
public sealed class DpapiKeyStoreTests
{
    private static readonly byte[] s_blob = [1, 2, 3, 4, 5, 6, 7, 8];

    [Fact]
    public void DpapiKeyStore_SaveThenLoad_ReturnsLoaded()
    {
        using var sandbox = new SandboxFolder();
        var path = KeyPath(sandbox);
        var store = new DpapiKeyStore();

        store.Save(path, s_blob);
        var loaded = store.TryLoad(path);

        loaded.Should().BeOfType<KeyLoadResult.Loaded>().Which.PlaintextBlob.Should().Equal(s_blob);
        File.ReadAllBytes(path).AsSpan(0, 4).ToArray().Should().Equal("NTK1"u8.ToArray());
        File.ReadAllBytes(path).AsSpan(4).IndexOf(s_blob).Should().Be(-1, "the blob is never stored in the clear");
        loaded.ToString().Should().NotContain("1, 2, 3").And.Contain("redacted");
    }

    [Fact]
    public void DpapiKeyStore_BlobProtectedWithOtherEntropy_ReturnsNotForThisUser()
    {
        using var sandbox = new SandboxFolder();
        var path = KeyPath(sandbox);
        var foreign = ProtectedData.Protect(s_blob, "another user or PC"u8.ToArray(), DataProtectionScope.CurrentUser);
        File.WriteAllBytes(path, [.. "NTK1"u8, 1, .. foreign]);

        new DpapiKeyStore().TryLoad(path).Should().BeOfType<KeyLoadResult.NotForThisUser>();
    }

    [Theory]
    [InlineData("XXXX")]
    [InlineData("NTK1")]
    [InlineData("NTK")]
    public void DpapiKeyStore_WrongMagic_ReturnsCorrupt(string header)
    {
        using var sandbox = new SandboxFolder();
        var path = KeyPath(sandbox);
        byte[] content = header == "NTK1" ? [.. "NTK1"u8, 9, 1, 2, 3] : [.. System.Text.Encoding.ASCII.GetBytes(header), 1, 2, 3];
        File.WriteAllBytes(path, content);

        new DpapiKeyStore().TryLoad(path).Should().BeOfType<KeyLoadResult.Corrupt>();
    }

    [Fact]
    public void DpapiKeyStore_MissingFile_ReturnsMissing()
    {
        using var sandbox = new SandboxFolder();

        new DpapiKeyStore().TryLoad(KeyPath(sandbox)).Should().BeOfType<KeyLoadResult.Missing>();
    }

    [Fact]
    public void DpapiKeyStore_Save_WritesOnlyInsideDataFolder()
    {
        using var sandbox = new SandboxFolder();
        var path = KeyPath(sandbox);

        new DpapiKeyStore().Save(path, s_blob);
        new DpapiKeyStore().Save(path, s_blob);

        sandbox.FilesOutsideAppDirectory().Should().BeEmpty();
        sandbox.AllFiles().Should().Equal(Path.Combine("data", "identity.key"));
    }

    private static string KeyPath(SandboxFolder sandbox)
    {
        var paths = new AppPaths(sandbox.AppDirectory);
        paths.EnsureDataDirectory();
        return paths.IdentityKeyPath;
    }
}
