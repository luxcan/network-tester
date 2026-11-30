namespace NetworkTester.App.Features.RunDetail;

/// <summary>
/// One "Both devices, per second" row (M-20): this device's and the peer's value with an optional sparkline each;
/// <paramref name="SparkIsNic"/> draws the sparkline in <c>Chart.Reverse</c> (the network card row).
/// </summary>
public sealed record HostMetricRowViewModel(
    string Label,
    string LocalText,
    IReadOnlyList<double>? LocalSpark,
    string PeerText,
    IReadOnlyList<double>? PeerSpark,
    bool SparkIsNic);
