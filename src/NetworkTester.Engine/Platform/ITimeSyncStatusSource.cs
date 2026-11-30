using NetworkTester.Domain.Clock;

namespace NetworkTester.Engine.Platform;

/// <summary>Windows' own view of the clock (M-19 step 1), read without parsing localised text (PRP 12 G1).</summary>
public interface ITimeSyncStatusSource
{
    /// <summary><see cref="WindowsTimeStatus.Unknown"/> when no language-independent reading works on this PC.</summary>
    WindowsTimeStatus Read();

    /// <summary>The server Windows is configured to sync with (the first NtpServer entry, flags stripped; the logon domain controller under NT5DS); null when none.</summary>
    string? ConfiguredTimeServer();
}
