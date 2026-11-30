namespace NetworkTester.Engine.Platform;

/// <summary>The calling thread's own CPU time (contracts gap C-G10, PRP 13): what a pacing thread spends spinning.</summary>
public interface IThreadCpuTime
{
    /// <summary>Kernel + user time of the calling thread so far, in nanoseconds. Allocation-free.</summary>
    long CurrentThreadCpuNs();
}
