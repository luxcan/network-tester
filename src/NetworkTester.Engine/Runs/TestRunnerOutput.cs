using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// A runner's raw result. <see cref="ApplyTo"/> calls the PRP 03 analyser and returns the summary with this test's
/// part filled in; the coordinator computes nothing itself.
/// </summary>
public abstract record TestRunnerOutput
{
    public abstract TestKind Kind { get; }

    public abstract RunSummary ApplyTo(RunSummary summary, ResponderReport? peer);

    /// <summary>Non-echo raw data to store with the run (echo probes arrive as <see cref="RunSample.EchoBatch"/>).</summary>
    public virtual IReadOnlyList<SampleChunk> FinalChunks(RunId run, DateTimeOffset runStartUtc) => [];

    /// <summary>Facts this test adds to the trust-badge inputs (PRP 13, runners).</summary>
    public virtual BadgeInputs ContributeTo(BadgeInputs inputs) => inputs;
}
