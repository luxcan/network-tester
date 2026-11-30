using System.Net;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Support.Echo;

/// <summary>
/// An initiator-side <see cref="ITestSession"/> for driving a runner without a coordinator (G19: the peer port may be a
/// proxy's); a <c>load</c> shared with a throughput runner tags the probes (PRP 10).
/// </summary>
internal sealed class TestEchoSession(SessionToken token, byte[] macKey, IPEndPoint peer, IMonotonicClock clock, ILoadContext? load = null) : ITestSession
{
    public RunId RunId { get; } = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));

    public SessionToken Token => token;

    public ReadOnlyMemory<byte> MacKey => macKey;

    public IPAddress PeerAddress => peer.Address;

    public int PeerDataPort => peer.Port;

    public string LocalName => "HQ";

    public string PeerName => "Branch-02";

    public IMonotonicClock Clock => clock;

    public ILoadContext Load { get; } = load ?? new LoadContext();

    public Task<ProgressBody?> NextPeerProgressAsync(CancellationToken ct) => Task.FromResult<ProgressBody?>(null);

    public Task<ResponderReport> PeerResultAsync(CancellationToken ct) =>
        throw new InvalidOperationException("Runners never await the peer's Result (PRP 09).");
}
