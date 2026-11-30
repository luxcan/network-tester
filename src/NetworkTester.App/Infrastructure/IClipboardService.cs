namespace NetworkTester.App.Infrastructure;

/// <summary>
/// Puts text on the Windows clipboard (PRP 16 G5, G6). False when another program held the clipboard through every
/// retry; the caller shows "Could not copy: another program is using the clipboard. Try again."
/// </summary>
public interface IClipboardService
{
    /// <summary>Plain text (Copy summary, PRP 19).</summary>
    Task<bool> SetTextAsync(string text);

    /// <summary>Text kept out of Windows clipboard history and cloud clipboard sync (the pairing code).</summary>
    Task<bool> SetSensitiveTextAsync(string text);
}
