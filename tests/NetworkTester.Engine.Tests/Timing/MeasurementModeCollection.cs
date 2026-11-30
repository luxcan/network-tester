using System.Diagnostics.CodeAnalysis;

namespace NetworkTester.Engine.Tests.Timing;

/// <summary>
/// Tests that read or change process-wide timing state (GC latency mode) or assert wall-clock bounds: never in parallel
/// with each other, so one test's load or mode is never another's flake (CLAUDE.md: a test that fails once is a race).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "xUnit collection definition.")]
public sealed class MeasurementModeCollection
{
    public const string Name = "Measurement mode and wall-clock timing";
}
