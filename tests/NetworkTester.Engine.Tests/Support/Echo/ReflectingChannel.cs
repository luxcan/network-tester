using System.Net.Sockets;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Support.Echo;

/// <summary>
/// An in-memory <see cref="IDatagramChannel"/> that answers every probe as the responder would (same bytes, reply flag,
/// echo MAC), through a fixed single-producer / single-consumer ring of pre-allocated slots. It allocates nothing itself,
/// ever: no lock (a contended <see cref="Lock"/> creates its wait event lazily) and no event (a
/// <see cref="ManualResetEventSlim"/> creates its kernel handle the first time it blocks) — both once showed up as 280 B
/// on the measured receive thread. So a test counts only the runner's allocations: it reads
/// <c>GC.GetAllocatedBytesForCurrentThread</c> at the <see cref="FromPacket"/>-th and the
/// (<see cref="FromPacket"/> + <see cref="Packets"/>)-th send and receive, on the runner's own threads.
/// </summary>
internal sealed class ReflectingChannel : IDatagramChannel
{
    private const int Slots = 8_192;

    private readonly byte[][] _ring = new byte[Slots][];
    private readonly int[] _lengths = new int[Slots];
    private readonly ProbeMac _mac;
    private int _head;
    private int _tail;
    private int _sends;
    private int _receives;
    private long _sendMark;
    private long _receiveMark;
    private int _measured;

    public ReflectingChannel(byte[] macKey)
    {
        _mac = new ProbeMac(macKey);
        for (var i = 0; i < Slots; i++)
        {
            _ring[i] = new byte[UdpDataPort.ReceiveBufferBytes];
        }
    }

    public int FromPacket { get; init; } = 200;

    public int Packets { get; init; } = 2_000;

    public long? SendAllocatedBytes { get; private set; }

    public long? ReceiveAllocatedBytes { get; private set; }

    public TaskCompletionSource Measured { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public AddressFamily Family => AddressFamily.InterNetwork;

    /// <summary>The runner's send thread only (the single producer).</summary>
    public int Send(ReadOnlySpan<byte> datagram, out SocketError error)
    {
        var count = ++_sends;
        if (count == FromPacket)
        {
            _sendMark = GC.GetAllocatedBytesForCurrentThread();
        }
        else if (count == FromPacket + Packets)
        {
            SendAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - _sendMark;
            Complete();
        }

        var tail = _tail;
        if (tail - Volatile.Read(ref _head) < Slots)
        {
            var slot = tail % Slots;
            datagram.CopyTo(_ring[slot]);
            _lengths[slot] = datagram.Length;
            Volatile.Write(ref _tail, tail + 1);
        }

        error = SocketError.Success;
        return datagram.Length;
    }

    /// <summary>The runner's receive thread only (the single consumer), after <see cref="WaitReadable"/> said yes.</summary>
    public int Receive(Span<byte> buffer, out SocketError error)
    {
        var count = ++_receives;
        if (count == FromPacket)
        {
            _receiveMark = GC.GetAllocatedBytesForCurrentThread();
        }
        else if (count == FromPacket + Packets)
        {
            ReceiveAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - _receiveMark;
            Complete();
        }

        var head = _head;
        var slot = head % Slots;
        var length = _lengths[slot];
        _ring[slot].AsSpan(0, length).CopyTo(buffer);
        Volatile.Write(ref _head, head + 1);

        var echo = buffer[..length];
        ProbeCodec.WriteReply(echo, ProbeCodec.NotAvailable, ProbeCodec.NotAvailable, 1_000, 2_000);
        _mac.WriteEchoMac(echo);
        error = SocketError.Success;
        return length;
    }

    /// <summary>Spins (then yields and sleeps, never allocating) until a datagram is queued or the time is up.</summary>
    public bool WaitReadable(int microseconds)
    {
        var deadline = Environment.TickCount64 + Math.Max(1, microseconds / 1_000);
        var spinner = default(SpinWait);
        while (Volatile.Read(ref _tail) == _head)
        {
            if (Environment.TickCount64 >= deadline)
            {
                return false;
            }

            spinner.SpinOnce();
        }

        return true;
    }

    public void SetDontFragment(bool enabled)
    {
    }

    public void Dispose() => _mac.Dispose();

    /// <summary>The second of the two threads to finish its window completes <see cref="Measured"/>.</summary>
    private void Complete()
    {
        if (Interlocked.Increment(ref _measured) == 2)
        {
            Measured.TrySetResult();
        }
    }
}
