using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NetworkTester.App.Tests.Support.Wpf;

/// <summary>
/// Renders an element at the default window size (ui-conventions U-2: 1280 x 800) without showing a window (G8):
/// the element is hosted in a fixed-size <see cref="Border"/>, measured, arranged and drawn to a 96 dpi bitmap.
/// </summary>
internal static class OffscreenRenderer
{
    public const int DefaultWidth = 1280;
    public const int DefaultHeight = 800;

    private const double Tolerance = 0.5;

    public static Task<RenderResult> RenderAsync(Func<FrameworkElement> create, IReadOnlyCollection<string> mustBeInside,
        int width = DefaultWidth, int height = DefaultHeight, string? saveAs = null)
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(mustBeInside);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        return WpfThread.InvokeAsync(() => Render(create(), mustBeInside, width, height, saveAs));
    }

    private static RenderResult Render(FrameworkElement element, IReadOnlyCollection<string> mustBeInside,
        int width, int height, string? saveAs)
    {
        var host = new Border { Width = width, Height = height, Background = Brushes.White, Child = element };
        host.Measure(new Size(width, height));
        host.Arrange(new Rect(0, 0, width, height));
        host.UpdateLayout();
        // Controls that finish their layout from the dispatcher queue (a DataGrid realises its star column widths there)
        // get one pass of queued work, as a shown window would, before the picture is taken.
        RunQueuedWork();
        host.UpdateLayout();

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);

        var named = NamedElements(host);
        var missing = new List<string>();
        var outOfBounds = new List<string>();
        foreach (var name in mustBeInside)
        {
            if (!named.TryGetValue(name, out var found))
            {
                missing.Add(name);
            }
            else if (Problem(found, host, width, height) is { } problem)
            {
                outOfBounds.Add($"{name} ({problem})");
            }
        }

        return new RenderResult(width, height, outOfBounds, missing, saveAs is null ? null : Save(bitmap, saveAs));
    }

    private static void RunQueuedWork()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    private static Dictionary<string, FrameworkElement> NamedElements(DependencyObject root)
    {
        var named = new Dictionary<string, FrameworkElement>(StringComparer.Ordinal);
        var pending = new Stack<DependencyObject>([root]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node is FrameworkElement element)
            {
                foreach (var name in new[] { AutomationProperties.GetAutomationId(element), element.Name })
                {
                    if (!string.IsNullOrEmpty(name))
                    {
                        named.TryAdd(name, element);
                    }
                }
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                pending.Push(VisualTreeHelper.GetChild(node, i));
            }
        }

        return named;
    }

    private static string? Problem(FrameworkElement element, Visual host, int width, int height)
    {
        for (DependencyObject? node = element; node is not null && !ReferenceEquals(node, host); node = VisualTreeHelper.GetParent(node))
        {
            if (node is UIElement { Visibility: not Visibility.Visible })
            {
                return "not visible";
            }
        }

        if (element.RenderSize.Width <= 0 || element.RenderSize.Height <= 0)
        {
            return "zero size";
        }

        var bounds = element.TransformToAncestor(host).TransformBounds(new Rect(element.RenderSize));
        var inside = bounds.Left >= -Tolerance && bounds.Top >= -Tolerance
            && bounds.Right <= width + Tolerance && bounds.Bottom <= height + Tolerance;
        return inside ? null : $"bounds {bounds.Left:0},{bounds.Top:0} {bounds.Width:0}x{bounds.Height:0} outside {width}x{height}";
    }

    private static string Save(BitmapSource bitmap, string name)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "renders");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name + ".png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
