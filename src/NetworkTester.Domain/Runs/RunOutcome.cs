using NetworkTester.Domain.Badges;

namespace NetworkTester.Domain.Runs;

/// <summary>
/// How a run ended (or that it has not). <see cref="DisplayText"/> is the tables / Activity / Copy summary form,
/// <see cref="HeaderText"/> the Run detail header (FEATURES 2.4, LinkDetail / Activity / RunDetail mockups).
/// </summary>
public sealed record RunOutcome(RunState State, string? Reason, string? StoppedBy, TimeSpan? StoppedAtElapsed, bool IsPartial)
{
    private const string PartialSuffix = " · partial";

    public static RunOutcome Pending { get; } = new(RunState.Pending, null, null, null, IsPartial: false);

    public static RunOutcome Running { get; } = new(RunState.Running, null, null, null, IsPartial: false);

    public static RunOutcome Completed { get; } = new(RunState.Completed, null, null, null, IsPartial: false);

    /// <summary>"Stopped by a.lee at 0:14 · partial".</summary>
    public static RunOutcome StoppedByUser(string userName, TimeSpan atElapsed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentOutOfRangeException.ThrowIfLessThan(atElapsed, TimeSpan.Zero);
        return new(RunState.Stopped, null, userName, atElapsed, IsPartial: true);
    }

    /// <summary>"Stopped: app closed at Branch-02 · partial".</summary>
    public static RunOutcome StoppedAppClosed(string deviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);
        return new(RunState.Stopped, $"app closed at {deviceName}", null, null, IsPartial: true);
    }

    /// <summary>"Failed: app closed at 09:14", "Failed: PC restarted at 09:14", "Failed: app closed at Branch-02".</summary>
    public static RunOutcome Failed(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(RunState.Failed, reason, null, null, IsPartial: false);
    }

    public string DisplayText => Compose(includeElapsed: true);

    public string HeaderText => Compose(includeElapsed: false);

    /// <summary>Pending and Stopped amber, Failed red, otherwise green (the UI paints Running blue from the state, U-9).</summary>
    public Level Level => State switch
    {
        RunState.Pending or RunState.Stopped => Level.Amber,
        RunState.Failed => Level.Red,
        _ => Level.Green,
    };

    private string Compose(bool includeElapsed)
    {
        var text = State switch
        {
            RunState.Pending => "Pending",
            RunState.Running => "Running",
            RunState.Completed => "Completed",
            RunState.Stopped when StoppedBy is not null => "Stopped by " + StoppedBy + ElapsedPart(includeElapsed),
            RunState.Stopped when Reason is not null => "Stopped: " + Reason,
            RunState.Stopped => "Stopped",
            RunState.Failed => Reason is null ? "Failed" : "Failed: " + Reason,
            _ => throw new InvalidOperationException("Unknown run state " + State + "."),
        };
        return IsPartial ? text + PartialSuffix : text;
    }

    private string ElapsedPart(bool includeElapsed)
    {
        if (!includeElapsed || StoppedAtElapsed is not { } elapsed)
        {
            return string.Empty;
        }

        return " at " + Formatting.DisplayText.Elapsed(elapsed, elapsed >= TimeSpan.FromHours(1));
    }
}
