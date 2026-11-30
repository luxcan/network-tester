namespace NetworkTester.Engine.SelfTest;

/// <summary>
/// The loopback self-test and instrument floor (M-21, FEATURES 2.8, PRP 13): this device's real runners against its own
/// Responder, 10 s UDP echo at 1,000 pps then 5 s TCP with 4 streams. Settings (PRP 20) and the Devices toolbar (PRP 18)
/// start it; it also runs by itself on first start and after an app or OS update.
/// </summary>
public interface ISelfTestService
{
    /// <summary>The last stored result (<c>SelfTest.LastJson</c>); null before the first self-test.</summary>
    SelfTestResult? Last { get; }

    bool IsRunning { get; }

    /// <summary>A self-test started or ended, or <see cref="Last"/> changed. Raised on an engine thread.</summary>
    event EventHandler? Changed;

    /// <summary>
    /// Runs the self-test and stores the result and one Activity row; null when cancelled (Stop: within 1 s, nothing
    /// stored). Refused (<see cref="InvalidOperationException"/>, the reason as its message) while a run is active, a
    /// heavy lease is held or another self-test is running.
    /// </summary>
    Task<SelfTestResult?> RunAsync(string startedBy, CancellationToken ct);

    /// <summary>Runs it when it is due (no result yet, or the app version or OS build changed) and nothing is running.</summary>
    Task RunIfDueAsync(CancellationToken ct);
}
