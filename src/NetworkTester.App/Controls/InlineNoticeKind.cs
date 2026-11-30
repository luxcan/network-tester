namespace NetworkTester.App.Controls;

/// <summary>The inline notice looks of ui-conventions U-8.</summary>
public enum InlineNoticeKind
{
    /// <summary>Wrong code, timeout, a startup problem: #FDE7E9 fill, #F1BBBF border, #8A1C14 text.</summary>
    Error,

    /// <summary>The load box up to half of the link.</summary>
    Amber,

    /// <summary>The load box above half of the link.</summary>
    Red,

    /// <summary>Revoke, Remove from this PC: the danger panel.</summary>
    Danger,
}
