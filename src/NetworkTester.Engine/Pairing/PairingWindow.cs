using System.Security.Cryptography;
using NetworkTester.Domain;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// The Show-a-code state machine (P-7.1–P-7.3): off by default; one fresh uniform 8-digit code, 10 minutes, single
/// use; one exchange at a time; every <c>PairStart</c> counts as a try unless it ends with a verified tagA (G12); the
/// window closes after 5 wrong tries. It alone opens and closes <see cref="PinnedCertificateValidator.PairingWindowOpen"/>.
/// Thread-safe; <see cref="Changed"/> is raised outside the lock.
/// </summary>
internal sealed class PairingWindow(PinnedCertificateValidator pins, TimeProvider time)
{
    private const int CodeSpace = 100_000_000;

    private readonly Lock _lock = new();
    private PairingWindowState _state = new PairingWindowState.Off();
    private PairingCode? _code;
    private byte[]? _prs;
    private int _wrongTries;
    private long _generation;
    private Ticket? _active;
    private Ticket? _committed;
    private ITimer? _expiry;

    public event EventHandler? Changed;

    public PairingWindowState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    /// <summary>Show a code / New code: replaces any old code (which then no longer pairs).</summary>
    public PairingCode Open(string address, int controlPort)
    {
        PairingCode code;
        lock (_lock)
        {
            Discard();
            var digits = RandomNumberGenerator.GetInt32(0, CodeSpace).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
            code = new PairingCode(digits, time.GetUtcNow() + NetworkTesterDefaults.PairingCodeLifetime, address, controlPort);
            _code = code;
            _prs = PairingFrames.Prs(digits);
            _wrongTries = 0;
            _generation++;
            var generation = _generation;
            _expiry = time.CreateTimer(_ => Expire(generation), null, NetworkTesterDefaults.PairingCodeLifetime, Timeout.InfiniteTimeSpan);
            _state = new PairingWindowState.Waiting(code);
            pins.PairingWindowOpen = true;
        }

        Raise();
        return code;
    }

    /// <summary>Stop pairing.</summary>
    public void Close()
    {
        lock (_lock)
        {
            Discard();
            _state = new PairingWindowState.Off();
        }

        Raise();
    }

    /// <summary>
    /// Starts the one exchange the window allows; null with the P-10 code to send otherwise (PairingClosed,
    /// PairingExpired or PairingBusy). The ticket carries its own copy of the PRS, zeroed by <see cref="End"/>.
    /// </summary>
    public Ticket? TryBegin(string fromAddress, string? fromName, out string refusalCode)
    {
        Ticket ticket;
        lock (_lock)
        {
            refusalCode = string.Empty;
            if (_code is null || _prs is null)
            {
                refusalCode = _state is PairingWindowState.Expired ? ErrorCodes.PairingExpired : ErrorCodes.PairingClosed;
                return null;
            }

            if (_active is not null)
            {
                refusalCode = ErrorCodes.PairingBusy;
                return null;
            }

            ticket = new Ticket(_generation, (byte[])_prs.Clone(), fromAddress);
            _active = ticket;
            _state = new PairingWindowState.Contact(_code, fromAddress, fromName);
        }

        Raise();
        return ticket;
    }

    /// <summary>A <c>PairStart</c> arrived: it is a wrong try until its tagA verifies (G12).</summary>
    public void CountTry(Ticket ticket)
    {
        lock (_lock)
        {
            if (IsActive(ticket) && !ticket.Counted)
            {
                ticket.Counted = true;
                _wrongTries++;
            }
        }
    }

    /// <summary>tagA verified: this try was not a wrong one.</summary>
    public void Uncount(Ticket ticket)
    {
        lock (_lock)
        {
            if (IsActive(ticket) && ticket.Counted)
            {
                ticket.Counted = false;
                _wrongTries--;
            }
        }
    }

    /// <summary>
    /// The point of no return before the peer is stored and pinned: true while the ticket's code is still the window's
    /// code. From here a Close, New code or expiry no longer hides the outcome: <see cref="Succeed"/> still shows Paired
    /// unless a new code is already on screen, and <see cref="Fail"/> (the commit was rolled back) frees the ticket.
    /// </summary>
    public bool TryCommit(Ticket ticket)
    {
        lock (_lock)
        {
            if (!IsActive(ticket) || _code is null)
            {
                return false;
            }

            _committed = ticket;
            return true;
        }
    }

    /// <summary>
    /// Ends a failed exchange: a counted try leaves WrongTry (or Closed after the 5th), an uncounted one goes back to
    /// Waiting. Returns the tries left. Idempotent.
    /// </summary>
    public int Fail(Ticket ticket)
    {
        int triesLeft;
        lock (_lock)
        {
            if (ReferenceEquals(_committed, ticket))
            {
                _committed = null;
            }

            triesLeft = Math.Max(0, NetworkTesterDefaults.PairingMaxWrongTries - _wrongTries);
            if (!IsActive(ticket))
            {
                End(ticket);
                return triesLeft;
            }

            _active = null;
            if (_code is not null)
            {
                if (!ticket.Counted)
                {
                    _state = new PairingWindowState.Waiting(_code);
                }
                else if (triesLeft == 0)
                {
                    Discard();
                    _state = new PairingWindowState.Closed(_wrongTries);
                }
                else
                {
                    _state = new PairingWindowState.WrongTry(_code, ticket.FromAddress, triesLeft);
                }
            }

            End(ticket);
        }

        Raise();
        return triesLeft;
    }

    /// <summary>
    /// The code is used: the window closes and shows the new peer. A committed exchange whose window was closed or
    /// expired meanwhile still shows Paired; one overtaken by a New code leaves the new code on screen.
    /// </summary>
    public void Succeed(Ticket ticket, PairedPeer peer)
    {
        lock (_lock)
        {
            var committed = ReferenceEquals(_committed, ticket);
            if (committed)
            {
                _committed = null;
            }

            if (IsActive(ticket))
            {
                _active = null;
                Discard();
                _state = new PairingWindowState.Paired(peer);
            }
            else if (committed && _code is null)
            {
                _state = new PairingWindowState.Paired(peer);
            }

            End(ticket);
        }

        Raise();
    }

    private static void End(Ticket ticket) => CryptographicOperations.ZeroMemory(ticket.Prs);

    private bool IsActive(Ticket ticket) => ReferenceEquals(_active, ticket) && ticket.Generation == _generation;

    private void Expire(long generation)
    {
        lock (_lock)
        {
            if (generation != _generation || _code is null)
            {
                return;
            }

            Discard();
            _state = new PairingWindowState.Expired();
        }

        Raise();
    }

    /// <summary>Forgets the code (zeroed), stops its timer and closes the validator's window. Caller holds the lock.</summary>
    private void Discard()
    {
        pins.PairingWindowOpen = false;
        _expiry?.Dispose();
        _expiry = null;
        if (_prs is not null)
        {
            CryptographicOperations.ZeroMemory(_prs);
        }

        _prs = null;
        _code = null;
        _generation++;
        _active = null;
    }

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>One exchange's claim on the window.</summary>
    internal sealed class Ticket(long generation, byte[] prs, string fromAddress)
    {
        public long Generation { get; } = generation;

        public byte[] Prs { get; } = prs;

        public string FromAddress { get; } = fromAddress;

        public bool Counted { get; set; }
    }
}
