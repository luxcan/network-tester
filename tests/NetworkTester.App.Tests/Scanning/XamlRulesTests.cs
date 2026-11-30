using System.Xml.Linq;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support.Scanning;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Scanning;

/// <summary>Permanent XAML rules (ui-conventions U-5, U-14). WPF bindings fail silently, so the text is the test.</summary>
public sealed class XamlRulesTests
{
    private const string TokensFile = "src/NetworkTester.App/Theme/Tokens.xaml";
    private const string AppFile = "src/NetworkTester.App/App.xaml";
    private const string MainWindowFile = "src/NetworkTester.App/Shell/MainWindow.xaml";

    private static readonly XNamespace s_presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace s_xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    // ui-conventions U-4, kept here as data: colours, fonts, metrics.
    private static readonly string[] s_u4Keys =
    [
        "Brush.Accent", "Brush.AccentHover", "Brush.AccentSubtle", "Brush.AccentBand", "Brush.CodeBox", "Brush.Ok", "Brush.Warn",
        "Brush.Error", "Brush.ErrorText", "Brush.Text", "Brush.TextSecondary", "Brush.TextMuted", "Brush.TextDisabled",
        "Brush.Surface.Window", "Brush.Surface.TitleBar", "Brush.Surface.Card", "Brush.Surface.TableHeader", "Brush.Surface.Footer",
        "Brush.Surface.ReadOnly", "Brush.Border", "Brush.BorderRow", "Brush.BorderControl", "Brush.BorderControlBottom",
        "Brush.BorderSubtle", "Brush.ButtonFace", "Brush.ButtonDisabled", "Brush.Scrim",
        "Brush.Amber.Background", "Brush.Amber.Border", "Brush.Amber.Text", "Brush.Amber.Strong",
        "Brush.Red.Background", "Brush.Red.Border", "Brush.Red.Text", "Brush.Red.Strong",
        "Brush.Error.Background", "Brush.Error.Border", "Brush.Chart.Reverse", "Brush.Chart.UnderLoad", "Brush.Chart.Grid",
        "Brush.Chart.RateLine", "Brush.PhaseWaiting",
        "Color.Accent", "Color.Chart.Reverse",
        "Font.Family", "Font.Mono", "Font.Size.Caption", "Font.Size.Small", "Font.Size.Body", "Font.Size.Section", "Font.Size.Title",
        "Font.Size.Empty", "Font.Size.Kpi", "Font.Size.Code", "Font.LetterSpacing.Code",
        "Size.ControlHeight", "Size.ControlHeight.Large", "Size.TableRow", "Radius.Control", "Radius.Card", "Radius.Modal",
        "Size.Dot", "Size.Dot.Inline", "Size.Dot.Phase", "Size.TitleBar", "Size.TabStrip", "Size.StatusStrip",
        "Size.Modal.Pair", "Size.Modal.EditDevice", "Size.Modal.EditDevice.MaxHeight", "Size.Modal.RunTest", "Size.Modal.CloseApp",
        "Padding.TableHeader", "Padding.ModalHeader", "Padding.ModalBody", "Padding.ModalFooter", "Padding.Card", "Padding.Content",
        "Spacing.4", "Spacing.6", "Spacing.8", "Spacing.10", "Spacing.12", "Spacing.16", "Spacing.20", "Spacing.24", "Shadow.Modal",
    ];

    private static readonly string[] s_basicControls = ["Button", "TextBox", "ComboBox", "CheckBox", "RadioButton", "DataGrid"];

    // U-5: the ONLY keyed variants of the basic controls.
    private static readonly string[] s_allowedKeyedStyles =
        ["Button.Primary", "Button.DangerOutline", "Button.Danger", "Button.Large", "Button.LargePrimary", "Button.Caption", "Button.Link", "TextBox.Code",
            "RadioButton.Segment"];

    [Fact]
    public void Xaml_NoHexColourLiterals_OutsideTokens()
    {
        var files = XamlFiles();

        var offenders = files
            .Where(file => file != TokensFile)
            .SelectMany(XamlScanner.HexColourLiterals)
            .Select(hit => $"{hit.RelativePath}:{hit.Line}: {hit.Value}")
            .ToList();

        offenders.Should().BeEmpty("colours come from Theme/Tokens.xaml brushes only (U-14)");
    }

    [Fact]
    public void Xaml_BasicControls_HaveNoKeyedHouseStyle()
    {
        var offenders = XamlFiles()
            .SelectMany(XamlScanner.StyleUsages)
            .Where(usage => !IsAllowedStyle(usage.Element, usage.StyleKey))
            .Select(usage => $"{usage.RelativePath}:{usage.Line}: <{usage.Element} Style=\"{usage.StyleKey}\">")
            .ToList();

        offenders.Should().BeEmpty("basic controls get the house look from implicit styles; only the U-5 variants are keyed");
    }

    [Fact]
    public void Xaml_EveryBindingPath_ExistsOnItsViewModel()
    {
        var appAssembly = typeof(ShellViewModel).Assembly;
        var bindings = XamlFiles()
            .SelectMany(file => XamlScanner.Bindings(file, appAssembly))
            .Where(binding => binding.Kind == XamlBindingKind.DataContextPath)
            .ToList();

        var offenders = bindings.Select(Unresolved).OfType<string>().ToList();

        bindings.Should().NotBeEmpty("MainWindow binds Title, so a scan that finds no binding is broken (G10)");
        offenders.Should().BeEmpty();
    }

    [Fact]
    public void Xaml_StyleTargetType_MatchesElement()
    {
        var appAssembly = typeof(ShellViewModel).Assembly;
        var keyed = XamlScanner.KeyedStyleTargetTypes();

        var offenders = XamlFiles()
            .SelectMany(XamlScanner.StyleUsages)
            .Where(usage => keyed.ContainsKey(usage.StyleKey))
            .Select(usage => (Usage: usage, Target: XamlScanner.ResolveTypeName(keyed[usage.StyleKey], appAssembly),
                Element: XamlScanner.ResolveTypeName(usage.ElementName, appAssembly)))
            .Where(x => x.Target is null || x.Element is null || !x.Target.IsAssignableFrom(x.Element))
            .Select(x => $"{x.Usage.RelativePath}:{x.Usage.Line}: <{x.Usage.Element}> uses '{x.Usage.StyleKey}' "
                + $"(TargetType {keyed[x.Usage.StyleKey]})")
            .ToList();

        offenders.Should().BeEmpty("a keyed style's TargetType is the element's type or one of its bases (U-14)");
    }

    [Fact]
    public void Xaml_NoStartupUri()
    {
        XamlScanner.Files().Should().Contain(AppFile);

        XamlScanner.Load(AppFile).Root!.Attribute("StartupUri").Should().BeNull("windows come from DI (PRP 00)");
    }

    [Fact]
    public void Xaml_NoBrandingHeaderRow()
    {
        var strips = XamlScanner.Load(MainWindowFile).Descendants(s_presentation + "Grid")
            .Single(grid => (string?)grid.Attribute(s_xaml + "Name") == "Strips");

        var rows = strips.Element(s_presentation + "Grid.RowDefinitions")!.Elements(s_presentation + "RowDefinition")
            .Select(row => ((string?)row.Attribute("Height"), (string?)row.Attribute("MinHeight")))
            .ToList();

        rows.Should().Equal([("32", null), ("Auto", "44"), ("*", null), ("Auto", "26")],
            "title bar, tab strip, content, status strip and nothing above them (U-3)");
    }

    [Fact]
    public void Tokens_DefinesEveryU4Key()
    {
        var keys = XamlScanner.Load(TokensFile).Root!.Elements()
            .Select(element => (string?)element.Attribute(s_xaml + "Key")).OfType<string>().ToHashSet(StringComparer.Ordinal);

        s_u4Keys.Where(key => !keys.Contains(key)).Should().BeEmpty("every ui-conventions U-4 token exists in Tokens.xaml");
    }

    [Fact]
    public void Controls_KeyedStyles_AreOnlyU5Variants()
    {
        var keyed = ThemeFiles()
            .SelectMany(file => XamlScanner.Load(file).Root!.Elements(s_presentation + "Style")
                .Select(style => (File: file, Key: (string?)style.Attribute(s_xaml + "Key"))))
            .Where(style => style.Key is not null)
            .ToList();

        keyed.Should().NotBeEmpty("Typography.xaml holds the Text.* roles (G10)");
        keyed.Where(style => !IsU5Key(style.Key!)).Select(style => $"{style.File}: {style.Key}")
            .Should().BeEmpty("only the U-5 variants and FocusVisual are keyed styles");
    }

    [Fact]
    public void Theme_HasNoImplicitTextBlockStyle()
    {
        var offenders = ThemeFiles()
            .SelectMany(file => XamlScanner.Load(file).Root!.Elements(s_presentation + "Style")
                .Where(style => style.Attribute(s_xaml + "Key") is null && (string?)style.Attribute("TargetType") == "TextBlock")
                .Select(_ => file))
            .ToList();

        offenders.Should().BeEmpty("an application-wide implicit TextBlock style leaks into every control template (PRP 15 G11)");
    }

    [Fact]
    public void Xaml_CaptionButtons_HaveAutomationNames()
    {
        var text = File.ReadAllText(Path.Combine(RepositoryRootLocator.Path, MainWindowFile));

        text.Should().Contain("AutomationProperties.Name=\"Minimise\"")
            .And.Contain("Value=\"Maximise\"")
            .And.Contain("Value=\"Restore\"")
            .And.Contain("AutomationProperties.Name=\"Close\"");
    }

    [Fact]
    public void Xaml_Files_AreCrlfWithoutBom()
    {
        var offenders = XamlFiles()
            .Select(file => (File: file, Bytes: File.ReadAllBytes(Path.Combine(RepositoryRootLocator.Path, file))))
            .Where(x => HasBom(x.Bytes) || HasBareLineFeed(x.Bytes))
            .Select(x => x.File)
            .ToList();

        offenders.Should().BeEmpty("XAML is UTF-8 without BOM and CRLF like every source file (CLAUDE.md; dotnet format skips .xaml)");
    }

    private static List<string> ThemeFiles() =>
        [.. XamlScanner.Files().Where(file => file.StartsWith("src/NetworkTester.App/Theme/", StringComparison.Ordinal))];

    private static bool IsU5Key(string key) =>
        key == "FocusVisual" || s_allowedKeyedStyles.Contains(key) || key.StartsWith("Text.", StringComparison.Ordinal);

    private static bool HasBom(byte[] bytes) => bytes is [0xEF, 0xBB, 0xBF, ..];

    private static bool HasBareLineFeed(byte[] bytes) =>
        bytes.Select((b, i) => b == (byte)'\n' && (i == 0 || bytes[i - 1] != (byte)'\r')).Any(bare => bare);

    private static List<string> XamlFiles()
    {
        var files = XamlScanner.Files().ToList();
        files.Should().NotBeEmpty("the App project has XAML (G10)");
        return files;
    }

    private static bool IsAllowedStyle(string element, string key) => element switch
    {
        "TextBlock" => key.StartsWith("Text.", StringComparison.Ordinal),
        _ when s_basicControls.Contains(element) =>
            s_allowedKeyedStyles.Contains(key) && key.StartsWith(element + ".", StringComparison.Ordinal),
        _ => true,
    };

    private static string? Unresolved(XamlBinding binding)
    {
        if (binding.DataContextType is null)
        {
            return $"{binding}: no data-context type in scope; declare d:DataContext=\"{{d:DesignInstance …}}\" or DataType on the template";
        }

        return XamlScanner.TryResolvePath(binding.DataContextType, binding.Path, out var error) ? null : $"{binding}: {error}";
    }
}
