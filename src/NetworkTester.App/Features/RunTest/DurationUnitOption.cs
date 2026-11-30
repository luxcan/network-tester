using NetworkTester.Domain.Profiles;

namespace NetworkTester.App.Features.RunTest;

/// <summary>One entry of a unit drop-down beside a typed duration ("minutes", "hours", TestModal.dc.html).</summary>
public sealed record DurationUnitOption(DurationUnit Unit, string Text);
