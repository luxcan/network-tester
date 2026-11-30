using NetworkTester.App.Infrastructure;

namespace NetworkTester.App.Tests.Support;

/// <summary>Records what would have reached the clipboard; <see cref="IsBusy"/> makes every copy fail like a held clipboard.</summary>
internal sealed class FakeClipboardService : IClipboardService
{
    public List<string> Texts { get; } = [];

    public List<string> SensitiveTexts { get; } = [];

    public bool IsBusy { get; set; }

    public Task<bool> SetTextAsync(string text)
    {
        Texts.Add(text);
        return Task.FromResult(!IsBusy);
    }

    public Task<bool> SetSensitiveTextAsync(string text)
    {
        SensitiveTexts.Add(text);
        return Task.FromResult(!IsBusy);
    }
}
