using System.Windows;
using System.Windows.Threading;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Support.Wpf;

/// <summary>
/// ONE long-lived STA thread with its own Dispatcher for the whole test assembly (G6). Every WPF object a test
/// creates lives here; tests that use it join <c>[Collection(WpfCollection.Name)]</c>. Never Show() a window.
/// </summary>
internal static class WpfThread
{
    private static readonly Lazy<Dispatcher> s_dispatcher = new(StartDispatcher, LazyThreadSafetyMode.ExecutionAndPublication);

    public static Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return s_dispatcher.Value.InvokeAsync(action).Task;
    }

    public static Task<T> InvokeAsync<T>(Func<T> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return s_dispatcher.Value.InvokeAsync(func).Task;
    }

    /// <summary>
    /// Creates the single <see cref="Application"/> (on this thread) if needed and merges each dictionary once.
    /// Use component URIs with the assembly name, e.g. <c>/NetworkTester;component/Theme/Tokens.xaml</c> (G7).
    /// </summary>
    public static void EnsureApplicationResources(params string[] componentUris)
    {
        ArgumentNullException.ThrowIfNull(componentUris);
        s_dispatcher.Value.Invoke(() =>
        {
            var application = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var merged = application.Resources.MergedDictionaries;
            foreach (var uri in componentUris)
            {
                if (!merged.Any(dictionary => dictionary.Source?.OriginalString == uri))
                {
                    merged.Add(new ResourceDictionary { Source = new Uri(uri, UriKind.Relative) });
                }
            }
        });
    }

    private static Dispatcher StartDispatcher()
    {
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        var thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "WPF tests",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!ready.Wait(AsyncAssert.DefaultTimeout))
        {
            throw new InvalidOperationException("The WPF test thread did not start.");
        }

        return dispatcher!;
    }
}
