namespace NetworkTester.Engine.Tests.Support.Impairment;

/// <summary>
/// A datagram as the proxy received it (before any mutation); <c>ReceivedTicks</c> is a Stopwatch timestamp.
/// <c>Delivered</c> means scheduled for delivery: not dropped by the profile and with somewhere to go. A send that then
/// fails is counted in <see cref="ImpairmentStats.InternalDrops"/>, not here.
/// </summary>
internal sealed record CapturedDatagram(ImpairmentDirection Direction, int Index, long ReceivedTicks, byte[] Bytes, bool Delivered);
