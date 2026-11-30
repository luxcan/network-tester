namespace NetworkTester.Engine.Runs;

/// <summary>A new <see cref="RunSnapshot"/> was published.</summary>
public sealed class RunUpdatedEventArgs(RunSnapshot snapshot) : EventArgs
{
    public RunSnapshot Snapshot { get; } = snapshot;
}
