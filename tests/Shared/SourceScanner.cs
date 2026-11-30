using System.Text.RegularExpressions;

namespace NetworkTester.Tests.Shared;

/// <summary>
/// Text scanner over the shipping C# sources (PRP 22). A small lexer separates code from comments and string
/// literals, so a rule can look at code only, at code plus strings, or at the string literals themselves.
/// Paths are repository-relative with '/' separators. Every lookup of a project fails loudly when the project
/// folder or its .csproj is missing, so a moved folder can never make a scan pass by finding nothing (G10).
/// </summary>
internal static partial class SourceScanner
{
    private const string SourceFolder = "src";

    public static string ProjectDirectory(string project)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);
        var directory = Path.Combine(RepositoryRootLocator.Path, SourceFolder, project);
        if (!File.Exists(Path.Combine(directory, project + ".csproj")))
        {
            throw new DirectoryNotFoundException($"Shipping project not found: {SourceFolder}/{project}/{project}.csproj");
        }

        return directory;
    }

    public static IReadOnlyList<string> Files(string project, string? namespacePrefix = null)
    {
        var files = EnumerateProject(ProjectDirectory(project), "*.cs");
        if (namespacePrefix is null)
        {
            return files;
        }

        return [.. files.Where(file => IsInNamespace(ReadSource(file), namespacePrefix))];
    }

    /// <summary>True when the source declares (in code, not a comment) a namespace equal to or under the prefix.</summary>
    public static bool IsInNamespace(string source, string namespacePrefix)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(namespacePrefix);
        return NamespaceDeclaration().Matches(Lex(source).Code)
            .Select(match => match.Groups[1].Value)
            .Any(name => name == namespacePrefix || name.StartsWith(namespacePrefix + ".", StringComparison.Ordinal));
    }

    /// <summary>Every file matching <paramref name="searchPattern"/> in every project under <c>src/</c>.</summary>
    public static IReadOnlyList<string> AllShippingFiles(string searchPattern = "*.cs")
    {
        var projects = Directory.GetDirectories(Path.Combine(RepositoryRootLocator.Path, SourceFolder))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (projects.Count == 0)
        {
            throw new DirectoryNotFoundException("No project under " + SourceFolder);
        }

        return [.. projects.SelectMany(project => EnumerateProject(ProjectDirectory(project!), searchPattern))];
    }

    public static IReadOnlyList<SourceMatch> Find(IEnumerable<string> files, Regex pattern, bool skipRs0030Regions = false) =>
        [.. Each(files).SelectMany(file => FindInText(file.Path, file.Source, pattern, skipRs0030Regions))];

    public static IReadOnlyList<SourceMatch> FindInText(
        string relativePath, string source, Regex pattern, bool skipRs0030Regions = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(pattern);
        var lexed = Lex(source);
        var exempt = skipRs0030Regions ? Rs0030RegionLines(source) : [];
        return [.. Matches(relativePath, source, lexed.Code, pattern, 0, lexed.Code.Length)
            .Where(match => !exempt.Contains(match.Line))];
    }

    /// <summary>Comments stripped, string literals kept. Non-C# files are scanned as they are.</summary>
    public static IReadOnlyList<SourceMatch> FindIncludingStrings(IEnumerable<string> files, Regex pattern) =>
        [.. Each(files).SelectMany(file => FindIncludingStringsInText(file.Path, file.Source, pattern))];

    public static IReadOnlyList<SourceMatch> FindIncludingStringsInText(string relativePath, string source, Regex pattern)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(pattern);
        var text = relativePath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? Lex(source).CodeAndStrings : source;
        return Matches(relativePath, source, text, pattern, 0, text.Length);
    }

    /// <summary>Every string literal; <see cref="SourceMatch.Text"/> is the literal's raw content between its quotes.</summary>
    public static IReadOnlyList<SourceMatch> StringLiterals(IEnumerable<string> files) =>
        [.. Each(files).SelectMany(file => StringLiteralsInText(file.Path, file.Source))];

    public static IReadOnlyList<SourceMatch> StringLiteralsInText(string relativePath, string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var lines = LineStarts(source);
        return [.. Lex(source).Literals.Select(literal => new SourceMatch(
            relativePath, LineOf(lines, literal.Start), source[literal.Start..literal.End]))];
    }

    /// <summary>
    /// Matches of <paramref name="pattern"/> (code only) inside the bodies of methods whose name matches
    /// <paramref name="methodName"/> (a pattern for the bare identifier, e.g. <c>\w*(SendLoop|ReceiveLoop)</c>).
    /// </summary>
    public static IReadOnlyList<SourceMatch> FindInMethods(IEnumerable<string> files, Regex methodName, Regex pattern) =>
        [.. Each(files).SelectMany(file => FindInMethodsInText(file.Path, file.Source, methodName, pattern))];

    public static IReadOnlyList<SourceMatch> FindInMethodsInText(
        string relativePath, string source, Regex methodName, Regex pattern)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(methodName);
        ArgumentNullException.ThrowIfNull(pattern);
        var code = Lex(source).Code;
        var declaration = new Regex(@"\b(?:" + methodName + @")\s*\(", RegexOptions.CultureInvariant);
        var found = new List<SourceMatch>();
        foreach (Match name in declaration.Matches(code))
        {
            var body = MethodBody(code, name.Index + name.Length - 1);
            if (body is { } range)
            {
                found.AddRange(Matches(relativePath, source, code, pattern, range.Start, range.End));
            }
        }

        return found;
    }

    /// <summary>Every call <c>.Name(…)</c> (code only) with its top-level argument expressions, trimmed.</summary>
    public static IReadOnlyList<(SourceMatch Match, IReadOnlyList<string> Arguments)> Calls(IEnumerable<string> files, string methodName) =>
        [.. Each(files).SelectMany(file => CallsInText(file.Path, file.Source, methodName))];

    public static IReadOnlyList<(SourceMatch Match, IReadOnlyList<string> Arguments)> CallsInText(
        string relativePath, string source, string methodName)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(methodName);
        var code = Lex(source).Code;
        var lines = LineStarts(source);
        var call = new Regex(@"\.\s*" + Regex.Escape(methodName) + @"\s*\(", RegexOptions.CultureInvariant);
        var found = new List<(SourceMatch, IReadOnlyList<string>)>();
        foreach (Match match in call.Matches(code))
        {
            var open = match.Index + match.Length - 1;
            var close = MatchingClose(code, open, '(', ')');
            var line = LineOf(lines, match.Index);
            found.Add((new SourceMatch(relativePath, line, LineText(source, lines, line)),
                close < 0 ? [] : TopLevelArguments(code[(open + 1)..close])));
        }

        return found;
    }

    private static List<string> TopLevelArguments(string arguments)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < arguments.Length; i++)
        {
            switch (arguments[i])
            {
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' or ']' or '}':
                    depth--;
                    break;
                case ',' when depth == 0:
                    parts.Add(arguments[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        var last = arguments[start..].Trim();
        if (last.Length > 0 || parts.Count > 0)
        {
            parts.Add(last);
        }

        return parts;
    }

    private static IReadOnlyList<string> EnumerateProject(string projectDirectory, string searchPattern) =>
        [.. Directory.EnumerateFiles(projectDirectory, searchPattern, SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(Path.GetRelativePath(projectDirectory, path)))
            .Select(path => Path.GetRelativePath(RepositoryRootLocator.Path, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)];

    private static bool IsBuildOutput(string pathInProject)
    {
        var first = pathInProject.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        return first.Equals("bin", StringComparison.OrdinalIgnoreCase) || first.Equals("obj", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<(string Path, string Source)> Each(IEnumerable<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return files.Select(file => (file, ReadSource(file)));
    }

    private static string ReadSource(string relativePath) =>
        File.ReadAllText(Path.Combine(RepositoryRootLocator.Path, relativePath));

    private static List<SourceMatch> Matches(
        string relativePath, string source, string scanned, Regex pattern, int start, int end)
    {
        var lines = LineStarts(source);
        var found = new List<SourceMatch>();
        for (var match = pattern.Match(scanned, start); match.Success && match.Index < end; match = match.NextMatch())
        {
            var line = LineOf(lines, match.Index);
            found.Add(new SourceMatch(relativePath, line, LineText(source, lines, line)));
            if (match.Length == 0)
            {
                break;
            }
        }

        return found;
    }

    private static HashSet<int> Rs0030RegionLines(string source)
    {
        var exempt = new HashSet<int>();
        var inside = false;
        var lines = source.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (PragmaDisableRs0030().IsMatch(lines[i]))
            {
                inside = true;
            }

            if (inside)
            {
                exempt.Add(i + 1);
            }

            if (PragmaRestoreRs0030().IsMatch(lines[i]))
            {
                inside = false;
            }
        }

        return exempt;
    }

    private static (int Start, int End)? MethodBody(string code, int openParen)
    {
        var close = MatchingClose(code, openParen, '(', ')');
        if (close < 0)
        {
            return null;
        }

        var next = close + 1;
        while (next < code.Length && char.IsWhiteSpace(code[next]))
        {
            next++;
        }

        if (next < code.Length && code[next] == '{')
        {
            var end = MatchingClose(code, next, '{', '}');
            return end < 0 ? null : (next, end + 1);
        }

        if (next + 1 < code.Length && code[next] == '=' && code[next + 1] == '>')
        {
            var end = code.IndexOf(';', next);
            return end < 0 ? null : (next, end + 1);
        }

        return null;
    }

    private static int MatchingClose(string code, int open, char opening, char closing)
    {
        var depth = 0;
        for (var i = open; i < code.Length; i++)
        {
            if (code[i] == opening)
            {
                depth++;
            }
            else if (code[i] == closing && --depth == 0)
            {
                return i;
            }
        }

        return -1;
    }

    private static int[] LineStarts(string source)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < source.Length; i++)
        {
            if (source[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }

        return [.. starts];
    }

    private static int LineOf(int[] lineStarts, int offset)
    {
        var index = Array.BinarySearch(lineStarts, offset);
        return (index >= 0 ? index : ~index - 1) + 1;
    }

    private static string LineText(string source, int[] lineStarts, int line)
    {
        var start = lineStarts[line - 1];
        var end = line < lineStarts.Length ? lineStarts[line] : source.Length;
        return source[start..end].Trim();
    }

    // ---------- lexer ----------

    private static LexedSource Lex(string source)
    {
        var code = source.ToCharArray();
        var codeAndStrings = source.ToCharArray();
        var literals = new List<(int Start, int End)>();
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            var next = i + 1 < source.Length ? source[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                var end = source.IndexOf('\n', i);
                end = end < 0 ? source.Length : end;
                Blank(code, i, end);
                Blank(codeAndStrings, i, end);
                i = end;
            }
            else if (c == '/' && next == '*')
            {
                var end = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? source.Length : end + 2;
                Blank(code, i, end);
                Blank(codeAndStrings, i, end);
                i = end;
            }
            else if (c == '\'')
            {
                var end = SkipCharLiteral(source, i);
                Blank(code, i, end);
                i = end;
            }
            else if (TryReadString(source, i, out var literal))
            {
                Blank(code, i, literal.End);
                literals.Add((literal.ContentStart, literal.ContentEnd));
                RestoreInterpolationHoles(source, code, literals, literal);
                i = literal.End;
            }
            else
            {
                i++;
            }
        }

        return new LexedSource(new string(code), new string(codeAndStrings), literals);
    }

    // The code inside an interpolation hole ({...} in $"...") is real code: put it back into Code, lexed on its own so
    // strings and comments nested in the hole are still blanked (G10: a scan must not miss $"{Thread.Sleep(1)}").
    private static void RestoreInterpolationHoles(string source, char[] code, List<(int Start, int End)> literals, StringLiteral literal)
    {
        foreach (var (start, end) in literal.Holes ?? [])
        {
            var hole = Lex(source[start..end]);
            hole.Code.CopyTo(0, code, start, hole.Code.Length);
            literals.AddRange(hole.Literals.Select(nested => (nested.Start + start, nested.End + start)));
        }
    }

    private static void Blank(char[] text, int start, int end)
    {
        for (var i = start; i < end && i < text.Length; i++)
        {
            if (text[i] is not ('\r' or '\n'))
            {
                text[i] = ' ';
            }
        }
    }

    private static int SkipCharLiteral(string s, int start)
    {
        for (var k = start + 1; k < s.Length; k++)
        {
            switch (s[k])
            {
                case '\\':
                    k++;
                    break;
                case '\'':
                    return k + 1;
                case '\n':
                    return k;
            }
        }

        return s.Length;
    }

    private static bool TryReadString(string s, int start, out StringLiteral literal)
    {
        literal = default;
        var j = start;
        var interpolated = false;
        var verbatim = false;
        while (j < s.Length && (s[j] == '$' || s[j] == '@'))
        {
            interpolated |= s[j] == '$';
            verbatim |= s[j] == '@';
            j++;
        }

        if (j >= s.Length || s[j] != '"')
        {
            return false;
        }

        var quotes = 0;
        while (j + quotes < s.Length && s[j + quotes] == '"')
        {
            quotes++;
        }

        if (!verbatim && quotes >= 3)
        {
            var close = s.IndexOf(new string('"', quotes), j + quotes, StringComparison.Ordinal);
            var end = close < 0 ? s.Length : close + quotes;
            literal = new StringLiteral(j + quotes, close < 0 ? s.Length : close, end, null);
            return true;
        }

        var holes = interpolated ? new List<(int Start, int End)>() : null;
        var k = j + 1;
        while (k < s.Length)
        {
            var c = s[k];
            if (verbatim && c == '"' && k + 1 < s.Length && s[k + 1] == '"')
            {
                k += 2;
            }
            else if (c == '"')
            {
                literal = new StringLiteral(j + 1, k, k + 1, holes);
                return true;
            }
            else if (!verbatim && c == '\\')
            {
                k += 2;
            }
            else if (!verbatim && c == '\n')
            {
                break;
            }
            else if (interpolated && c == '{' && k + 1 < s.Length && s[k + 1] == '{')
            {
                k += 2;
            }
            else if (interpolated && c == '{')
            {
                var close = SkipInterpolationHole(s, k);
                holes!.Add((k + 1, s[close - 1] == '}' ? close - 1 : close));
                k = close;
            }
            else
            {
                k++;
            }
        }

        literal = new StringLiteral(j + 1, Math.Min(k, s.Length), Math.Min(k, s.Length), holes);
        return true;
    }

    private static int SkipInterpolationHole(string s, int open)
    {
        var depth = 0;
        var k = open;
        while (k < s.Length)
        {
            if (s[k] == '\'')
            {
                k = SkipCharLiteral(s, k);
                continue;
            }

            if (s[k] != '{' && s[k] != '}' && TryReadString(s, k, out var nested))
            {
                k = nested.End;
                continue;
            }

            if (s[k] == '{')
            {
                depth++;
            }
            else if (s[k] == '}' && --depth == 0)
            {
                return k + 1;
            }

            k++;
        }

        return s.Length;
    }

    [GeneratedRegex(@"^\s*namespace\s+([A-Za-z_][\w.]*)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex NamespaceDeclaration();

    [GeneratedRegex(@"^\s*#pragma\s+warning\s+disable\s+[^\r\n]*\bRS0030\b", RegexOptions.CultureInvariant)]
    private static partial Regex PragmaDisableRs0030();

    [GeneratedRegex(@"^\s*#pragma\s+warning\s+restore\s+[^\r\n]*\bRS0030\b", RegexOptions.CultureInvariant)]
    private static partial Regex PragmaRestoreRs0030();

    private sealed record LexedSource(string Code, string CodeAndStrings, IReadOnlyList<(int Start, int End)> Literals);

    // Holes: the code ranges inside {...} of a regular or verbatim interpolated string (raw strings are not split).
    private readonly record struct StringLiteral(int ContentStart, int ContentEnd, int End, IReadOnlyList<(int Start, int End)>? Holes);
}
