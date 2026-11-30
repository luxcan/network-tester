using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Peers;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Loopback;

/// <summary>
/// Two engines on 127.0.0.1 (PRP 22 Stage B, built by PRP 08): <see cref="Initiator"/> ("HQ") and <see cref="Responder"/>
/// ("Branch-02"), each with its own container, data folder and control port, already paired by writing each other's
/// peer row and pin (no CPace). <see cref="DisposeAsync"/> stops both (well within 2 s) and deletes their folders.
/// </summary>
internal sealed class LoopbackPair : IAsyncDisposable
{
    private LoopbackPair(LoopbackEngine initiator, LoopbackEngine responder, LoopbackOptions options)
    {
        Initiator = initiator;
        Responder = responder;
        Options = options;
    }

    public LoopbackEngine Initiator { get; }

    public LoopbackEngine Responder { get; }

    public LoopbackOptions Options { get; }

    public static async Task<LoopbackPair> StartAsync(LoopbackOptions? options = null)
    {
        options ??= new LoopbackOptions();
        var initiator = await LoopbackEngine.CreateAsync(options.InitiatorName, options, options.InitiatorSettings);
        LoopbackEngine? responder = null;
        try
        {
            responder = await LoopbackEngine.CreateAsync(options.ResponderName, options, options.ResponderSettings);
            var paired = options.Time.GetUtcNow();
            await initiator.Devices.UpsertPeerAsync(responder.AsPeer(options.InitiatorDials, paired), CancellationToken.None);
            await responder.Devices.UpsertPeerAsync(initiator.AsPeer(options.ResponderDials, paired), CancellationToken.None);
            var pair = new LoopbackPair(initiator, responder, options);
            if (options.StartEngines)
            {
                await initiator.StartAsync();
                await responder.StartAsync();
            }

            return pair;
        }
        catch
        {
            if (responder is not null)
            {
                await responder.DisposeAsync();
            }

            await initiator.DisposeAsync();
            throw;
        }
    }

    /// <summary>A run from <see cref="Initiator"/> to <see cref="Responder"/>, awaited to its end.</summary>
    public async Task<Run> RunAsync(RunRequest request)
    {
        var session = await AsyncAssert.CompletesAsync(Initiator.Coordinator.StartAsync(request, CancellationToken.None));
        return await AsyncAssert.CompletesAsync(session.Completion, TimeSpan.FromSeconds(20));
    }

    /// <summary>A request from the initiator for <paramref name="profile"/>, started by a.lee on HQ.</summary>
    public RunRequest Request(ProfileKind profile, int? rateMbps = null) =>
        new(Responder.Id, profile, null, rateMbps, null, new ReportedUser("a.lee", Initiator.Name));

    /// <summary>Completes when both directories show the other device as Up (the peer link is established).</summary>
    public async Task WaitForPeerLinkAsync()
    {
        await AsyncAssert.CompletesAsync(WaitForStatusAsync(Initiator, Responder.Id, Reachability.Up));
        await AsyncAssert.CompletesAsync(WaitForStatusAsync(Responder, Initiator.Id, Reachability.Up));
    }

    public static Task<PeerView> WaitForStatusAsync(LoopbackEngine engine, DeviceId peer, Reachability reachability) =>
        WaitForViewAsync(engine, peer, view => view.Status.Reachability == reachability);

    /// <summary>Completes with the first view of <paramref name="peer"/> in <paramref name="engine"/>'s directory that matches.</summary>
    public static Task<PeerView> WaitForViewAsync(LoopbackEngine engine, DeviceId peer, Func<PeerView, bool> matches)
    {
        var done = new TaskCompletionSource<PeerView>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, EventArgs e)
        {
            if (engine.Directory.Peers.FirstOrDefault(p => p.Peer.Id == peer) is { } view && matches(view))
            {
                done.TrySetResult(view);
            }
        }

        engine.Directory.Changed += Check;
        Check(null, EventArgs.Empty);
        return done.Task.ContinueWith(
            t =>
            {
                engine.Directory.Changed -= Check;
                return t.Result;
            },
            TaskScheduler.Default);
    }

    public async ValueTask DisposeAsync() =>
        await Task.WhenAll(Initiator.DisposeAsync().AsTask(), Responder.DisposeAsync().AsTask());
}
