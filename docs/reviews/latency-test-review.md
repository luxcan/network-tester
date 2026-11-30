# Latency test review (28 Nov 2026)

Three independent reviews (fault coverage, method, troubleshooting), consolidated and checked against FEATURES.md by a fourth. Nothing here is applied to FEATURES.md yet.

### 1. Verdict

No, not on its own. The method is sound. Stopwatch-only RTT, subtracting the responder's turnaround, the loss split by direction, the RFC definitions, sample-count guards and the trust badges are all right, and the timing is far more precise than WAN links need. As a 60-second sample of an idle path it reliably finds random loss down to about 0.1%, which direction is losing, dropouts of 40 ms or more, the RTT level, jitter and PDV present at that moment, reordering, duplicates, a blocked UDP port, and faults on the test PC itself.

The trouble is that every probe is small (72 B), evenly spaced, best effort, on one flow, during one quiet minute. The faults that most often spoil calls over IPsec and SD-WAN are of four kinds:
- **Packet size:** MTU and fragmentation problems.
- **Load:** queues that fill when the link is busy.
- **Time of day and rare events:** busy hours, rekeys, failovers.
- **Which flow or class the traffic is:** ECMP members, SD-WAN steering, QoS.

The Latency test cannot see any of these.

Two of those groups are already covered elsewhere in the design:
- Load is covered by Commission link (2.3.4).
- Time is covered by continuous monitoring. It records the data, but nothing in the MVP interprets it.

The bigger practical risk is the result screen. The only built-in threshold is "loss < 0.5%" (2.1), so the verdict can say "Healthy" on a link with 0% loss and call-breaking jitter or gaps, and it never says what it did not test.

Four small changes would make it a good enough light test:
- add a large-packet check,
- fix how the headline jitter figure is defined,
- judge the verdict against call-level thresholds, not loss alone,
- state on every result what was not tested.

### 2. What it catches, partly catches, or misses

| Problem | Verdict | How or why | Covered instead |
|---|---|---|---|
| Steady random loss | Catches | 3,000 probes: zero losses means under about 0.1% (95% confidence). Quick check (about 600 probes) can only show under about 0.5%, which is the threshold itself. | Monitoring, over hours |
| Which direction loses | Catches (totals) | The responder counts what it received. A single burst cannot be given a direction. | – |
| Dropouts of 40 ms to 3 s during the run | Catches | Loss episodes and longest burst, but counted in packets, not milliseconds. In monitoring only gaps of 3 s or more are labelled "outage". | Monitoring |
| Jitter, PDV | Catches, with a caveat | The RFC 3550 estimator is an exponential average weighted to the last ~16 packets. "The" headline value is not defined, and the final value describes only the last ~0.3 s. Quick check can never show PDV or p99 (it needs 1,000 samples and has about 595). | – |
| Reordering, duplicates | Catches | RFC 4737, serial-number arithmetic | – |
| RTT level, long route or hairpin | Partly | The number is shown, but there is nothing to judge it against | Matrix (Phase 2) |
| Path change or SD-WAN failover during the run | Partly | Visible as a step on the timeline, but the summary blends both halves. The per-direction envelope fit (2.3.12) splits only on clock steps, not path steps. | Route markers (Phase 2) |
| Test-PC faults (Wi-Fi, client VPN, CPU, timers, minimised window) | Catches | Trust badges in 2.3.0 and 2.3.7 | VM and power-plan badges (Phase 2) |
| UDP blocked by a firewall | Catches | "Responder unreachable on UDP 47201". "Return path blocked" (responder got everything, initiator got nothing) has no wording of its own. | – |
| TCP answered by a middlebox (SD-WAN, WAN optimiser) | Partly | Both numbers are collected in the same run, but the badge is Phase 2 | 2.3.2 / 2.3.7 (Phase 2) |
| MTU or fragmentation black hole on IPsec, GRE or SD-WAN | Misses | 72 B probes. The spec never says whether echo probes set DF ("don't fragment"), so even the "Large" 1400 B preset can be fragmented and reassembled, which hides the fault. | Find MTU (2.3.8). The links include IPsec VPN, so by the Q7 rule it is MVP and part of Commission link, but not part of Latency or Quick check. |
| Bufferbloat (latency under load) | Misses, by design | The link is idle | Commission link (2.3.4) |
| Policing, shaping, burst drops (video frame bursts) | Misses | 40 kbit/s, paced | TCP throughput partly. UDP fixed-rate (Phase 2). |
| Busy-hour congestion | Misses in a snapshot | One quiet minute | Monitoring records it. There is no hour-of-day view, and rollups do not store the direction split. |
| Rare or periodic events (IPsec rekeys, failovers) | Mostly misses | A 60 s run catches an every-10-minutes event about 10% of the time | Monitoring. Raw samples are kept 30 days, but pattern detection is Phase 2. |
| One bad ECMP/LAG member, per-flow SD-WAN balancing | Misses (luck) | One 5-tuple, so one hash | ECMP badge, throughput only (Phase 2) |
| QoS class (EF/AF41 policed, remarked, or a small queue) | Misses | Probes are DSCP 0 (best effort) | DSCP check 2.3.10 (Later) |
| SD-WAN application-aware steering | Misses | UDP 47201 is not "Teams" to a DPI engine | None |
| NAT rebinding mid-session | Risk | 2.7.6 learns the source port once. In monitoring, a "run that never ends", a rebind could read as 100% loss. | None |
| NAT or firewall idle timeout | Misses | Probes never go idle. This matters little for media, which does not idle. | None |
| IPv4 and IPv6 taking different paths | Misses | One address family per run, and it is not shown | None |
| Duplex mismatch | Misses | Needs load | Throughput retransmits; Diagnose (Phase 2) |

### 3. Recommended changes

None of these add registration fields. Every suggested new probe stays under the 256 kbit/s "heavy" floor in 2.7.2, so no new confirmation is needed.

**Must**

| # | Change | Reason |
|---|---|---|
| M1 | **Large-packet check inside Latency and Quick check.** Every 10th probe goes at 1,300 B (clamped to 1,472 B on IPv4, 1,452 B on IPv6) with DF set, and its echo also goes back with DF. Fill the padding with random bytes. Report loss and RTT per size class. Compute the headline RTT, jitter and PDV from the small probes only: large packets add serialisation delay and would inflate PDV on slow links. Add a finding: "Large packets lost, small fine: MTU or fragmentation likely. Run Find MTU." Treat WSAEMSGSIZE ("message too large") as a finding, as 2.3.8 does. State in 2.3.1 that echo probes set DF, including the Large preset. Record Q7 as decided "yes", since IPsec is a stated link type. | The design itself calls MTU "the most common commissioning failure on tunnels", and call video is 1,000-1,300 B packets. The cost is about 55 kbit/s extra, so the total stays under 100 kbit/s and the session stays light. |
| M2 | **Define the jitter headline.** Report the mean of J over the whole run plus the maximum J in any 1 s interval, with PDV as the co-headline. Add a unit test with a spike in the last second. | As written, the headline can say "Healthy" after a jittery minute, or show a spike for a good one. |
| M3 | **Judge the verdict against a built-in "Calls" threshold set, not loss alone.** For example: loss < 1%, no gap over 200 ms, RTT p95 < 150 ms, PDV < 50 ms. Label it provisional. The verdict names the failing metric ("Not good for calls: PDV 72 ms, limit 50"). Judge any jitter limit on per-direction jitter (2.3.12), because RTT jitter sums both legs. | Today "Healthy" means only "under 0.5% loss". |
| M4 | **One fixed coverage line on every latency result:** "Idle link, 72 B and 1,300 B best-effort packets (DSCP 0, UDP 47201), 60 s at 10:42. Not tested: load (run Commission link), QoS classes, other times of day (see monitoring)." | Stops a green result from closing a ticket that the test could not judge. It costs one sentence. |

**Should**

| # | Change | Reason |
|---|---|---|
| S1 | Quick check at **50 pps for 30 s** (about 1,475 samples), still about 40 kbit/s | p99 and PDV become valid, and the zero-loss bound drops from about 0.5% to about 0.2%. |
| S2 | A loss confidence bound ("0 of 2,995: under 0.1% at 95% confidence"; Clopper-Pearson when the count is not zero) | Keeps a 600-probe zero from reading as strongly as a 3,000-probe zero. |
| S3 | **Report gaps in milliseconds.** Count gaps of 200 ms or more. Add a "too late for a call" count: RTT above min + 200 ms, computed from the stored raw data. In monitoring, label 0.2-3 s gaps "dropout", separate from 3 s outages. | These are what call users hear. No protocol change is needed. |
| S4 | **The responder returns its received-sequence list (a bitmap of about 375 B) and its per-packet receive times in Result.** | Gives each loss episode a direction ("the 09:14 burst was Branch-02 → HQ"). It also closes a gap none of the reviewers spotted: 2.3.12 needs the responder's receive time, but the probe layout in 2.3.1 carries only the turnaround. |
| S5 | **A level-shift check on min RTT:** more than 20% for 5 s within a run, or for 2 min in monitoring. Give statistics per segment, split the 2.3.12 envelope fit at the step, and put a marker on the chart ("RTT level changed 8 to 23 ms at 09:14"). Use the same trigger as 2.3.9. | It is a pure Domain function. It catches failovers and path changes, and keeps the summary honest. |
| S6 | Bring the **middlebox badge** (connect min below 0.5 × UDP min) into the MVP | Both values are already in the same run, and SD-WAN and WAN optimisers are in scope. |
| S7 | **Rotate probes across 4 source ports, round-robin.** Report per-flow loss and p50, plus a badge "one flow of 4 impaired: ECMP/LAG member or SD-WAN path". Admission (2.7.6) must accept a small set of ports per session. | Catches "some calls bad, some fine" at no extra bandwidth. |
| S8 | **NAT rebinding:** accept a new source port only for a probe with a valid MAC and a sequence number above the highest seen. Log it as an event, not as loss. | Mainly protects monitoring, which never ends. The sequence check keeps replays from turning the responder into a reflector. |
| S9 | Add **per-direction received counts** to the minute rollups now | Morning congestion is usually one direction. Adding a column later means a migration and lost history. |
| S10 | **Expose duration (1 / 5 / 10 min) and packet size** in Run test for the Latency profile. Today the Voice-like and Large presets cannot be reached from any screen. | Ten minutes is already inside the responder cap. It catches events every few minutes. |

**Nice (later or Phase 2)**
- Small random variation in monitoring send times (±30% of the interval): fixed 10 pps can lock in step with timer-driven events. Keep fixed 20 ms for on-demand runs, which matches voice packet timing and the RFC 3550 estimator. Fix the citation: periodic sampling is RFC 3432, Poisson is RFC 2330 / RFC 7679.
- Warm-up by time as well as count: the longer of 5 probes and 1 s after the first echo.
- Separate "return path blocked" wording when the responder received everything and the initiator got nothing.
- An hour-of-day heat map of p95 and loss.
- Bring periodic-pattern detection into the MVP. It can wait: raw samples are kept 30 days.
- VM and power-plan badges. Read NIC speed and duplex at both ends.
- Show the address family tested; offer an option to test both.
- Spread the 10 connects across the run. Show DNS resolve time.
- Hairpin check, both-ends-initiate, idle-gap probe, SIO_TIMESTAMPING spike.
- A video-like burst pattern, with UDP fixed-rate in Phase 2, because it is heavy on small links.

### 4. Where the reviewers got it wrong

- **"Path MTU discovery is Phase 2":** this was in the brief, and all three reviewers worked from it. By the design's own Q7 rule, IPsec in the link list makes Find MTU MVP and part of Commission link already. The real gaps are that it is not in Latency or Quick check, and that DF on echo probes is unspecified.
- **Coverage, NAT rebinding and idle timeout as "must":** this overstates it. A rebind inside a 60 s private site-to-site run is rare; the risk is in monitoring, so it is a should. Idle timeouts barely affect media, which never idles.
- **Coverage, Poisson schedule by default for Latency:** wrong for on-demand runs. A fixed 20 ms interval matches voice packetisation and is what the RFC 3550 estimator assumes. Varying the timing belongs in monitoring only.
- **Coverage, "bit-error loss 15-20× higher for 1,300 B":** it is about 13× by on-wire length, and bit-error loss is rare on modern links. Size matters here because of MTU, not bit errors.
- **Coverage and method, "add a configurable data port to mimic Teams":** the data port is already configurable (Settings > This device). A port number does not fool DPI and needs IT firewall changes, so a label (M4) is the right MVP answer.
- **Method, "the time pattern is lost if monitoring keeps only per-minute counts":** raw samples are kept 30 days in hourly chunks (2.5), so episodes can be recomputed later. What is missing is interpretation, not data.
- **Troubleshoot, "RTT jitter < 30 ms" as a call threshold:** RTT jitter sums both legs, so a one-way 30 ms target should be judged on per-direction jitter (2.3.12).
- **Troubleshoot, an expected-RTT field in Edit device:** this adds registration, which the design keeps minimal. Use the Phase 2 matrix comparison instead.
- **Missed by all three:** 2.3.12 per-direction delay variation needs the responder's receive time, which the probe format does not carry (S4). And if mixed sizes are added, the headline statistics must come from the small probes only (M1).

Design reviewed: docs/FEATURES.md (2.1, 2.3.0-2.3.13, 2.4, 2.5, 2.7.2, 2.7.6). No files were changed.