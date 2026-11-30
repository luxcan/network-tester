using System.Text;
using Xunit.Sdk;

namespace NetworkTester.Tests.Shared;

/// <summary>
/// Golden-file compare (PRP 22 T-8, protocol.md P-14). Goldens are read from the test output folder
/// (copied there by <c>None Update="Golden\**"</c>) and compared byte for byte, CRLF included.
/// Regeneration happens ONLY in an opt-in, skipped <c>Golden_Regenerate_&lt;Area&gt;</c> test via <see cref="Write"/>.
/// </summary>
internal static class Golden
{
    private const int WindowBytes = 16;

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static byte[] ReadBytes(string relativePath) => File.ReadAllBytes(Resolve(relativePath));

    public static string ReadText(string relativePath) => s_utf8.GetString(ReadBytes(relativePath));

    public static void AssertMatches(string relativePath, ReadOnlySpan<byte> actual)
    {
        var expected = ReadBytes(relativePath);
        var offset = FirstDifference(expected, actual);
        if (offset < 0)
        {
            return;
        }

        var windowStart = offset - (offset % WindowBytes);
        var message = new StringBuilder()
            .Append("golden mismatch: ").Append(relativePath)
            .Append(": first difference at offset ").Append(offset)
            .Append(" (0x").Append(offset.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)).Append(')')
            .Append("; expected length ").Append(expected.Length)
            .Append(", actual length ").Append(actual.Length).AppendLine()
            .Append("expected: ").AppendLine(HexWindow(expected, windowStart))
            .Append("actual:   ").Append(HexWindow(actual, windowStart))
            .ToString();
        throw new XunitException(message);
    }

    public static void AssertMatchesText(string relativePath, string actual)
    {
        ArgumentNullException.ThrowIfNull(actual);
        AssertMatches(relativePath, s_utf8.GetBytes(actual));
    }

    public static void Write(string sourceRelativePath, ReadOnlySpan<byte> content)
    {
        var path = Path.GetFullPath(Path.Combine(RepositoryRootLocator.Path, sourceRelativePath));
        if (!path.StartsWith(RepositoryRootLocator.Path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A golden is written inside the repository only: " + sourceRelativePath, nameof(sourceRelativePath));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content.ToArray());
    }

    private static string Resolve(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        var path = Path.Combine(AppContext.BaseDirectory, relativePath);
        if (!File.Exists(path))
        {
            throw new XunitException("golden missing: " + path);
        }

        return path;
    }

    private static int FirstDifference(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
    {
        var common = expected.CommonPrefixLength(actual);
        return common == expected.Length && common == actual.Length ? -1 : common;
    }

    private static string HexWindow(ReadOnlySpan<byte> bytes, int start)
    {
        var text = new StringBuilder().Append(start.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)).Append(':');
        for (var i = start; i < start + WindowBytes && i < bytes.Length; i++)
        {
            text.Append(' ').Append(bytes[i].ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return start >= bytes.Length ? text.Append(" (end)").ToString() : text.ToString();
    }
}
