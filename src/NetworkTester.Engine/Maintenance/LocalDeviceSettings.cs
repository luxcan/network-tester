using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using Microsoft.Extensions.Options;
using NetworkTester.Domain.Validation;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// Settings › This device, Limits and the time server (PRP 20): Load reads what the engine runs with; Save validates,
/// bind-checks the ports that change (G9: a port the Responder holds now is not checked against itself), writes each
/// changed Settings key, writes one <c>LimitsChanged</c> Activity row per changed limit and one <c>SettingsChanged</c>
/// row for the rest, then applies everything without a restart through <see cref="IEngineHost.ApplySettingsAsync"/>
/// (which also updates the local device row, so Hello carries the new name). A rebind that fails after the save turns
/// into the same port message with a fresh suggestion; the saved value stays (G8).
/// </summary>
public sealed class LocalDeviceSettings : ILocalDeviceSettings, IDisposable
{
    private readonly ISettingsStore _settings;
    private readonly IDeviceStore _devices;
    private readonly ILocalSystemInfo _system;
    private readonly IEngineHost _engine;
    private readonly IActivityLog _activity;
    private readonly PortAvailability _ports;
    private readonly IOptionsMonitor<EngineOptions> _options;
    private readonly IAppPaths _paths;
    private readonly TimeProvider _time;
    private readonly Func<string?> _domainName;
    private readonly SemaphoreSlim _saving = new(1, 1);

    internal LocalDeviceSettings(
        ISettingsStore settings,
        IDeviceStore devices,
        ILocalSystemInfo system,
        IEngineHost engine,
        IActivityLog activity,
        PortAvailability ports,
        IOptionsMonitor<EngineOptions> options,
        IAppPaths paths,
        TimeProvider time,
        Func<string?> domainName)
    {
        _settings = settings;
        _devices = devices;
        _system = system;
        _engine = engine;
        _activity = activity;
        _ports = ports;
        _options = options;
        _paths = paths;
        _time = time;
        _domainName = domainName;
    }

    /// <summary>This PC's DNS domain ("example.lan"), empty when it has none (BCL, cross-platform).</summary>
    internal static string? SystemDomainName()
    {
        try
        {
            return IPGlobalProperties.GetIPGlobalProperties().DomainName;
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    public async Task<LocalDeviceEdit> LoadAsync(CancellationToken ct)
    {
        var current = await CurrentAsync(ct).ConfigureAwait(false);
        var (durationValue, durationUnit) = LocalDeviceValidator.DurationText(current.Limits.MaxDurationPerDirection);
        return new LocalDeviceEdit(
            current.Name,
            current.AdvertisedAddress,
            current.InterfaceAddress,
            Text(current.ControlPort),
            Text(current.DataPort),
            current.Limits.MaxThroughputMbps is { } mbps ? Text(mbps) : string.Empty,
            durationValue,
            durationUnit,
            Text(current.Limits.MaxStreams),
            Text(current.Limits.MaxHeavyTestsPerHour),
            current.TimeServer ?? string.Empty);
    }

    public void Dispose() => _saving.Dispose();

    public IReadOnlyList<LocalAddress> Interfaces() => _system.LocalIPv4Addresses();

    public IReadOnlyList<string> AddressSuggestions()
    {
        var suggestions = new List<string>();
        if (Fqdn() is { } fqdn)
        {
            suggestions.Add(fqdn);
        }

        suggestions.AddRange(Interfaces().Select(i => i.Address.ToString()));
        return [.. suggestions.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    public IReadOnlyList<ValidationMessage> Validate(LocalDeviceEdit edit) => LocalDeviceValidator.Validate(edit, Interfaces());

    public string? AddressHint(LocalDeviceEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        return LocalDeviceValidator.IsIPv4(edit.AdvertisedAddress) && Fqdn() is { } fqdn ? LocalDeviceValidator.FqdnHint(fqdn) : null;
    }

    public IReadOnlyList<ValidationMessage> ResponderErrors()
    {
        var options = _options.CurrentValue;
        var bound = new SavedValues(string.Empty, string.Empty, options.InterfaceAddress, options.ControlPort, options.DataPort, options.Limits, null);
        return AfterApply(_engine.Responder, bound).Errors;
    }

    public async Task<SaveOutcome> SaveAsync(LocalDeviceEdit edit, string savedBy, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentException.ThrowIfNullOrWhiteSpace(savedBy);
        var errors = Validate(edit);
        if (errors.Count > 0)
        {
            return new SaveOutcome(false, errors, null, null, [], _engine.Responder);
        }

        await _saving.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var before = await CurrentAsync(ct).ConfigureAwait(false);
            var after = Typed(edit, before);
            var check = CheckPorts(before, after);
            if (check.Errors.Count > 0)
            {
                return new SaveOutcome(false, check.Errors, check.SuggestedControl, check.SuggestedData, [], _engine.Responder);
            }

            await StoreAsync(before, after, ct).ConfigureAwait(false);
            var lines = await LogAsync(before, after, savedBy, ct).ConfigureAwait(false);
            await _engine.ApplySettingsAsync(ct).ConfigureAwait(false);
            var status = _engine.Responder;
            var applied = AfterApply(status, after);
            return new SaveOutcome(true, applied.Errors, applied.SuggestedControl, applied.SuggestedData, lines, status);
        }
        finally
        {
            _saving.Release();
        }
    }

    public async Task<PortsSheet> PortsSheetAsync(CancellationToken ct)
    {
        var current = await CurrentAsync(ct).ConfigureAwait(false);
        var peers = await _devices.ListPeersAsync(includeRevoked: false, ct).ConfigureAwait(false);
        return PortsSheetBuilder.Build(current.Name, current.AdvertisedAddress, _paths.ExecutablePath, current.ControlPort, current.DataPort, peers);
    }

    /// <summary>The bind check of one port, worded for its field (in use / excluded range with a suggestion, or the interface is gone).</summary>
    private static ValidationMessage? Message(PortCheck check, string field, int port, int? suggested, string? interfaceAddress) => check switch
    {
        PortCheck.PortInUse => new(field, LocalDeviceValidator.InUseMessage(port, suggested)),
        PortCheck.ExcludedRange => new(field, LocalDeviceValidator.ReservedMessage(port, suggested)),
        PortCheck.AddressUnavailable => new(nameof(LocalDeviceEdit.InterfaceAddress), LocalDeviceValidator.InterfaceGoneMessage(interfaceAddress ?? IPAddress.Any.ToString())),
        _ => null,
    };

    private static SavedValues Typed(LocalDeviceEdit edit, SavedValues before)
    {
        LocalDeviceValidator.TryThroughput(edit.MaxThroughputText, out var mbps);
        var limits = before.Limits with
        {
            MaxThroughputMbps = mbps,
            MaxDurationPerDirection = LocalDeviceValidator.Duration(edit.MaxDurationValueText, edit.MaxDurationUnit)!.Value,
            MaxStreams = LocalDeviceValidator.WholeNumber(edit.MaxStreamsText)!.Value,
            MaxHeavyTestsPerHour = LocalDeviceValidator.WholeNumber(edit.HeavyTestsPerHourText)!.Value,
        };
        var server = edit.TimeServerOverrideText.Trim();
        return new SavedValues(
            edit.DeviceName.Trim(),
            edit.AdvertisedAddress.Trim(),
            edit.InterfaceAddress,
            LocalDeviceValidator.Port(edit.ControlPortText)!.Value,
            LocalDeviceValidator.Port(edit.DataPortText)!.Value,
            limits,
            server.Length == 0 ? null : server);
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static PortResult AfterApply(ResponderStatus status, SavedValues after)
    {
        if (status.IsListening || status.Failure is not { } failure || status.FailedPort is not { } port)
        {
            return PortResult.None;
        }

        var check = failure switch
        {
            ResponderFailure.ExcludedRange => PortCheck.ExcludedRange,
            ResponderFailure.AddressUnavailable => PortCheck.AddressUnavailable,
            _ => PortCheck.PortInUse,
        };
        var isControl = port == after.ControlPort;
        var field = isControl ? nameof(LocalDeviceEdit.ControlPortText) : nameof(LocalDeviceEdit.DataPortText);
        var message = Message(check, field, port, status.SuggestedPort, after.InterfaceAddress);
        return new PortResult(
            message is null ? [] : [message],
            isControl ? status.SuggestedPort : null,
            isControl ? null : status.SuggestedPort);
    }

    /// <summary>G9: only a port that changes, or every port while the Responder holds none (or moves interface), is bind-checked.</summary>
    private PortResult CheckPorts(SavedValues before, SavedValues after)
    {
        var listening = _engine.Responder.IsListening && string.Equals(before.InterfaceAddress, after.InterfaceAddress, StringComparison.Ordinal);
        var bindTo = after.InterfaceAddress is { } text && IPAddress.TryParse(text, out var address) ? address : IPAddress.Any;
        var errors = new List<ValidationMessage>();
        int? suggestedControl = null;
        int? suggestedData = null;
        if (!(listening && after.ControlPort == before.ControlPort))
        {
            var check = _ports.Check(bindTo, after.ControlPort, alsoUdp: false);
            if (check is PortCheck.PortInUse or PortCheck.ExcludedRange)
            {
                suggestedControl = _ports.SuggestFree(bindTo, after.ControlPort, alsoUdp: false, new HashSet<int> { after.DataPort });
            }

            AddIfAny(errors, Message(check, nameof(LocalDeviceEdit.ControlPortText), after.ControlPort, suggestedControl, after.InterfaceAddress));
        }

        if (!(listening && after.DataPort == before.DataPort) && errors.All(e => e.Field != nameof(LocalDeviceEdit.InterfaceAddress)))
        {
            var check = _ports.Check(bindTo, after.DataPort, alsoUdp: true);
            if (check is PortCheck.PortInUse or PortCheck.ExcludedRange)
            {
                suggestedData = _ports.SuggestFree(bindTo, after.DataPort, alsoUdp: true, new HashSet<int> { after.ControlPort, suggestedControl ?? after.ControlPort });
            }

            AddIfAny(errors, Message(check, nameof(LocalDeviceEdit.DataPortText), after.DataPort, suggestedData, after.InterfaceAddress));
        }

        return new PortResult(errors, suggestedControl, suggestedData);
    }

    private static void AddIfAny(List<ValidationMessage> errors, ValidationMessage? message)
    {
        if (message is not null)
        {
            errors.Add(message);
        }
    }

    /// <summary>What the engine runs with now: the loaded options over the local device row and the host name.</summary>
    private async Task<SavedValues> CurrentAsync(CancellationToken ct)
    {
        var options = _options.CurrentValue;
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false);
        return new SavedValues(
            options.DeviceName ?? local?.Name ?? _system.Hostname,
            options.AdvertisedAddress ?? local?.AdvertisedAddress ?? string.Empty,
            options.InterfaceAddress,
            options.ControlPort,
            options.DataPort,
            options.Limits,
            options.TimeServerOverride);
    }

    /// <summary>Each changed key, invariant text; "" clears an optional value (the engine then reads it as unset).</summary>
    private async Task StoreAsync(SavedValues before, SavedValues after, CancellationToken ct)
    {
        var changes = new List<(string Key, string Value)>();
        void Changed(string key, string old, string value)
        {
            if (!string.Equals(old, value, StringComparison.Ordinal))
            {
                changes.Add((key, value));
            }
        }

        Changed(SettingKeys.DeviceName, before.Name, after.Name);
        Changed(SettingKeys.DeviceAdvertisedAddress, before.AdvertisedAddress, after.AdvertisedAddress);
        Changed(SettingKeys.DeviceInterfaceAddress, before.InterfaceAddress ?? string.Empty, after.InterfaceAddress ?? string.Empty);
        Changed(SettingKeys.PortsControl, Text(before.ControlPort), Text(after.ControlPort));
        Changed(SettingKeys.PortsData, Text(before.DataPort), Text(after.DataPort));
        Changed(SettingKeys.LimitsMaxThroughputMbps, Mbps(before), Mbps(after));
        Changed(
            SettingKeys.LimitsMaxDurationPerDirectionSeconds,
            Text((int)before.Limits.MaxDurationPerDirection.TotalSeconds),
            Text((int)after.Limits.MaxDurationPerDirection.TotalSeconds));
        Changed(SettingKeys.LimitsMaxStreams, Text(before.Limits.MaxStreams), Text(after.Limits.MaxStreams));
        Changed(SettingKeys.LimitsMaxHeavyTestsPerHour, Text(before.Limits.MaxHeavyTestsPerHour), Text(after.Limits.MaxHeavyTestsPerHour));
        Changed(SettingKeys.ClockTimeServerOverride, before.TimeServer ?? string.Empty, after.TimeServer ?? string.Empty);
        foreach (var (key, value) in changes)
        {
            await _settings.SetAsync(key, value, ct).ConfigureAwait(false);
        }

        static string Mbps(SavedValues values) => values.Limits.MaxThroughputMbps is { } mbps ? Text(mbps) : string.Empty;
    }

    private async Task<IReadOnlyList<string>> LogAsync(SavedValues before, SavedValues after, string savedBy, CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        var limitLines = SettingsActivityText.LimitLines(before.Limits, after.Limits);
        foreach (var line in limitLines)
        {
            await _activity.AppendAsync(SettingsActivityText.LimitsChanged(after.Name, savedBy, line, now), ct).ConfigureAwait(false);
        }

        var deviceLines = SettingsActivityText.DeviceLines(before, after);
        if (deviceLines.Count > 0)
        {
            await _activity.AppendAsync(SettingsActivityText.SettingsChanged(after.Name, savedBy, deviceLines, now), ct).ConfigureAwait(false);
        }

        return [.. deviceLines, .. limitLines];
    }

    /// <summary>"hq-pc01.example.lan": this PC's name in lower case with its domain; null when there is no domain.</summary>
    private string? Fqdn()
    {
        var domain = _domainName()?.Trim().TrimStart('.');
        if (string.IsNullOrEmpty(domain))
        {
            return null;
        }

        var host = _system.Hostname.Trim().ToLowerInvariant();
        return host.Contains('.', StringComparison.Ordinal) ? host : host + "." + domain.ToLowerInvariant();
    }

    private sealed record PortResult(IReadOnlyList<ValidationMessage> Errors, int? SuggestedControl, int? SuggestedData)
    {
        public static PortResult None { get; } = new([], null, null);
    }
}
