using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Pairing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Support;

/// <summary>
/// An <see cref="IPairingService"/> a test drives: <see cref="SetWindow"/> raises <see cref="WindowChanged"/> like the
/// engine, OpenWindowAsync hands out <see cref="Codes"/> in turn, PairAsync runs <see cref="PairHandler"/>.
/// </summary>
internal sealed class FakePairingService : IPairingService
{
    public const string FirstDigits = "48291375";
    public const string SecondDigits = "51736204";

    private readonly TimeProvider _time;
    private PairingWindowState _window = new PairingWindowState.Off();
    private int _codesHandedOut;

    public FakePairingService(TimeProvider time)
    {
        _time = time;
    }

    public event EventHandler? WindowChanged;

    public PairingWindowState Window => Volatile.Read(ref _window);

    /// <summary>The advertised address and control port the codes carry.</summary>
    public string Address { get; set; } = "hq.example.lan";

    public int ControlPort { get; set; } = 47200;

    public IReadOnlyList<string> Codes { get; set; } = [FirstDigits, SecondDigits];

    public int OpenCalls { get; private set; }

    public int CloseCalls { get; private set; }

    public List<(string Address, string Code)> PairCalls { get; } = [];

    /// <summary>Default: succeeds with <see cref="PairedBranch05"/>.</summary>
    public Func<string, string, CancellationToken, Task<PairingOutcome>> PairHandler { get; set; } =
        (_, _, _) => Task.FromResult<PairingOutcome>(new PairingOutcome.Succeeded(PairedBranch05()));

    /// <summary>Branch-05, v1.0.0, fingerprint 2B90-44AF-1C7D, both directions.</summary>
    public static PairedPeer PairedBranch05(bool viaNat = false, DialDirections directions = DialDirections.Both) => new(
        new PeerDevice(new DeviceId(Guid.Parse("5e0b05a1-0000-4000-8000-000000000005")), "Branch-05", "branch05.example.lan",
            "10.50.0.9", null, Fingerprint.FromHex("2B9044AF1C7D" + new string('0', 52)), "1.0.0", 1, TestTimes.Start, "a.lee",
            directions, viaNat, null, null, null),
        viaNat);

    public PairingCode CodeFor(string digits) =>
        new(digits, _time.GetUtcNow() + TimeSpan.FromMinutes(10), Address, ControlPort);

    /// <summary>Sets the state and raises the event on the calling thread.</summary>
    public void SetWindow(PairingWindowState state)
    {
        Volatile.Write(ref _window, state);
        WindowChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task SetWindowFromEngineThreadAsync(PairingWindowState state) => Task.Run(() => SetWindow(state));

    public Task<PairingCode> OpenWindowAsync(CancellationToken ct)
    {
        OpenCalls++;
        var code = CodeFor(Codes[Math.Min(_codesHandedOut++, Codes.Count - 1)]);
        SetWindow(new PairingWindowState.Waiting(code));
        return Task.FromResult(code);
    }

    public Task CloseWindowAsync(CancellationToken ct)
    {
        CloseCalls++;
        SetWindow(new PairingWindowState.Off());
        return Task.CompletedTask;
    }

    public Task<PairingOutcome> PairAsync(string address, string code, CancellationToken ct)
    {
        PairCalls.Add((address, code));
        return PairHandler(address, code, ct);
    }
}
