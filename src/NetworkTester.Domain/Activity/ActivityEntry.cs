using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Activity;

/// <summary>One row of the Activity log, texts already composed by the writer.</summary>
public sealed record ActivityEntry(
    long Id,
    DateTimeOffset Utc,
    ActivityKind Kind,
    string EventText,
    string DevicesText,
    string StartedByText,
    string GrantedText,
    long? VolumeBytes,
    string OutcomeText,
    OutcomeTone OutcomeTone,
    RunId? RunId,
    DeviceId? PeerId);
