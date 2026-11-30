using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Tests.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Peers;

public sealed class PeerDirectoryTests
{
    [Fact]
    public async Task PeerDirectory_Peers_NonRevokedFirstThenRevoked()
    {
        await using var pair = await LoopbackPair.StartAsync();
        var store = pair.Initiator.Devices;
        var zed = Peer("Zed-Site");
        var alpha = Peer("Alpha-Site");
        var revoked = Peer("DR-Site");
        await store.UpsertPeerAsync(zed, CancellationToken.None);
        await store.UpsertPeerAsync(revoked, CancellationToken.None);
        await store.UpsertPeerAsync(alpha, CancellationToken.None);
        await store.RevokeAsync(revoked.Id, TestTimes.Start, CancellationToken.None);

        await pair.Initiator.Directory.RefreshAsync(CancellationToken.None);

        pair.Initiator.Directory.Peers.Select(p => p.Peer.Name).Should().Equal("Alpha-Site", "Branch-02", "Zed-Site", "DR-Site");
        pair.Initiator.Directory.Peers[^1].Status.Reachability.Should().Be(Reachability.Revoked);
    }

    [Fact]
    public async Task PeerDirectory_Revoke_KillsConnectionsSessionsAndWritesRevokedRow()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(RunCoordinatorTests.UntilCancelled(runner));
        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None);
        await AsyncAssert.CompletesAsync(runner.FirstSecond);
        pair.Responder.Sessions.Count.Should().BeGreaterThan(0);

        await pair.Responder.Directory.RevokeAsync(pair.Initiator.Id, "r.singh", CancellationToken.None);
        var run = await AsyncAssert.CompletesAsync(session.Completion);

        pair.Responder.Sessions.Count.Should().Be(0, "sessions are disarmed at once");
        pair.Responder.Pins.IsDenied(pair.Initiator.Identity.Fingerprint).Should().BeTrue("the identity is deny-listed");
        pair.Responder.Links.IsConnected(pair.Initiator.Id).Should().BeFalse();
        run.Outcome.State.Should().Be(RunState.Failed, "the open run connection was closed at once");
        var row = await AsyncAssert.CompletesAsync(pair.Responder.Activity.WaitForAsync(e => e.Kind == ActivityKind.Revoked));
        row.DevicesText.Should().Be("HQ");
        row.StartedByText.Should().Be("r.singh");
        row.GrantedText.Should().Be("Identity added to deny list");
        row.OutcomeText.Should().Be("Revoked");
        pair.Responder.Directory.Peers.Single(p => p.Peer.Id == pair.Initiator.Id).Status.Reachability.Should().Be(Reachability.Revoked);
    }

    [Fact]
    public async Task PeerDirectory_SaveLinkSettings_RaisesChanged()
    {
        await using var pair = await LoopbackPair.StartAsync();
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        pair.Initiator.Directory.Changed += (_, _) => changed.TrySetResult();

        await pair.Initiator.Directory.SaveLinkSettingsAsync(LinkSettings.DefaultFor(pair.Responder.Id) with { LinkSpeedMbps = 500 }, CancellationToken.None);
        await AsyncAssert.CompletesAsync(changed.Task);

        pair.Initiator.Directory.Peers.Single(p => p.Peer.Id == pair.Responder.Id).Link.LinkSpeedMbps.Should().Be(500);
    }

    /// <summary>G12: a threshold is crossed by time alone; the 1 s re-evaluation raises Changed with no new frame.</summary>
    [Fact]
    public async Task PeerDirectory_ThresholdCrossed_RaisesChangedWithoutNewFrame()
    {
        var time = TestTimes.NewFakeTime();
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { Time = time, StartEngines = false });
        var directory = pair.Initiator.Directory;
        await directory.StartAsync(CancellationToken.None);
        var changes = 0;
        directory.Changed += (_, _) => changes++;
        Status(directory, pair).Reachability.Should().Be(Reachability.Unknown, "never heard since this app started");

        time.Advance(TimeSpan.FromSeconds(119));
        Status(directory, pair).Reachability.Should().Be(Reachability.Unknown);
        changes.Should().Be(0, "nothing the row shows changed");
        time.Advance(TimeSpan.FromSeconds(2));

        changes.Should().Be(1, "the 2 min threshold passed: one Changed, without any frame or store change");
        var status = Status(directory, pair);
        status.Reachability.Should().Be(Reachability.Unreachable);
        status.RunTestDisabledReason.Should().Be("Branch-02 has not answered for 2 min");
        await directory.StopAsync(NetworkTester.Engine.Hosting.EngineStopReason.AppClosing, CancellationToken.None);
    }

    private static PeerStatus Status(PeerDirectory directory, LoopbackPair pair) =>
        directory.Peers.Single(p => p.Peer.Id == pair.Responder.Id).Status;

    private static PeerDevice Peer(string name) => new(
        DeviceId.New(), name, name.ToLowerInvariant() + ".example.lan", "10.20.0.9", null, Fingerprint.FromCertificateDer([.. name.Select(c => (byte)c)]),
        "1.0.0", 1, TestTimes.Start, "a.lee", DialDirections.None, false, null, null, null);
}
