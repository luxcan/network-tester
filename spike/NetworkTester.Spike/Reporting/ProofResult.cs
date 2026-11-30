using System.Globalization;

namespace NetworkTester.Spike.Reporting;

/// <summary>
/// The evidence one proof produced: measured values, self-checks, notes and every file it wrote outside the
/// spike folder. <see cref="Proven"/> is null when the proof could not decide on this PC (it needs a human or a
/// second machine).
/// </summary>
internal sealed class ProofResult(string proof, string label)
{
    public string Proof { get; } = proof;

    public string Label { get; } = label;

    public string OsBuild { get; } = EnvironmentInfo.OsBuild;

    public string StartedUtc { get; } = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    public bool? Proven { get; set; }

    public string Verdict { get; set; } = string.Empty;

    public Dictionary<string, string> Measurements { get; } = [];

    public List<CheckResult> Checks { get; } = [];

    public List<string> Notes { get; } = [];

    public List<string> FilesWrittenOutside { get; } = [];

    public void Measure(string name, object value)
    {
        Measurements[name] = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    public void Measure(string name, double value, string format)
    {
        Measurements[name] = value.ToString(format, CultureInfo.InvariantCulture);
    }

    public bool Check(string name, bool passed, string detail)
    {
        Checks.Add(new CheckResult(name, passed, detail));
        Console.WriteLine(Redactor.Apply($"  {(passed ? "PASS" : "FAIL")} {name}: {detail}"));
        return passed;
    }

    public void Note(string text)
    {
        Notes.Add(text);
    }

    public void Decide(bool? proven, string verdict)
    {
        Proven = proven;
        Verdict = verdict;
    }
}
