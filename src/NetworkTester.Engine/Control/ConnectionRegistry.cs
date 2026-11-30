using System.Collections.Concurrent;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Control;

/// <summary>
/// Every open authenticated <see cref="ControlConnection"/>, inbound and outbound, by remote fingerprint: revoke closes
/// them at once (FEATURES 2.1), and PRP 08 finds its outbound links here. Thread-safe.
/// </summary>
internal sealed class ConnectionRegistry
{
    private readonly ConcurrentDictionary<ControlConnection, byte> _open = new();

    public void Add(ControlConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _open.TryAdd(connection, 0);
        _ = connection.Completion.ContinueWith(_ => _open.TryRemove(connection, out byte _), TaskScheduler.Default);
    }

    public IReadOnlyList<ControlConnection> ByFingerprint(Fingerprint fingerprint) =>
        [.. _open.Keys.Where(c => c.RemoteFingerprint == fingerprint)];

    public IReadOnlyList<ControlConnection> All() => [.. _open.Keys];
}
