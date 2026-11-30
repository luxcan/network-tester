using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// <see cref="IPairingService"/> over the pairing window (Show a code) and the pairing client (Enter a code). The
/// server half of the exchange runs in <see cref="PairingServerHandler"/> on the control listener.
/// </summary>
public sealed class PairingService : IPairingService
{
    private readonly PairingWindow _window;
    private readonly PairingClient _client;
    private readonly LocalHelloFactory _hello;
    private readonly ILocalSystemInfo _system;

    internal PairingService(PairingWindow window, PairingClient client, LocalHelloFactory hello, ILocalSystemInfo system)
    {
        _window = window;
        _client = client;
        _hello = hello;
        _system = system;
        _window.Changed += (_, _) => WindowChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? WindowChanged;

    public PairingWindowState Window => _window.State;

    /// <summary>The code names where to dial: the advertised address (else the host name) and the control port.</summary>
    public async Task<PairingCode> OpenWindowAsync(CancellationToken ct)
    {
        var local = await _hello.LocalAsync(ct).ConfigureAwait(false);
        var advertised = string.IsNullOrWhiteSpace(local.AdvertisedAddress) ? _system.Hostname : local.AdvertisedAddress;
        var port = local.ControlPort > 0 ? local.ControlPort : NetworkTesterDefaults.ControlPort;
        var address = PeerAddress.TryParse(advertised, port, out var parsed) ? parsed! : new PeerAddress(_system.Hostname, port);
        return _window.Open(address.Host, address.Port);
    }

    public Task CloseWindowAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _window.Close();
        return Task.CompletedTask;
    }

    public Task<PairingOutcome> PairAsync(string address, string code, CancellationToken ct) => _client.PairAsync(address, code, ct);
}
