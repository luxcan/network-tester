using System.Windows;
using System.Windows.Threading;

namespace NetworkTester.Spike;

/// <summary>
/// G6: a small WPF window owned by the spike process itself (a console window belongs to the terminal host, so
/// minimising it proves nothing). Runs its own STA dispatcher thread.
/// </summary>
internal sealed class MinimisedWindow : IDisposable
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private Dispatcher? _dispatcher;
    private Window? _window;

    public MinimisedWindow()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "spike-window" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait();
    }

    public void SetState(WindowState state)
    {
        _dispatcher!.Invoke(() =>
        {
            _window!.WindowState = state;
            if (state == WindowState.Normal)
            {
                _window.Activate();
            }
        });
    }

    public WindowState State => _dispatcher!.Invoke(() => _window!.WindowState);

    public void Dispose()
    {
        _dispatcher?.Invoke(() => _window?.Close());
        _dispatcher?.InvokeShutdown();
        _thread.Join();
        _ready.Dispose();
    }

    private void Run()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _window = new Window
        {
            Title = "NetworkTester.Spike - pacing proof",
            Width = 360,
            Height = 90,
            ShowActivated = true,
            Content = new System.Windows.Controls.TextBlock
            {
                Text = "Pacing proof running. Leave this window alone.",
                Margin = new Thickness(12),
            },
        };
        _window.Show();
        _ready.Set();
        Dispatcher.Run();
    }
}
