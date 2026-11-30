namespace NetworkTester.App.Navigation;

/// <summary>One part of the tab strip's breadcrumb ("Devices › Branch-02 › …"); <paramref name="Target"/> null = the current part (SemiBold, not a link).</summary>
public sealed record BreadcrumbPart(string Text, NavTarget? Target);
