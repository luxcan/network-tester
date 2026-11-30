using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Security;

/// <summary>
/// Loads <c>data\identity.key</c> once per start, or creates a new identity when it is missing, belongs to another
/// PC or user, or is corrupt (FEATURES 2.7.8, PRP 07 § 8 Q3: overwrite, keep the old peer rows). The certificate's
/// private key is handed to the OS TLS stack through <see cref="ICertificateLoader"/> and released on dispose.
/// </summary>
public sealed partial class IdentityProvider(
    IKeyStore keyStore,
    ICertificateLoader loader,
    IAppPaths paths,
    IDeviceStore devices,
    IActivityLog activity,
    ILocalSystemInfo system,
    TimeProvider time,
    ILogger<IdentityProvider> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DeviceIdentity? _current;
    private bool _disposed;

    /// <summary><see cref="InvalidOperationException"/> before <see cref="LoadOrCreateAsync"/>.</summary>
    public DeviceIdentity Current => _current ?? throw new InvalidOperationException("The identity is not loaded yet.");

    /// <summary>Idempotent: the second call returns the identity of the first.</summary>
    public async Task<DeviceIdentity> LoadOrCreateAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_current is not null)
            {
                return _current;
            }

            _current = await LoadOrCreateCoreAsync(ct).ConfigureAwait(false);
            return _current;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_current is { } identity)
            {
                identity.Certificate.Dispose();
                loader.RemoveLeftoverKey(identity.Id);
            }
        }
        finally
        {
            _gate.Release();
        }

        _gate.Dispose();
    }

    private async Task<DeviceIdentity> LoadOrCreateCoreAsync(CancellationToken ct)
    {
        var keyPath = paths.IdentityKeyPath;
        DeviceId id;
        byte[] pkcs8;
        byte[] der;
        var created = false;
        string? replacedReason = null;
        var loaded = keyStore.TryLoad(keyPath);
        if (loaded is KeyLoadResult.Loaded found)
        {
            try
            {
                (id, pkcs8, der) = IdentityBlob.Parse(found.PlaintextBlob);
            }
            catch (FormatException)
            {
                loaded = new KeyLoadResult.Corrupt("The decrypted identity does not parse.");
                (id, pkcs8, der) = (default, [], []);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(found.PlaintextBlob);
            }
        }
        else
        {
            (id, pkcs8, der) = (default, [], []);
        }

        if (loaded is not KeyLoadResult.Loaded)
        {
            (id, pkcs8, der) = CreateAndSave(keyPath);
            created = true;
            if (loaded is KeyLoadResult.NotForThisUser or KeyLoadResult.Corrupt)
            {
                replacedReason = PairingTexts.IdentityReplaced;
                LogIdentityReplaced(logger, loaded is KeyLoadResult.Corrupt ? "corrupt" : "another user or PC");
            }
            else
            {
                LogIdentityCreated(logger, id);
            }
        }

        try
        {
            loader.RemoveLeftoverKey(id);
            var certificate = loader.CreateServerCertificate(id, pkcs8, der);
            try
            {
                var identity = new DeviceIdentity(id, certificate, der, Fingerprint.FromCertificateDer(der), created, replacedReason);
                var local = await EnsureLocalDeviceRowAsync(id, ct).ConfigureAwait(false);
                if (replacedReason is not null)
                {
                    await activity.AppendAsync(PairingActivity.IdentityChanged(local.Name, identity.Fingerprint, time.GetUtcNow()), ct).ConfigureAwait(false);
                }

                LogIdentityLoaded(logger, id, identity.Fingerprint.ShortForm);
                return identity;
            }
            catch
            {
                // Not loaded: the named KSP key would otherwise outlive this start (CLAUDE.md "One accepted exception").
                certificate.Dispose();
                loader.RemoveLeftoverKey(id);
                throw;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    private (DeviceId Id, byte[] Pkcs8, byte[] Der) CreateAndSave(string keyPath)
    {
        var id = DeviceId.New();
        var (pkcs8, der) = SelfSignedCertificateFactory.Create(id, time.GetUtcNow());
        var blob = IdentityBlob.Write(id, pkcs8, der);
        try
        {
            keyStore.Save(keyPath, blob);
        }
        catch
        {
            CryptographicOperations.ZeroMemory(pkcs8);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(blob);
        }

        return (id, pkcs8, der);
    }

    /// <summary>One local row with this id; a replaced identity keeps the old row's name, addresses and ports.</summary>
    private async Task<LocalDevice> EnsureLocalDeviceRowAsync(DeviceId id, CancellationToken ct)
    {
        var existing = await devices.GetLocalAsync(ct).ConfigureAwait(false);
        if (existing is not null && existing.Id == id)
        {
            return existing;
        }

        var local = existing is not null
            ? existing with { Id = id }
            : new LocalDevice(id, system.Hostname, system.Hostname, string.Empty, null, NetworkTesterDefaults.ControlPort, NetworkTesterDefaults.DataPort);
        await devices.SaveLocalAsync(local, ct).ConfigureAwait(false);
        return local;
    }

    [LoggerMessage(EventId = 7001, Level = LogLevel.Information, Message = "Created a new device identity {DeviceId}")]
    private static partial void LogIdentityCreated(ILogger logger, DeviceId deviceId);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Warning, Message = "The identity key file could not be used ({Why}); a new identity was created")]
    private static partial void LogIdentityReplaced(ILogger logger, string why);

    [LoggerMessage(EventId = 7003, Level = LogLevel.Information, Message = "Device identity {DeviceId} loaded, fingerprint {Fingerprint}")]
    private static partial void LogIdentityLoaded(ILogger logger, DeviceId deviceId, string fingerprint);
}
