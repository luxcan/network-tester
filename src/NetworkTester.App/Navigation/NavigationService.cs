using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Shell;

namespace NetworkTester.App.Navigation;

/// <summary>
/// Resolves <c>GetKeyedService&lt;ViewModelBase&gt;(target.GetType())</c>: tab screens are singletons (state kept), detail
/// screens transient, modals transient and shown through <see cref="IDialogService"/> without changing the screen.
/// </summary>
public sealed partial class NavigationService : INavigationService
{
    private readonly IServiceProvider _services;
    private readonly IDialogService _dialogs;
    private readonly ILogger<NavigationService> _logger;

    public NavigationService(IServiceProvider services, IDialogService dialogs, ILogger<NavigationService> logger)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(logger);
        _services = services;
        _dialogs = dialogs;
        _logger = logger;
    }

    public event EventHandler? Navigated;

    public NavTarget? Current { get; private set; }

    public ViewModelBase? CurrentScreen { get; private set; }

    public async Task NavigateAsync(NavTarget target, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        var viewModel = _services.GetKeyedService<ViewModelBase>(target.GetType());
        switch (viewModel)
        {
            case null:
                LogUnregisteredTarget(_logger, target.GetType().Name);
                return;
            case ModalViewModel modal:
                await modal.LoadAsync(target, ct).ConfigureAwait(true);
                await _dialogs.ShowAsync(modal, ct).ConfigureAwait(true);
                return;
        }

        var previous = CurrentScreen;
        if (previous is not null && !ReferenceEquals(previous, viewModel))
        {
            previous.Unload();
        }

        await viewModel.LoadAsync(target, ct).ConfigureAwait(true);
        Current = target;
        CurrentScreen = viewModel;
        Navigated?.Invoke(this, EventArgs.Empty);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No screen is registered for navigation target {Target}; staying where we are")]
    private static partial void LogUnregisteredTarget(ILogger logger, string target);
}
