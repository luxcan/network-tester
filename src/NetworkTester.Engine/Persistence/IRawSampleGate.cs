namespace NetworkTester.Engine.Persistence;

/// <summary>Whether per-packet raw samples are kept (the disk-space guard, FEATURES 2.5).</summary>
public interface IRawSampleGate
{
    bool KeepRawSamples { get; }

    /// <summary>"Low disk: raw samples paused" while paused, otherwise null.</summary>
    string? PausedReason { get; }
}
