using NetworkTester.Domain.Badges;
using NetworkTester.Engine.Maintenance;

namespace NetworkTester.App.Tests.Support;

/// <summary>An <see cref="IRemoveFromPcService"/> that records who asked and answers <see cref="Result"/>; <see cref="Gate"/> holds it open.</summary>
internal sealed class FakeRemoveFromPcService : IRemoveFromPcService
{
    public const string Final = "Nothing of Network Tester remains outside this folder. Close the app, then delete the folder.";

    public string ConfirmationText { get; } =
        "This deletes every Windows Firewall rule whose program is this NetworkTester.exe, including the ones Windows created from its own "
        + "prompt. Windows asks for administrator approval once. The data in this folder (data\\networktester.db and identity.key) is not "
        + "touched, and nothing is added.";

    public RemoveFromPcResult Result { get; set; } = new(true, false, Level.Green,
        ["Removed 2 Windows Firewall rules that pointed at this NetworkTester.exe.", Final], true);

    public TaskCompletionSource? Gate { get; set; }

    public List<string> Requests { get; } = [];

    public async Task<RemoveFromPcResult> RemoveAsync(string requestedBy, CancellationToken ct)
    {
        Requests.Add(requestedBy);
        if (Gate is { } gate)
        {
            await gate.Task.ConfigureAwait(false);
        }

        return Result;
    }
}
