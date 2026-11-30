namespace NetworkTester.Domain.Activity;

/// <summary>Activity outcome colour: plain, grey (app closed), amber (stopped), red (refused, failed).</summary>
public enum OutcomeTone
{
    Normal,
    Muted,
    Warn,
    Error,
}
