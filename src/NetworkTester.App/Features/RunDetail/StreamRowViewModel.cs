namespace NetworkTester.App.Features.RunDetail;

/// <summary>One per-stream row of the throughput table; "—" where a direction has no result yet.</summary>
public sealed record StreamRowViewModel(
    string Stream,
    string ForwardMbps,
    string ForwardRetransmits,
    string ForwardRtt,
    string ReverseMbps,
    string ReverseRetransmits,
    string ReverseRtt);
