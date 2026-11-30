using System.Collections.Concurrent;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Tests.Support.Echo;

/// <summary>A synchronous <see cref="IProgress{T}"/> that keeps every sample (never <c>Progress&lt;T&gt;</c>, PRP 08 G5).</summary>
internal sealed class RecordingProgress : IProgress<RunSample>
{
    public ConcurrentQueue<RunSample> Samples { get; } = new();

    public void Report(RunSample value) => Samples.Enqueue(value);
}
