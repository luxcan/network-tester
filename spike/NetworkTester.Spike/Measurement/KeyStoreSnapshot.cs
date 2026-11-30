using System.Security.Cryptography.X509Certificates;

namespace NetworkTester.Spike.Measurement;

/// <summary>
/// Read-only listing of the places a private key or certificate can land outside the folder: the user and machine
/// CNG/CAPI key folders, the DPAPI master-key folder and the CurrentUser\My store.
/// </summary>
internal sealed class KeyStoreSnapshot
{
    private KeyStoreSnapshot(HashSet<string> entries)
    {
        Entries = entries;
    }

    public HashSet<string> Entries { get; }

    public static IReadOnlyList<string> Folders { get; } =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Crypto", "Keys"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Crypto", "RSA"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Protect"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Crypto"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Crypto", "Keys"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Crypto", "RSA", "MachineKeys"),
    ];

    public static KeyStoreSnapshot Take()
    {
        var entries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in Folders.Where(Directory.Exists))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 }))
                {
                    entries.Add(file);
                }
            }
            catch (UnauthorizedAccessException)
            {
                entries.Add($"{folder} (access denied)");
            }
        }

        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        foreach (var certificate in store.Certificates)
        {
            entries.Add($"Cert:CurrentUser\\My\\{certificate.Thumbprint}");
            certificate.Dispose();
        }

        return new KeyStoreSnapshot(entries);
    }

    public IReadOnlyList<string> AddedSince(KeyStoreSnapshot earlier)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        return [.. Entries.Except(earlier.Entries, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
    }
}
