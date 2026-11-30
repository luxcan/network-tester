using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// The initiator's raw echo record (PRP 09 §8 Q7): compact parallel arrays sized for the whole test (about 34 B a
/// probe, index i = seq − first seq), written by two threads without locks — the send thread writes the send fields and
/// then publishes the count, the receive thread writes the echo fields of published probes only. A duplicate echo is
/// counted and listed (first copy wins). Statuses are decided only when samples are built (<see cref="Sample"/>).
/// </summary>
internal sealed class EchoRecorder
{
    private const byte LargeFlag = 1;
    private const byte WarmupFlag = 2;
    private const byte SendFailedFlag = 4;
    private const int DuplicateListCapacity = 256;

    private readonly long[] _sendNs;
    private readonly long[] _receiveNs;
    private readonly long[] _turnaroundNs;
    private readonly long[] _responderReceiveNs;
    private readonly byte[] _flags;
    private readonly byte[] _load;
    private readonly List<uint> _duplicates = new(DuplicateListCapacity);
    private int _sent;
    private long _received;
    private long _badEchoes;
    private long _badMacs;

    public EchoRecorder(int capacity, uint firstSeq, int smallBytes, int largeBytes, long lateThresholdNs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(lateThresholdNs);
        Capacity = capacity;
        FirstSeq = firstSeq;
        SmallBytes = smallBytes;
        LargeBytes = largeBytes;
        LateThresholdNs = lateThresholdNs;
        _sendNs = new long[capacity];
        _receiveNs = new long[capacity];
        _turnaroundNs = new long[capacity];
        _responderReceiveNs = new long[capacity];
        _flags = new byte[capacity];
        _load = new byte[capacity];
    }

    public int Capacity { get; }

    public uint FirstSeq { get; }

    public int SmallBytes { get; }

    public int LargeBytes { get; }

    public long LateThresholdNs { get; }

    /// <summary>Probes handed to the socket so far (published by the send thread).</summary>
    public int Sent => Volatile.Read(ref _sent);

    public long Received => Interlocked.Read(ref _received);

    public long BadEchoes => Interlocked.Read(ref _badEchoes);

    public long BadMacs => Interlocked.Read(ref _badMacs);

    public int DuplicateCount
    {
        get
        {
            lock (_duplicates)
            {
                return _duplicates.Count;
            }
        }
    }

    public IReadOnlyList<uint> Duplicates()
    {
        lock (_duplicates)
        {
            return [.. _duplicates];
        }
    }

    public long SendNsAt(int index) => _sendNs[index];

    /// <summary>Send thread, BEFORE the datagram goes out: an echo can beat the return of <c>Send</c> on loopback.</summary>
    public void OnSending(int index, long sendNs, bool large, bool warmup, TestDirection? load)
    {
        _sendNs[index] = sendNs;
        _flags[index] = (byte)((large ? LargeFlag : 0) | (warmup ? WarmupFlag : 0));
        _load[index] = load is { } direction ? (byte)((byte)direction + 1) : (byte)0;
        Volatile.Write(ref _sent, index + 1);
    }

    /// <summary>The local stack refused the datagram (WSAEMSGSIZE): never on the network, so never loss (P-8.3).</summary>
    public void MarkSendFailed(int index) => _flags[index] |= SendFailedFlag;

    /// <summary>Receive thread. False when the seq was never sent (counted as a bad echo).</summary>
    public bool OnEcho(uint seq, long receiveNs, long turnaroundNs, long responderReceiveNs)
    {
        var index = unchecked(seq - FirstSeq);
        if (index >= (uint)Sent || receiveNs < 0 || turnaroundNs < 0 || responderReceiveNs < 0)
        {
            Interlocked.Increment(ref _badEchoes);
            return false;
        }

        if (_receiveNs[index] != 0)
        {
            lock (_duplicates)
            {
                _duplicates.Add(seq);
            }

            return true;
        }

        _turnaroundNs[index] = turnaroundNs;
        _responderReceiveNs[index] = responderReceiveNs + 1;
        Volatile.Write(ref _receiveNs[index], receiveNs + 1);
        Interlocked.Increment(ref _received);
        return true;
    }

    public void CountBadEcho() => Interlocked.Increment(ref _badEchoes);

    public void CountBadMac() => Interlocked.Increment(ref _badMacs);

    public bool IsReceived(int index) => Volatile.Read(ref _receiveNs[index]) != 0;

    /// <summary>
    /// Probe <paramref name="index"/> as a sample. Received → Received, or Late when its raw RTT passed the threshold;
    /// not received → Lost, or <see cref="EchoStatus.InFlightAtStop"/> when sent within the late threshold before a Stop
    /// at <paramref name="stopNs"/> (−1 = no Stop); a refused send → <see cref="EchoStatus.SendFailedMessageSize"/>.
    /// </summary>
    public EchoSample Sample(int index, long stopNs)
    {
        var flags = _flags[index];
        var large = (flags & LargeFlag) != 0;
        var sendNs = _sendNs[index];
        var receivePlusOne = Volatile.Read(ref _receiveNs[index]);
        long? receiveNs = receivePlusOne == 0 ? null : receivePlusOne - 1;
        var status = (flags & SendFailedFlag) != 0 ? EchoStatus.SendFailedMessageSize
            : receiveNs is { } t4 ? (t4 - sendNs > LateThresholdNs ? EchoStatus.Late : EchoStatus.Received)
            : stopNs >= 0 && sendNs > stopNs - LateThresholdNs ? EchoStatus.InFlightAtStop
            : EchoStatus.Lost;
        return new EchoSample(
            unchecked(FirstSeq + (uint)index),
            large ? SizeClass.Large : SizeClass.Small,
            large ? LargeBytes : SmallBytes,
            sendNs,
            receiveNs,
            receiveNs is null ? null : _turnaroundNs[index],
            receiveNs is null ? null : _responderReceiveNs[index] - 1,
            status,
            (flags & WarmupFlag) != 0,
            _load[index] == 0 ? null : (TestDirection)(_load[index] - 1));
    }
}
