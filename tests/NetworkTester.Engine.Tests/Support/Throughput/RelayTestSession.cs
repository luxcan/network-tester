using System.Net;
using System.Threading.Channels;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Support.Throughput;

/// <summary>
/// An initiator-side <see cref="ITestSession"/> whose peer Progress frames are what <see cref="ResponderSide"/>'s
/// responder sends: the control channel of one test without TLS (PRP 10 loopback tests).
/// </summary>
internal sealed class RelayTestSession(SessionToken token, byte[] macKey, IPEndPoint peer, IMonotonicClock clock, ILoadContext? load = null) : ITestSession
{
    private readonly Channel<ProgressBody> _progress = Channel.CreateUnbounded<ProgressBody>();

    public RunId RunId { get; } = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));

    public SessionToken Token => token;

    public ReadOnlyMemory<byte> MacKey => macKey;

    public IPAddress PeerAddress => peer.Address;

    public int PeerDataPort => peer.Port;

    public string LocalName => "HQ";

    public string PeerName => "Branch-02";

    public IMonotonicClock Clock => clock;

    public ILoadContext Load { get; } = load ?? new LoadContext();

    /// <summary>Every frame the responder sent, in order.</summary>
    public List<ProgressBody> Sent { get; } = [];

    public IResponderSession ResponderSide(ArmedSession armed) => new Responder(this, armed, clock);

    public async Task<ProgressBody?> NextPeerProgressAsync(CancellationToken ct)
    {
        try
        {
            return await _progress.Reader.ReadAsync(ct);
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    public Task<ResponderReport> PeerResultAsync(CancellationToken ct) =>
        throw new InvalidOperationException("Runners never await the peer's Result (PRP 09).");

    private void Deliver(ProgressBody progress)
    {
        lock (Sent)
        {
            Sent.Add(progress);
        }

        _progress.Writer.TryWrite(progress);
    }

    private sealed class Responder(RelayTestSession relay, ArmedSession armed, IMonotonicClock clock) : IResponderSession
    {
        public RunId RunId => armed.RunId;

        public ArmedSession Armed => armed;

        public IMonotonicClock Clock => clock;

        public ValueTask SendProgressAsync(ProgressBody progress, CancellationToken ct)
        {
            relay.Deliver(progress);
            return ValueTask.CompletedTask;
        }

        public ValueTask SendResultAsync(ResultBody result, CancellationToken ct) => ValueTask.CompletedTask;
    }
}
