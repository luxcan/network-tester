namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// "Remove from this PC…" (FEATURES 2.7.7, 2.8): deletes every Windows Firewall rule whose program is this exe (one
/// administrator approval, none when there is nothing to delete), reports what happened, and writes one Activity row.
/// The data folder is never touched and nothing is added anywhere.
/// </summary>
public interface IRemoveFromPcService
{
    /// <summary>The confirmation panel's body.</summary>
    string ConfirmationText { get; }

    Task<RemoveFromPcResult> RemoveAsync(string requestedBy, CancellationToken ct);
}
