using System.Globalization;
using System.Windows;
using System.Xml.Linq;
using NetworkTester.App.Tests.Support.Scanning;
using NetworkTester.App.Theme.Converters;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Peers;

namespace NetworkTester.App.Tests.Theme;

public sealed class ConverterTests
{
    private static readonly XNamespace s_xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Theory]
    [InlineData(RunState.Running, "Brush.Accent")]
    [InlineData(RunState.Completed, "Brush.Ok")]
    [InlineData(RunState.Stopped, "Brush.Warn")]
    [InlineData(RunState.Failed, "Brush.Error")]
    [InlineData(RunState.Pending, "Brush.TextMuted")]
    public void RunStateToBrush_EachState_MapsToTokenKey(RunState state, string key)
    {
        new RunStateToBrushConverter().TokenKey(state).Should().Be(key);
    }

    [Theory]
    [InlineData(PhaseState.Done, "Brush.Ok")]
    [InlineData(PhaseState.Current, "Brush.Accent")]
    [InlineData(PhaseState.Waiting, "Brush.PhaseWaiting")]
    [InlineData(PhaseState.NotRun, "Brush.PhaseWaiting")]
    [InlineData(PhaseState.Stopped, "Brush.Warn")]
    [InlineData(PhaseState.Failed, "Brush.Error")]
    public void PhaseStateToBrush_EachState_MapsToTokenKey(PhaseState state, string key)
    {
        new PhaseStateToBrushConverter().TokenKey(state).Should().Be(key);
    }

    [Theory]
    [InlineData(Reachability.Up, "Brush.Ok")]
    [InlineData(Reachability.Degraded, "Brush.Warn")]
    [InlineData(Reachability.Unreachable, "Brush.Error")]
    [InlineData(Reachability.NotRunning, "Brush.TextDisabled")]
    [InlineData(Reachability.Unknown, "Brush.TextDisabled")]
    [InlineData(Reachability.Revoked, "Brush.TextDisabled")]
    public void ReachabilityToBrush_EachState_MapsToTokenKey(Reachability state, string key)
    {
        new ReachabilityToBrushConverter().TokenKey(state).Should().Be(key);
    }

    [Theory]
    [InlineData(Level.Green, "Brush.Ok")]
    [InlineData(Level.Amber, "Brush.Warn")]
    [InlineData(Level.Red, "Brush.Error")]
    public void LevelToBrush_EachLevel_MapsToTokenKey(Level level, string key)
    {
        new LevelToBrushConverter().TokenKey(level).Should().Be(key);
    }

    [Fact]
    public void LevelToBrush_Null_IsBodyText()
    {
        new LevelToBrushConverter().NullTokenKey.Should().Be("Brush.Text");
        new ReachabilityToBrushConverter().NullTokenKey.Should().BeNull("only a nullable state has a plain colour");
    }

    [Theory]
    [InlineData(ClockStatusKind.Synced, "Brush.Ok")]
    [InlineData(ClockStatusKind.Unverified, "Brush.Warn")]
    [InlineData(ClockStatusKind.OutOfSync, "Brush.Error")]
    [InlineData(ClockStatusKind.Unknown, "Brush.TextDisabled")]
    public void ClockStatusKindToBrush_EachKind_MapsToTokenKey(ClockStatusKind kind, string key)
    {
        new ClockStatusKindToBrushConverter().TokenKey(kind).Should().Be(key);
    }

    [Theory]
    [InlineData(OutcomeTone.Normal, "Brush.Text")]
    [InlineData(OutcomeTone.Muted, "Brush.TextMuted")]
    [InlineData(OutcomeTone.Warn, "Brush.Warn")]
    [InlineData(OutcomeTone.Error, "Brush.Error")]
    public void OutcomeToneToBrush_EachTone_MapsToTokenKey(OutcomeTone tone, string key)
    {
        new OutcomeToneToBrushConverter().TokenKey(tone).Should().Be(key);
    }

    [Fact]
    public void StateConverters_EveryValue_IsATokenInTokensXaml()
    {
        var tokens = XamlScanner.Load("src/NetworkTester.App/Theme/Tokens.xaml").Root!.Elements()
            .Select(e => (string?)e.Attribute(s_xaml + "Key")).OfType<string>().ToHashSet(StringComparer.Ordinal);

        var keys = Enum.GetValues<RunState>().Select(new RunStateToBrushConverter().TokenKey)
            .Concat(Enum.GetValues<PhaseState>().Select(new PhaseStateToBrushConverter().TokenKey))
            .Concat(Enum.GetValues<Reachability>().Select(new ReachabilityToBrushConverter().TokenKey))
            .Concat(Enum.GetValues<Level>().Select(new LevelToBrushConverter().TokenKey))
            .Concat(Enum.GetValues<ClockStatusKind>().Select(new ClockStatusKindToBrushConverter().TokenKey))
            .Concat(Enum.GetValues<OutcomeTone>().Select(new OutcomeToneToBrushConverter().TokenKey))
            .Append(new LevelToBrushConverter().NullTokenKey!);

        keys.Should().OnlyContain(key => tokens.Contains(key));
    }

    [Fact]
    public void TokenBrush_NotAState_IsUnset()
    {
        new RunStateToBrushConverter().Convert("Running", typeof(object), null!, CultureInfo.InvariantCulture)
            .Should().Be(DependencyProperty.UnsetValue);
    }

    [Theory]
    [InlineData(true, false, Visibility.Visible)]
    [InlineData(false, false, Visibility.Collapsed)]
    [InlineData(true, true, Visibility.Collapsed)]
    [InlineData(false, true, Visibility.Visible)]
    public void BoolToVisibility_WithAndWithoutInvert(bool value, bool invert, Visibility expected)
    {
        new BoolToVisibilityConverter { Invert = invert }.Convert(value, typeof(Visibility), null!, CultureInfo.InvariantCulture)
            .Should().Be(expected);
    }

    [Theory]
    [InlineData(null, Visibility.Collapsed)]
    [InlineData("", Visibility.Collapsed)]
    [InlineData("Low disk: raw samples paused", Visibility.Visible)]
    public void NullToVisibility_EmptyTextCollapses(string? value, Visibility expected)
    {
        new NullToVisibilityConverter().Convert(value!, typeof(Visibility), null!, CultureInfo.InvariantCulture).Should().Be(expected);
    }
}
