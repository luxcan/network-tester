using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An <see cref="IRawSampleGate"/> a test opens and shuts.</summary>
internal sealed class InMemoryRawSampleGate : IRawSampleGate
{
    public bool KeepRawSamples { get; set; } = true;

    public string? PausedReason => KeepRawSamples ? null : "Low disk: raw samples paused";
}
