using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Shell;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.App.Features.Pairing;

/// <summary>
/// The ONE Pair device modal (PairModal.dc.html, FEATURES 2.1): Show a code follows <see cref="IPairingService.Window"/>
/// live, Enter a code runs one <see cref="IPairingService.PairAsync"/>. The pairing window opens only when Show a code is
/// pressed and closes again when the modal closes unpaired (G3). The code and the typed address are never logged.
/// </summary>
public sealed partial class PairDeviceViewModel : ModalViewModel<PairDeviceResult>
{
    internal const string WaitingText = "Waiting for the other device…";
    internal const string ClipboardBusyText = "Could not copy: another program is using the clipboard. Try again.";
    internal const string ExpiredText = "The code expired before anyone used it. Press New code to show another.";
    internal const string ClosedText = "Pairing closed after 5 wrong codes. Press Show a code to start again.";
    internal const string EnterHintText = "Enter the address and the 8-digit code";
    internal const string WaitingHintText = "Only one device can pair with this code.";

    private static readonly TimeSpan s_tick = TimeSpan.FromSeconds(1);

    private static readonly string[] s_derived =
    [
        nameof(IsShowTab), nameof(IsEnterTab), nameof(CanSwitchTab), nameof(IsShowTabEnabled), nameof(IsEnterTabEnabled), nameof(IsContacting), nameof(IsAddressInvalid),
        nameof(FooterHint), nameof(IsShowOffVisible), nameof(IsShowCodeVisible), nameof(IsShowEndedVisible),
        nameof(RestartText), nameof(IsEnterFormVisible), nameof(IsPairButtonVisible), nameof(IsStopButtonVisible),
    ];

    private readonly IPairingService _pairing;
    private readonly IDeviceStore _devices;
    private readonly IEngineHost _engine;
    private readonly IClipboardService _clipboard;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;

    private PairingCode? _code;
    private ITimer? _countdown;
    private bool _windowOpened;
    private bool _detached;
    private int _controlPort = NetworkTesterDefaults.ControlPort;
    private int _dataPort = NetworkTesterDefaults.DataPort;
    private string _localName = string.Empty;
    private string _contactingAddress = string.Empty;
    private PeerDevice? _pairedPeer;

    public PairDeviceViewModel(IPairingService pairing, IDeviceStore devices, IEngineHost engine, IClipboardService clipboard,
        IUiDispatcher ui, TimeProvider time, ILogger<PairDeviceViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(pairing);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        _pairing = pairing;
        _devices = devices;
        _engine = engine;
        _clipboard = clipboard;
        _ui = ui;
        _time = time;
        AddressText = string.Empty;
        CodeText = string.Empty;
        CodeAutomationName = string.Empty;
        ExpiresText = string.Empty;
        StatusText = WaitingText;
        Address = string.Empty;
        Code = string.Empty;
        AddressLabel = AddressLabelFor(_controlPort);
        ApplyListening();
        _pairing.WindowChanged += OnWindowChanged;
        _engine.ResponderStatusChanged += OnResponderStatusChanged;
        Closed += OnClosed;
    }

    public override string Title => "Pair device";

    // ===== Tabs =====
    [ObservableProperty]
    public partial PairTab SelectedTab { get; set; }

    /// <summary>Bound two-way to the first TabItem's IsSelected.</summary>
    public bool IsShowTab
    {
        get => SelectedTab == PairTab.ShowCode;
        set
        {
            if (value)
            {
                SelectedTab = PairTab.ShowCode;
            }
        }
    }

    /// <summary>Bound two-way to the second TabItem's IsSelected.</summary>
    public bool IsEnterTab
    {
        get => SelectedTab == PairTab.EnterCode;
        set
        {
            if (value)
            {
                SelectedTab = PairTab.EnterCode;
            }
        }
    }

    /// <summary>The tabs stay switchable unless a pairing is in flight or done.</summary>
    public bool CanSwitchTab => !IsContacting && !IsPaired;

    /// <summary>The selected tab stays enabled (its text must not grey out); the other one follows <see cref="CanSwitchTab"/>.</summary>
    public bool IsShowTabEnabled => IsShowTab || CanSwitchTab;

    public bool IsEnterTabEnabled => IsEnterTab || CanSwitchTab;

    // ===== Show a code =====
    public string ShowOffIntro { get; } =
        "Use this when the other person will type a code on their device. Pairing is off until you press the button, and stays on for 10 minutes.";

    public string ShowCodeIntroBefore { get; } = "Read the address and the code to the person at the other device. They press ";

    public string ShowCodeIntroBold { get; } = "Pair device › Enter a code";

    public string ShowCodeIntroAfter { get; } = " and type both.";

    [ObservableProperty]
    public partial PairShowState ShowState { get; private set; }

    /// <summary>"hq.example.lan", or "hq.example.lan:47300" when the control port is not the default.</summary>
    [ObservableProperty]
    public partial string AddressText { get; private set; }

    /// <summary>"4829 1375".</summary>
    [ObservableProperty]
    public partial string CodeText { get; private set; }

    /// <summary>"Code 4829 1375" (U-15).</summary>
    [ObservableProperty]
    public partial string CodeAutomationName { get; private set; }

    /// <summary>"in 9:42 · works once".</summary>
    [ObservableProperty]
    public partial string ExpiresText { get; private set; }

    /// <summary>"Waiting for the other device…" / "Branch-05 (10.50.0.9) is pairing…".</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; }

    /// <summary>"Listening on ports 47200–47201", or "Not listening: port 47200 is in use".</summary>
    [ObservableProperty]
    public partial string ListeningText { get; private set; }

    [ObservableProperty]
    public partial bool IsListening { get; private set; }

    /// <summary>"A wrong code was tried from 10.50.0.9 · 4 tries left. After 5, pairing closes."</summary>
    [ObservableProperty]
    public partial string? WrongTryText { get; private set; }

    /// <summary>Expired / Closed (§ 8 Q7) or a busy clipboard.</summary>
    [ObservableProperty]
    public partial string? ShowNoticeText { get; private set; }

    public bool IsShowOffVisible => IsShowTab && !IsPaired && ShowState == PairShowState.Off;

    public bool IsShowCodeVisible => IsShowTab && !IsPaired && ShowState is PairShowState.Waiting or PairShowState.Contact;

    public bool IsShowEndedVisible => IsShowTab && !IsPaired && ShowState is PairShowState.Expired or PairShowState.Closed;

    /// <summary>The button under the Expired / Closed notice.</summary>
    public string RestartText => ShowState == PairShowState.Expired ? "New code" : "Show a code";

    // ===== Enter a code =====
    public string EnterIntro { get; } = "Use this when the other device is showing a code. Type what the other person reads to you.";

    /// <summary>"Address of the other device (name or IP; add :port if not 47200)" with this device's control port.</summary>
    [ObservableProperty]
    public partial string AddressLabel { get; private set; }

    public string CodeLabel { get; } = "8-digit code from the other device";

    public string AddressPlaceholder { get; } = "e.g. branch05.example.lan";

    public string CodePlaceholder { get; } = "e.g. 4829 1375";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PairCommand))]
    public partial string Address { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PairCommand))]
    public partial string Code { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PairCommand))]
    public partial PairEnterState EnterState { get; private set; }

    public bool IsContacting => EnterState == PairEnterState.Contacting;

    /// <summary>Red border only once something was typed that is not an address (no red on an empty form, § 8 Q5).</summary>
    public bool IsAddressInvalid => !string.IsNullOrWhiteSpace(Address) && !IsAddressValid;

    /// <summary><see cref="PairingOutcome.Failed.Text"/> verbatim; cleared when either field changes.</summary>
    [ObservableProperty]
    public partial string? EnterFailureText { get; private set; }

    public bool IsEnterFormVisible => IsEnterTab && !IsPaired;

    public bool IsPairButtonVisible => IsEnterFormVisible && !IsContacting;

    public bool IsStopButtonVisible => IsEnterFormVisible && IsContacting;

    // ===== Success (both tabs) =====
    [ObservableProperty]
    public partial bool IsPaired { get; private set; }

    /// <summary>"Paired with Branch-05 · v1.0.0".</summary>
    [ObservableProperty]
    public partial string? PairedHeading { get; private set; }

    /// <summary>"2B90-44AF-1C7D".</summary>
    [ObservableProperty]
    public partial string? FingerprintText { get; private set; }

    /// <summary>"(should match the one on Branch-05's screen)".</summary>
    [ObservableProperty]
    public partial string? FingerprintNote { get; private set; }

    [ObservableProperty]
    public partial string? WhoCanStartText { get; private set; }

    /// <summary>"This link goes through NAT." when the pairing found NAT.</summary>
    [ObservableProperty]
    public partial string? NatText { get; private set; }

    /// <summary>The footer's left hint (§ 5 footer table); empty when the state has none.</summary>
    public string FooterHint
    {
        get
        {
            if (IsPaired && _pairedPeer is { } peer)
            {
                return peer.Name + " now appears on Devices.";
            }

            if (IsShowCodeVisible)
            {
                return WaitingHintText;
            }

            if (IsEnterFormVisible)
            {
                return IsContacting ? "Contacting " + _contactingAddress + "…" : CanPair() ? string.Empty : EnterHintText;
            }

            return string.Empty;
        }
    }

    protected override PairDeviceResult CancelResult => PairDeviceResult.Cancelled;

    private bool IsAddressValid => PeerAddress.TryParse(Address, _controlPort, out _);

    /// <summary>Reads this device's name and ports; the window stays off (nothing opens until Show a code is pressed).</summary>
    public async Task InitializeAsync(PairTab tab, CancellationToken ct)
    {
        SelectedTab = tab;
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(true);
        if (local is not null)
        {
            _localName = local.Name;
            _controlPort = local.ControlPort;
            _dataPort = local.DataPort;
            AddressLabel = AddressLabelFor(_controlPort);
        }

        ApplyListening();
        RaiseDerived();
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsCloseBlocked))
        {
            CloseModalCommand.NotifyCanExecuteChanged();
        }
    }

    // ===== Commands =====

    /// <summary>"Show a code" and "New code": a fresh code replaces the old one.</summary>
    [RelayCommand]
    private Task ShowCodeAsync(CancellationToken ct) => RunSafeAsync(async token =>
    {
        _windowOpened = true;
        WrongTryText = null;
        ShowNoticeText = null;
        await _pairing.OpenWindowAsync(token).ConfigureAwait(true);
        Apply(_pairing.Window);
    }, "Could not show a code", ct);

    [RelayCommand]
    private Task StopPairingAsync(CancellationToken ct) => RunSafeAsync(async token =>
    {
        await _pairing.CloseWindowAsync(token).ConfigureAwait(true);
        _windowOpened = false;
        StopCountdown();
        WrongTryText = null;
        ShowNoticeText = null;
        ShowState = PairShowState.Off;
    }, "Could not stop pairing", ct);

    [RelayCommand]
    private Task CopyAddressAndCodeAsync() => RunSafeAsync(async _ =>
    {
        if (_code is null)
        {
            return;
        }

        var copied = await _clipboard.SetSensitiveTextAsync("Address: " + AddressText + "\r\nCode: " + CodeText).ConfigureAwait(true);
        ShowNoticeText = copied ? null : ClipboardBusyText;
    }, "Could not copy", CancellationToken.None);

    [RelayCommand(CanExecute = nameof(CanPair), IncludeCancelCommand = true)]
    private async Task PairAsync(CancellationToken ct)
    {
        var digits = PairingCode.Normalise(Code) ?? throw new InvalidOperationException("Pair runs only with an 8-digit code.");
        _contactingAddress = Address.Trim();
        EnterFailureText = null;
        EnterState = PairEnterState.Contacting;
        IsCloseBlocked = true;
        try
        {
            var outcome = await _pairing.PairAsync(_contactingAddress, digits, ct).ConfigureAwait(true);
            switch (outcome)
            {
                case PairingOutcome.Succeeded succeeded:
                    SetPaired(succeeded.Peer);
                    EnterState = PairEnterState.Paired;
                    break;
                case PairingOutcome.Failed when ct.IsCancellationRequested:
                    EnterState = PairEnterState.Form;
                    break;
                case PairingOutcome.Failed failed:
                    LogPairingFailed(Logger, failed.Failure);
                    EnterState = PairEnterState.Form;
                    EnterFailureText = failed.Text;
                    break;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stop: back to the form with the fields kept and no failure text.
            EnterState = PairEnterState.Form;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogPairingFailedUnexpectedly(Logger, ex);
            EnterState = PairEnterState.Form;
            EnterFailureText = "Pairing failed: " + ex.Message;
        }
        finally
        {
            IsCloseBlocked = false;
        }
    }

    /// <summary>The footer's Cancel: during "Contacting…" it stops the exchange first (G4), then closes.</summary>
    [RelayCommand]
    private async Task DismissAsync()
    {
        if (PairCommand.IsRunning)
        {
            PairCancelCommand.Execute(null);
            await (PairCommand.ExecutionTask ?? Task.CompletedTask).ConfigureAwait(true);
        }

        Cancel();
    }

    /// <summary>The header ×: refused while a pairing is in flight, like Esc (U-7).</summary>
    [RelayCommand(CanExecute = nameof(CanCloseModal))]
    private void CloseModal() => Cancel();

    [RelayCommand]
    private void Done() => Close(new PairDeviceResult(_pairedPeer?.Id, RunQuickCheck: false));

    [RelayCommand]
    private void RunQuickCheck() => Close(new PairDeviceResult(_pairedPeer?.Id, RunQuickCheck: true));

    private bool CanPair() =>
        !IsContacting && !IsPaired && IsAddressValid && PairingCode.Normalise(Code) is not null;

    private bool CanCloseModal() => !IsCloseBlocked;

    // ===== State =====
    partial void OnSelectedTabChanged(PairTab value) => RaiseDerived();

    partial void OnShowStateChanged(PairShowState value) => RaiseDerived();

    partial void OnEnterStateChanged(PairEnterState value) => RaiseDerived();

    partial void OnIsPairedChanged(bool value) => RaiseDerived();

    partial void OnAddressChanged(string value)
    {
        EnterFailureText = null;
        RaiseDerived();
    }

    partial void OnCodeChanged(string value)
    {
        EnterFailureText = null;
        RaiseDerived();
    }

    private void RaiseDerived()
    {
        foreach (var name in s_derived)
        {
            OnPropertyChanged(name);
        }
    }

    private void OnWindowChanged(object? sender, EventArgs e) => _ui.Post(() =>
    {
        if (!_detached)
        {
            Apply(_pairing.Window);
        }
    });

    private void OnResponderStatusChanged(object? sender, EventArgs e) => _ui.Post(ApplyListening);

    /// <summary>Always on the UI thread (G1). Only a window this modal opened is shown (FEATURES 2.1: never open by default).</summary>
    private void Apply(PairingWindowState state)
    {
        if (!_windowOpened)
        {
            return;
        }

        switch (state)
        {
            case PairingWindowState.Waiting waiting:
                SetCode(waiting.Code);
                StatusText = WaitingText;
                ShowState = PairShowState.Waiting;
                break;
            case PairingWindowState.Contact contact:
                SetCode(contact.Code);
                StatusText = contact.FromName is { } name
                    ? name + " (" + contact.FromAddress + ") is pairing…"
                    : contact.FromAddress + " is pairing…";
                ShowState = PairShowState.Contact;
                break;
            case PairingWindowState.WrongTry wrongTry:
                SetCode(wrongTry.Code);
                StatusText = WaitingText;
                WrongTryText = WrongTryNotice(wrongTry.FromAddress, wrongTry.TriesLeft);
                ShowState = PairShowState.Waiting;
                break;
            case PairingWindowState.Paired paired:
                StopCountdown();
                _windowOpened = false;
                SetPaired(paired.Peer);
                ShowState = PairShowState.Paired;
                break;
            case PairingWindowState.Expired:
                EndWindow(PairShowState.Expired, ExpiredText);
                break;
            case PairingWindowState.Closed:
                EndWindow(PairShowState.Closed, ClosedText);
                break;
            default:
                StopCountdown();
                ShowState = PairShowState.Off;
                break;
        }
    }

    private void EndWindow(PairShowState state, string notice)
    {
        StopCountdown();
        WrongTryText = null;
        ShowNoticeText = notice;
        ShowState = state;
    }

    private void SetCode(PairingCode code)
    {
        if (Equals(_code, code))
        {
            return;
        }

        _code = code;
        AddressText = code.AddressText;
        CodeText = code.DisplayText;
        CodeAutomationName = "Code " + code.DisplayText;
        WrongTryText = null;
        StartCountdown();
    }

    /// <summary>The ONLY place the success panel's text is composed.</summary>
    private void SetPaired(PairedPeer paired)
    {
        var peer = paired.Peer;
        _pairedPeer = peer;
        PairedHeading = "Paired with " + peer.Name + " · v" + peer.AppVersion;
        FingerprintText = peer.Fingerprint.ShortForm;
        FingerprintNote = "(should match the one on " + peer.Name + "'s screen)";
        WhoCanStartText = DisplayText.WhoCanStartTests(peer.DialDirections, LocalName, peer.Name);
        NatText = paired.ViaNat ? "This link goes through NAT." : null;
        IsPaired = true;
    }

    private string LocalName => string.IsNullOrWhiteSpace(_localName) ? "This device" : _localName;

    private void StartCountdown()
    {
        StopCountdown();
        Tick();
        if (_code is not null && ShowState != PairShowState.Expired)
        {
            _countdown = _time.CreateTimer(_ => _ui.Post(Tick), null, s_tick, s_tick);
        }
    }

    private void StopCountdown()
    {
        _countdown?.Dispose();
        _countdown = null;
    }

    /// <summary>Recomputed from the expiry every tick, never counted down (G2): at or past it the code shows as expired.</summary>
    private void Tick()
    {
        if (_code is null || _detached)
        {
            return;
        }

        var left = _code.ExpiresUtc - _time.GetUtcNow();
        if (left <= TimeSpan.Zero)
        {
            EndWindow(PairShowState.Expired, ExpiredText);
            return;
        }

        ExpiresText = "in " + DisplayText.Clock(left, total: null, approximate: false) + " · works once";
    }

    private void ApplyListening()
    {
        var status = _engine.Responder;
        IsListening = status.IsListening;
        ListeningText = status.IsListening
            ? "Listening on ports " + DisplayText.PortRange(Math.Min(_controlPort, _dataPort), Math.Max(_controlPort, _dataPort))
            : ResponderStatusText.StatusLine(status, _time.LocalTimeZone);
    }

    /// <summary>The modal is done (any button, ×, Esc): stop listening, stop a running exchange, close an unpaired window (G3).</summary>
    private void OnClosed(object? sender, EventArgs e)
    {
        Closed -= OnClosed;
        _detached = true;
        _pairing.WindowChanged -= OnWindowChanged;
        _engine.ResponderStatusChanged -= OnResponderStatusChanged;
        StopCountdown();
        if (PairCommand.IsRunning)
        {
            PairCancelCommand.Execute(null);
        }

        if (_windowOpened)
        {
            _windowOpened = false;
            _ = CloseWindowAfterModalAsync();
        }
    }

    private async Task CloseWindowAfterModalAsync()
    {
        try
        {
            await _pairing.CloseWindowAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogCloseWindowFailed(Logger, ex);
        }
    }

    private static string WrongTryNotice(string fromAddress, int triesLeft) => string.Create(CultureInfo.InvariantCulture,
        $"A wrong code was tried from {fromAddress} · {triesLeft} {(triesLeft == 1 ? "try" : "tries")} left. After {NetworkTesterDefaults.PairingMaxWrongTries}, pairing closes.");

    private static string AddressLabelFor(int controlPort) => string.Create(CultureInfo.InvariantCulture,
        $"Address of the other device (name or IP; add :port if not {controlPort})");

    [LoggerMessage(Level = LogLevel.Information, Message = "Pairing failed: {Failure}")]
    private static partial void LogPairingFailed(ILogger logger, PairingFailure failure);

    [LoggerMessage(Level = LogLevel.Error, Message = "Pairing failed unexpectedly")]
    private static partial void LogPairingFailedUnexpectedly(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not close the pairing window after the Pair device modal closed")]
    private static partial void LogCloseWindowFailed(ILogger logger, Exception exception);
}
