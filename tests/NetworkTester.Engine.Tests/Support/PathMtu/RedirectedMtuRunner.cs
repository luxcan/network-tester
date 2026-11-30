using System.Net;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Support.PathMtu;

/// <summary>
/// The REAL <see cref="PathMtuRunner"/> inside a full loopback run, with its probes sent to <see cref="Target"/> (the
/// impairment proxy in front of the responder's data port) instead of the port in <c>TestAccept</c>: a two-engine run
/// through a size-capped "tunnel". Set <see cref="Target"/> before the run starts; until then the port is not redirected.
/// </summary>
internal sealed class RedirectedMtuRunner(PathMtuRunner inner) : ITestRunner
{
    public IPEndPoint? Target { get; set; }

    public TestKind Kind => TestKind.PathMtu;

    public Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct) =>
        inner.RunAsync(granted, Target is { } target ? new Redirected(session, target) : session, progress, ct);

    private sealed class Redirected(ITestSession inner, IPEndPoint target) : ITestSession
    {
        public RunId RunId => inner.RunId;

        public SessionToken Token => inner.Token;

        public ReadOnlyMemory<byte> MacKey => inner.MacKey;

        public IPAddress PeerAddress => target.Address;

        public int PeerDataPort => target.Port;

        public string LocalName => inner.LocalName;

        public string PeerName => inner.PeerName;

        public IMonotonicClock Clock => inner.Clock;

        public ILoadContext Load => inner.Load;

        public Task<ProgressBody?> NextPeerProgressAsync(CancellationToken ct) => inner.NextPeerProgressAsync(ct);

        public Task<ResponderReport> PeerResultAsync(CancellationToken ct) => inner.PeerResultAsync(ct);
    }
}
