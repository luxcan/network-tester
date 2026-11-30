using System.Net;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Peers;

/// <summary>
/// The <see cref="ITestSession"/> of one reachability check (PRP 20): the asking device's data port and the session its
/// grant armed. The check keeps no Progress and awaits no Result, so neither ever arrives here.
/// </summary>
internal sealed class ReachabilityCheckSession(
    RunId runId, SessionToken token, byte[] macKey, IPAddress peerAddress, int peerDataPort, string localName, string peerName, IMonotonicClock clock)
    : ITestSession
{
    public RunId RunId { get; } = runId;

    public SessionToken Token { get; } = token;

    public ReadOnlyMemory<byte> MacKey { get; } = macKey;

    public IPAddress PeerAddress { get; } = peerAddress;

    public int PeerDataPort { get; } = peerDataPort;

    public string LocalName { get; } = localName;

    public string PeerName { get; } = peerName;

    public IMonotonicClock Clock { get; } = clock;

    public ILoadContext Load { get; } = new LoadContext();

    public Task<ProgressBody?> NextPeerProgressAsync(CancellationToken ct) => Task.FromResult<ProgressBody?>(null);

    public Task<ResponderReport> PeerResultAsync(CancellationToken ct) =>
        Task.FromException<ResponderReport>(new InvalidOperationException("A reachability check awaits no result."));
}
