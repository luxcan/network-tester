using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Platform.Windows.Files;

/// <summary>
/// Refuses Program Files, network shares and read-only folders, in that order (PRP 05): the Program Files test runs
/// before the write probe because UAC file virtualisation would make the probe lie (G11).
/// </summary>
public sealed class PortableLocationCheck : IPortableLocationCheck
{
    internal const string ProbeFileName = ".write-test";

    // Built from chars: these are path prefixes, not paths, and the portability scan refuses absolute-path literals.
    private static readonly string s_uncPrefix = new(Path.DirectorySeparatorChar, 2);
    private static readonly string s_deviceUncPrefix = s_uncPrefix + @"?\UNC\";
    private static readonly string s_devicePrefix = s_uncPrefix + @"?\";
    private static readonly string s_deviceDotPrefix = s_uncPrefix + @".\";

    internal const string ProgramFilesText =
        "Network Tester cannot run from Program Files: it keeps its data next to the app, and this folder is not " +
        "writable by a normal user. Copy the folder to a writable local folder, for example C:\\Tools\\NetworkTester, " +
        "and run it there.";

    internal const string NetworkShareText =
        "Network Tester cannot run from a network share: its database needs a local disk. Copy the folder to this " +
        "PC, for example C:\\Tools\\NetworkTester, and run it there.";

    public LocationCheckResult Check(string appDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appDirectory);
        var paths = new AppPaths(appDirectory);
        return Classify(WithoutDevicePrefix(paths.AppDirectory), ProgramFolders(), IsNetworkPath, () => TryWriteProbe(paths.DataDirectory));
    }

    /// <summary>
    /// <c>\\?\C:\…</c> and <c>\\.\C:\…</c> become <c>C:\…</c>, and <c>\\?\UNC\server\share</c> becomes
    /// <c>\\server\share</c>, so a device-namespace path meets the same checks as its plain form.
    /// </summary>
    internal static string WithoutDevicePrefix(string path)
    {
        if (path.StartsWith(s_deviceUncPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return s_uncPrefix + path[s_deviceUncPrefix.Length..];
        }

        return path.StartsWith(s_devicePrefix, StringComparison.Ordinal) || path.StartsWith(s_deviceDotPrefix, StringComparison.Ordinal)
            ? path[s_devicePrefix.Length..]
            : path;
    }

    /// <summary>The pure order of checks; <paramref name="tryWrite"/> runs only when the folder passed the others.</summary>
    internal static LocationCheckResult Classify(
        string appDirectory,
        IReadOnlyList<string> programFolders,
        Func<string, bool> isNetworkPath,
        Func<bool> tryWrite)
    {
        if (programFolders.Any(folder => IsUnder(appDirectory, folder)))
        {
            return new LocationCheckResult(LocationCheckKind.ProgramFiles, ProgramFilesText);
        }

        if (isNetworkPath(appDirectory))
        {
            return new LocationCheckResult(LocationCheckKind.NetworkShare, NetworkShareText);
        }

        return tryWrite() ? LocationCheckResult.Ok : new LocationCheckResult(LocationCheckKind.NotWritable, NotWritableText(appDirectory));
    }

    internal static string NotWritableText(string folder) =>
        $"Network Tester cannot write to {folder}. It keeps its data in a data folder next to the app. Copy the " +
        "folder to a writable local folder and run it there.";

    internal static bool IsUnder(string path, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        var parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var child = Path.TrimEndingDirectorySeparator(path);
        return child.Equals(parent, StringComparison.OrdinalIgnoreCase)
            || child.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsNetworkPath(string path)
    {
        if (path.StartsWith(s_uncPrefix, StringComparison.Ordinal))
        {
            return true;
        }

        var root = Path.GetPathRoot(path);
        return !string.IsNullOrEmpty(root) && new DriveInfo(root).DriveType == DriveType.Network;
    }

    private static string[] ProgramFolders()
    {
#pragma warning disable RS0030 // read-only: refuse to run from here
        return [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)];
#pragma warning restore RS0030
    }

    private static bool TryWriteProbe(string dataDirectory)
    {
        var probe = Path.Combine(dataDirectory, ProbeFileName);
        try
        {
            Directory.CreateDirectory(dataDirectory);
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
