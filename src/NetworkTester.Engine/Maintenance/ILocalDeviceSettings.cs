using NetworkTester.Domain.Validation;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// Settings › This device, Limits and the time server (FEATURES 2.1, 2.7.2): the saved values, the field rules, and the
/// save (port bind checks, the Settings table, one Activity row per changed limit, applied without a restart). Settings
/// are changed only here, on this device: no peer can change them (FEATURES 2.7.11).
/// </summary>
public interface ILocalDeviceSettings
{
    Task<LocalDeviceEdit> LoadAsync(CancellationToken ct);

    /// <summary>The interface picker's IPv4 addresses (adapters that are up).</summary>
    IReadOnlyList<LocalAddress> Interfaces();

    /// <summary>The FQDN first (this PC's name + its domain, when it has one), then the local IPv4 addresses.</summary>
    IReadOnlyList<string> AddressSuggestions();

    /// <summary>The pure field rules (no binding): every message, by field.</summary>
    IReadOnlyList<ValidationMessage> Validate(LocalDeviceEdit edit);

    /// <summary>The amber hint under the address (an IPv4 literal while a domain is known); null when none applies.</summary>
    string? AddressHint(LocalDeviceEdit edit);

    /// <summary>
    /// The field message for the Responder's current failure (a port in use or reserved, the interface gone), so Settings
    /// opens with it under the failing field (§ 8 Q9); empty while it listens. The suggestion is <c>ResponderStatus.SuggestedPort</c>.
    /// </summary>
    IReadOnlyList<ValidationMessage> ResponderErrors();

    Task<SaveOutcome> SaveAsync(LocalDeviceEdit edit, string savedBy, CancellationToken ct);

    /// <summary>"Ports to open (for IT)": this exe's path, the configured ports and the paired devices.</summary>
    Task<PortsSheet> PortsSheetAsync(CancellationToken ct);
}
