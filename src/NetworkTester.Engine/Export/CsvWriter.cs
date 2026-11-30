using System.Globalization;
using System.Text;

namespace NetworkTester.Engine.Export;

/// <summary>
/// One CSV file (docs/export-csv.md "Common"): UTF-8 without BOM, CRLF, RFC 4180 quoting, a header row, invariant culture,
/// booleans 1/0, empty = null, no arrows (G3). Streams through a 64 KB buffer (G11): rows are written as they are made,
/// never collected. The file is created new; an existing name gets " (2)", " (3)" … (G10).
/// </summary>
internal sealed class CsvWriter : IAsyncDisposable
{
    private const int BufferBytes = 64 * 1024;
    private const int MaxNameTries = 1_000;
    private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'";
    private const string ThreeDecimals = "0.000";
    private const double NanosecondsPerMs = 1e6;

    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;
    private static readonly char[] s_needsQuotes = [',', '"', '\r', '\n'];

    private readonly StreamWriter _writer;
    private readonly Dictionary<string, int> _index;
    private readonly string?[] _row;
    private bool _completed;

    private CsvWriter(StreamWriter writer, string filePath, IReadOnlyList<string> columns)
    {
        _writer = writer;
        FilePath = filePath;
        _index = columns.Select((name, i) => (name, i)).ToDictionary(c => c.name, c => c.i, StringComparer.Ordinal);
        _row = new string?[columns.Count];
    }

    public string FilePath { get; }

    /// <summary>Data rows written so far (the header not counted).</summary>
    public long Rows { get; private set; }

    /// <summary>Creates the file in <paramref name="folder"/> (never overwriting one) and writes the header row.</summary>
    public static CsvWriter CreateNew(string folder, string fileName, IReadOnlyList<string> columns)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(columns);
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException("The folder does not exist.");
        }

        var (stream, path) = OpenNew(folder, fileName);
        var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), BufferBytes) { NewLine = "\r\n" };
        var csv = new CsvWriter(writer, path, columns);
        writer.Write(string.Join(',', columns));
        writer.Write(writer.NewLine);
        return csv;
    }

    /// <summary>Sets one cell of the row being built; an unknown column is a programming error.</summary>
    public CsvWriter Set(string column, string? value)
    {
        _row[_index.TryGetValue(column, out var i) ? i : throw new ArgumentException($"No column {column}.", nameof(column))] = value;
        return this;
    }

    /// <summary>Writes the row being built and starts an empty one.</summary>
    public void EndRow()
    {
        for (var i = 0; i < _row.Length; i++)
        {
            if (i > 0)
            {
                _writer.Write(',');
            }

            if (_row[i] is { } value)
            {
                _writer.Write(Quote(value));
            }
        }

        _writer.Write(_writer.NewLine);
        Array.Clear(_row);
        Rows++;
    }

    /// <summary>Marks the file complete; a writer disposed without it deletes its partial file.</summary>
    public void Complete() => _completed = true;

    public async ValueTask DisposeAsync()
    {
        await _writer.DisposeAsync().ConfigureAwait(false);
        if (!_completed)
        {
            File.Delete(FilePath);
        }
    }

    /// <summary>"2026-11-28T01:12:03.000000Z".</summary>
    public static string? Time(DateTimeOffset? utc) => utc?.UtcDateTime.ToString(TimestampFormat, s_invariant);

    /// <summary>Nanoseconds as milliseconds with 3 decimals.</summary>
    public static string? MsFromNs(long? ns) => ns is { } value ? (value / NanosecondsPerMs).ToString(ThreeDecimals, s_invariant) : null;

    /// <summary>Any fractional value (ms, Mbit/s, %) with 3 decimals.</summary>
    public static string? Number(double? value) =>
        value is { } v && double.IsFinite(v) ? v.ToString(ThreeDecimals, s_invariant) : null;

    public static string? Integer(long? value) => value?.ToString(s_invariant);

    public static string? Bool(bool? value) => value is { } v ? (v ? "1" : "0") : null;

    /// <summary>Free text without arrows (G3): "HQ ↔ Branch-02" → "HQ and Branch-02", "4 → 6" → "4 to 6".</summary>
    public static string? Text(string? value) =>
        value?.Replace(" ↔ ", " and ", StringComparison.Ordinal).Replace('↔', '-')
            .Replace(" → ", " to ", StringComparison.Ordinal).Replace('→', '-');

    private static string Quote(string value) =>
        value.IndexOfAny(s_needsQuotes) < 0 ? value : "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static (FileStream Stream, string Path) OpenNew(string folder, string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var n = 1; n <= MaxNameTries; n++)
        {
            var name = n == 1 ? fileName : string.Create(s_invariant, $"{stem} ({n}){extension}");
            var path = Path.Combine(folder, name);
            try
            {
                return (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1, FileOptions.SequentialScan), path);
            }
            catch (IOException) when (File.Exists(path))
            {
                // Taken: never overwrite (G10), try the next number.
            }
        }

        throw new IOException("Too many export files with the same name.");
    }
}
