# Deploying Network Tester

How to build, deploy, upgrade and remove the portable app (PRP 21; FEATURES 2.7.7, 2.8). Examples use the
placeholders `HQ`, `Branch-02`, `C:\Tools\NetworkTester` and `10.20.0.5`.

## What you get

One zip, `NetworkTester-<version>-win-x64.zip`, and its checksum `NetworkTester-<version>-win-x64.zip.sha256`.
Inside is one folder, `NetworkTester\`, holding `NetworkTester.exe`, the .NET runtime it carries (nothing to
install), the debug symbols (`*.pdb`, so a crash report is readable) and `Remove.cmd`. There is no installer, no
Start-menu or desktop shortcut and no auto-update.

## Build it (development PC)

```powershell
pwsh scripts/package.ps1
```

It publishes a self-contained win-x64 folder (not single-file, not trimmed) into `artifacts/publish/NetworkTester`,
adds `packaging/Remove.cmd`, checks that no `data\`, database, identity key, settings file, Spike file or XML doc
file is in it, and writes the zip and its `.sha256` to `artifacts/`. The version is whatever `<Version>` in
`Directory.Build.props` says; the script only reads it. Rebuilding the same version replaces the zip.

`pwsh scripts/verify-portable.ps1` then proves on a real extract that the app writes nothing outside its folder and
survives an upgrade (add `-NoListen` on a PC whose firewall must not change: the app then cannot listen on the
network, so Windows never asks about it).

## Deploy to a site PC

1. Check the hash: `Get-FileHash NetworkTester-<version>-win-x64.zip -Algorithm SHA256` must print the value in the
   `.sha256` file.
2. If the zip came by e-mail, chat or a browser, unblock it **before** extracting: right-click the zip, Properties,
   tick Unblock, OK (or `Unblock-File NetworkTester-<version>-win-x64.zip`). Otherwise every extracted file carries
   the download mark and Windows SmartScreen warns about the unsigned exe ("Windows protected your PC").
3. Extract to a writable **local** folder, for example `C:\Tools\NetworkTester`. Not under `C:\Program Files` (not
   writable without admin) and not on a network share (the database cannot lock there); the app refuses both and
   says why. From a USB stick, use NTFS or exFAT: FAT32 caps a file at 4 GB, below the database's 5 GB budget
   (`docs/spike-report.md` section 9).
4. Run `NetworkTester.exe` as the signed-in user, no admin. The first start creates `data\` beside the exe with the
   database (`networktester.db`, plus `-wal` and `-shm` while it runs) and the device's identity key
   (`identity.key`, protected for this Windows user).
5. One copy per PC: a second start brings the open window forward. Leave the app open on PCs that other devices
   test, for example `HQ`: a closed app answers nothing.

The first time the app listens on the network, Windows Defender Firewall may ask whether to allow it. Whatever the
answer, Windows creates rules for this exe; Remove deletes them (below).

## Ports to open (for IT)

Only on devices that **other** devices test (for example `HQ`, when `Branch-02` starts the tests), inbound, for the
program `<folder>\NetworkTester.exe`:

| Port | Protocol | Used for |
| --- | --- | --- |
| 47200 | TCP | control: pairing and every test request (TLS) |
| 47201 | TCP | data: connect-time and throughput tests |
| 47201 | UDP | data: latency, loss and MTU probes |

Those are the defaults; the configured values, the exe path and a Copy button are on Settings > Firewall > Ports to
open. A device that only starts tests needs nothing opened. Network Tester never adds or changes a firewall rule.
Example: `Branch-02` pairs with `HQ` at `10.20.0.5`, so IT opens the three ports on `HQ` for its exe.

## Upgrade

1. Close the app.
2. Delete everything in the folder **except `data\`**.
3. Extract the new zip into the same folder (its `NetworkTester\` folder over the old one) and start the app.

Identity, pairings and history are kept. Extracting over the old files without deleting them first also works,
but leaves files the new version no longer ships.

Never copy `data\` to another PC or another Windows user: the identity key will not open there, and the copy
becomes a new device that has to be paired again.

## Remove

1. In the app: Settings > Remove from this PC... (Windows asks for administrator approval once), then close the
   app and delete the folder.
2. If the app will not start: run `Remove.cmd` in the folder, then delete the folder.
3. Folder already deleted? Copy the folder (or only `Remove.cmd`) back to the **same path** and run `Remove.cmd`
   there: firewall rules point at that exact path. If the drive letter has changed (a USB stick on another port),
   run it from the original drive letter, or remove the rules in Windows Defender Firewall with Advanced Security.

`Remove.cmd` deletes every Windows Defender Firewall rule whose program is the `NetworkTester.exe` beside it,
including the ones Windows created from its own prompt, then checks that none is left. It asks for administrator
approval once, and only when there is a rule to delete. It also deletes, as the signed-in user, any temporary key
named `NetworkTester-...` that a crashed run left in this user's key store (see below). It never adds or changes a
rule and touches nothing else. Rules set by IT policy (Group Policy) are counted and left to IT. Exit codes:
0 done, 1 administrator approval not given, 2 something could not be removed, 3 run from a network drive.

## What Windows itself records

The app writes only inside its folder, with one accepted exception: while it runs, its TLS key sits as one named
`NetworkTester-...` key file in this user's key store (`%APPDATA%\Microsoft\Crypto\Keys`), because Windows TLS
cannot use a key held only in memory. The app deletes it when it closes, a crashed run's key is deleted at the next
start, and `Remove.cmd` deletes any that is left. With a roaming profile, a crashed run's key can roam until then.

Windows also keeps its own records that a program ran or was used, for every program: Prefetch, the recently-run
lists (MuiCache, UserAssist, BAM, Compatibility Assistant) and, after you pick a folder in the app's folder dialog
(Export CSV), the dialog's recently-used-folder list (ComDlg32). These are Windows' records, not Network Tester's
files, and they are not removed. Firewall entries in a third-party security product and rules set by IT policy are
IT's to remove.
