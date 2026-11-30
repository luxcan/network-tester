using System.Security.Cryptography;
using System.Text;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// The one hidden <c>Runs</c> row per pair that monitoring's raw samples hang on (PRP 14 G8): a deterministic id (a name-based
/// UUID, version 8: SHA-256 of "NetworkTester-monitoring" ‖ the peer id; SHA-1 is refused by CA5350), <c>Profile = Monitoring</c>, <c>State = Completed</c>
/// from creation, so no run list, Activity query or orphan recovery ever shows it. Chunk index = whole hours since the
/// Unix epoch.
/// </summary>
internal static class MonitoringPseudoRun
{
    private const string Namespace = "NetworkTester-monitoring";
    private const string StartedBy = "monitoring";

    /// <summary>The origin of <see cref="HourlyChunkIndex"/>: chunk n holds the samples sent in the n-th hour since 1970.</summary>
    public static DateTimeOffset ChunkOrigin => DateTimeOffset.UnixEpoch;

    public static RunId IdFor(DeviceId peer)
    {
        Span<byte> input = stackalloc byte[Namespace.Length + 16];
        Encoding.ASCII.GetBytes(Namespace, input);
        peer.Value.TryWriteBytes(input[Namespace.Length..]);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(input, hash);
        var bytes = hash[..16];
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new RunId(new Guid(bytes));
    }

    public static int HourlyChunkIndex(DateTimeOffset utc) => (int)Math.Floor((utc - ChunkOrigin).TotalHours);

    /// <summary>The row itself, created once on first use; never listed (PRP 05 G15).</summary>
    public static Run Create(DeviceId peer, string localName, DateTimeOffset nowUtc) => new()
    {
        Id = IdFor(peer),
        PeerId = peer,
        Profile = ProfileKind.Monitoring,
        Plan = new RunPlan(ProfileKind.Monitoring, [], TimeSpan.Zero, TotalIsApproximate: false, IsHeavy: false),
        Granted = [],
        ProtocolVersion = 1,
        StartedUtc = nowUtc,
        StartedBy = new ReportedUser(StartedBy, localName),
        Outcome = RunOutcome.Completed,
        Phases = [],
        IsInitiator = true,
    };
}
