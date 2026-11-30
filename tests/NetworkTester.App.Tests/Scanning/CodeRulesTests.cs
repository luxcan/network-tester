using System.Reflection;
using System.Text.RegularExpressions;
using NetworkTester.App.Shell;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Scanning;

/// <summary>Permanent code rules (ui-conventions U-11, U-14; CLAUDE.md § Conventions).</summary>
public sealed partial class CodeRulesTests
{
    private const string StartupCrashFile = "src/NetworkTester.App/App.xaml.cs";

    private static readonly string[] s_wpfAssemblies = ["PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml"];

    [Fact]
    public void Code_NoMessageBox_ExceptStartupCrash()
    {
        var offenders = SourceScanner.Find(SourceScanner.AllShippingFiles(), MessageBoxCall())
            .Where(match => match.RelativePath != StartupCrashFile)
            .Select(match => match.ToString())
            .ToList();

        offenders.Should().BeEmpty("the only MessageBox is the last-resort startup crash in App.xaml.cs (U-14)");
    }

    [Fact]
    public void Code_ViewModels_ExposeNoWpfTypes()
    {
        var viewModels = typeof(ShellViewModel).Assembly.GetTypes()
            .Where(type => type.Name.Split('`')[0].EndsWith("ViewModel", StringComparison.Ordinal))
            .ToList();

        var offenders = viewModels
            .SelectMany(type => PublicSignatureTypes(type).Where(IsWpfType).Select(wpf => $"{type.Name} exposes {wpf.FullName}"))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        viewModels.Should().Contain(typeof(ShellViewModel), "the scan must see at least one view model (G10)");
        offenders.Should().BeEmpty("view models stay WPF-free: brushes, visibility and dispatchers belong to views (U-11)");
    }

    [Fact]
    public void Code_NoDateTimeNow_InSource()
    {
        var offenders = SourceScanner.Find(SourceScanner.AllShippingFiles(), WallClockRead())
            .Select(match => match.ToString())
            .ToList();

        offenders.Should().BeEmpty("inject TimeProvider; never read the wall clock directly (CLAUDE.md § Conventions)");
    }

    [Fact]
    public void Code_NoPerformanceCounter_InSource()
    {
        var offenders = SourceScanner.Find(SourceScanner.AllShippingFiles(), PerformanceCounterUse())
            .Select(match => match.ToString())
            .ToList();

        offenders.Should().BeEmpty("host metrics never use localised performance-counter names or register a category (PRP 13 G1)");
    }

    [Fact]
    public void Code_NoColorLiterals_InAppCSharp()
    {
        var files = SourceScanner.Files("NetworkTester.App");
        var offenders = SourceScanner.FindIncludingStrings(files, ColourInCode())
            .Select(match => match.ToString())
            .ToList();

        files.Should().NotBeEmpty();
        offenders.Should().BeEmpty("colours come from Theme/Tokens.xaml; converters and charts look tokens up (PRP 15 § 7)");
    }

    private static IEnumerable<Type> PublicSignatureTypes(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        var properties = type.GetProperties(flags).Select(property => property.PropertyType);
        var methods = type.GetMethods(flags)
            .Where(method => !method.IsSpecialName)
            .SelectMany(method => method.GetParameters().Select(parameter => parameter.ParameterType).Append(method.ReturnType));
        var events = type.GetEvents(flags).Select(@event => @event.EventHandlerType!);
        return properties.Concat(methods).Concat(events).SelectMany(Unwrap);
    }

    private static IEnumerable<Type> Unwrap(Type type)
    {
        yield return type;
        var inner = type.HasElementType ? [type.GetElementType()!] : type.IsGenericType ? type.GetGenericArguments() : [];
        foreach (var nested in inner.SelectMany(Unwrap))
        {
            yield return nested;
        }
    }

    private static bool IsWpfType(Type type) =>
        type.Assembly.GetName().Name is { } name
        && (s_wpfAssemblies.Contains(name) || name.StartsWith("PresentationFramework.", StringComparison.Ordinal));

    [GeneratedRegex(@"\bMessageBox\s*\.", RegexOptions.CultureInvariant)]
    private static partial Regex MessageBoxCall();

    [GeneratedRegex(@"\bDateTime(?:Offset)?\s*\.\s*(?:Utc)?Now\b", RegexOptions.CultureInvariant)]
    private static partial Regex WallClockRead();

    [GeneratedRegex(@"PerformanceCounter(?:Category)?", RegexOptions.CultureInvariant)]
    private static partial Regex PerformanceCounterUse();

    [GeneratedRegex(@"\bColor\s*\.\s*FromA?Rgb\s*\(|\bColorConverter\s*\.\s*ConvertFromString\s*\(|""#[0-9A-Fa-f]{6}", RegexOptions.CultureInvariant)]
    private static partial Regex ColourInCode();
}
