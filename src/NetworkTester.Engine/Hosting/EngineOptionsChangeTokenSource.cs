using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace NetworkTester.Engine.Hosting;

/// <summary>Fires when <see cref="EngineSettingsCache"/> reloads, so <c>IOptionsMonitor&lt;EngineOptions&gt;</c> rebuilds without a restart.</summary>
internal sealed class EngineOptionsChangeTokenSource : IOptionsChangeTokenSource<EngineOptions>, IDisposable
{
    private readonly Lock _lock = new();
    private CancellationTokenSource _current = new();

    public string? Name => Options.DefaultName;

    public IChangeToken GetChangeToken()
    {
        lock (_lock)
        {
            return new CancellationChangeToken(_current.Token);
        }
    }

    public void Signal()
    {
        CancellationTokenSource previous;
        lock (_lock)
        {
            previous = _current;
            _current = new CancellationTokenSource();
        }

        previous.Cancel();
        previous.Dispose();
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _current.Dispose();
        }
    }
}
