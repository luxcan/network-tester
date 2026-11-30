using System.Net;
using System.Net.Sockets;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// The responder's reverse transport (G6): probes leave the shared data port (DF always on there, G3) for the endpoint
/// learned from the initiator's own announce and nothing else; acks are handed over by the data port's receive thread
/// (<see cref="OnAck"/>, already MAC-checked) through one slot and a <see cref="ManualResetEventSlim"/>.
/// </summary>
internal sealed class DataPortMtuTransport(UdpDataPort dataPort, SocketAddress initiator, IMonotonicClock clock) : IMtuTransport, IDisposable
{
    private static readonly TimeSpan s_waitSlice = TimeSpan.FromMilliseconds(50);

    private readonly ManualResetEventSlim _arrived = new(false);
    private readonly Lock _lock = new();
    private bool _has;
    private uint _seq;
    private ulong _probeMac;
    private int _received;

    public SocketError Send(ReadOnlySpan<byte> probe) => dataPort.SendProbe(probe, initiator);

    /// <summary>From the receive thread: the latest valid ack of this session (allocation-free).</summary>
    public void OnAck(uint seq, ulong ackedProbeMac, uint receivedPayloadBytes)
    {
        lock (_lock)
        {
            _has = true;
            _seq = seq;
            _probeMac = ackedProbeMac;
            _received = (int)Math.Min(receivedPayloadBytes, int.MaxValue);
        }

        _arrived.Set();
    }

    public bool WaitAck(uint seq, ulong probeMac, long deadlineNs, out int receivedPayloadBytes, CancellationToken ct)
    {
        receivedPayloadBytes = 0;
        while (!ct.IsCancellationRequested)
        {
            _arrived.Reset();
            lock (_lock)
            {
                if (_has && _seq == seq && _probeMac == probeMac)
                {
                    receivedPayloadBytes = _received;
                    return true;
                }
            }

            var remaining = deadlineNs - clock.NowNs();
            if (remaining <= 0)
            {
                return false;
            }

            var slice = TimeSpan.FromTicks(Math.Min(remaining / TimeSpan.NanosecondsPerTick, s_waitSlice.Ticks));
            try
            {
                _arrived.Wait(slice, ct);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        return false;
    }

    public void Dispose() => _arrived.Dispose();
}
