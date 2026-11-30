using System.Net;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// The <see cref="ITestSession"/> of one monitoring segment (PRP 14): the token, MAC key and data port from the peer's
/// TestAccept on the peer link, the peer's address as that link sees it. No load ever runs inside it, the responder
/// sends no Progress for monitoring, and its Results go to the <see cref="PairMonitor"/> (not to this session).
/// </summary>
internal sealed class MonitoringTestSession : ITestSession
{
    private readonly byte[] _macKey;

    public MonitoringTestSession(RunId segment, TestAcceptBody accept, IPAddress peerAddress, string localName, string peerName, IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(accept);
        ArgumentNullException.ThrowIfNull(peerAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentException.ThrowIfNullOrWhiteSpace(peerName);
        ArgumentNullException.ThrowIfNull(clock);
        RunId = segment;
        Token = SessionToken.FromBytes(accept.SessionToken);
        _macKey = [.. accept.MacKey];
        PeerAddress = peerAddress;
        PeerDataPort = accept.DataPort ?? Domain.NetworkTesterDefaults.DataPort;
        LocalName = localName;
        PeerName = peerName;
        Clock = clock;
    }

    public RunId RunId { get; }

    public SessionToken Token { get; }

    public ReadOnlyMemory<byte> MacKey => _macKey;

    public IPAddress PeerAddress { get; }

    public int PeerDataPort { get; }

    public string LocalName { get; }

    public string PeerName { get; }

    public IMonotonicClock Clock { get; }

    public ILoadContext Load { get; } = new LoadContext();

    /// <summary>A monitoring responder sends no Progress: this waits until the segment is stopped, then says "no more".</summary>
    public async Task<ProgressBody?> NextPeerProgressAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopped: there is no Progress to give.
        }

        return null;
    }

    /// <summary>Not used: monitoring reads the per-minute Results itself; nothing awaits a merged report.</summary>
    public Task<ResponderReport> PeerResultAsync(CancellationToken ct) =>
        Task.FromException<ResponderReport>(new NotSupportedException("A monitoring segment's Results go to its pair monitor."));
}
