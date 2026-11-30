using System.Globalization;
using System.IO;
using NetworkTester.Engine.Hosting;

namespace NetworkTester.App.Infrastructure;

/// <summary>
/// The one-line <c>data\startup-error.txt</c> written only when the app cannot start (CLAUDE.md § Portability): no stack
/// trace, nothing outside the data folder, overwritten each time.
/// </summary>
public static class StartupErrorWriter
{
    /// <summary>"&lt;UTC ISO-8601&gt; &lt;ExceptionType&gt;: &lt;Message&gt;"; false when even this file could not be written.</summary>
    public static bool TryWrite(IAppPaths paths, Exception error, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(time);
        var line = LineFor(error, time.GetUtcNow());
        try
        {
            paths.EnsureDataDirectory();
            File.WriteAllText(paths.StartupErrorPath, line + Environment.NewLine);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The caller's MessageBox then leaves out "Details are in …"; there is nowhere else to write.
            return false;
        }
    }

    internal static string LineFor(Exception error, DateTimeOffset nowUtc)
    {
        var message = string.Join(' ', error.Message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return string.Create(CultureInfo.InvariantCulture, $"{nowUtc.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ} {error.GetType().Name}: {message}");
    }
}
