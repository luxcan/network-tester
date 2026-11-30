using System.Globalization;
using System.Net;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Validation;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Maintenance;
using NetworkTester.Engine.Platform;

namespace NetworkTester.App.Tests.Support;

/// <summary>
/// An <see cref="ILocalDeviceSettings"/> with the Settings mockup's values. Its one rule (ports 1024–65535) stands in for
/// the engine's validator, whose wording Engine.Tests covers; a test replaces <see cref="Rules"/> or <see cref="OnSave"/>.
/// </summary>
internal sealed class FakeLocalDeviceSettings : ILocalDeviceSettings
{
    public const string PortMessage = "Enter a port from 1024 to 65535.";

    public static LocalDeviceEdit Mockup { get; } = new(
        "HQ", "hq.example.lan", null, "47200", "47201", string.Empty, "1", DurationUnit.Hours, "4", "6", string.Empty);

    public LocalDeviceEdit Saved { get; set; } = Mockup;

    public List<LocalAddress> Addresses { get; } = [new("Ethernet", IPAddress.Parse("10.1.2.3"))];

    public List<string> Suggestions { get; } = ["hq-pc01.example.lan", "10.1.2.3"];

    public string? Hint { get; set; }

    public List<ValidationMessage> ResponderProblems { get; } = [];

    public Func<LocalDeviceEdit, IReadOnlyList<ValidationMessage>> Rules { get; set; } = PortRule;

    /// <summary>The answer to a save; null = saved without messages (and <see cref="Saved"/> becomes the edit).</summary>
    public Func<LocalDeviceEdit, SaveOutcome>? OnSave { get; set; }

    public List<(LocalDeviceEdit Edit, string SavedBy)> Saves { get; } = [];

    public PortsSheet Sheet { get; set; } = new("Network Tester on HQ (hq.example.lan)",
        [
            new("Program", @"C:\Tools\NetworkTester\NetworkTester.exe", string.Empty),
            new("Inbound TCP", "47200", "control channel (TLS)"),
            new("Inbound TCP", "47201", "data (connect time, throughput)"),
            new("Inbound UDP", "47201", "data (latency probes, Find MTU)"),
            new("From", "the other Network Tester devices: Branch-02 (10.20.0.5)", string.Empty),
            new("Outbound", "nothing to open: a device that only starts tests needs no inbound rule.", string.Empty),
        ],
        "Network Tester on HQ (hq.example.lan)\r\n");

    public Task<LocalDeviceEdit> LoadAsync(CancellationToken ct) => Task.FromResult(Saved);

    public IReadOnlyList<LocalAddress> Interfaces() => Addresses;

    public IReadOnlyList<string> AddressSuggestions() => Suggestions;

    public IReadOnlyList<ValidationMessage> Validate(LocalDeviceEdit edit) => Rules(edit);

    public string? AddressHint(LocalDeviceEdit edit) => Hint;

    public IReadOnlyList<ValidationMessage> ResponderErrors() => ResponderProblems;

    public Task<SaveOutcome> SaveAsync(LocalDeviceEdit edit, string savedBy, CancellationToken ct)
    {
        Saves.Add((edit, savedBy));
        var outcome = OnSave?.Invoke(edit) ?? new SaveOutcome(true, [], null, null, [], ResponderStatus.NotStarted);
        if (outcome.Saved)
        {
            Saved = edit;
        }

        return Task.FromResult(outcome);
    }

    public Task<PortsSheet> PortsSheetAsync(CancellationToken ct) => Task.FromResult(Sheet);

    private static IReadOnlyList<ValidationMessage> PortRule(LocalDeviceEdit edit)
    {
        var errors = new List<ValidationMessage>();
        if (!IsPort(edit.ControlPortText))
        {
            errors.Add(new(nameof(LocalDeviceEdit.ControlPortText), PortMessage));
        }

        if (!IsPort(edit.DataPortText))
        {
            errors.Add(new(nameof(LocalDeviceEdit.DataPortText), PortMessage));
        }

        return errors;
    }

    private static bool IsPort(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is >= 1024 and <= 65535;
}
