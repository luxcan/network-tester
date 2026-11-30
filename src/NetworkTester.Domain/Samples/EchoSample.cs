using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Samples;

/// <summary>
/// One SENT echo probe, in send order. Kept compact for 24 h runs (PRP 02 G9): optional nanosecond values are
/// stored as value + 1 (0 = absent), the enums as bytes, and the fields ordered widest first (48 bytes).
/// All nanoseconds are monotonic, never wall clock.
/// </summary>
public readonly record struct EchoSample
{
    private const byte NoLoad = 0;

    private readonly long _sendNs;
    private readonly long _receiveNsPlusOne;
    private readonly long _turnaroundNsPlusOne;
    private readonly long _responderReceiveNsPlusOne;
    private readonly uint _seq;
    private readonly int _payloadBytes;
    private readonly SizeClass _sizeClass;
    private readonly EchoStatus _status;
    private readonly bool _isWarmup;
    private readonly byte _loadDirectionPlusOne;

    public EchoSample(
        uint seq,
        SizeClass sizeClass,
        int payloadBytes,
        long sendNs,
        long? receiveNs,
        long? turnaroundNs,
        long? responderReceiveNs,
        EchoStatus status,
        bool isWarmup,
        TestDirection? loadDirection)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(payloadBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(sendNs);
        _seq = seq;
        _sizeClass = sizeClass;
        _payloadBytes = payloadBytes;
        _sendNs = sendNs;
        _receiveNsPlusOne = Encode(receiveNs, nameof(receiveNs));
        _turnaroundNsPlusOne = Encode(turnaroundNs, nameof(turnaroundNs));
        _responderReceiveNsPlusOne = Encode(responderReceiveNs, nameof(responderReceiveNs));
        _status = status;
        _isWarmup = isWarmup;
        _loadDirectionPlusOne = loadDirection is { } direction ? (byte)((byte)direction + 1) : NoLoad;
    }

    public uint Seq => _seq;

    public SizeClass SizeClass => _sizeClass;

    public int PayloadBytes => _payloadBytes;

    /// <summary>Initiator monotonic send time (t1).</summary>
    public long SendNs => _sendNs;

    /// <summary>Initiator monotonic receive time of the reply (t4).</summary>
    public long? ReceiveNs => Decode(_receiveNsPlusOne);

    /// <summary>Responder hold time (t3 - t2).</summary>
    public long? TurnaroundNs => Decode(_turnaroundNsPlusOne);

    /// <summary>Responder monotonic receive time (R), from its Result report.</summary>
    public long? ResponderReceiveNs => Decode(_responderReceiveNsPlusOne);

    public EchoStatus Status => _status;

    public bool IsWarmup => _isWarmup;

    /// <summary>The throughput direction loading the link when this probe was sent, if any.</summary>
    public TestDirection? LoadDirection =>
        _loadDirectionPlusOne == NoLoad ? null : (TestDirection)(_loadDirectionPlusOne - 1);

    /// <summary>(t4 - t1) - turnaround (M-1); null unless Received or Late with both values.</summary>
    public long? NetworkRttNs =>
        Status is EchoStatus.Received or EchoStatus.Late && RawRttNs is { } raw && TurnaroundNs is { } turnaround
            ? raw - turnaround
            : null;

    /// <summary>t4 - t1.</summary>
    public long? RawRttNs => ReceiveNs is { } receive ? receive - SendNs : null;

    private static long Encode(long? value, string name)
    {
        if (value is not { } present)
        {
            return 0;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(present, name);
        ArgumentOutOfRangeException.ThrowIfEqual(present, long.MaxValue, name);
        return present + 1;
    }

    private static long? Decode(long plusOne) => plusOne == 0 ? null : plusOne - 1;
}
