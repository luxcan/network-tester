namespace NetworkTester.Engine.Platform;

/// <summary>One power or session event and when this device saw it (wall clock, UTC).</summary>
public sealed class PowerEventArgs(PowerEventKind kind, DateTimeOffset atUtc) : EventArgs
{
    public PowerEventKind Kind { get; } = kind;

    public DateTimeOffset AtUtc { get; } = atUtc;
}
