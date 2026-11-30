using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using NetworkTester.Engine.Tests.Support.Impairment;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support;

public sealed class ImpairmentProxyTests
{
    private const int Seed = 42;

    [Fact]
    public async Task Forward_CleanProfile_DeliversEveryDatagramInOrder()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), ImpairmentProfile.Clean, ImpairmentProfile.Clean, Seed);

        SendIndexes(initiator, proxy, 0, 1_000);
        var received = await ReceiveIndexesAsync(responder, 1_000);

        received.Should().Equal(Enumerable.Range(0, 1_000));
        proxy.Stats.InternalDrops.Should().Be(0);
    }

    [Fact]
    public async Task Forward_DropIndexes_DropsExactlyThose()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        var forward = new ImpairmentProfile { DropIndexes = new HashSet<int> { 3, 10, 999 } };
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), forward, ImpairmentProfile.Clean, Seed);

        SendIndexes(initiator, proxy, 0, 1_000);
        var received = await ReceiveIndexesAsync(responder, 997);
        await AsyncAssert.CompletesAsync(proxy.WhenSeenAsync(ImpairmentDirection.Forward, 1_000));

        received.Should().Equal(Enumerable.Range(0, 1_000).Except([3, 10, 999]));
        proxy.Stats.ForwardDropped.Should().Equal(3, 10, 999);
        proxy.Stats.InternalDrops.Should().Be(0);
    }

    [Fact]
    public async Task Forward_SameSeedTwice_DropsIdenticalIndexes()
    {
        var profile = new ImpairmentProfile { DropProbability = 0.1 };

        var first = await ForwardDropsAsync(profile, Seed, 1_000);
        var second = await ForwardDropsAsync(profile, Seed, 1_000);

        first.Should().NotBeEmpty($"seed {Seed} with 10 % loss over 1,000 datagrams drops some");
        first.Count.Should().BeLessThan(200, $"seed {Seed}");
        second.Should().Equal(first, $"the same seed ({Seed}) must drop the same indexes");
    }

    [Fact]
    public async Task Forward_ChangingDuplicateProbability_DoesNotShiftDropDecisions()
    {
        var withoutDuplicates = await ForwardDropsAsync(new ImpairmentProfile { DropProbability = 0.1 }, Seed, 500);
        var withDuplicates = await ForwardDropsAsync(
            new ImpairmentProfile { DropProbability = 0.1, DuplicateProbability = 0.05 }, Seed, 500);

        withDuplicates.Should().Equal(withoutDuplicates, $"seed {Seed}: every datagram draws the same random values");
    }

    [Fact]
    public async Task Reverse_DropIndexes_ForwardUntouched()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        using var stop = new CancellationTokenSource();
        var reverse = new ImpairmentProfile { DropIndexes = new HashSet<int> { 5, 50 } };
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), ImpairmentProfile.Clean, reverse, Seed);
        var echo = EchoAsync(responder, stop.Token);

        SendIndexes(initiator, proxy, 0, 100);
        var echoed = await ReceiveIndexesAsync(initiator, 98);
        await AsyncAssert.CompletesAsync(proxy.WhenSeenAsync(ImpairmentDirection.Reverse, 100));

        echoed.Should().Equal(Enumerable.Range(0, 100).Except([5, 50]));
        proxy.Stats.ForwardDropped.Should().BeEmpty();
        proxy.Stats.ForwardDelivered.Should().Be(100);
        proxy.Stats.ReverseDropped.Should().Equal(5, 50);
        await stop.CancelAsync();
        await AsyncAssert.CompletesAsync(echo);
    }

    [Fact]
    public async Task Forward_Reorder_SwapsHeldDatagramWithNext()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        var forward = new ImpairmentProfile { ReorderProbability = 1.0 };
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), forward, ImpairmentProfile.Clean, Seed);

        SendIndexes(initiator, proxy, 0, 10);
        var received = await ReceiveIndexesAsync(responder, 10);

        received.Should().Equal(1, 0, 3, 2, 5, 4, 7, 6, 9, 8);
        proxy.Stats.Reordered.Should().Be(5);
    }

    [Fact]
    public async Task Forward_ReorderOddCount_ReleasesLastHeldDatagram()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        var forward = new ImpairmentProfile { ReorderProbability = 1.0 };
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), forward, ImpairmentProfile.Clean, Seed);

        SendIndexes(initiator, proxy, 0, 9);
        var received = await ReceiveIndexesAsync(responder, 9);

        received.Should().Equal(1, 0, 3, 2, 5, 4, 7, 6, 8);
        proxy.Stats.Reordered.Should().Be(4, "the last datagram had nothing to swap with");
        proxy.Stats.ForwardDelivered.Should().Be(9);
        proxy.Stats.InternalDrops.Should().Be(0);
    }

    [Fact]
    public async Task Forward_Duplicate_DeliversTwoCopies()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        var forward = new ImpairmentProfile { DuplicateProbability = 0.2 };
        var expected = ExpectedForwardDuplicates(Seed, 200, forward.DuplicateProbability);
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), forward, ImpairmentProfile.Clean, Seed);

        SendIndexes(initiator, proxy, 0, 200);
        var received = await ReceiveIndexesAsync(responder, 200 + expected.Count);

        expected.Should().NotBeEmpty($"seed {Seed} with 20 % duplicates over 200 datagrams");
        received.Distinct().Should().BeEquivalentTo(Enumerable.Range(0, 200));
        received.GroupBy(index => index).Where(group => group.Count() == 2).Select(group => group.Key)
            .Should().BeEquivalentTo(expected, $"seed {Seed}: the 4th draw of each datagram decides its duplicate");
        received.GroupBy(index => index).Should().OnlyContain(group => group.Count() <= 2);
        proxy.Stats.Duplicated.Should().Be(expected.Count);
    }

    [Fact]
    public async Task Forward_SizeCap1400_DropsLargerDeliversSmaller()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        var forward = new ImpairmentProfile { SizeCapBytes = 1_400 };
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), forward, ImpairmentProfile.Clean, Seed);

        Send(initiator, proxy, Payload(0, 1_400));
        Send(initiator, proxy, Payload(1, 1_401));
        Send(initiator, proxy, Payload(2, 1_400));
        var received = await ReceiveAsync(responder, 2);

        received.Select(bytes => bytes.Length).Should().Equal(1_400, 1_400);
        received.Select(IndexOf).Should().Equal(0, 2);
        proxy.Stats.ForwardDropped.Should().Equal(1);
    }

    [Fact]
    public async Task Reverse_Mutate_ReplacesBytes()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        using var stop = new CancellationTokenSource();
        var reverse = new ImpairmentProfile
        {
            Mutate = (_, bytes) =>
            {
                bytes[40] ^= 0xFF;
                return bytes;
            },
        };
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), ImpairmentProfile.Clean, reverse, Seed);
        var echo = EchoAsync(responder, stop.Token);
        var sent = Payload(7, 72);

        Send(initiator, proxy, sent);
        var received = (await ReceiveAsync(initiator, 1))[0];

        received[40].Should().Be((byte)(sent[40] ^ 0xFF));
        received.Where((_, i) => i != 40).Should().Equal(sent.Where((_, i) => i != 40));
        await stop.CancelAsync();
        await AsyncAssert.CompletesAsync(echo);
    }

    [Fact]
    public async Task Forward_DelayIndexes_DeliversAfterOthers()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        // 30 s outlasts any test run, so the order cannot depend on the clock; DisposeAsync drops it unsent.
        var forward = new ImpairmentProfile
        {
            DelayIndexes = new Dictionary<int, TimeSpan> { [2] = TimeSpan.FromSeconds(30) },
        };
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), forward, ImpairmentProfile.Clean, Seed);

        SendIndexes(initiator, proxy, 0, 10);
        var received = await ReceiveIndexesAsync(responder, 9);
        await AsyncAssert.CompletesAsync(proxy.WhenSeenAsync(ImpairmentDirection.Forward, 10));

        received.Should().Equal(0, 1, 3, 4, 5, 6, 7, 8, 9);
        proxy.Stats.ForwardDelivered.Should().Be(9, "index 2 is still in flight behind the later ones");
        proxy.Stats.ForwardDropped.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_MidStream_TakesEffectForLaterIndexes()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), ImpairmentProfile.Clean, ImpairmentProfile.Clean, Seed);

        SendIndexes(initiator, proxy, 0, 10);
        (await ReceiveIndexesAsync(responder, 10)).Should().Equal(Enumerable.Range(0, 10));

        proxy.Update(ImpairmentDirection.Forward, new ImpairmentProfile { DropProbability = 1.0 });
        SendIndexes(initiator, proxy, 10, 10);
        await AsyncAssert.CompletesAsync(proxy.WhenSeenAsync(ImpairmentDirection.Forward, 20));

        proxy.Update(ImpairmentDirection.Forward, ImpairmentProfile.Clean);
        SendIndexes(initiator, proxy, 20, 10);
        var afterOutage = await ReceiveIndexesAsync(responder, 10);

        afterOutage.Should().Equal(Enumerable.Range(20, 10), "nothing sent during the outage may arrive");
        proxy.Stats.ForwardDropped.Should().Equal(Enumerable.Range(10, 10));
    }

    [Fact]
    public async Task Mutate_Throws_FailsWaitersAndDispose_NotTheTestHost()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        var forward = new ImpairmentProfile
        {
            Mutate = (_, bytes) =>
            {
                bytes[40] ^= 0xFF;   // a 16-byte datagram: IndexOutOfRangeException on the proxy's receive thread
                return bytes;
            },
        };
        var proxy = new ImpairmentProxy(EndPointOf(responder), forward, ImpairmentProfile.Clean, Seed);

        SendIndexes(initiator, proxy, 0, 1);
        var seen = () => AsyncAssert.CompletesAsync(proxy.WhenSeenAsync(ImpairmentDirection.Forward, 1));
        var dispose = async () => await proxy.DisposeAsync();

        (await seen.Should().ThrowAsync<InvalidOperationException>()).WithInnerException<IndexOutOfRangeException>();
        (await dispose.Should().ThrowAsync<InvalidOperationException>()).WithInnerException<IndexOutOfRangeException>();
    }

    [Fact]
    public void Constructor_ProbabilityAboveOne_Throws()
    {
        var act = () => new ImpairmentProxy(
            new IPEndPoint(IPAddress.Loopback, 9), new ImpairmentProfile { DropProbability = 1.5 }, ImpairmentProfile.Clean, Seed);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task DisposeAsync_StopsWithinOneSecond()
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        var proxy = new ImpairmentProxy(
            EndPointOf(responder), new ImpairmentProfile { Delay = TimeSpan.FromSeconds(30) }, ImpairmentProfile.Clean, Seed);
        SendIndexes(initiator, proxy, 0, 10);
        await AsyncAssert.CompletesAsync(proxy.WhenSeenAsync(ImpairmentDirection.Forward, 10));

        var stopwatch = Stopwatch.StartNew();
        await proxy.DisposeAsync();

        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    private static async Task<List<int>> ForwardDropsAsync(ImpairmentProfile profile, int seed, int count)
    {
        using var responder = NewUdp();
        using var initiator = NewUdp();
        await using var proxy = new ImpairmentProxy(EndPointOf(responder), profile, ImpairmentProfile.Clean, seed);

        SendIndexes(initiator, proxy, 0, count);
        await AsyncAssert.CompletesAsync(proxy.WhenSeenAsync(ImpairmentDirection.Forward, count));

        return [.. proxy.Stats.ForwardDropped];
    }

    // Mirrors the proxy's draws for a forward profile: Random(seed) directly, four draws per datagram
    // (drop, jitter, reorder, duplicate), the fourth deciding the duplicate.
    private static HashSet<int> ExpectedForwardDuplicates(int seed, int count, double probability)
    {
        var random = new Random(seed);
        var duplicates = new HashSet<int>();
        for (var index = 0; index < count; index++)
        {
            random.NextDouble();
            random.NextDouble();
            random.NextDouble();
            if (random.NextDouble() < probability)
            {
                duplicates.Add(index);
            }
        }

        return duplicates;
    }

    private static Socket NewUdp()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)
        {
            ReceiveBufferSize = 4 * 1024 * 1024,
        };
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return socket;
    }

    private static IPEndPoint EndPointOf(Socket socket) => (IPEndPoint)socket.LocalEndPoint!;

    private static byte[] Payload(int index, int size = 16)
    {
        var bytes = new byte[size];
        bytes.AsSpan().Fill(0xA5);
        BinaryPrimitives.WriteInt32BigEndian(bytes, index);
        return bytes;
    }

    private static int IndexOf(byte[] datagram) => BinaryPrimitives.ReadInt32BigEndian(datagram);

    private static void Send(Socket socket, ImpairmentProxy proxy, byte[] payload) =>
        socket.SendTo(payload, SocketFlags.None, proxy.ListenEndPoint);

    private static void SendIndexes(Socket socket, ImpairmentProxy proxy, int first, int count)
    {
        for (var index = first; index < first + count; index++)
        {
            Send(socket, proxy, Payload(index));
        }
    }

    private static async Task<List<int>> ReceiveIndexesAsync(Socket socket, int count) =>
        [.. (await ReceiveAsync(socket, count)).Select(IndexOf)];

    private static Task<List<byte[]>> ReceiveAsync(Socket socket, int count) =>
        AsyncAssert.CompletesAsync(ReceiveCoreAsync(socket, count));

    private static async Task<List<byte[]>> ReceiveCoreAsync(Socket socket, int count)
    {
        var buffer = new byte[65_536];
        var received = new List<byte[]>(count);
        while (received.Count < count)
        {
            var result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0));
            received.Add(buffer[..result.ReceivedBytes]);
        }

        return received;
    }

    private static async Task EchoAsync(Socket socket, CancellationToken ct)
    {
        var buffer = new byte[65_536];
        try
        {
            while (true)
            {
                var result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), ct);
                await socket.SendToAsync(buffer.AsMemory(0, result.ReceivedBytes), SocketFlags.None, result.RemoteEndPoint, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The test asked the echo to stop.
        }
    }
}
