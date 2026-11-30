namespace NetworkTester.Engine.Platform;

/// <summary>The verdict on the app folder; <paramref name="Text"/> is the user-facing reason, empty when Ok.</summary>
public sealed record LocationCheckResult(LocationCheckKind Kind, string Text)
{
    public static LocationCheckResult Ok { get; } = new(LocationCheckKind.Ok, string.Empty);

    public bool IsOk => Kind == LocationCheckKind.Ok;
}
