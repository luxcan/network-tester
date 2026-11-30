using System.Windows;
using System.Windows.Controls;

namespace NetworkTester.App.Shell;

/// <summary>
/// The tab strip's toolbar slot: the screen's actions come from the <see cref="DataTemplate"/> keyed
/// <c>"Toolbar." + view-model type name</c> in <c>Shell/ViewTemplates.xaml</c>; none = an empty slot. Never null: WPF would
/// then fall back to the screen's own view template (or its ToString) and draw the screen in the toolbar.
/// </summary>
internal sealed class ToolbarTemplateSelector : DataTemplateSelector
{
    public const string KeyPrefix = "Toolbar.";

    internal static DataTemplate Empty { get; } = CreateEmpty();

    public override DataTemplate SelectTemplate(object item, DependencyObject container) =>
        item is not null && (container as FrameworkElement)?.TryFindResource(KeyFor(item.GetType())) is DataTemplate toolbar
            ? toolbar
            : Empty;

    internal static string KeyFor(Type viewModelType)
    {
        ArgumentNullException.ThrowIfNull(viewModelType);
        return KeyPrefix + viewModelType.Name;
    }

    private static DataTemplate CreateEmpty()
    {
        var template = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(Border)) };
        template.Seal();
        return template;
    }
}
