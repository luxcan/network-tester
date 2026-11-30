using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Firewall;

/// <summary>The long form of an existing path (<c>GetLongPathNameW</c>): a rule stored with an 8.3 name still matches (G5).</summary>
internal static partial class LongPath
{
    private const int MaxPath = 32_767;

    public static string Of(string existingPath)
    {
        var buffer = new char[MaxPath];
        var length = GetLongPathNameW(existingPath, buffer, (uint)buffer.Length);
        return length == 0 || length > buffer.Length ? existingPath : new string(buffer, 0, (int)length);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetLongPathNameW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial uint GetLongPathNameW(string shortPath, [Out] char[] longPath, uint bufferLength);
}
