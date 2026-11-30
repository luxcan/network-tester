using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Navigation;

namespace NetworkTester.App.Tests.Support;

/// <summary>A modal a test opens, completes or blocks; Cancel completes with "cancelled". Remembers the target navigation loaded it for.</summary>
internal sealed class TestModal : ModalViewModel<string>
{
    public TestModal()
        : base(NullLogger.Instance)
    {
    }

    public override string Title => "Test modal";

    public NavTarget? LastTarget { get; private set; }

    protected override string CancelResult => "cancelled";

    public override Task LoadAsync(NavTarget target, CancellationToken ct)
    {
        LastTarget = target;
        return Task.CompletedTask;
    }

    public void Complete(string result) => Close(result);
}
