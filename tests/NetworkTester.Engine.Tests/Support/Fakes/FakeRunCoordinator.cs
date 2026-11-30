using System.Collections.Concurrent;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>
/// An <see cref="IRunCoordinator"/> that reports what is running (PRP 13: the self-test's "a run is active" check) and, for
/// the App's view models (PRP 18, linked into App.Tests), records preflights and starts and answers them through
/// <see cref="OnPreflight"/> / <see cref="OnStart"/> (unset = <see cref="NotSupportedException"/>). <see cref="Raise"/>
/// raises <see cref="RunStarted"/> / <see cref="RunEnded"/> as the engine would.
/// </summary>
internal sealed class FakeRunCoordinator : IRunCoordinator
{
    public event EventHandler<RunSessionEventArgs>? RunStarted;

    public event EventHandler<RunSessionEventArgs>? RunEnded;

    public List<IRunSession> Active { get; } = [];

    public IReadOnlyList<IRunSession> ActiveRuns => [.. Active];

    public ConcurrentQueue<(RunRequest Request, CancellationToken Token)> Preflights { get; } = new();

    public ConcurrentQueue<RunRequest> Starts { get; } = new();

    public Func<RunRequest, CancellationToken, Task<RunPreflight>>? OnPreflight { get; set; }

    public Func<RunRequest, CancellationToken, Task<IRunSession>>? OnStart { get; set; }

    public Task<RunPreflight> PreflightAsync(RunRequest request, CancellationToken ct)
    {
        Preflights.Enqueue((request, ct));
        return OnPreflight?.Invoke(request, ct) ?? throw new NotSupportedException("No preflight answer was set.");
    }

    public Task<IRunSession> StartAsync(RunRequest request, CancellationToken ct)
    {
        Starts.Enqueue(request);
        return OnStart?.Invoke(request, ct) ?? throw new NotSupportedException("No start answer was set.");
    }

    /// <summary>Adds (started) or removes (ended) <paramref name="session"/> and raises the matching event.</summary>
    public void Raise(IRunSession session, bool started, DeviceId peer = default, ProfileKind profile = ProfileKind.Latency)
    {
        ArgumentNullException.ThrowIfNull(session);
        var args = new RunSessionEventArgs(session, peer, profile, isHeavy: false);
        if (started)
        {
            Active.Add(session);
            RunStarted?.Invoke(this, args);
        }
        else
        {
            Active.Remove(session);
            RunEnded?.Invoke(this, args);
        }
    }
}
