using System.Net;
using System.Net.Sockets;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.TcpThroughput;
using NetworkTester.Engine.Tests.Support.Throughput;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.Runners.TcpThroughput;

[Collection(MeasurementModeCollection.Name)]
public sealed class TcpThroughputRunnerTests
{
    [Fact]
    public async Task WindowOverrideUnset_NoBufferOptionsTouched()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spy = new SpySocketSetup();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 2, seconds: 1, omitSeconds: 0, streams: 2);

        await loopback.RunAsync(spec, runner: loopback.CreateRunner(setup: spy));

        spy.Calls.Should().Equal(["connect", "connect"], "G1: SO_SNDBUF / SO_RCVBUF are never set without the expert override");
    }

    [Fact]
    public async Task WindowOverrideSet_BothBuffersSetBeforeConnect()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spy = new SpySocketSetup();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 2, seconds: 1, omitSeconds: 0, streams: 1, windowOverrideBytes: 256 * 1024);

        await loopback.RunAsync(spec, runner: loopback.CreateRunner(setup: spy));

        spy.Calls.Should().Equal(["buffers 262144", "connect"], "both buffers are set BEFORE connect: the window scale is negotiated in the SYN (G1)");
        spy.SeenAtConnect.Should().ContainSingle().Which.Should().Be((262_144, 262_144));
    }

    [Fact]
    public async Task TcpInfoUnavailable_StatsOmittedFlagSet()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 2, seconds: 1, omitSeconds: 0, streams: 1);

        var run = await loopback.RunAsync(spec, runner: loopback.CreateRunner(reader: new UnavailableTcpInfoReader()));

        run.Output.LocalStatsUnavailable.Should().BeTrue();
        run.Output.SenderStats.Should().BeEmpty("G10: the stream stats are omitted, never invented");
        var inputs = run.Output.ContributeTo(new BadgeInputs
        {
            LocalName = "HQ",
            PeerName = "Branch-02",
            LocalIsInitiator = true,
            Profile = ProfileKind.Throughput,
            Summary = RunSummary.Empty,
            MeasuringSpans = [],
        });
        inputs.SenderStatsMissing.Should().BeTrue("PRP 04's \"TCP stats unavailable\" input");
        run.GoodputMbps.Should().BePositive("the test itself never fails for missing stats");
    }

    [Fact]
    public async Task TcpInfoFailsAfterFirstRead_LastGoodStatsKept()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 2, seconds: 2, omitSeconds: 0, streams: 2);

        var run = await loopback.RunAsync(spec, runner: loopback.CreateRunner(reader: new FirstReadOnlyTcpInfoReader()));

        run.Output.LocalStatsUnavailable.Should().BeFalse("one failed read later never throws away the reads that worked");
        run.Output.SenderStats.Should().HaveCount(2).And.OnlyContain(s => s.CongestionControl == "CUBIC");
    }

    private sealed class SpySocketSetup : IStreamSocketSetup
    {
        private readonly SocketStreamSetup _real = new();

        public List<string> Calls { get; } = [];

        public List<(int Send, int Receive)> SeenAtConnect { get; } = [];

        public void SetBufferSizes(Socket socket, int bytes)
        {
            lock (Calls)
            {
                Calls.Add("buffers " + bytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            _real.SetBufferSizes(socket, bytes);
        }

        public ValueTask ConnectAsync(Socket socket, IPEndPoint peer, CancellationToken ct)
        {
            lock (Calls)
            {
                Calls.Add("connect");
                if (Calls.Any(c => c.StartsWith("buffers", StringComparison.Ordinal)))
                {
                    SeenAtConnect.Add((socket.SendBufferSize, socket.ReceiveBufferSize));
                }
            }

            return _real.ConnectAsync(socket, peer, ct);
        }
    }

    private sealed class UnavailableTcpInfoReader : ITcpInfoReader
    {
        public bool TryRead(Socket socket, out StreamTcpStats stats)
        {
            stats = new StreamTcpStats(0, 0, 0, 0, 0, string.Empty);
            return false;
        }

        public int? IdealSendBacklog(Socket socket) => null;
    }

    /// <summary>The real reader for each socket's first read; every later read fails, as on a socket the peer just reset.</summary>
    private sealed class FirstReadOnlyTcpInfoReader : ITcpInfoReader
    {
        private readonly WindowsTcpInfoReader _real = new();
        private readonly HashSet<Socket> _read = [];

        public bool TryRead(Socket socket, out StreamTcpStats stats)
        {
            if (_read.Add(socket))
            {
                return _real.TryRead(socket, out stats);
            }

            stats = new StreamTcpStats(0, 0, 0, 0, 0, string.Empty);
            return false;
        }

        public int? IdealSendBacklog(Socket socket) => null;
    }
}
