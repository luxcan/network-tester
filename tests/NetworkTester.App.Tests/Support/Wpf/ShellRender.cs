using System.Net;
using System.Windows;
using System.Windows.Media;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Shell;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Support.Wpf;

/// <summary>
/// The real main window over a <see cref="ShellHarness"/>, for off-screen render tests at 1280 x 800: the app's
/// resources, a listening Responder, the shell initialised, and lookups by x:Name across the modal's own namescope.
/// </summary>
internal static class ShellRender
{
    private static readonly string[] s_appResources =
    [
        "/NetworkTester;component/Theme/Tokens.xaml",
        "/NetworkTester;component/Theme/Typography.xaml",
        "/NetworkTester;component/Theme/Controls.xaml",
        "/NetworkTester;component/Shell/ViewTemplates.xaml",
    ];

    /// <summary>Loads the app resources, sets the Responder listening on <paramref name="endpoint"/> and initialises the shell.</summary>
    public static async Task StartAsync(ShellHarness rig, string endpoint = "10.1.2.3")
    {
        ArgumentNullException.ThrowIfNull(rig);
        WpfThread.EnsureApplicationResources(s_appResources);
        rig.Engine.SetResponder(ResponderStatus.Listening(new IPEndPoint(IPAddress.Parse(endpoint), 47200), TestTimes.Start));
        await await WpfThread.InvokeAsync(() => rig.Shell.InitializeAsync(new(LocationCheckResult.Ok, rig.Engine.Responder, null), CancellationToken.None));
    }

    public static MainWindow NewWindow(ShellHarness rig)
    {
        ArgumentNullException.ThrowIfNull(rig);
        return new(rig.Shell, new InteractiveStateTracker(new TimeProviderMonotonicClock(rig.Time)), NullLogger<MainWindow>.Instance);
    }

    /// <summary>The window itself is never shown (G8): its content moves into the renderer's host.</summary>
    public static FrameworkElement ContentOf(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        content.DataContext = window.DataContext;
        foreach (var key in window.Resources.Keys)
        {
            content.Resources[key] = window.Resources[key];
        }

        return content;
    }

    /// <summary>By x:Name anywhere in the rendered tree: a modal view's names live in its own namescope, not the window's.</summary>
    public static FrameworkElement Element(Window window, string name)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.FindName(name) is FrameworkElement direct)
        {
            return direct;
        }

        var pending = new Stack<DependencyObject>([(DependencyObject)window.FindName("Root")]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node is FrameworkElement { Name: var found } element && found == name)
            {
                return element;
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                pending.Push(VisualTreeHelper.GetChild(node, i));
            }
        }

        throw new InvalidOperationException(name + " not found");
    }

    /// <summary>The element's bounds in the coordinates of its top-most visual (the renderer's host).</summary>
    public static Rect BoundsIn(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        Visual top = element;
        while (VisualTreeHelper.GetParent(top) is Visual parent)
        {
            top = parent;
        }

        return element.TransformToAncestor(top).TransformBounds(new Rect(element.RenderSize));
    }
}
