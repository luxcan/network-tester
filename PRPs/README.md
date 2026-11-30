# PRPs — Product Requirement Prompts

A **PRP** is a PRD plus curated codebase intelligence plus an agent runbook: the minimum viable packet an
implementing agent needs to ship production-ready code **in one pass**.

> A PRD says *what* and *why*. A PRP adds *where in this codebase*, *with which APIs*, *what will bite you*,
> and *how you prove it works*.

This set covers the **MVP** of Network Tester (`docs/FEATURES.md` § 3, MVP row, and every **[MVP]** tag). Phase 2
and Later items are out of scope, but no PRP may paint over the seams they need (the platform boundary, the
`TestSpec` `$kind` hierarchy, capability negotiation, `GetSummary`-style peer pulls, the Certify link modal's place
on the Devices toolbar).

## How to use one

```
Implement PRPs/09-timing-udp-echo-connect.md
```

The agent must: read `CLAUDE.md` → read the PRP top to bottom → read every file in its §4 Context (always
`PRPs/ai_docs/contracts.md` first) → follow the §5 task list in order → run the §6 validation loop until every
level passes → tick the §1 definition-of-done boxes → set `status: done` in the front matter.

**Never start a PRP whose `depends_on` are not `done`.**

## Conventions

- Filenames: `NN-slug.md`. **`NN` is a stable id, not a running order.** It was assigned in dependency order for
  this first set; a PRP added later takes the next free number even if it executes earlier. A PRP's number never
  changes — `ai_docs/contracts.md`, other PRPs' `depends_on` and test names cite it. **Execution order is defined
  by § Dependency graph and each row's `Depends on`, never by the number.**
- Front matter (`id`, `title`, `status`, `depends_on`, `milestone`, `confidence`) is authoritative — for this file
  too. Where a table below disagrees with a PRP's front matter, the front matter wins and the table is the bug.
- `status`: `draft` → `ready` → `in-progress` → `done`. `milestone`: `mvp` for this set.
- Template in `templates/prp_base.md`. Shared, reusable context in `ai_docs/`.
- Section shape (match `templates/prp_base.md`): front matter · §1 Goal + Definition of done checkboxes · §2 Why
  (value, what it unblocks, FEATURES/mockup references) · §3 Scope in / out **with the owning PRP for each out**
  · §4 Context (design references, files to read, library/API notes with pinned versions, a **verified gotchas
  table**) · §5 Blueprint (exact paths, signatures from `contracts.md`, ordered task list, pseudocode only where
  the approach matters, integration points) · §6 Validation loop (Level 1 build/format, Level 2 named tests
  `Method_Condition_Expectation`, Level 3 run it) · §7 Anti-patterns · §8 Open questions **with defaults** ·
  *Deviations* (filled while building).
- A PRP that needs a product decision lists it in §8 with a **default**, so an agent is never blocked: it proceeds
  on the default and flags it.
- Every type a PRP creates is listed in `contracts.md` with that PRP as owner. A PRP never creates a type another
  PRP owns; it extends it and says so.
- Every PRP's §6 conforms to PRP 22 (testing strategy): naming, fakes, the impairment proxy, `-c Release`, timing
  traits.
- Cite rule ids (`FEATURES 2.3.1`, `P-8`, `M-6`, `U-7`) rather than paraphrasing a rule into a second copy that will
  drift.

## Index

Rows are in **execution order** (05 now waits for 01 and 04, so it runs after both; 13 runs before 14). Every `Depends on` cell is the PRP's own `depends_on` front matter and is the
complete declared edge list. Group = writer group used to author the PRPs (related PRPs share a group).

| # | PRP | Depends on | Group | Confidence |
| --- | --- | --- | --- | --- |
| 00 | [Foundation & solution scaffold](00-foundation-scaffold.md) | — | 1 | 9/10 |
| 22 | [Testing strategy (living)](22-testing-strategy.md) | 00 | 1 | 8/10 |
| 01 | [Spike — platform proofs and report](01-spike-platform-proofs.md) | 00 | 1 | 6/10 |
| 02 | [Domain model — devices, specs, profiles, limits, display text](02-domain-model.md) | 00 | 2 | 8/10 |
| 03 | [Domain statistics — latency, loss, jitter, throughput, MTU](03-domain-statistics.md) | 02 | 2 | 8/10 |
| 04 | [Domain verdicts, trust badges and findings](04-domain-verdicts-badges-findings.md) | 03 | 2 | 7/10 |
| 05 | [Storage — portable data folder, EF Core SQLite, logs, retention](05-storage-sqlite.md) | 01, 02, 03, 04 | 3 | 8/10 |
| 06 | [Protocol — framing, messages, UDP probe codec, golden frames](06-protocol-wire.md) | 02 | 3 | 8/10 |
| 07 | [Identity, TLS control channel and CPace pairing](07-identity-tls-pairing.md) | 01, 05, 06 | 4 | 6/10 |
| 08 | [Engine host — responder, sessions, caps, leases, runs, peer links](08-engine-host-responder.md) | 04, 05, 06, 07 | 4 | 7/10 |
| 09 | [Timing, UDP echo latency and TCP connect time](09-timing-udp-echo-connect.md) | 03, 08 | 5 | 7/10 |
| 10 | [TCP throughput and latency under load](10-tcp-throughput-under-load.md) | 04, 09 | 5 | 7/10 |
| 11 | [Path MTU discovery (Find MTU)](11-path-mtu.md) | 09 | 5 | 7/10 |
| 12 | [Clock check and peer clock cross-check](12-clock-check.md) | 03, 08, 09 | 3 | 7/10 |
| 13 | [Host metrics on both devices, trust-badge inputs, self-test](13-host-metrics-self-test.md) | 04, 09, 10, 12 | 5 | 6/10 |
| 14 | [Continuous monitoring and reachability state](14-continuous-monitoring-reachability.md) | 04, 09, 12, 13 | 4 | 6/10 |
| 15 | [App shell and design system](15-app-shell-design-system.md) | 02, 05, 08 | 6 | 7/10 |
| 16 | [First launch and Pair device modal](16-first-launch-pairing-ui.md) | 07, 15 | 6 | 7/10 |
| 17 | [Devices table and Edit device modal](17-devices-table-edit-device.md) | 12, 14, 15, 16 | 6 | 7/10 |
| 18 | [Run test modal and Run detail screen](18-run-test-and-run-detail.md) | 04, 10, 11, 13, 15, 17 | 6 | 6/10 |
| 19 | [Link detail, history, Activity, CSV export and Copy summary](19-link-detail-activity-export.md) | 14, 18 | 3 | 7/10 |
| 20 | [Settings — This device, limits, clock, firewall detection, Remove from this PC](20-settings-firewall-remove.md) | 12, 13, 15, 16 | 4 | 7/10 |
| 21 | [Portable packaging and Remove.cmd](21-portable-packaging.md) | 19, 20 | 1 | 7/10 |

**22 is a living PRP.** It depends only on `00`, is referenced by every other PRP's §6, and is never "finished"
ahead of the rest: it builds the shared test harness (UDP impairment proxy, loopback harness, throwaway data
folder, XAML scanning helpers, the "nothing written outside the folder" test) early and every later PRP adds
cases to it.

**01 produces a report, not shipping code.** `docs/spike-report.md` holds the measured numbers and a
proven / not-proven table per OS-dependent feature (contracts.md § 8). PRPs 07, 09, 10, 12, 20 and 21 read it
before they start and record in their *Deviations* any item that was not proven.

## Dependency graph

```
FOUNDATION
00 foundation
├── 22 testing strategy (living; 00 only; every §6 conforms)
├── 01 spike ─────────────────────────────────────┐ (report feeds 05, 07, 09, 10, 12, 20, 21)
└── 02 domain model
    ├── 03 statistics ── 04 verdicts/badges/findings
    ├── 05 storage (01, 02, 03, 04) ─┐
    └── 06 protocol (02) ────────────┤
                                     ▼
ENGINE                    07 identity/TLS/pairing  (01, 05, 06)
                                 │
                          08 engine host/responder (04, 05, 06, 07)
                          └── 09 timing + UDP echo + connect (03, 08)
                              ├── 10 throughput + under load (04, 09)
                              ├── 11 path MTU (09)
                              └── 12 clock check (03, 08, 09)
                                  └── 13 host metrics + self-test (04, 09, 10, 12)
                                      └── 14 monitoring + reachability (04, 09, 12, 13)

APP
15 shell + design system (02, 05, 08)
├── 16 first launch + Pair device (07, 15)
│   ├── 17 devices table + Edit device (12, 14, 15, 16)
│   │   └── 18 Run test + Run detail (04, 10, 11, 13, 15, 17)
│   │       └── 19 link detail + Activity + export (14, 18)
│   └── 20 Settings + firewall + Remove (12, 13, 15, 16)
└──────────── 21 packaging (19, 20) — last
```

The graph draws the spine; **§ Index's `Depends on` column is the complete edge list** (some edges, such as
18 ← 04, are transitive and not drawn).

**Critical path to the MVP:**
`00 → 02 → 03 → 04 → 05 → 07 → 08 → 09 → 10 → 13 → 14 → 17 → 18 → 19 → 21` (01 must finish before 05;
06 runs beside 03–05; 12 runs beside 10 and must finish before 13).

The **demoable** prefix ends at `16` (two devices pair and see each other); the first measured result appears at
`18`; the MVP's "done means" (FEATURES § 3: paired, commissioned in one press, watched continuously, every number
badged) is reached at `19`, and `21` makes it shippable.

## Shared context (`ai_docs/`)

| File | Contents |
| --- | --- |
| `contracts.md` | **The authoritative registry.** Every namespace, public type (file, kind, purpose, owner, extended by), the seam signatures between PRPs (platform ports, store ports, `ITestRunner`/`ITestResponder`, `IRunCoordinator`/`IRunSession`, `IPairingService`, `IPeerDirectory`, `IMonitoringService`), the data files and every table with its owner. Read it first; where a PRP disagrees with it, the PRP is wrong. |
| `protocol.md` | The wire protocol v1 (P-1…P-14): ports, TLS rules, framing, every message and body field, connection kinds and lifetimes, versioning and capability strings, the CPace pairing exchange, the 72-byte UDP probe layout and MACs, negotiation/caps/leases, error codes, dial-error texts, admission rules, timeouts, golden-frame guidance. |
| `measurement.md` | Normative statistics (M-1…M-22): RTT, nearest-rank percentiles and the log histogram, minimum samples, loss/late/duplicates/reordering (RFC 4737, RFC 1982), loss direction, bursts and gaps in ms, RTT jitter headline (RFC 3550 on RTT, mean + worst second), PDV, per-direction delay variation (lower-envelope fit), size classes, level shift, intervals and rollups, connect time, throughput and latency under load, path MTU, the provisional Calls verdict, MVP trust badges, the findings catalogue, the coverage / "Not tested" line, clock check, host metrics, self-test, monitoring. Worked examples. |
| `ui-conventions.md` | Screen → mockup → PRP map, startup order, window anatomy, design tokens (colours, type, metrics), the implicit-style policy, tables, modals (one per concept), inline notices, dots and state colours, charts, MVVM/DI/navigation, display formats, the close prompt, text-scanning XAML tests, accessibility. |

Authority order: `CLAUDE.md` → `contracts.md` → `protocol.md` · `measurement.md` · `ui-conventions.md` →
`docs/FEATURES.md` → `design/mockups/*.dc.html` → the individual PRPs.
