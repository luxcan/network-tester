namespace NetworkTester.Domain.Latency;

/// <summary>The loss episodes of one size class (M-5), shared by the run summary and the minute rollup.</summary>
internal sealed record EpisodeScan(int Episodes, int LongestBurstProbes, double LongestGapMs, IReadOnlyList<LossEpisode> Bursts);
