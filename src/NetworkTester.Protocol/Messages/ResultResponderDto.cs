namespace NetworkTester.Protocol.Messages;

/// <summary>
/// <c>Result.responder</c> (protocol.md P-4.1): which probes arrived (<see cref="ReceivedBitmap"/>, bit i = seq
/// <see cref="FirstSeq"/> + i) and when (<see cref="ReceiveTimesNs"/>), both encoded only by <see cref="ResultEncoding"/>.
/// </summary>
public sealed record ResultResponderDto(
    long Received,
    byte[] ReceivedBitmap,
    byte[] ReceiveTimesNs,
    uint FirstSeq,
    int? TtlSeen = null,
    int? TosSeen = null);
