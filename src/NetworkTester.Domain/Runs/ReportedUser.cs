namespace NetworkTester.Domain.Runs;

/// <summary>Who started something, as reported by the device it was started on (never verified, FEATURES 2.7).</summary>
public sealed record ReportedUser(string UserName, string DeviceName)
{
    /// <summary>"a.lee on HQ".</summary>
    public string OnText => $"{UserName} on {DeviceName}";

    /// <summary>"a.lee (reported by HQ)".</summary>
    public string ReportedByText => $"{UserName} (reported by {DeviceName})";
}
