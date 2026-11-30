using System.Windows;
using System.Windows.Controls;

namespace NetworkTester.App.Tests.Support.Wpf;

/// <summary>The renderer must catch what it exists to catch (G10): an element past the edge, a hidden one, a missing one.</summary>
[Collection(WpfCollection.Name)]
public sealed class OffscreenRendererTests
{
    [Fact]
    public async Task RenderAsync_ElementBeyondRightEdge_ReportedOutOfBounds()
    {
        var result = await OffscreenRenderer.RenderAsync(CreateCanvas, ["Near", "Far", "Hidden"]);

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().HaveCount(2);
        result.OutOfBounds.Should().Contain(entry => entry.StartsWith("Far (bounds", StringComparison.Ordinal));
        result.OutOfBounds.Should().Contain("Hidden (not visible)");
    }

    [Fact]
    public async Task RenderAsync_UnknownName_ReportedMissing()
    {
        var result = await OffscreenRenderer.RenderAsync(CreateCanvas, ["Near", "Nowhere"]);

        result.Missing.Should().Equal("Nowhere");
        result.OutOfBounds.Should().BeEmpty();
        result.SavedPngPath.Should().BeNull();
    }

    [Fact]
    public async Task EnsureApplicationResources_CalledTwice_KeepsOneApplication()
    {
        WpfThread.EnsureApplicationResources();
        var first = await WpfThread.InvokeAsync(() => Application.Current);
        WpfThread.EnsureApplicationResources();
        var second = await WpfThread.InvokeAsync(() => Application.Current);

        first.Should().NotBeNull().And.BeSameAs(second);
    }

    private static FrameworkElement CreateCanvas()
    {
        var canvas = new Canvas();
        canvas.Children.Add(Positioned(new Border { Name = "Near", Width = 100, Height = 20 }, 10, 10));
        canvas.Children.Add(Positioned(new Border { Name = "Far", Width = 50, Height = 20 }, 1300, 10));
        canvas.Children.Add(Positioned(new Border { Name = "Hidden", Width = 50, Height = 20, Visibility = Visibility.Collapsed }, 10, 40));
        return canvas;
    }

    private static Border Positioned(Border border, double left, double top)
    {
        Canvas.SetLeft(border, left);
        Canvas.SetTop(border, top);
        return border;
    }
}
