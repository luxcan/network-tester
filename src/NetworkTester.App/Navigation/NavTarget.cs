using System.Diagnostics.CodeAnalysis;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;

namespace NetworkTester.App.Navigation;

/// <summary>
/// Where the shell can go (ui-conventions U-11). Nested records = one tightly coupled hierarchy in one file. Modal targets
/// (Edit device, Run test) are added by the PRP that owns the modal (PRP 15 § 8 Q3).
/// </summary>
[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "A closed set of targets, matched by pattern (NavTarget.Devices).")]
public abstract record NavTarget
{
    /// <summary>The tab that stays highlighted while this target is shown: Link detail and Run detail live under Devices.</summary>
    public abstract NavTarget OwningTab { get; }

    public sealed record Devices : NavTarget
    {
        public override NavTarget OwningTab => this;
    }

    public sealed record Activity : NavTarget
    {
        public override NavTarget OwningTab => this;
    }

    /// <summary><paramref name="Section"/>: a section id owned by PRP 20 ("this-device", "pairing", …); null = the top.</summary>
    public sealed record Settings(string? Section = null) : NavTarget
    {
        public override NavTarget OwningTab => new Settings();
    }

    public sealed record LinkDetail(DeviceId PeerId) : NavTarget
    {
        public override NavTarget OwningTab => new Devices();
    }

    public sealed record RunDetail(RunId RunId) : NavTarget
    {
        public override NavTarget OwningTab => new Devices();
    }

    /// <summary>
    /// The Run test modal (PRP 18 registers it; PRP 17 adds the target so the Devices rows can name it, with PRP 18's
    /// shape). Until a view model is registered, navigating to it logs a warning and nothing opens.
    /// </summary>
    public sealed record RunTest(DeviceId PeerId, ProfileKind? Profile = null, RunRequest? Again = null) : NavTarget
    {
        public override NavTarget OwningTab => new Devices();
    }

    /// <summary>The Edit &lt;name&gt; modal (PRP 17): opens over the current screen through the dialog service.</summary>
    public sealed record EditDevice(DeviceId PeerId) : NavTarget
    {
        public override NavTarget OwningTab => new Devices();
    }
}
