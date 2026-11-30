using System.Net;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runs;

/// <summary>What a runner gets for one granted test on the initiator side.</summary>
public interface ITestSession
{
    RunId RunId { get; }

    SessionToken Token { get; }

    ReadOnlyMemory<byte> MacKey { get; }

    IPAddress PeerAddress { get; }

    int PeerDataPort { get; }

    string LocalName { get; }

    string PeerName { get; }

    IMonotonicClock Clock { get; }

    /// <summary>Which direction is loading the link now (latency under load, PRP 10).</summary>
    ILoadContext Load { get; }

    /// <summary>
    /// The responder's next <c>Progress</c> frame of this run's current phase; null when the phase's tests ended. Every
    /// test of a concurrent phase sees every frame (<c>Progress</c> carries no test kind).
    /// </summary>
    Task<ProgressBody?> NextPeerProgressAsync(CancellationToken ct);

    /// <summary>The responder's <c>Result</c> for THIS test, all chunks merged; awaited by the coordinator only.</summary>
    Task<ResponderReport> PeerResultAsync(CancellationToken ct);
}
