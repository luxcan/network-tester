using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>One sub-command of the spike. Interactive proofs print what the user must do and wait for Enter.</summary>
internal interface IProof
{
    string Name { get; }

    bool Interactive { get; }

    Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken);
}
