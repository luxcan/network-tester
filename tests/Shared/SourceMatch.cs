namespace NetworkTester.Tests.Shared;

/// <summary>One scan hit: repository-relative path ('/' separated), 1-based line, the trimmed source line.</summary>
internal sealed record SourceMatch(string RelativePath, int Line, string Text)
{
    public override string ToString() => $"{RelativePath}:{Line}: {Text}";
}
