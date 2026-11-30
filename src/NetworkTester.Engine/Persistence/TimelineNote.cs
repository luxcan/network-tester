using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Persistence;

/// <summary>A note on a link's timeline; Text is 1 to <see cref="MaxTextLength"/> characters; Id 0 until stored.</summary>
public sealed record TimelineNote(
    long Id,
    DeviceId PeerId,
    DateTimeOffset AtUtc,
    DateTimeOffset? EndUtc,
    string Text,
    string CreatedBy)
{
    public const int MaxTextLength = 500;
}
