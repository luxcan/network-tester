using System.Runtime.InteropServices;

namespace NetworkTester.App.Infrastructure;

/// <summary>The App's only P/Invoke (PRP 15 G6); everything else OS-specific sits behind Engine.Platform.</summary>
internal static partial class NativeMethods
{
    /// <summary>ASFW_ANY: any process may set the foreground window.</summary>
    public const int AllowAnyProcess = -1;

    /// <summary>Lets the first instance take the foreground when this (foreground) process signals it.</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(int processId);
}
