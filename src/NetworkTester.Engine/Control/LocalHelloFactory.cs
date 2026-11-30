using System.Reflection;
using System.Security.Cryptography;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Control;

/// <summary>
/// Builds this device's <c>Hello</c> / <c>HelloAck</c> (protocol.md P-4.1) from the local device row, the identity,
/// <see cref="LocalCapabilities"/>, <see cref="LocalOsFeatures"/> and <see cref="ILocalSystemInfo"/>. The stopwatch
/// frequency is <see cref="TimeProvider.TimestampFrequency"/>: the Engine never reads <c>Stopwatch</c> itself (PRP 09).
/// HelloAck carries this device's clock status and own SNTP check (PRP 12). Every body carries a fresh 16-byte nonce (the CPace sid, P-7).
/// </summary>
internal sealed class LocalHelloFactory(
    IdentityProvider identity,
    IDeviceStore devices,
    LocalCapabilities capabilities,
    LocalOsFeatures osFeatures,
    ILocalSystemInfo system,
    IClockCheckService clock,
    TimeProvider time)
{
    private const int NonceBytes = 16;

    /// <summary>"1.0.0": the product version without build metadata.</summary>
    public static string AppVersion { get; } = ReadAppVersion();

    public async Task<HelloBody> CreateHelloAsync(string purpose, CancellationToken ct)
    {
        var local = await LocalAsync(ct).ConfigureAwait(false);
        return new HelloBody(
            ProtocolVersions.Min,
            ProtocolVersions.Max,
            AppVersion,
            identity.Current.Id.Value,
            local.Name,
            system.Hostname,
            ControlPurposes.ToWire(purpose),
            RandomNumberGenerator.GetBytes(NonceBytes),
            time.TimestampFrequency,
            system.OsBuild,
            osFeatures.Snapshot(),
            capabilities.Snapshot(),
            system.UserName,
            local.AdvertisedAddress,
            local.ControlPort,
            local.DataPort,
            UtcOffsetMinutes());
    }

    public async Task<HelloAckBody> CreateHelloAckAsync(int chosenVersion, string observedSourceAddress, CancellationToken ct)
    {
        var local = await LocalAsync(ct).ConfigureAwait(false);
        return new HelloAckBody(
            chosenVersion,
            AppVersion,
            identity.Current.Id.Value,
            local.Name,
            system.Hostname,
            RandomNumberGenerator.GetBytes(NonceBytes),
            time.TimestampFrequency,
            system.OsBuild,
            osFeatures.Snapshot(),
            capabilities.Snapshot(),
            observedSourceAddress,
            ClockStatusMapper.ToDto(clock.Current),
            UtcOffsetMinutes());
    }

    /// <summary>The local device row the identity provider guarantees.</summary>
    public async Task<LocalDevice> LocalAsync(CancellationToken ct) =>
        await devices.GetLocalAsync(ct).ConfigureAwait(false)
        ?? throw new InvalidOperationException("The local device row is missing: load the identity first.");

    private static string ReadAppVersion()
    {
        var assembly = typeof(LocalHelloFactory).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var plus = informational.IndexOf('+', StringComparison.Ordinal);
            return plus < 0 ? informational : informational[..plus];
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }

    private int UtcOffsetMinutes() => (int)time.LocalTimeZone.GetUtcOffset(time.GetUtcNow()).TotalMinutes;
}
