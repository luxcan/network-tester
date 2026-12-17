# Network Tester: field-test checklist (two real PCs)

The automated suite proves everything that one PC can prove. This list is the rest: the Level 3 checks the
PRPs could not run without a second PC, a person, administrator rights or a real link. Work top to bottom;
later sections assume the pair made in section 2.

**Set-up:** PC **A** (here called `HQ`) and PC **B** (`Branch-02`), each with its own copy of
`NetworkTester-<version>-win-x64.zip` unzipped to a writable local folder such as `C:\Tools\NetworkTester`
(see `docs/deploy.md`). Keep both windows at the default size, not maximised. Steps marked **(admin)** need
someone with administrator rights; undo each one afterwards. On any failure: note the step, take a
screenshot, and use **Copy summary** on the run (Run detail) or the Activity row.

## 1. First start and no trace (each PC)
- [ ] First start creates only `data\networktester.db` (+ `-wal`, `-shm`) and `data\identity.key`. (PRP 05, 21)
- [ ] Devices tab shows the empty state and "This device: <hostname> · listening on <ip>:47200". (16)
- [ ] (admin) Copy the folder into `C:\Program Files\NetworkTesterTest` and run it: it refuses with the Program
      Files text. Delete the copy. (05, 15)

## 2. Pairing (PRP 07, 16)
- [ ] A › Pair device › Show a code: code, countdown ticking, "Listening on ports 47200–47201".
- [ ] B › Enter a code with a wrong code: "The code did not match… (4 tries left)"; A shows a wrong try from B's IP.
- [ ] B with the right code: success on both; the fingerprints match each other; both leave the empty state.
- [ ] Copy the code, press Win + V: the code is **not** in clipboard history.
- [ ] Close A's modal while a code shows, then B tries it: "… is not pairing right now, or its code expired…".
- [ ] B › Enter a code against A with A's app closed: "Network Tester is not running there."
- [ ] (admin) Add a temporary inbound DROP rule for TCP 47200 on A: B gets "No answer on port 47200 after 5 s…",
      not a wrong-code text. Remove the rule.
- [ ] From a third, unpaired PC: `Test-NetConnection <A> -Port 47200`. Within 5 min A's Activity shows
      "Refused connections · from <ip> · not a paired device". (19)
- [ ] Copy A's `data\` folder to a different Windows user (or PC) and start it there: a new identity, an
      "identity changed" row, and B drops it silently.

## 3. Monitoring and device states (PRP 12, 14, 17) — leave both apps open 15 min
- [ ] A's row: Up with a ticking age; RTT, Loss and Jitter appear; Clock "±x ms".
- [ ] Status strip shows "Clock: synced ±x ms" within a minute (domain-joined PC).
- [ ] Close B's app: A's row turns hollow grey "Not running · app closed since hh:mm" at once; Run test greyed.
- [ ] Unplug B's cable for 10 s: one Outage gap of about 10 s, still Up. Unplug for 3 min: amber after ~60 s,
      red after ~2 min.
- [ ] Sleep A for 2 min: a HostDown gap, not an Outage.
- [ ] `powercfg /requests` does not list Network Tester while only monitoring.
- [ ] Link detail (click B's name): five cards, chart with p50 and band, today's runs; 24 h / 7 d / 30 d re-query;
      the closed-app period reads "app closed at Branch-02", not an outage. (19)
- [ ] Settings › Rename A: B's Devices table shows the new name within a minute. (20)

## 4. Tests (PRP 09, 10, 11, 13, 18)
- [ ] Quick check A → B: live Run detail, RTT chart grows each second, completes with findings and the
      "Not tested: …" line.
- [ ] Latency 5 min, window minimised: the PC does not sleep (`powercfg /requests` lists the app while running,
      not after). Status strip shows "Latency · Branch-02 · m:ss of 5:00"; Stop ends within 1 s, "partial".
- [ ] During a run, close B's app: A ends "Stopped: app closed at Branch-02 · partial".
- [ ] Throughput 400 Mbit/s, 10 s each way, on a 1 Gbit/s LAN: both directions ≈ 400 Mbit/s; Task Manager on both
      PCs agrees and never goes above; Stop drops traffic at once.
- [ ] Above 50 % of the link speed: red box and the stronger tick; changing the rate clears the tick.
- [ ] Reverse direction still works with A's firewall blocking all inbound for the app.
- [ ] CPU burner on B during throughput: B's busiest core is high and the CPU-bound badge fires for B.
      Copy a large file over the same NIC: "other traffic" shows it.
- [ ] Per-second host metrics for **both** PCs are stored; on Wi-Fi the connection reads Wi-Fi with a signal.
- [ ] With a 5 % loss tool (e.g. clumsy) on B's inbound: the loss direction reads HQ → Branch-02.
- [ ] (admin) Block UDP 47201 inbound on B: the run ends unreachable, not 100 % loss. Remove the rule.
- [ ] (admin) Lower one PC's MTU (`netsh interface ipv4 set subinterface "<name>" mtu=1400 store=active`):
      Commission link shows Find MTU 1,400 B, and both Activity logs show it. Restore `mtu=1500`.
- [ ] Commission link through a real bottleneck (100 Mbit/s port or shaped queue): the loaded increase shows on
      that direction only, and latency after load returns to idle.
- [ ] Save notes on a run, reopen it from Activity: notes kept. Export CSV opens in Excel; Copy summary pastes
      cleanly into Notepad.

## 5. Clock (PRP 12)
- [ ] Disconnect the network: the clock status turns "Unverified" naming the server.
- [ ] (admin) Move A's clock by 2 s (`Set-Date`): within 2 s Red "The clock stepped by 2.0 s at hh:mm"; a running
      test shows the red badge. Re-sync afterwards.
- [ ] If a site runs non-English Windows: the clock card still shows the right source and sync state.

## 6. Settings, firewall and removal (PRP 20, 21)
- [ ] Settings matches the mockup card for card; port 80 → "Enter a port from 1024 to 65535."; a port in use →
      the in-use message with a working "Use …" link.
- [ ] Heavy tests per hour 6 → 4, Save: Activity logs the change; B's 5th heavy test in the hour is refused.
- [ ] Ports to open (for IT): shows this exe's real path and ports; Copy puts the same text on the clipboard.
- [ ] Let Windows create its first-listen rules, then Remove from this PC…: one UAC prompt, "Removed N Windows
      Firewall rules…"; `wf.msc` shows none for the exe. Say No to UAC once: the cancelled text.
- [ ] Close the app, run `Remove.cmd`; decline UAC once ("Administrator approval was not given…", nothing removed).
- [ ] Kill the app in Task Manager, then run `Remove.cmd`: the leftover `NetworkTester-…` key under
      `%APPDATA%\Microsoft\Crypto\Keys` is reported removed.
- [ ] After Remove and deleting the folder: nothing named Network Tester remains (firewall, `%APPDATA%` keys,
      `%LocalAppData%`, `%TEMP%`, Start menu, registry).

## 7. Optional
- [ ] Unzip to a FAT32/exFAT USB stick and start once: the database opens (spike report § 9).
- [ ] Windows 10 or Windows Server site builds: pairing and a Quick check succeed (TLS 1.3 or 1.2).
