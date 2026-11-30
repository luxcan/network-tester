using Microsoft.Win32;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// W32Time configuration read (read-only) from <c>HKLM\SYSTEM\CurrentControlSet\Services\W32Time</c>. The server
/// name never reaches the report unless it is the Windows default (G16).
/// </summary>
internal sealed record TimeConfiguration(string Type, string? Server, string ServerFlags, int ServerCount)
{
    public const string WindowsDefaultServer = "time.windows.com";

    public string DisplayServer => Server is null ? "none" : Server.Equals(WindowsDefaultServer, StringComparison.OrdinalIgnoreCase) ? Server : "<organisation server, redacted>";

    public static TimeConfiguration Read()
    {
        using var parameters = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\W32Time\Parameters");
        var type = parameters?.GetValue("Type") as string ?? "unknown";
        var ntpServer = parameters?.GetValue("NtpServer") as string ?? string.Empty;
        var entries = ntpServer.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = entries.FirstOrDefault();
        string? server = null;
        var flags = string.Empty;
        if (first is not null)
        {
            var parts = first.Split(',');
            server = parts[0];
            flags = parts.Length > 1 ? parts[1] : string.Empty;
        }

        if (type.Equals("NT5DS", StringComparison.OrdinalIgnoreCase))
        {
            var logonServer = Environment.GetEnvironmentVariable("LOGONSERVER")?.TrimStart('\\');
            server = string.IsNullOrEmpty(logonServer) ? null : logonServer;
        }

        return new TimeConfiguration(type, server, flags, entries.Length);
    }
}
