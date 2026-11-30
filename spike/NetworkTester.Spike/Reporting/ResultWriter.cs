using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace NetworkTester.Spike.Reporting;

/// <summary>
/// Writes <c>spike-results/&lt;label&gt;-&lt;proof&gt;.json</c> beside the exe (never in a known folder) and a
/// Markdown block to stdout. Both pass through <see cref="Redactor"/> (G16).
/// </summary>
internal static class ResultWriter
{
    private static readonly JsonSerializerOptions s_json = new()
    {
        WriteIndented = true,
        NewLine = "\r\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static async Task<string> WriteAsync(ProofResult result, string outputDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        Directory.CreateDirectory(outputDirectory);
        var path = Path.Combine(outputDirectory, $"{result.Label}-{result.Proof}.json");
        var json = Redactor.Apply(JsonSerializer.Serialize(result, s_json));
        await File.WriteAllTextAsync(path, json + "\r\n", new UTF8Encoding(false), cancellationToken);
        Console.WriteLine(Redactor.Apply(ToMarkdown(result)));
        return path;
    }

    public static string ToMarkdown(ProofResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var status = result.Proven switch
        {
            true => "Proven",
            false => "Not proven",
            null => "Undecided on this PC",
        };
        var text = new StringBuilder();
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"### {result.Proof} ({result.Label}, {result.OsBuild}) - {status}");
        text.AppendLine();
        if (result.Verdict.Length > 0)
        {
            text.AppendLine(result.Verdict);
            text.AppendLine();
        }

        if (result.Measurements.Count > 0)
        {
            text.AppendLine("| Measurement | Value |");
            text.AppendLine("| --- | --- |");
            foreach (var (name, value) in result.Measurements)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"| {name} | {value.Replace("|", "\\|", StringComparison.Ordinal)} |");
            }

            text.AppendLine();
        }

        foreach (var check in result.Checks)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- {(check.Passed ? "PASS" : "FAIL")} `{check.Name}`: {check.Detail}");
        }

        foreach (var note in result.Notes)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- Note: {note}");
        }

        foreach (var file in result.FilesWrittenOutside)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- Written outside the folder: {file}");
        }

        return text.ToString();
    }
}
