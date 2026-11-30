using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Logging;
using NetworkTester.Platform.Windows;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Control;

/// <summary>
/// One in-process "device" for PRP 07's loopback tests: its own throwaway data folder (real DPAPI key file, real KSP
/// key), in-memory stores, a capturing logger, the Engine and Windows registrations, and a control listener on
/// 127.0.0.1:0 that it advertises. Two of them pair with each other; time is the shared <see cref="FakeTimeProvider"/>.
/// </summary>
internal sealed class TestDevice : IAsyncDisposable
{
    private readonly SandboxFolder _sandbox;
    private readonly ServiceProvider _services;

    private TestDevice(string name, SandboxFolder sandbox, ServiceProvider services, FakeTimeProvider time)
    {
        Name = name;
        _sandbox = sandbox;
        _services = services;
        Time = time;
    }

    public string Name { get; }

    public FakeTimeProvider Time { get; }

    public SandboxFolder Sandbox => _sandbox;

    public FakeDeviceStore Devices => Get<FakeDeviceStore>();

    public FakeActivityLog Activity => Get<FakeActivityLog>();

    public FakeLocalSystemInfo System => Get<FakeLocalSystemInfo>();

    public CapturingLoggerProvider Logs => Get<CapturingLoggerProvider>();

    public DeviceIdentity Identity => Get<IdentityProvider>().Current;

    public PinnedCertificateValidator Pins => Get<PinnedCertificateValidator>();

    public ControlListener Listener => Get<ControlListener>();

    public IControlDialer Dialer => Get<IControlDialer>();

    public IPairingService Pairing => Get<IPairingService>();

    public ConnectionRegistry Registry => Get<ConnectionRegistry>();

    /// <summary>"127.0.0.1:&lt;port&gt;": what the other person types next to the code.</summary>
    public string Address => "127.0.0.1:" + Port;

    public int Port { get; private set; }

    public static async Task<TestDevice> StartAsync(string name, FakeTimeProvider time, TestDeviceOptions? options = null)
    {
        options ??= new TestDeviceOptions();
        var sandbox = new SandboxFolder();
        var services = new ServiceCollection();
        var logs = new CapturingLoggerProvider();
        services.AddSingleton<TimeProvider>(time);
        services.AddSingleton<IAppPaths>(new AppPaths(sandbox.AppDirectory));
        services.AddSingleton(new FakeDeviceStore());
        services.AddSingleton<IDeviceStore>(sp => sp.GetRequiredService<FakeDeviceStore>());
        services.AddSingleton(new FakeActivityLog());
        services.AddSingleton<IActivityLog>(sp => sp.GetRequiredService<FakeActivityLog>());

        // PRP 08's test and peerLink handlers sit on the same listener and need these stores to be built.
        services.AddSingleton<IRunStore>(new InMemoryRunStore());
        services.AddSingleton<IRollupStore>(new InMemoryRollupStore());
        services.AddSingleton<IGapStore>(new InMemoryGapStore());
        services.AddSingleton<IRawSampleGate>(new InMemoryRawSampleGate());
        services.AddSingleton<ISettingsStore>(new InMemorySettingsStore());
        services.AddSingleton(new FakeLocalSystemInfo { Hostname = name.ToLowerInvariant() + ".example.lan", UserName = options.UserName });
        services.AddSingleton<ILocalSystemInfo>(sp => sp.GetRequiredService<FakeLocalSystemInfo>());
        services.AddSingleton(logs);
        services.AddSingleton<ILoggerFactory>(logs);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));

        // PRP 12: the clock check never reaches a real time server or this PC's Windows time status in a test.
        services.AddSingleton<ISntpQuery>(new FakeSntpQuery(time));
        services.AddSingleton<ITimeSyncStatusSource>(new FakeTimeSyncStatusSource(time));
        services.AddSingleton<IClockCheckStore>(new InMemoryClockCheckStore());
        services.AddNetworkTesterWindowsPlatform();
        services.AddNetworkTesterEngine();

        // Registered last, so a test handler replaces the product handler of the same purpose.
        foreach (var handler in options.ExtraHandlers)
        {
            services.AddSingleton(handler);
        }

        if (options.Connector is { } connector)
        {
            services.AddSingleton(connector);
        }

        var provider = services.BuildServiceProvider();
        var device = new TestDevice(name, sandbox, provider, time);
        try
        {
            await device.InitialiseAsync(options);
            return device;
        }
        catch
        {
            await device.DisposeAsync();
            throw;
        }
    }

    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    /// <summary>Enter a code on THIS device for <paramref name="server"/>'s window.</summary>
    public Task<PairingOutcome> PairWithAsync(TestDevice server, string code) =>
        AsyncAssert.CompletesAsync(Pairing.PairAsync(server.Address, code, CancellationToken.None));

    /// <summary>Completes when the window reaches a state matching <paramref name="match"/>.</summary>
    public Task<PairingWindowState> WaitForWindowAsync(Func<PairingWindowState, bool> match)
    {
        var done = new TaskCompletionSource<PairingWindowState>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, EventArgs e)
        {
            if (match(Pairing.Window))
            {
                done.TrySetResult(Pairing.Window);
            }
        }

        Pairing.WindowChanged += OnChanged;
        OnChanged(null, EventArgs.Empty);
        return AsyncAssert.CompletesAsync(done.Task.ContinueWith(
            t =>
            {
                Pairing.WindowChanged -= OnChanged;
                return t.Result;
            },
            TaskScheduler.Default));
    }

    /// <summary>Pins each device on the other directly, as if they had paired earlier.</summary>
    public async Task PinMutuallyAsync(TestDevice other)
    {
        await Devices.UpsertPeerAsync(other.AsPeer(), CancellationToken.None);
        await other.Devices.UpsertPeerAsync(AsPeer(), CancellationToken.None);
        Pins.Pin(other.Identity.Fingerprint, other.Identity.Id);
        other.Pins.Pin(Identity.Fingerprint, Identity.Id);
    }

    public PeerDevice AsPeer() => new(
        Identity.Id, Name, System.Hostname, Address, "127.0.0.1", Identity.Fingerprint, "1.0.0", 1, Time.GetUtcNow(), "a.lee",
        DialDirections.Both, false, null, null, null);

    /// <summary>A dial of <paramref name="purpose"/> from this device to <paramref name="server"/>.</summary>
    public Task<DialOutcome> DialAsync(TestDevice server, string purpose) =>
        AsyncAssert.CompletesAsync(Dialer.DialAsync(
            new DialRequest("127.0.0.1", server.Port, purpose, purpose == ControlPurposes.Pair ? null : server.Identity.Id, server.Name), CancellationToken.None));

    public async ValueTask DisposeAsync()
    {
        // Disposing the services deletes this device's named KSP key: it must run even when the listener cannot be
        // resolved or stopped (a half-built device), or the key outlives the test run.
        try
        {
            await Listener.StopAsync();
        }
        finally
        {
            await _services.DisposeAsync();
            _sandbox.Dispose();
        }
    }

    private async Task InitialiseAsync(TestDeviceOptions options)
    {
        Get<IAppPaths>().EnsureDataDirectory();
        var identity = await Get<IdentityProvider>().LoadOrCreateAsync(CancellationToken.None);
        await Pins.ReloadAsync(CancellationToken.None);
        if (options.StartListener)
        {
            Listener.Start(options.ListenOn);
            Port = Listener.LocalEndPoint!.Port;
        }

        var local = await Devices.GetLocalAsync(CancellationToken.None);
        await Devices.SaveLocalAsync(
            local! with { Id = identity.Id, Name = Name, AdvertisedAddress = options.AdvertisedAddress, InterfaceAddress = options.InterfaceAddress, ControlPort = Port },
            CancellationToken.None);
    }
}
