using System.Net;
using System.Runtime.CompilerServices;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Protocol.Probes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Sessions;

public sealed class SessionTableTests
{
    private static readonly byte[] s_key = [.. Enumerable.Range(0, ProbeMac.KeyLength).Select(i => (byte)i)];
    private readonly SessionTable _table = new(TestTimes.NewFakeTime(), new FixedOptionsMonitor<EngineOptions>(new EngineOptions()));

    [Fact]
    public void SessionTable_TryGetArmed_DoesNotAllocate()
    {
        var peer = DeviceId.New();
        var tokens = Enumerable.Range(0, 8).Select(_ => Arm(peer).Token).ToArray();
        var missing = SessionToken.NewRandom();
        _table.TryGetArmed(tokens[7], out _).Should().BeTrue();
        _table.TryGetArmed(missing, out _).Should().BeFalse();

        // Warm-up pass first: what the runtime does on THIS thread the first time round (a JIT or type load, which once
        // showed as 5,352 B here, PRP 07 Deviation 33) is not the lookup's allocation.
        LookUp(_table, tokens, missing, out _);
        var allocated = LookUp(_table, tokens, missing, out var found);

        found.Should().Be(10_000);
        allocated.Should().Be(0, "the probe path looks sessions up for every packet");
    }

    /// <summary>10,000 hits and 10,000 misses; the bytes this thread allocated meanwhile. Fully optimised at once (no OSR).</summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static long LookUp(SessionTable table, SessionToken[] tokens, SessionToken missing, out int found)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        found = 0;
        for (var i = 0; i < 10_000; i++)
        {
            if (table.TryGetArmed(tokens[i % tokens.Length], out _))
            {
                found++;
            }

            table.TryGetArmed(missing, out _);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void SessionTable_RevokedPeer_AllSessionsDisarmed()
    {
        var revoked = DeviceId.New();
        var other = DeviceId.New();
        var a = Arm(revoked);
        var b = Arm(revoked);
        var kept = Arm(other);

        var removed = _table.DisarmAll(revoked);

        removed.Should().BeEquivalentTo([a, b]);
        _table.TryGetArmed(a.Token, out _).Should().BeFalse();
        _table.TryGetArmed(b.Token, out _).Should().BeFalse();
        _table.TryGetArmed(kept.Token, out var found).Should().BeTrue();
        found.Should().BeSameAs(kept);
        _table.HasArmedSessionFrom(IPAddress.Loopback).Should().BeTrue();
    }

    [Fact]
    public void SessionTable_FirstLearnedPort_RaisesInboundContactOnce()
    {
        var contacts = new List<InboundContactEventArgs>();
        _table.InboundContact += (_, e) => contacts.Add(e);
        var session = Arm(DeviceId.New());

        session.LearnPort(new IPEndPoint(IPAddress.Loopback, 50_123).Serialize());
        session.LearnPort(new IPEndPoint(IPAddress.Loopback, 50_124).Serialize());
        _table.NotifyTcpAdmitted(session);

        contacts.Should().ContainSingle();
        contacts[0].Transport.Should().Be(InboundContactEventArgs.UdpData);
        contacts[0].PeerName.Should().Be("HQ");
        contacts[0].LocalPort.Should().Be(new EngineOptions().DataPort);
        session.LearnedPort.Should().Be(50_124);
        session.Counters.NatRebinds.Should().Be(1, "a later valid packet from another port is a NAT rebind (P-12.3)");
    }

    [Fact]
    public void SessionTable_LightSessions_AreCountedApartFromHeavy()
    {
        Arm(DeviceId.New());
        Arm(DeviceId.New(), heavy: true);

        _table.LightSessionCount.Should().Be(1);
    }

    private ArmedSession Arm(DeviceId peer, bool heavy = false)
    {
        var request = new ArmedSessionRequest(
            RunId.New(), peer, "HQ", ProfileKind.QuickCheck, UdpEchoSpec.Default(TimeSpan.FromSeconds(30)), IPAddress.Loopback, heavy, TestTimes.Start.AddMinutes(1));
        var session = _table.Create(request, SessionToken.NewRandom(), s_key);
        _table.Arm(session);
        return session;
    }
}
