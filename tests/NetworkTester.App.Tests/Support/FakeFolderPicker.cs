using NetworkTester.App.Infrastructure;

namespace NetworkTester.App.Tests.Support;

/// <summary>Answers the folder dialog with <see cref="Answer"/> (null = Cancel) and records where each dialog opened.</summary>
internal sealed class FakeFolderPicker : IFolderPicker
{
    public string? Answer { get; set; }

    public List<string?> OpenedAt { get; } = [];

    public string? PickFolder(string? initialFolder)
    {
        OpenedAt.Add(initialFolder);
        return Answer;
    }
}
