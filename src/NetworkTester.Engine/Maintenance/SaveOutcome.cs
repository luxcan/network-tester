using NetworkTester.Domain.Validation;
using NetworkTester.Engine.Hosting;

namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// A Settings save: <see cref="Saved"/> false = nothing was stored and <see cref="Errors"/> say why (field = the
/// <see cref="LocalDeviceEdit"/> member name). Saved with errors = the values were stored but the Responder could not
/// bind them (G8). <see cref="SuggestedControlPort"/> / <see cref="SuggestedDataPort"/> back the "Use 47202" links;
/// <see cref="ChangeLines"/> are the Activity texts ("Heavy tests per hour 4 → 6"); <see cref="Responder"/> is the
/// status after the settings were applied.
/// </summary>
public sealed record SaveOutcome(
    bool Saved,
    IReadOnlyList<ValidationMessage> Errors,
    int? SuggestedControlPort,
    int? SuggestedDataPort,
    IReadOnlyList<string> ChangeLines,
    ResponderStatus Responder);
