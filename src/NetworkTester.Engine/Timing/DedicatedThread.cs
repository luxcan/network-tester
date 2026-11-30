namespace NetworkTester.Engine.Timing;

/// <summary>
/// Runs a measurement loop on a thread of its own (CLAUDE.md § Measurement): background, <see cref="ThreadPriority.Highest"/>,
/// named (the names are a contract for PRP 13's pacing-thread exemption). Never a thread-pool thread, whose priority
/// would leak to unrelated work (PRP 09 G20).
/// </summary>
internal static class DedicatedThread
{
    /// <summary>Completes when <paramref name="body"/> returns, or faults with what it threw.</summary>
    public static Task Run(string name, Action body)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(body);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                body();
                done.TrySetResult();
            }
            catch (Exception ex)
            {
                done.TrySetException(ex);
            }
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.Highest,
            Name = name,
        };
        thread.Start();
        return done.Task;
    }
}
