using System.Runtime.CompilerServices;

namespace NetworkTester.Tests.Shared;

/// <summary>
/// Awaits a task with a timeout so a hang fails in seconds instead of wedging the run (PRP 22 T-5).
/// Never wait for a condition with Thread.Sleep or Task.Delay; await a task through this instead.
/// </summary>
internal static class AsyncAssert
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    public static async Task<T> CompletesAsync<T>(
        Task<T> task, TimeSpan? timeout = null, [CallerMemberName] string caller = "")
    {
        ArgumentNullException.ThrowIfNull(task);
        await CompletesAsync((Task)task, timeout, caller).ConfigureAwait(false);
        return await task.ConfigureAwait(false);
    }

    public static async Task CompletesAsync(Task task, TimeSpan? timeout = null, [CallerMemberName] string caller = "")
    {
        ArgumentNullException.ThrowIfNull(task);
        var limit = timeout ?? DefaultTimeout;
        try
        {
            await task.WaitAsync(limit).ConfigureAwait(false);
        }
        catch (TimeoutException) when (!task.IsCompleted)
        {
            throw new TimeoutException($"{caller}: the awaited task did not complete within {limit.TotalSeconds:0.###} s.");
        }
    }
}
