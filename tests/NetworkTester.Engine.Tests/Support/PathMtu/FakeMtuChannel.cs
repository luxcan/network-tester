using System.Net.Sockets;
using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Support.PathMtu;

/// <summary>
/// An in-memory initiator socket for the MTU runner (PRP 11) on a <see cref="FakeClock"/>: a DF send above
/// <see cref="LocalLimit"/> fails with <see cref="SocketError.MessageSize"/> (the OS's PMTU cache, G1); a send at or below
/// <see cref="PathLimit"/> is acknowledged at once as the responder would (received size, probe MAC, echo MAC); anything
/// else vanishes. A wait with nothing to read moves the fake clock on by the time asked for, so time-outs cost nothing.
/// </summary>
internal sealed class FakeMtuChannel(FakeClock clock, byte[] macKey) : IDatagramChannel
{
    private readonly ProbeMac _mac = new(macKey);
    private readonly Queue<byte[]> _acks = new();
    private bool _dontFragment = true;

    /// <summary>DF sends above this fail locally; null = never.</summary>
    public int? LocalLimit { get; init; }

    /// <summary>Sizes at or below this are acknowledged; null = every size, below 0 = none.</summary>
    public int? PathLimit { get; init; }

    /// <summary>Every send: the fake clock's ns, the size and whether DF was on.</summary>
    public List<(long Ns, int Size, bool DontFragment)> Sends { get; } = [];

    public AddressFamily Family => AddressFamily.InterNetwork;

    public int Send(ReadOnlySpan<byte> datagram, out SocketError error)
    {
        Sends.Add((clock.NowNs(), datagram.Length, _dontFragment));
        if (_dontFragment && datagram.Length > LocalLimit)
        {
            error = SocketError.MessageSize;
            return 0;
        }

        error = SocketError.Success;
        if (PathLimit is null || datagram.Length <= PathLimit)
        {
            ProbeCodec.TryRead(datagram, out var probe).Should().BeTrue("the runner sends well-formed probes");
            var ack = new byte[ProbeLimits.MtuAckBytes];
            MtuAckWriter.Write(ack, probe, datagram.Length, _mac);
            _acks.Enqueue(ack);
        }

        return datagram.Length;
    }

    public int Receive(Span<byte> buffer, out SocketError error)
    {
        var ack = _acks.Dequeue();
        ack.CopyTo(buffer);
        error = SocketError.Success;
        return ack.Length;
    }

    public bool WaitReadable(int microseconds)
    {
        if (_acks.Count > 0)
        {
            return true;
        }

        clock.AdvanceNs(microseconds * 1_000L);
        return false;
    }

    public void SetDontFragment(bool enabled) => _dontFragment = enabled;

    public void Dispose() => _mac.Dispose();
}
