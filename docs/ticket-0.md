# Ticket 0 — Feasibility spike

Ticket 0 proves, with measurements, the claims that the design cannot settle on paper. It writes **no product code**: spike code is throwaway, kept on a branch, and only the measured results and decisions return to the documents. Each test has a number to hit; below the "fail" line the stated fallback applies and the named ADR or requirement is changed. Nothing here is solved in words: a row stays open until it has a measured result recorded in `HISTORY.md` and the ADR it unblocks.

**Names**: "Ticket 0" in the other documents means this document and the spike tickets that carry out its proofs: 01–04 (Windows), 34 (global gesture), 35 (Linux) and 36 (macOS); the tickets themselves are numbered from 01 ([tickets](tickets/README.md)).

## Reference machines
- **Main (worst case, reproducible)**: Hyper-V virtual machine, Windows 10 22H2, 2 vCPU, 4 GB RAM, virtual SSD stored on a **SATA SSD** of the host (the host PC's other disk is NVMe). No HDD limit applies: a start-up measured here is a valid measure, not a slow-disk artefact. The thresholds for start-up, memory and Donut latency are measured here.
- **Windows 11**: the owner's desktop PC with two monitors; also used to try the Donut across screens and with different DPI.
- **macOS**: the owner's Mac mini (Apple M1, 8 GB RAM), for M1–M6.
- **Linux**: virtual machines with Ubuntu 24.04 and the current Fedora, for L1–L6.

Timings are the median of 10 runs, cold (after a reboot, or with the file cache dropped for the first run); the machine, Windows build and run count go in the report. Sizes are measured on the final published artifact.

## Part A — Windows (blocks 1.0)

| ID | Test | Measure | Pass | Fail → fallback | Unblocks |
|---|---|---|---|---|---|
| W1 | AppContainer + .NET runtime + libvips worker converts PNG → AVIF from inherited handles | conversion succeeds; Worker has no file path access | succeeds on Windows 11 **and** Windows 10 22H2 | cannot run in AppContainer → **S5 fails: "no network" promise removed from PRD/README**; Job Object + restricted token kept as defence in depth only | ADR 0003, S5 |
| W2 | Network from inside the Worker | TCP connect to a reachable host and a DNS lookup, both attempted | both fail | any succeeds → as W1 | S5 |
| W3 | Handles and seekability | TIFF and AVIF read through inherited handles; a seek-heavy TIFF | works; handle must be seekable | pipe-only input → copy not allowed (ADR 0003; the only copies are the declared spooled browser files, S12), so that format is dropped from 1.0 | ADR 0003, ipc-spec |
| W4 | Worker reads its own files | AppContainer can load Worker, .NET runtime and libvips from the install folder after the installer sets the ACL (read+execute for ALL APPLICATION PACKAGES) | loads with per-user install, no admin | needs admin or another folder → installer redesign | installer |
| W5 | WIC / HEIC inside AppContainer | HEIC decode with the user's WIC extensions; list of extensions actually required | decode works, or a clear message when missing | WIC unusable in sandbox → HEIC not in 1.0 | matrix |
| W6 | libvips content (NetVips.Native) | AVIF write, GIF write (cgif), BMP and ICO codecs, loader list, SVG loader can be disabled, `vips_block_untrusted_set` works | AVIF, GIF write present; untrusted loaders blockable | missing format → removed from the 1.0 matrix or own codec added (BMP, ICO: own decoder/encoder with fuzzing) | ADR 0006, matrix |
| W7 | UI cold start (ReadyToRun + trimming; Native AOT optional) | cold start of the UI on the main reference machine, from process start to the second frame drawn with the window accepting input (median of 10 cold starts) | start ≤ **1.3 s** (revised 2026-11-12 from 1 s after the measures of ticket 03c, see Results) | above → the optimisations of ticket 03c that worked (software rendering, ticket 03d), then Native AOT (ticket 38) as an option, or the threshold is reviewed again with data | ADR 0001 |
| W8 | Installer size | size of per-user installer and portable ZIP with the 1.0 Modules (first estimate from a prototype in ticket 03a, final measure on the real installer in ticket 31) | ≤ 45 MB target; ≤ 60 MB acceptable | > 60 MB → scope or libraries reviewed before 1.0 | PRD |
| W9 | Trimmed Worker | each library marked n.v. (not verified) in the TRD publishes trimmed with warnings as errors | all pass | failing library replaced (e.g. CSV: Sep → CsvHelper) | TRD |
| W10 | In-app Donut: drag over an Avalonia window | OLE drag-over opens an overlay; time from the first drag-enter event received by the window to the first frame of the overlay; whether format information is available before the drop | ≤ 100 ms to overlay; Format known before drop, or "analysing" state works | file list only at drop → Donut offers formats from extension as a hint, marked "analysing" | ADR 0008 |
| W16 | Watchdog and cancel (run in tickets 07b and 08) | a hung Worker is killed within 10 s of missing heartbeat; cancel leaves no partial file; crash leaves none after the next start (journal) | all three | partial files remain → journal logic fixed before 1.0 | S1, S7 |
| W17 | Antivirus behaviour | Microsoft Defender and one other free consumer antivirus (named in the report) on the installer and the app (SmartScreen, heuristics); run on the final installer in ticket 31 (the Sentinel is checked in ticket 34) | no detection, or documented | detections → code signing earlier than 1.2; document | PRD |
| W18 | Installer licence and signing | Inno Setup licence text for the used version read; SignPath Foundation eligibility terms read | both documented | unsuitable → another installer; signing path chosen before 1.0 | TRD |
| W19 | Isolation without the filtering services (Hyper-V VM) | the network probes of W2 (TCP, UDP, DNS, loopback; `run-proofs.ps1` of ticket 01) in five states, each restored afterwards from a VM checkpoint: (a) normal, (b) the three Windows Firewall profiles off, (c) the Windows Firewall service stopped, (d) the Base Filtering Engine stopped (if Windows refuses a stop, the service is set to disabled and the VM rebooted), (e) an outbound allow rule added for the AppContainer profile | every state recorded with the outcome of each probe; probes failing in all five = the block does not depend on the firewall | any probe succeeds in a state → the promise depends on that state; the canary (W20) and the service check become the guard and the README says "checked at start-up", not "always" | S5, ADR 0003 |
| W20 | The network canary notices it | the canary of ticket 07c (probes `local` 127.0.0.1 and `net` 192.0.2.1:443) in the five states of W19, each with a healthy and with a broken sandbox (outbound allow rule), and each online, offline, and with the network adapter disabled (`Disable-NetAdapter`, restored afterwards); the Winsock code of each probe is recorded | `isolated` only where `net` gives `WSAEACCES` and `local` is blocked; `leaked` wherever a probe connects; the codes tell a healthy from a broken sandbox also offline; zero false `isolated`; verdict within 1.2 s | a healthy sandbox that gives `WSAENETUNREACH` offline → `unproven` and the promise hidden there; the owner decides whether to accept it or change the rule; a false `isolated` → the canary is not adopted until there are none | S5, ticket 07c |

## Part A2 — Windows global-gesture spike (for 1.2, does not block 1.0)
Same table layout as Part A. Run in ticket 34. They matter only for the Global Donut (1.2) and for the back Face of the Donut, which 1.0 does not have (at most 8 targets). W11 moved here from Part A for that reason; W11g is its global counterpart.

| ID | Test | Measure | Pass | Fail → fallback | Unblocks |
|---|---|---|---|---|---|
| W11 | Wheel during an in-app drag | mouse-wheel events reach the in-app Donut during an OLE drag | events arrive | not delivered → mouse-only flip (wheel, or an edge zone); Tab only if it also arrives during the drag (to be measured, the focus may stay with the drag source) | ADR 0008 |
| W11g | Wheel events reach the hook during a drag | wheel events seen by the minimal hook while a file drag is in progress | events arrive | not delivered → the global Donut has one Face | ADR 0009 |
| W12 | Minimal mouse hook + non-activating overlay | gesture → overlay latency, cold start | ≤ 300 ms | slower → pre-started lightweight overlay; else 1.2 reduced | ADR 0009 |
| W13 | Sentinel resident memory | private working set at rest, after 10 minutes | ≤ 20 MB | > 20 MB → look for what holds memory; if not fixable, residency stays off by default and the figure is published | ADR 0009 |
| W14 | False triggers | 50 text selections, 50 window drags and 50 file-manager drags with the modifier held | Donut opens on file drags only; 0 opens in the other 100 | opens on others → stricter gesture (longer threshold, file-drag detection), else the global Donut is cut | ADR 0009 |
| W15 | Elevated windows and hook timeouts | drag onto/from an elevated window; callback deadline when the system is loaded | behaviour documented; hook not removed by the system in a 10-minute stress run | removed → hook callback only posts to its own thread | ADR 0009 |

## Part B — Linux spike (does not block 1.0)
Goal: decide whether Linux can ship in 1.x and with which promise. Distros: Ubuntu 24.04 and Fedora (current), as virtual machines.

| ID | Test | Pass | Fail → fallback |
|---|---|---|---|
| L1 | Worker with `no_new_privs` + seccomp (`socket()` only `AF_UNIX`) + Landlock, no privileges | TCP connect, UDP send and DNS lookup all **fail**; opening any path outside inherited descriptors fails; conversion of PNG → WebP works | seccomp fails → no Linux build; Landlock missing (kernel < 5.13) → run with seccomp only and say so; no network block → "no network" promise not made on Linux |
| L2 | Libraries load before Landlock is applied; .NET runtime and libvips work under the restrictions | works | document needed start-up order; otherwise no Linux build |
| L3 | bubblewrap `--unshare-all` as an extra layer: system `bwrap`, inside Flatpak (`flatpak-spawn --sandbox --no-network --forward-fd`), and from an AppImage on Ubuntu 24.04 | works where user namespaces are allowed; failure is detected and falls back to L1 | none needed (L1 is the base) |
| L4 | In-app Donut under X11 and Wayland; drag from the file manager gives usable file list | overlay opens on both | Wayland without it → Donut disabled there, drop zone remains |
| L5 | Global hook on X11; Wayland check (run in ticket 34, 1.2) | works on X11; clearly unavailable on Wayland | feature off, documented |
| L6 | Packaging: Flatpak build and AppImage run on a clean VM; size; `libfuse2t64` need | both start | choose the one that works; document the other |

## Part C — macOS spike (does not block 1.0)
Goal: decide whether macOS can ship in 1.x without depending on an Apple account.

| ID | Test | Pass | Fail → fallback |
|---|---|---|---|
| M1 | Worker signed **ad hoc** with `app-sandbox` + `inherit`, no `network.client`, started with `posix_spawn` | TCP connect and DNS lookup both **fail**; the Worker reads and writes only the inherited descriptors; PNG → WebP works | network not blocked → "no network" promise not made on macOS; descriptors unusable → XPC with `NSFileHandle` tested; neither works → no macOS build |
| M2 | ImageIO and HEIC inside the sandbox | decode works | HEIC not offered on macOS |
| M3 | Gatekeeper with the ad-hoc build on the current macOS and Apple Silicon | "Open Anyway" path works as documented | README instructions corrected |
| M4 | `CGEventTap` with Input Monitoring; behaviour of the permission after an ad-hoc rebuild (run in ticket 34, 1.2) | works; re-grant need documented | global Donut off on macOS |
| M5 | Drag from Finder into the in-app Donut | works | drop zone only |
| M6 | (Only if an Apple account is active) Developer ID signing and notarisation of the same build | works, and the sandbox result does not change | none: notarisation is only distribution |

## Which ticket runs which proof
The tickets are in [tickets/README.md](tickets/README.md).

| Proofs | Ticket |
|---|---|
| W1, W2, W3, W4 | 01 Sandbox spike |
| W5, W6 | 02 Image engine content |
| W7, W9, and a first W8 estimate | 03a Build spike |
| W18 | 03b Licence and signing checks |
| W19 | Issue [#47](https://github.com/AndreaAzzarello/kalei/issues/47) (reference VM, with the package of ticket 01) |
| W20 | 07c Network canary |
| W10 | 04 In-app Donut spike |
| W16 | 07b (hang and cancel) and 08 (journal) |
| W8 (final), W17 | 31 Installer |
| W11, W11g, W12, W13, W14, W15, L5, M4 | 34 Global gesture spike (1.2) |
| L1–L4, L6 | 35 Linux spike |
| M1–M3, M5, M6 | 36 macOS spike |

## Results
Measured or read results, newest first. A row not listed here is still open.

### W16, the Output half (ticket 08, run 2026-12-15)
**Pass on the Windows 11 PC** (tests on the real launcher: AppContainer, Job Object, a Worker that writes to the inherited Output handle). No partial Output file and no journal entry remain after: a Worker that reports `E_IO` after writing, `Cancel` while it writes (the Worker ignores it and is ended after 3 s), a Worker that exits after writing without a final frame (`E_CRASH`). A success leaves exactly one file with its final name and the Source byte-identical. **Crash of Kalei itself:** a process that opened the files like the Broker and was killed leaves the partial file and its journal entry; the next start deletes that file, a look-alike `.kalei-<other guid>.tmp` stays. Two facts measured on the way: a read by position (`RandomAccess.Read`) moves the file offset shared with the Worker through an inherited handle on Windows (the header is read through a second handle); `CreateNew` over a dangling symbolic link creates the file behind it (the temporary name is a random guid, and the final rename never follows a link). Not run: Windows 10 VM, a real full disk.

### W16 and the cold Hello of the Worker (ticket 07b, run 2026-11-15)
Real launcher of ticket 07b (AppContainer without capabilities + Job Object), real Worker published trimmed (not ReadyToRun), kit `E:\KaleiVM-07b` built from the branch of PR #66. Reference VM: Hyper-V Windows 10 Pro 22H2 build 19045.6456, 2 vCPU, 4 GB, Defender on, firewall services running, normal (not elevated) PowerShell. Report valid (no dry run); clean-up of the profile and the folder access confirmed.

**Sandbox proofs: 20 of 20 pass on Windows 10 22H2, and on the Windows 11 PC** (also by the 22 tests on the real process, run locally and on the CI runner). Every "must fail" proof has a control outside the sandbox that worked: TCP to 1.1.1.1:443 (access denied), UDP DNS (no answer), DNS lookup (host unknown) and TCP to a local listener (timeout) all fail inside; file by path, user profile listing and writes to temp and to the Worker folder are denied; a listed handle is readable, an unlisted one is not inherited; a child process is refused; the Worker sees none of the user's environment variables; the 256 MB cap ends an allocating Worker with `E_MEM`; the CPU cap ends a spinning one; the 2 s request timeout gives `E_TIME`; without the set-up nothing starts (`E_SANDBOX`).

**W16, Worker part: pass.** A Worker that stops sending after its `Hello` is killed with reason `Heartbeat` **10.1 s** after the start (limit 10 s plus the poll); a Worker that ignores `Cancel` is ended 3 s after it (outcome `Cancelled` 4.5 s after the start, `Cancel` sent at 1.5 s); the Worker is gone 49 ms after its launcher is killed and at once when it ends normally (kill-on-close). The partial Output file and the journal half of W16 belong to ticket [08](tickets/08-broker-and-output-writing.md).

**Cold `Hello` of the Worker** (method of W7: reboot, 150 s settle, one start; "after Start" is what the handshake timer measures; `Start` is the creation of the sandboxed process):

| Start | uptime | `Start` | after `Start` | total |
|---|---|---|---|---|
| first after the copy | – | 45.3 ms | 671.8 ms | 717.1 ms |
| cold 1 | 150 s | 59.8 ms | 740.8 ms | 800.6 ms |
| cold 2 | 150 s | 53.2 ms | 795.9 ms | 849.1 ms |
| cold 3 | 151 s | 47.3 ms | 757.7 ms | 805.0 ms |
| **cold 4** | 151 s | **523.1 ms** | **4,835 ms** | 5,358 ms |
| **cold 5** | 153 s | **586.2 ms** | **5,387 ms** | 5,973 ms |
| cold 6 | 150 s | 38.8 ms | 694.7 ms | 733.6 ms |
| cold 7 | 151 s | 41.7 ms | 700.1 ms | 741.8 ms |
| cold 8 | 150 s | 40.2 ms | 654.6 ms | 694.8 ms |
| cold 9 | 151 s | 41.5 ms | 685.8 ms | 727.3 ms |
| cold 10 | 150 s | 40.0 ms | 634.1 ms | 674.1 ms |

Cold, after `Start`: min 634 ms, **median 720 ms**, max 5,387 ms (8 of 10 between 634 and 796 ms). Warm on the Windows 11 PC: median 206 ms in total, 183 ms after `Start`. The two slow starts are consecutive and `Start` itself was ten times slower than usual (523 and 586 ms against about 40): the whole VM was slow after those reboots, not the Worker. With the 5 s timeout the start 5 would have failed with a healthy Worker; the 2.5 s review threshold was exceeded, so the handshake timeout was revised to **15 s** (owner decision, 2026-11-15; reasoning in [ipc-spec](ipc-spec.md#watchdog)). Future option, not now: a ReadyToRun Worker (about 700 ms cold against 206 ms warm, mostly JIT), to be measured with the engines in ticket 09a.

**Not verified here**: the firewall-off states (W19, W20; ticket 07c and issue #47); a native allocation (libvips) against the memory cap (ticket 09a): a .NET Worker is stopped by its own GC at 75% of the cap, so the cause `E_MEM` is deduced from the job's peak memory; the W16 Output half on the Windows 10 VM and with a real full disk (run on the Windows 11 PC, see above).

### W7 — Cold-start breakdown on the reference VM (ticket 03c, issue [#56](https://github.com/AndreaAzzarello/kalei/issues/56), run 2026-11-11)
Machine: Hyper-V Windows 10 22H2 build 19045.6456, 2 vCPU, 4 GB, SATA SSD host disk, Defender real-time protection on (the VM's checkpoint "aggiornato"). Code and kit: branch `spike/03a-build` (commits `92efe87` and `8abb070`, throwaway, not merged). Same window, same measure as #47 (process creation to the second animation frame after the window opened), plus phase markers.
- **Method**: six variants, all self-contained ReadyToRun + trimming; reboot before each start, 150 s settle time (uptime at every start 150–151 s), one start, reboot. One unmeasured warm-up start of each variant before the first reboot (it makes Defender scan the new files). Rounds 1–5 ran all six variants, rounds 6–10 only a, b, d (reduced plan to save time: c, e, f have **5** starts instead of 10), 45 valid starts, 0 failed, 0 interrupted. The order rotated every round; variants are compared **in the same round** because the baseline drifts upwards.
- **Variants**: **a** baseline of #47 with the markers; **b** window shown at once with minimal content, full view after the second frame; **c** `Avalonia.Desktop` replaced by `Win32` + `Skia` + `HarfBuzz`, explicit default font, ComboBox filled after the second frame (this removes one assembly, `Avalonia.Desktop.dll`; the baseline never loaded X11, FreeDesktop or Native); **d** ReadyToRun composite, `TieredPGO` off, non-concurrent GC, `UseSystemResourceKeys`; **e** software rendering (`Win32RenderingMode.Software`, no ANGLE/EGL); **f** b + c + d.

| Variant | Starts | Second frame, median (min–max) | Paired difference to a, same round | ≤ 1000 ms | Complete content, median (max) |
|---|---|---|---|---|---|
| a baseline | 10 | **968** (925–993) | – | 10/10 | 968 (993) |
| b window first | 10 | 918 (887–945) | −49 | 10/10 | 986 (1014; 2 of 10 above 1000) |
| c lean start | 5 | 961 (950–974) | +23 | 5/5 | 977 |
| d runtime options | 10 | 1528 (1509–2193) | +578 | 0/10 | 1528 |
| e software rendering | 5 | **811** (776–827) | −150 | 5/5 | 811 |
| f b + c + d | 5 | 1493 (1467–1535) | +530 | 0/5 | 1523 |

- **Where the time goes (baseline a, median from process creation, ms)**: first managed code 210 (apphost, host and CLR start; cannot be split without event tracing), Main 278, AppBuilder 372, Avalonia and Skia platform services 655 (this step alone takes 280), theme loaded 736, window created 810, first layout 883, window opened 892, second frame **968**. By share: up to Main 29%, builder + platform 39%, theme + window + layout + second frame about 31%. CPU time (user + kernel) is about 313 ms of 968: about two thirds of the start is waiting; whether it is disk, Defender scanning image loads or something else was not measured.
- **Reading**: **b** moves the second frame earlier by 49 ms but the complete window arrives 18 ms *later* than in a: no real gain, and the cost is before the window exists. **c** gives nothing (+23 over 5 rounds). **d** is much worse in every phase (first managed code 292 against 210, platform services 427 against 280) with less CPU (211 ms against 313): the 17 MB composite image makes the cold start wait more; the Microsoft pages read (ReadyToRun, compilation and garbage collector settings, trimming options) state no start-up gain for composite, TieredPGO, concurrent GC or system resource keys. **f** inherits d's loss. **e** is the only lever that worked: platform services fall from 280 to 153 ms (−127), the second frame by about 150 ms.
- **Against #47**: the baseline passes here (median 968, max 993) where #47 failed (median 1122.7, min 1020.8, max 1614.8, the first start the slowest). The method differs (warm-up start, rotated order, markers, state of the VM) and the data cannot say which factor weighs. Within this series the baseline rises from 925 ms (round 1) to 993 ms (round 10), about 7 ms per round, cause not measured.
- **Not verified**: Native AOT; software rendering on a PC with a GPU (Donut latency, animation, CPU; ticket [03d](tickets/03d-software-rendering-vs-gpu.md)); whether ANGLE on the VM already ran on a software Direct3D adapter; the cause of the drift and of the gap to #47; a lighter theme than Fluent (about 230 ms are spent in theme, window creation and layout; not tried); the embedded font Bricolage Grotesque, which is not in the spike and may add time in the real window (ticket 10a). The "ReadFile" counter in the raw data counts only read calls, not mapped images, so it says nothing about disk. c, e and f have 5 starts, so their medians are indicative.
- **Owner decision (2026-11-12)**: the W7 threshold is revised to **1.3 s** and the UI ships with ReadyToRun + trimming; see the next section.

### W7 — Decision after ticket 03c (2026-11-12)
- **Threshold revised**: cold start of the UI on the main reference machine (2 vCPU, 4 GB, SATA SSD, Defender), **median of 10 cold starts at the second frame ≤ 1.3 s** (was 1 s).
- **Why**: the cold start is the worst case (first start after a reboot on the weakest machine). The value measured for ReadyToRun + trimming goes from about 970 ms (files already scanned by Defender, ticket 03c) to about 1120 ms (first start after the copy or install, #47), and both stay under 1.3 s with a headroom of 332 ms and 177 ms. The 1 s limit was an initial value that was not derived from data. It was revised after the measures, on 2026-11-12, with the figures above.
- **Warm target**: none existed in the documents; the 418 ms of the Windows 11 PC (ticket 03a) is a measurement, not a target, and it stays recorded as such.
- **Consequences**: the UI is published with ReadyToRun + trimming; Native AOT is no longer mandatory and stays an opportunistic trial after the CI of ticket [39](tickets/39-ci-github-actions.md) (ticket [38](tickets/38-native-aot-trial.md)), with the numbers to beat on the VM (baseline 968 ms, software rendering 811 ms, same kit, no automatic sign-in needed). Software rendering is **not** adopted; ticket [03d](tickets/03d-software-rendering-vs-gpu.md) compares it with the GPU on the Windows 11 PC. Open risk: the Bricolage Grotesque font is not in the spike and may raise the time in the real window; it is measured again when the real window exists (ticket [10a](tickets/10a-main-window-file-card.md)).

### W1, W2, W3, W4, W7, W8 and W10 — Reference VM (issue #47, run 2026-11-11)
Machine: **Hyper-V VM, Windows 10 Pro 22H2 build 19045.6456, 2 vCPU, 4 GB** (host disk: SATA SSD). Screen 958×925 at 100% (96 DPI), one screen. Windows Firewall service and BFE running, the three profiles on, no third-party firewall, Microsoft Defender the only antivirus, no .NET SDK. The report records the token as not elevated and not a member of Administrators. Internet reachable (controls of W2). Package: the spikes of tickets 01, 03a and 04 published self-contained and run by one script outside the repository; the sanitised report was composed on the host from the raw state files (no user name, computer name or personal path; checked by search). .NET 10.0.13, libvips 8.18.7.
- **W1, W2, W3, W4 pass on Windows 10 22H2** (15 pass, 0 fail, 0 inconclusive, exit 0): AVIF 4,202 bytes and WebP 9,780 bytes from inherited handles in AppContainer + Job Object, checked in pixels; TCP, UDP, DNS and loopback fail inside and succeed outside; TIFF 887 seeks and AVIF 226 through seekable handles; the Worker loads after the `icacls` grant with no administrator rights; filesystem by path denied (0 of 6), memory cap 2 GB, timeout, no child process, kill-on-close (7 ms and 0 ms). Details and the AVIF size difference with Windows 11: [ADR 0003](adr/0003-worker-sandbox-and-handle-passing.md#result-on-the-reference-vm-issue-47-w1w4-2026-11-11). ADR 0003 and 0006 are now accepted for both systems; the stopped-firewall states stay open (W19, W20).
- **W8 pass on Windows 10 22H2**: the trimmed Worker starts and its 10 smoke tests pass (10 of 10, "ALL PASS"). The size estimate is machine independent (42.7 MB, above).
- **W7 FAIL for ReadyToRun + trimming against the original 1 s threshold (revised to 1.3 s on 2026-11-12: the median of 1122.7 ms below passes it; see the two W7 sections above)**: the window of the spike `AotWindow`, 10 cold starts (reboot before each, 150 s for the desktop to settle, then one start; the same window and the same measure, process creation to the second animation frame, as on the Windows 11 PC): 1614.8, 1234.8, 1054.6, 1394.1, 1140.1, 1036.9, 1111.8, 1066.5, 1133.6 and 1020.8 ms. **Median 1122.7 ms** against the 1000 ms threshold (min 1020.8, max 1614.8): all ten starts are above it, the first the slowest. The 418 ms of the Windows 11 PC is warm on 16 CPUs and not comparable. Native AOT is not measured (ticket [38](tickets/38-native-aot-trial.md)); **ADR 0001 unchanged, the decision is open**: ticket [03c](tickets/03c-w7-cold-start-breakdown.md) (issue [#56](https://github.com/AndreaAzzarello/kalei/issues/56)) first breaks the start down into phases and tries optimisations without AOT, then the owner chooses between AOT, a revised threshold and optimisation.
- **W10 pass, criterion 1 of ticket 04**: 10 valid cold rows (first drag-enter of each new process; one screen at 100%, render scaling 1.00): frame2 **median 32.2 ms, max 53.5 ms**; frame1 median 19.3 ms, max 28.4 ms; **10 of 10 under 100 ms**; ring inside the window 10 of 10; drops Copy with the source unchanged 10 of 10; the Format is known before the drop (hint from the extension, header sniff `png`; one `.jpg` that is a PNG was recognised). Limits of this series: every drop was **one file** (the `files` column is 1 in all rows, the kit asked for the 5 samples), so the file-list cost is the one-file case; one screen, so nothing about scaling (that is the Windows 11 result); whether the VM was rebooted before this series is not recorded, each run is a new process on a warm file cache like the Windows 11 series. The owner saw a median of 31.4 ms in a first round at the screen; that round's log was deleted when the script restarted the phase (kit bug below), so the 10 rows are from the second round and 31.4 ms is not in the data.
- **Temporary automatic sign-in (a W7 aid, removed)**: the system task reported `ok`, "LSA secret removed" and "Winlogon values restored and verified" (15:52 UTC, not forced). The report's own check of the Winlogon registry values did not run, because the VM had already been returned to its checkpoint, which removes everything anyway.
- **Kit bug (not product code, outside the repository)**: the final script hung in the W10 phase and then crashed, and a restart repeated W10. Cause, reproduced on the host with the real files: the raw drop-log lines are read with `Get-Content`, and in Windows PowerShell 5.1 those strings carry the properties `PSPath`, `PSDrive` and others; `ConvertTo-Json -Depth 8` expands them (one line is 1.7 KB at depth 2, 440 KB at depth 4, unbounded at depth 8; cast to text it is 58 bytes), so `w10.json` was never written and the phase never counted as done. The end of the crash (probably out of memory) and the original error text were not seen. Fix: cast the lines to `[string]`. The firewall kit of W19 does not use that code.
- **Not verified**: W19 and W20 (stopped-service and allow-rule states, canary); third-party firewall or antivirus other than Defender; HEIC through WIC; Native AOT; Donut with the 5 sample files and with scaling on the VM; the Winlogon registry check after the sign-in cleanup.

### W10 — In-app Donut spike (ticket 04, run 2026-11-10)
Machine: **Windows 11 dev PC — to repeat on the reference VM (Hyper-V Win10 22H2, 2 vCPU, 4 GB), issue [#47](https://github.com/AndreaAzzarello/kalei/issues/47)**. Three monitors: index 0 1920×1080 at 100% (primary), index 1 3840×2160 at 300% (its right edge touches the left edge of index 0), index 2 1920×1080 at 100% (right of index 0). Avalonia 12.1.6, .NET 10. Code, 32 tests of the pure logic (pass) and scripts: branch `spike/04-donut` (not merged). Logs hold only extensions, Formats, sizes and timings.
- **Latency (first drag-enter of each new process; warm file cache, not a rebooted machine; frame2 = second frame tick after the first drag-enter handler call, the figure compared with 100 ms)**:

  | Series | Valid cold rows | frame2 median | frame2 max | frame1 median | ≤ 100 ms |
  |---|---|---|---|---|---|
  | monitor 0, 100% | 6 | 26.0 ms | 27.9 ms | 17.3 ms | 6/6 |
  | monitor 1, 300% (window also over monitor 0) | 4 | 24.5 ms | 26.1 ms | 16.5 ms | 4/4 |
  | window across the edge between monitors 0 and 2, both 100% | 5 | 30.2 ms | 31.4 ms | 20.6 ms | 5/5 |
- **Missing rows explained (not "the first run is not logged")**: the first version wrote each row from a 1 s timer after the drag-enter, and with `--exit-after-drop` the window closed about 0.5 s after the drop, so a drop within roughly 0.5 s of the drag-enter exited before the row was written. Of the 10 + 5 + 12 processes, 15 left a row. Re-entries of the same process (7 rows, frame2 3–10 ms, warm) had been counted in the first summaries and lowered the medians; the table above excludes them. Fixed on the spike branch (row written at the second frame, column `enter`, `run-cold.ps1` repeats a run without a valid row, `-Exe` for a published build). The series above come from the first version; **no series has the 10 valid cold runs the criterion asks for**.
- **Format known before the drop (pass)**: at drag-enter the window already gets the file list and names (`TryGetFiles`, about 7 ms), so the extension hint is ready in about 11 ms and a header sniff of 16 bytes (about 1–2 ms, after the overlay is up) already identifies the Format (it recognised a `.jpg` that is a PNG). An unknown extension shows the hub as "analysing". Nothing needs to wait for the drop.
- **Drop is Copy and the source is untouched (pass)**: 27 of 27 drops in the three series report `Copy` and leave the first file unchanged (SHA-256 before and 500 ms after, size, last-write time).
- **Scaling proof (second run, log v2, 2026-11-10; monitor 0 set to 150%, then 200%; monitor 2 at 100%)**:

  | Series | Valid cold rows | frame2 median | frame2 max | frame1 median | ≤ 100 ms | Ring inside window |
  |---|---|---|---|---|---|---|
  | monitor 0, 150% | 10 of 10 processes | 36.0 ms | 43.5 ms | 25.1 ms | 10/10 | 10/10 |
  | 150% / 100%, window across the edge of monitors 0 and 2 | 5 (7 re-entries excluded) | 28.0 ms | 38.8 ms | 19.3 ms | 5/5 | 5/5 |
  | monitor 0, 200% | 5 | 28.2 ms | 33.0 ms | 18.7 ms | 5/5 | 5/5 |
  | 200% / 100%, window across the edge of monitors 0 and 2 | 5 of 5 attempts | 26.3 ms | 27.2 ms | 18.2 ms | 5/5 | 5/5 |

  Drops: 25 of 25 `Copy`, source unchanged 25 of 25. Seen by eye in every round, at 150% and 200%, also with the cursor on the 100% half and on the edge between the monitors: ring whole and centred on the cursor. The 150% series has the highest median (36.0 ms, max 43.5 ms), well under 100 ms; no cause measured.
- **Why the recorded screen differs (0 at 150%, 2 at 200%)**: `screenIdx` and `screenScaling` come from `Screens.ScreenFromVisual`, called when the row is written; the Avalonia documentation says only that it returns the screen containing the visual. The straddle mode centres the window on the edge between two screens, so both halves are nearly equal in size (at 200%: 1800 px wide, about 900 px on each side) and which screen is "the one containing it" can fall either way; the rule Windows uses to pick it (largest intersection) is our reading, not checked. The window's own scale (`renderScaling`) stayed the one of monitor 0 (1.50 and 2.00) in every row, because the window never moved to another monitor. **Not explained**: the pair "index 2, scaling 2.00" does not match monitor 2 (100%); the order of `Screens.All` may differ, not verified. The ring position does not depend on it: it comes from the cursor in the window's own units (`e.GetPosition`) and the window `Bounds`, never from the screen index.
- **Placement (pass)**: ring fully inside the window in 25 of 25 valid rows at 100%, 150%, 200% and 300%, and with the window across two screens of equal and of different scale. In the 200% series on monitor 0 the window (900×620 DIP = 1800×1240 px) is taller than the 1080 px screen, so `windowStraddles` was true there without any second monitor involved.
- **Consequence for the main window (ticket [10a](tickets/10a-main-window-file-card.md))**: the spike window (900×620 DIP) did not fit a 1920×1080 screen at 200%, whose usable area is about 960×540 DIP before the taskbar. Initial and minimum size of the real window must fit 1366×768 at 100% and 1920×1080 at 200%, with no clipped content; added to the criteria of 10a.
- **Not verified here**: the reference VM (Windows 10 22H2) and cold timings (criterion 1), measured later: pass, see "Reference VM" above; the first series (100%, 300%) have fewer than 10 valid rows each.
- **ADR 0008**: no fallback taken, unchanged. Criteria 2, 3, 4 and 5 of ticket 04 pass. Criterion 1 passed on the reference VM on 2026-11-11 (median 32.2 ms, 10 of 10), so ticket 04 and issue [#5](https://github.com/AndreaAzzarello/kalei/issues/5) are complete.

### W7, W8 and W9 — Build spike (ticket 03a, run 2026-11-10)
Machine: **Windows 11 dev PC — to repeat cold on the reference VM (Hyper-V Win10 22H2, 2 vCPU, 4 GB), issue [#47](https://github.com/AndreaAzzarello/kalei/issues/47)**. Windows 11 build 26300, 16 logical CPUs, .NET SDK 10.0.402, Avalonia 12.1.6. Code and results: branch `spike/03a-build` (not merged).
- **W7 not verified for Native AOT.** `dotnet publish -p:PublishAot=true` restores and compiles (AXAML and compiled bindings included) and stops at "Platform linker not found": the MSVC "Desktop development with C++" workload is not installed. Owner decision: do not install it; the AOT publish is to be tried on a GitHub Actions Windows runner in ticket [38](tickets/38-native-aot-trial.md) (analysis of the runtime advisory first, see the [TRD](TRD.md)), and [ADR 0001](adr/0001-avalonia-net10-aot-ui-only.md) stays as it is until then.
- **W7 fallback measured: ReadyToRun + trimming works.** A window with one AXAML view starts in a **median of 418 ms** (min 408, max 489, 10 runs; the first run after publish took 489 ms), from process creation to the second animation frame after the window opened. **Warm** (file cache not dropped, no reboot) on a 16-CPU PC: not the cold 2 vCPU figure of the threshold (≤ 1 s), so it does not pass or fail W7; it only shows the fallback is far from the limit here.
- **W8 first estimate: 42.7 MB zipped** (target 45 MB, limit 60 MB): app 23.5 MB (folder 55 MB) + Worker 19.2 MB (folder 44 MB, libvips alone 18 MB), without `.pdb`. Both include a .NET runtime; sharing it would cut the total. Final measure on the real installer: ticket 31.
- **W9 pass after two replacements.** Run A (libraries as in the TRD): NetVips, Sep, CsvHelper 34, System.Text.Json, System.Xml, Markdig, ReverseMarkdown and HtmlSanitizer give no trim warning; **YamlDotNet's typed serializer gives 29 warnings and MiniExcel gives 3**. Run B, with warnings as errors: YamlDotNet through `YamlStream` (no type reflection) passes; XLSX through Sylvan.Data.Excel 0.5.8 (MIT) for reading plus an own minimal writer passes (Sylvan's own writer fails with IL2060/IL2067). A smoke test for every library, run **on the trimmed binary**, passes 10 of 10. Decision: **CSV library is Sep**; MiniExcel is replaced.
- **Not verified here**: Native AOT. Cold start on the VM and the trimmed Worker on Windows 10 22H2 were measured later: W7 **failed** there against the original 1 s threshold (median 1122.7 ms; threshold revised to 1.3 s on 2026-11-12), W8 passes; see "Reference VM" and the W7 sections above.

### W1, W2, W3 and W4 — Sandbox spike (ticket 01, run 2026-11-10)
Machine: **Windows 11 dev PC — to repeat on the reference VM (Hyper-V Win10 22H2, 2 vCPU, 4 GB), issue [#47](https://github.com/AndreaAzzarello/kalei/issues/47)**. Windows build 10.0.26300, 16 logical CPUs, .NET 10.0.13, NetVips 3.2.0, libvips 8.18.7; Windows Firewall service and BFE running, all profiles on, no loopback exemption for the spike profile; third-party firewall or antivirus not inspected. Code, 15 tests (all pass) and `results/report.json`: branch `spike/01-sandbox` (not merged). Every "must fail" proof has a positive control outside the sandbox that succeeded; a failed control is reported as inconclusive, never as a pass. Details and the mechanism: [ADR 0003](adr/0003-worker-sandbox-and-handle-passing.md#result-of-the-sandbox-spike-ticket-01-w1w4-2026-11-10).
- **W1 pass (Windows 11).** AppContainer with no capabilities + Job Object, handles from `PROC_THREAD_ATTRIBUTE_HANDLE_LIST`: PNG 1600×1200 to AVIF (5,075 bytes) and to WebP (9,780 bytes), output decoded and checked by the launcher. Windows 10 22H2: pass, see "Reference VM" above.
- **W2 pass (Windows 11), S5 holds here.** TCP to 1.1.1.1:443: socket access denied; UDP DNS query to 1.1.1.1:53: no answer in 4 s; DNS lookup: host unknown; TCP to a listener on 127.0.0.1: timeout. Controls: all four succeed outside the sandbox. Windows 10 22H2: pass, see "Reference VM" above (normal firewall state only; W19 and W20 are still open).
- **W3 pass (Windows 11).** Handles are seekable: a 4096×4096 tiled deflate pyramid TIFF (6 levels, 24 regions read from the deepest level to the first) took 887 seeks, an AVIF 226. No Format needs removing. Windows 10 22H2: pass, same seek counts.
- **W4 pass (Windows 11).** Before the grant the Worker does not start (exit `0x80008085`); after `icacls` read and execute for ALL APPLICATION PACKAGES (`S-1-15-2-1`) on a folder the user owns, the Worker, the .NET runtime and libvips load. No administrator rights. Windows 10 22H2: pass.
- **Also shown**: filesystem access by path denied (0 of 6 allowed, 6 of 6 outside); Job Object memory cap 2 GB (out of memory at 1,472 MB), timeout kill (4 s), child processes refused, Worker gone within 3 ms of the app exiting or being killed. LPAC is not needed.
- **Measures (warm, median of 10)**: 46 ms from process creation to the first message, about 80 ms to convert, about 190 ms for the whole Worker run, 119 MB peak private memory. Not cold-start timings.
- **Not verified**: cold timings of the Worker; stopped Firewall services or third-party firewall; HEIC through WIC inside the sandbox (stays with ticket 18); a Worker started from the installer-set folder (ticket 07b and 31).

### Network isolation and the firewall (primary sources, read 2026-11-10; plan for W19 and W20)
- **What Microsoft documents**: AppContainer isolation is done by WFP filters: the "Windows Application Isolation" sublayer ("These filters apply to applications running in an App-Container and requires App-Container network capabilities"), "UWP default" and "AppContainer loopback" block filters, and the Base Filtering Engine adds and removes the filters. Sources and quotes: [ADR 0003](adr/0003-worker-sandbox-and-handle-passing.md#what-enforces-the-network-block-microsoft-documentation-read-2026-11-10).
- **What Microsoft does not document** (none of the four pages read says it): the behaviour of AppContainer network access with the Windows Firewall service or the BFE stopped, the profiles off, or a rule or policy that allows the traffic (fail-closed or fail-open). **Not verified**: our test on Windows 11 ran with the BFE and the firewall service running and all profiles on.
- **Consequence**: W19 and W20 above, issue #47 for the VM runs, ticket [07c](tickets/07c-network-canary.md) for the canary, and the promise "no network" worded as "checked at start-up on your PC" until they pass.

### W5 and W6 — Image engine content (ticket 02, run 2026-11-10)
Machine: owner's Windows 11 PC, .NET SDK 10.0.402, NetVips 3.2.0, NetVips.Native.win-x64 8.18.7 (libvips 8.18.7). Outside the sandbox. Code and run output: branch `spike/02-image-engine` (not merged into main). 17 tests, all pass; a missing feature is asserted as absent.
- **W6 pass, with two losses.** Present and read back with pixels decoded: PNG, JPG, WebP, TIFF, GIF write (`gifsave`), AVIF write (AV1, brand `avif`). Absent: BMP, ICO (no native codec, so ticket 17 writes them), ImageMagick, JPEG 2000/XL, PDF.
- **Blocking works**: SVG loader disabled by `Operation.Block` (checked by behaviour); `BlockUntrusted` blocks SVG and leaves trusted loaders; no other untrusted loader is compiled in.
- **W5 partial**: WIC decodes a HEIC here (HEIF extension present); libvips cannot (no HEVC in libheif), so HEIC goes through WIC as planned. **Not verified**: the strictly required extensions, the decode in the sandbox, Windows 10 22H2.
- Image Format set for 1.0 written into the [conversion matrix](conversion-matrix.md): BMP, ICO and HEIC leave 1.0 until tickets 17 and 18 confirm them.

### W18 — Installer licence and signing (ticket 03b, read 2026-11-10; no machine needed)
- **Inno Setup 7.1.1**: licence read; use for any purpose is permitted, free; the site only asks commercial users to buy a licence. Pass. Owner decision: the installer counts as binary redistribution, so the Inno Setup copyright and web address go into THIRD-PARTY-NOTICES (ticket 30). Details and links: [TRD](TRD.md).
- **SignPath Foundation**: terms read; requires an existing public release, MFA for all team members, manual approval of every release, a "Code signing policy" on the home page; the Foundation is the publisher and may refuse. Result: **needs the owner to apply**, after a first public release; the owner will apply then, and 1.0 may ship unsigned (requirements recorded in ticket 32). The `/apply` form and the supported CI are **not verified**.
- **Mayenne Sans**: original `OFL.txt` **not found**, and **not needed**: only Bricolage Grotesque (OFL 1.1, declared by its authors) is cited, with no mention of the ancestor font.

Dependencies after the spikes: the solution skeleton needs 03a; the sandbox launcher needs 01; the image Module needs 02; the in-app Donut host needs 04; the installer needs 01, 03a and 03b.
