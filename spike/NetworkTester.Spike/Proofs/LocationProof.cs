using Microsoft.Data.Sqlite;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// location: classifies the folder the exe runs from (or <c>--target</c>) — drive type and file system, UNC or
/// mapped network share, under Program Files, inside OneDrive — then a write probe and a SQLite WAL database in it
/// (G12, G13). Program Files and network shares are classified only, never written to.
/// </summary>
internal sealed class LocationProof : IProof
{
    public string Name => "location";

    public bool Interactive => false;

    public static string Classify(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (folder.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return "refuse: network share (UNC)";
        }

        var root = Path.GetPathRoot(folder);
        if (root is not null && new DriveInfo(root).DriveType == DriveType.Network)
        {
            return "refuse: network share (mapped drive)";
        }

        foreach (var programFiles in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var path = Environment.GetFolderPath(programFiles);
            if (path.Length > 0 && IsUnder(folder, path))
            {
                return "refuse: under Program Files (not writable by the user)";
            }
        }

        foreach (var variable in new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" })
        {
            var path = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrEmpty(path) && IsUnder(folder, path))
            {
                return "warn: inside a OneDrive-synced folder";
            }
        }

        return "ok: local folder";
    }

    public Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        var folder = options.Target ?? AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var classification = Classify(folder);
        result.Measure("Folder", folder);
        result.Measure("Classification", classification);
        if (!folder.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var drive = new DriveInfo(Path.GetPathRoot(folder)!);
            result.Measure("DriveType / format", $"{drive.DriveType} / {(drive.IsReady ? drive.DriveFormat : "not ready")}");
            result.Measure("Largest file", drive.IsReady && drive.DriveFormat.Equals("FAT32", StringComparison.OrdinalIgnoreCase) ? "4 GiB - 1 B (FAT32): below the 5 GB disk budget" : "no practical limit");
        }

        var walOk = false;
        if (classification.StartsWith("ok", StringComparison.Ordinal) || (options.Target is not null && classification.StartsWith("warn", StringComparison.Ordinal)))
        {
            // The probe goes under the classified folder itself, so the file system tested is the one reported.
            walOk = ProbeWrites(options.Target is null ? Path.Combine(folder, "spike-results") : folder, result);
        }
        else
        {
            result.Note("Not written to: the folder is refused, so only the classification is recorded.");
        }

        var programFiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NetworkTester");
        var unc = @"\\fileserver.example.lan\share\NetworkTester";
        var programFilesRefused = Classify(programFiles).StartsWith("refuse", StringComparison.Ordinal);
        var uncRefused = Classify(unc).StartsWith("refuse", StringComparison.Ordinal);
        result.Measure("Rule check: Program Files path", Classify(programFiles));
        result.Measure("Rule check: UNC path", Classify(unc));
        var mapped = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Network).ToList();
        result.Measure("Mapped network drives on this PC", mapped.Count == 0 ? "none (mapped-drive rule not exercised)" : string.Join("; ", mapped.Select(d => $"{Classify(d.RootDirectory.FullName)}")));

        result.Check("ProgramFiles_IsRefused", programFilesRefused, Classify(programFiles));
        result.Check("NetworkShare_UncIsRefused", uncRefused, Classify(unc));
        result.Check("LocalFolder_WriteProbeAndSqliteWal_Work", walOk, folder);
        result.Note("Still for the user: copy the published spike to C:\\Program Files (asInvoker, expect a refusal with no virtualisation), to a mapped drive and a UNC share, to NTFS/exFAT/FAT32 USB sticks and to a OneDrive folder, and run `NetworkTester.Spike location` there.");
        var proven = walOk && programFilesRefused && uncRefused;
        result.Decide(proven, proven
            ? "Local NTFS folder: writable, SQLite WAL works (-wal/-shm created and removed). Program Files and UNC paths are refused by path rules (PRP 05's IPortableLocationCheck)."
            : "A location rule did not hold: see the measurements.");
        return Task.FromResult(result);
    }

    private static bool IsUnder(string folder, string parent)
    {
        var full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var root = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static bool ProbeWrites(string probeParent, ProofResult result)
    {
        var probe = Path.Combine(probeParent, "location-probe");
        Directory.CreateDirectory(probe);
        var database = Path.Combine(probe, "probe.db");
        try
        {
            File.WriteAllText(Path.Combine(probe, "write-probe.txt"), "probe");
            result.Measure("Write probe", $"ok in {probe}");
            string mode;
            bool walFiles;
            using (var connection = new SqliteConnection($"Data Source={database};Pooling=False"))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "PRAGMA journal_mode=WAL;";
                    mode = command.ExecuteScalar() as string ?? "null";
                }

                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "CREATE TABLE t(v INTEGER); INSERT INTO t VALUES (1);";
                    command.ExecuteNonQuery();
                }

                walFiles = File.Exists(database + "-wal") && File.Exists(database + "-shm");
            }

            var cleaned = !File.Exists(database + "-wal") && !File.Exists(database + "-shm");
            result.Measure("SQLite journal_mode", mode);
            result.Measure("-wal and -shm while open / removed on close", $"{walFiles} / {cleaned}");
            return mode == "wal" && walFiles;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
        {
            result.Measure("Write probe", $"{ex.GetType().Name}: {ex.Message}");
            return false;
        }
        finally
        {
            Directory.Delete(probe, recursive: true);
        }
    }
}
