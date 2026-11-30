namespace NetworkTester.Engine.Pairing;

/// <summary>Show a code / Enter a code (FEATURES 2.1, protocol.md P-7; the Pair device modal of PRP 16 binds to it).</summary>
public interface IPairingService
{
    /// <summary>Off until Show a code is pressed (P-7.1).</summary>
    PairingWindowState Window { get; }

    /// <summary>Raised on an engine thread; view models marshal it to the UI thread.</summary>
    event EventHandler? WindowChanged;

    /// <summary>Show a code / New code: a fresh single-use 8-digit code valid 10 minutes, replacing any old one.</summary>
    Task<PairingCode> OpenWindowAsync(CancellationToken ct);

    /// <summary>Stop pairing.</summary>
    Task CloseWindowAsync(CancellationToken ct);

    /// <summary>Enter a code: pairs with the device at <paramref name="address"/>; a failure carries its P-11 text.</summary>
    Task<PairingOutcome> PairAsync(string address, string code, CancellationToken ct);
}
