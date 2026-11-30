using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.PathMtu;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Runners.PathMtu;

/// <summary>The MTU runner against a fake socket on a fake clock: no network, no real time (PRP 22 Stage B).</summary>
public sealed class PathMtuRunnerTests
{
    private const long Ms = 1_000_000;

    [Fact]
    public async Task Forward_FakeChannelMessageSizeAbove1400_LocalPmtuCacheRecordedNotLoss()
    {
        var (output, channel) = await RunAsync(clock => new FakeMtuChannel(clock, Key) { LocalLimit = 1400 }, Spec(TimeSpan.FromMilliseconds(300)));

        var search = output.Steps.Where(s => !s.NoDf).ToList();
        search.Where(s => s.SizeBytes > 1400).Should().NotBeEmpty().And.OnlyContain(s => s.LocalMessageSize && s.Try == 1 && !s.Acked,
            "a local refusal ends its size at once: never a time-out, never retried");
        search.Should().NotContain(s => !s.Acked && !s.LocalMessageSize, "nothing was lost on the path");
        var summary = output.ApplyTo(RunSummary.Empty, null).Mtu!;
        summary.ForwardLargestPayload.Should().Be(1400);
        summary.LocalPmtuCacheBytes.Should().Be(1428, "the cache value: 1,400 B payload + 28 B (M-14, PRP 03)");
        summary.IcmpReturnedForward.Should().BeNull("nothing was lost, so there is no ICMP question");
        channel.Sends.Where(s => !s.DontFragment).Should().ContainSingle("the non-DF fragment probe is sent once (acknowledged first try)")
            .Which.Size.Should().Be(1472);
        channel.Sends[^1].DontFragment.Should().BeFalse();
        output.Steps.Where(s => s.NoDf).Should().ContainSingle().Which.Acked.Should().BeTrue();
    }

    [Fact]
    public async Task Forward_SilentDropAboveCap_RecordedBlackholed()
    {
        var (output, _) = await RunAsync(clock => new FakeMtuChannel(clock, Key) { PathLimit = 1372 }, Spec(TimeSpan.FromMilliseconds(300)));

        var summary = output.ApplyTo(RunSummary.Empty, null).Mtu!;
        summary.ForwardLargestPayload.Should().Be(1372);
        summary.IcmpReturnedForward.Should().BeFalse("sizes were lost with no local refusal after them: blackholed");
        summary.LocalPmtuCacheBytes.Should().BeNull();
        output.Steps.Where(s => !s.NoDf && s.SizeBytes > 1372).Should().OnlyContain(s => !s.Acked && !s.LocalMessageSize)
            .And.Subject.GroupBy(s => s.SizeBytes).Should().OnlyContain(g => g.Count() == 3, "3 tries per lost size");
    }

    [Fact]
    public async Task Probes_SpacedAtLeastFiftyMilliseconds()
    {
        var (_, channel) = await RunAsync(clock => new FakeMtuChannel(clock, Key) { PathLimit = 1000 }, Spec(TimeSpan.FromMilliseconds(300)));

        channel.Sends.Should().HaveCountGreaterThan(10);
        var gaps = channel.Sends.Zip(channel.Sends.Skip(1), (a, b) => b.Ns - a.Ns).ToList();
        gaps.Should().OnlyContain(gap => gap >= 50 * Ms, "≤ 20 pps keeps the session light (G5)");
        gaps.Should().Contain(gap => gap < 60 * Ms, "an acknowledged size goes on at the spacing, not the time-out");
    }

    [Fact]
    public async Task PerTryTimeout_FromSpec_Honoured()
    {
        var (output, channel) = await RunAsync(clock => new FakeMtuChannel(clock, Key) { PathLimit = -1 }, Spec(TimeSpan.FromMilliseconds(700)));

        output.Steps.Select(s => s.SizeBytes).Should().Equal([1472, 1472, 1472, 548, 548, 548], "the ceiling, then the floor fails: the search stops");
        var gaps = channel.Sends.Zip(channel.Sends.Skip(1), (a, b) => b.Ns - a.Ns).ToList();
        gaps.Should().OnlyContain(gap => gap >= 700 * Ms && gap <= 701 * Ms, "each try waits exactly the granted time-out");
        output.ApplyTo(RunSummary.Empty, null).Mtu!.ForwardPathMtu.Should().BeNull("even the floor failed");
    }

    [Fact]
    public async Task RunAsync_SpecForAnotherFamily_Throws()
    {
        var clock = new FakeClock();
        var runner = Runner(clock, _ => new FakeMtuChannel(clock, Key));
        var session = new TestEchoSession(SessionToken.NewRandom(), Key, new IPEndPoint(IPAddress.IPv6Loopback, 47201), clock);

        var run = () => runner.RunAsync(Spec(TimeSpan.FromMilliseconds(300)), session, new RecordingProgress(), CancellationToken.None);

        await run.Should().ThrowAsync<ArgumentOutOfRangeException>("an IPv4 search is never sent to an IPv6 peer");
    }

    private static byte[] Key { get; } = RandomNumberGenerator.GetBytes(ProbeMac.KeyLength);

    private static PathMtuSpec Spec(TimeSpan perTry) =>
        PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, idleRtt: null) with { PerTryTimeout = perTry };

    private static PathMtuRunner Runner(FakeClock clock, Func<IPEndPoint, Engine.Runners.UdpEcho.IDatagramChannel> channel) =>
        new(new WindowsUdpSocketOptions(), new FakePreciseWaiterFactory(clock), clock.Time, NullLogger<PathMtuRunner>.Instance, channel);

    private static async Task<(PathMtuRunnerOutput Output, FakeMtuChannel Channel)> RunAsync(Func<FakeClock, FakeMtuChannel> create, PathMtuSpec spec)
    {
        var clock = new FakeClock();
        var channel = create(clock);
        var runner = Runner(clock, _ => channel);
        var session = new TestEchoSession(SessionToken.NewRandom(), Key, new IPEndPoint(IPAddress.Loopback, 47201), clock);
        var output = (PathMtuRunnerOutput)await runner.RunAsync(spec, session, new RecordingProgress(), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));
        return (output, channel);
    }
}
