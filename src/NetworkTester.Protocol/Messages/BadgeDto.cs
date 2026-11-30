using NetworkTester.Domain.Badges;

namespace NetworkTester.Protocol.Messages;

/// <summary>One trust badge in <c>Result.badges</c> (protocol.md P-4.1); <see cref="Level"/> is <c>"green"|"amber"|"red"</c>.</summary>
public sealed record BadgeDto(string Kind, Level Level, string Text);
