using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Clock;

/// <summary>
/// What this device measured about one peer's clock (<see cref="Estimate"/>, peer − this) and the peer's own SNTP
/// check as it reported it, at <see cref="AtUtc"/>; the input of <see cref="ClockStatusEvaluator.CrossCheck"/>. The
/// peer is identified by <see cref="PeerId"/> (names are not unique); <see cref="PeerName"/> is only for the text.
/// </summary>
public sealed record PeerClockEvidence(DeviceId PeerId, string PeerName, PeerOffsetEstimate Estimate, SntpMeasurement? PeerOwnCheck, DateTimeOffset AtUtc);
