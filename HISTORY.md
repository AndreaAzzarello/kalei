# History

Dated entries, newest first, 5–8 lines each, updated at every commit. No sensitive data or personal paths.

## 2026-12-31 — File Explorer shortcut: design (1.1)
- Owner decisions: resident App only on opt-in; release 1.1 before the context menu; no signing required; Ctrl+Shift+K only while Explorer or the desktop is in front.
- ADR 0011, tickets 42–47, PRD, app-flow, design brief, architecture (S11), glossary and settings spec updated. No code.
- Owner decision: Details expands the shortcut's progress window (failed and skipped rows, Retry); no second main window.
- Not verified: everything the spike (ticket 42) measures.

## 2026-12-31 — Ticket 14b, PR 2: after the review
- Test that the scan stops looking at dropped files past the Batch limit; an unused variable removed.
- Published App from clean artifacts: three files converted through "Choose files". A scripted drag did not reach the window: the real drag is left to the manual test.

## 2026-12-31 — Ticket 14b, PR 2: the Donut for a drag of several files
- The files are looked for from DragEnter (headers only, off the UI thread) and the Donut opens with the common Formats; a release on a Slice converts the Batch, with the ring as Cancel all. The drop reuses the same search.
- No Donut, and nothing read before the drop, with a folder or a cloud-only file (also a single one); none above the Batch limit or with no common Format.
- Fixed: a Donut of an earlier drag showed again under the note of a refused one; the scan no longer reads headers past the Batch limit.
- app-flow D1, ticket 14b criterion 4.

## 2026-12-23 — Ticket 14b: criterion 2 measured on the reference VM
- Met for folders (10,000 files: at most 36 ms), not met for loose files: 112 ms at 3,000, 1,095 ms at 10,000, spent inside Avalonia's `TryGetFiles`. Accepted as a known limit for 1.0 (ticket 14b, issue #91). No code change.

## 2026-12-23 — Ticket 14b: a probe that cannot write ended the App
- On the VM `--batch-marks C:\...` (a normal user cannot create a file there): the App ended at the first drag or folder choice. The same for `--startup-marks` and `--drag-marks`. A line that cannot be written is now lost, nothing else.

## 2026-12-23 — Ticket 14b: every file of a Batch failed in the published App
- Manual test: two or more files ended as `E_CRASH`. `System.Threading.Tasks.Parallel` was in the folder but not in `Kalei.App.deps.json`: a manifest left by an earlier publish was reused. Clean builds (CI) were not affected.
- `Directory.Build.targets` makes the manifest again at every trimmed publish (App and Worker); `PublishedDepsTests` failed on both before it.
- A failed row writes the error code before the sentence; a row with the keyboard focus shows it whole.
- Noted on ticket 25: an exception of the App shows as a crash of the converter.

## 2026-12-23 — Ticket 14b, PR 1: second pass on the review
- A dropped Batch kept the drag look for the whole search for files: it goes at the drop.
- The probe counted the start of the App in its first line and not the layout of the list in "loaded": a start line at the drag or at the choice, "loaded" written after layout.
- A failed row's icon is in the error colour.
- Added tests: layout while converting, closing during the search and during the name clash question. Screenshots redone, with the converting state.

## 2026-12-23 — Ticket 14b, PR 1: review (ponytail) and checks
- Unused members removed (`HasSummary`, `ToString` of the row, and `IsFailed`, brought back below for the icon colour). First pass too shallow: see the entry above.
- Release build with warnings as errors, format check, 1242 tests, both publishes with warnings as errors.

## 2026-12-23 — Ticket 14b, step 5: the probe of the UI thread, documents
- `--batch-marks <file>`: longest gap of the UI thread per step (dropped, loaded, converted, closing), numbers only. The 100 ms of criterion 2 are still to be measured on the reference VM.
- app-flow (states 1, 9, D6, edge), design brief (Batch layout), notes in tickets 14b and 25.

## 2026-12-23 — Ticket 14b, step 4: files and folders are dropped
- `DropCheck`: several items or a folder are a Batch; the refusals "one file at a time" and "no folders" are gone, a shortcut alone is still refused. A Batch in the air is not looked at and has no Donut (PR 2).
- Tests of 12b that expected the refusals rewritten; "Choose files" and the Drop zone's screen-reader name speak of files and folders.

## 2026-12-23 — Ticket 14b, step 3: the Batch in the window
- A virtualised list above the card's `ScrollViewer`, which holds the actions in a Batch: rows `Auto,*,Auto`, only the scroller moves (replacing the row definitions from code left it unmeasured).
- To keep two rows of the list at 200% and at 480x440: target label beside the chips, "Show in folder" and "Use the source folder" as icon buttons, in a Batch only.
- "Choose files" takes several, "Choose folder…" takes a folder. Closing during a run hides the window and ends it when the Core has stopped.
- Tests: layout in en and it at three sizes, 10,000 rows (under 40 controls), automation names, edge, focus, arrows, closing; screenshots in both themes.

## 2026-12-23 — Ticket 14b, step 2: the Batch in the ViewModel
- `MainViewModel.Batch.cs` and `BatchRow`: scan and run off the UI thread, progress queued and taken every 100 ms (only the changed rows), Cancel all, Retry (failed and cancelled, same target only), summary and edge.
- A cancelled run with no failure has no edge; a run where every file was skipped keeps the Done edge and says "No file converted" (owner). "Retry (N)" is the label.
- `StopAsync` cancels and waits for the Core: tried with the real sandbox, no temporary file, journal entry or Worker left.
- "No format in common" cannot happen with the shipped image manifest: proved with a made-up catalog.

## 2026-12-23 — Ticket 14b, step 1: the Category of a Batch row
- `BatchItem.Category` (from the header, "other" when not read): the window takes its accent from it.

## 2026-12-23 — Ticket 14a, criterion 6 measured on the reference VM
- 10,000 small PNGs with 1 Worker: all done, Core peak working set 79 MB (limit 500), Worker 28 MB, scan 0.6 s, no journal entry or temporary file left. Three 8000 x 8000: all done, Worker 388 MB.
- Time per file about 160 to 170 ms, estimated from the progress lines: the VM stood still between files 500 and 1,000, so the report's run time is not a measure.

## 2026-12-22 — Ticket 14a, advisor before the pull request
- A dropped link that cannot be resolved for lack of access no longer stops the whole scan. Limits table: Parallel Workers "at least 1". Ticket 14a: the Preview measure with real photographs is deferred.

## 2026-12-22 — Ticket 14a, review (ponytail)
- One finding: a subfolder that would be skipped (hidden, link, too deep) and was also dropped by hand gave a "skipped" row and its files converted. Now it gets no row; test added (it failed before).

## 2026-12-22 — Ticket 14a, documents
- Ticket 14a: the rules decided, what is done and what is not (the 10,000-file run on the VM). Note in 14b: how to call the engine, the manual check of "Apply to all", Retry with only cancelled files.
- Seen while testing (no App file changed; not compared with `main`): headless App tests sometimes fail with "a different thread owns it" (2 of 8 runs of the App tests alone, no App file changed), and `LoaderWhitelistTests` with a file still open (#79).

## 2026-12-22 — Ticket 14a, step 4: measure tool for the reference VM
- `Kalei.SandboxCheck batch-files` and `batch`: a Batch with the real sandbox and Worker, in a process of its own; JSON with time per file, peak working set of the Core process and of the Workers, journal entries and temporary files left.
- Smoke run on the Windows 11 PC (16 CPUs, 2 Workers): 500 small PNGs to WebP, all done, 120.8 ms per file, Core peak 73 MB, Worker 31 MB; three 8000 x 8000: 1.4 s each, Worker 407 MB. The 10,000 run on the VM is still to do.

## 2026-12-22 — Ticket 14a, step 3: the Conversions of a Batch
- `BatchRunner.RunAsync`: in order, at most N at once, one outcome per row; a failure or an exception stays on its row; Cancel ends the running and waiting rows as cancelled; Retry is the same call with the earlier outcomes (failed and cancelled only). One `ClashRule` per run; `Remaining` counts the files not finished, the running ones included.
- Chosen folder: the dropped tree is created just before each file, never through a link already there, never the chosen folder itself again (`E_IO`).
- Parallel writes: Broker and journal share nothing but folders (guid names with `CreateNew`: `ConversionJournal.Begin`, `FileBroker.Open`; final name by a move that never replaces: `BrokeredConversion.Commit`). No change needed; `ParallelBrokerTests` shows it (4 at once, 25 rounds).

## 2026-12-22 — Ticket 14a: Workers started at the same moment failed to start
- Found by the first Batch test with the real sandbox: `E_SANDBOX` on some files. One launcher, 4 starts together: `CreateAppContainerProfile` answered 0x8000FFFF or 0x8007000A (even for a profile that exists) and `CreateProcess` failed with 2. It was there before; nothing started Conversions in parallel until now (the inspection starts up to 2).
- Fix: `WindowsSandboxLauncher.Start` holds one static lock for the whole start, profile included (before, only the handle inheritance). Test `ParallelStartTests` (25 rounds of 4) failed every run before and passed 4 of 4 after. Not covered: two Kalei processes starting at once.

## 2026-12-22 — Ticket 14a, step 2: the targets of a Batch
- `BatchRunner.Offer`: `FormatRule` of the Donut library on the rows that can be converted; none of them: nothing offered, without calling the rule. Faces in the order of `TargetFormats.FaceOrder`.
- `Kalei.Core` now references `Kalei.Donut` (the note of ticket 11 expected it; the library is pure .NET with no dependency). Named `BatchRunner`: the analyser refuses a type ending in "Queue".

## 2026-12-22 — Ticket 14a, step 1: what a drop of files and folders becomes
- `BatchScanner` (Core): files and folders to rows (path, subfolder under the dropped folder, Format, targets, one skip reason), headers only; above the Batch limit `E_COUNT` and no row (it stops at the first row over). Folder walk by hand with `AttributesToSkip = 0` and `IgnoreInaccessible = false`: the defaults would drop hidden and denied entries silently.
- Dropped by hand is taken even if hidden, system or a link; inside a folder those are skipped, links are told from other reparse points by `LinkTarget` (cloud files not tried). A dropped junction is walked, inner ones are not. Same file twice counts once (paths compared without case).
- Limits: files per Batch 10,000 (max 100,000), depth 32 (max 64, the dropped folder is 0), Workers min(cores / 2, 4, 4 GB / Worker memory), at least 1. Tests: `BatchScannerTests` (20), 10,000 and 10,001 with real files.

## 2026-12-22 — Ticket 15, journal recovery with an Output folder that is gone (owner question 3)
- Checked: the recovery never crashed on a folder that is not there, but it deleted the entry (a `DirectoryNotFoundException` counted as "nothing to remove"), so a partial file on a stick pulled out, or on a share that could not be reached, stayed for good when the drive came back. Test `An_entry_whose_Output_folder_is_gone_is_kept_and_the_file_is_removed_when_the_folder_comes_back` failed before the fix (entry lost). Fix: `TryRecover` keeps the entry when the folder does not exist (`Directory.Exists`) and retries at the next start. Cost: an entry whose folder was removed for good stays in the journal folder (a few bytes, one `Directory.Exists` per start). Not measured: how long `Directory.Exists` takes on a share that does not answer (the recovery runs after the second frame, off the window's start, but the Conversions wait for it).

## 2026-12-22 — Ticket 15, step 4: the window's own check after the question (advisor)
- Found by the advisor: the Core looks again at the header, pair, options and size after the answer, but not at the window's own check (the stamp: exists, size, last write, Format). A Source deleted or renamed while the dialog was open ended as E_IO with "Couldn't write the file…", and a different PNG under the limit was converted while the card still showed the old one. Now the model wraps the prompt: after Keep both it compares the stamp again (off the UI thread); if it differs, the answer becomes Skip and the window does what it does for a changed file (back to the Drop zone, "The file changed or was moved. Drop it again."). A Skip the user chose is left alone. Tests: changed and gone, and the user's Skip.
- The Skip line stops at three lines (ellipsis; the whole text stays the accessible name) and the window brings it into view: on the worst card at 560x460 and 480x440 any line makes the card taller than the room, so it scrolls (test `The_Skip_line_on_the_worst_card_is_short_and_within_reach`, both languages, both sizes). `--ask-on-conflict` does not combine with `--drag-marks` (that one matches only its own two arguments): the comment says so and a test covers the argument.

## 2026-12-22 — Ticket 15, step 3: review (ponytail)
- Accepted: the cancellation callback of the dialog posts `Close` only if the window is still visible (the answer may have closed it a moment before); `NameTaken` uses the full path of the folder like the Broker. Nothing else found: Skip opens nothing, the checks run again after the answer, a late file is never replaced, no name reaches a log.

## 2026-12-22 — Ticket 15, step 2: Output folder, dialog and the window behind it
- Card: a one-line Output row (label, folder name or "Next to the source file", Choose folder…), and "Use the source folder" only when a folder was chosen; it replaces the first, taller layout that made the existing `The_worst_card_fits` fail at 560x460 and 480x440 (content 401 against 356 and 336). The picker is `StorageProvider.OpenFolderPickerAsync`; a folder with no local path or a relative one is refused with a line on the card and nothing changes. The folder lives in `MainViewModel.OutputFolder` (memory only) and goes to the Conversion in place of the Source's folder.
- `NameClashDialog` (modal Window, Keep both default with the focus, Tab: checkbox, Keep both, Skip; Esc, the X and Alt+F4 are Skip for this file only; no Replace). Opening and closing it never changes the main window's state: the Conversion stays in Converting, so `IsBusy` already refuses a drop, a second Convert, Remove and a folder change while it is open (tests with `DragDrop` on the window behind it, which the headless platform does not block). The Cancel ring is hidden while it is open. A cancelled token closes it. After Skip the focus goes to Convert (the existing focus rule after Converting) and the line "Nothing converted: name.ext already exists." is a polite live region.
- Button and focus styles moved from `MainWindow.axaml` to `App.axaml` so the dialog shares them (CheckBox added to the focus ring); all App tests green, screenshots of both themes checked (the text on the accent is #151518 in dark, measured).
- `--ask-on-conflict` sets the "ask" mode until ticket 24 has its selector. `ClashRule` asks one question at a time, so parallel Conversions (14a) can share it.
- Tests: `OutputFolderViewModelTests` (15), `NameClashWindowTests` (18), one `DragWindowTests` case (release on a Slice in ask mode: the question comes before the Conversion ends, no ring while it is open); `ScreenshotTests.Clash_shots` writes the Output row and the dialog in light and dark, en and it, with long names, when `KALEI_SHOTS` is set. Documents: ticket 15 (what is proved and what waits for 14a/14b), notes in 24, 14a and 14b, app-flow state 10.

## 2026-12-22 — Ticket 15, step 1: the name clash decided in the Core
- `ConversionRunner` takes an optional `ClashRule` ("ask every time"). After the header, pair, option and size checks and before the Broker opens anything, a taken name (`FileBroker.NameTaken`: the same test as `Commit`, a file, a folder or a dangling link) is put to the rule. Skip returns `ConversionResult.Skipped` (not an error: `ErrorCode` and IPC v1 are untouched; this is also the "clash declined" reason for 14a) with no Worker, no temporary file and no journal entry. Keep both goes on and gets the next free name.
- Because the answer can take minutes, the checks run again after it (`Check`): a Source deleted, moved, changed into another Format or grown over the limit while the question was open ends as E_IO, E_FORMAT or E_SIZE, before anything is opened. A cancelled token while asking ends as E_CANCELLED.
- A name taken by someone else after the answer is never replaced: `Commit` gives it the next number (Keep both may become `(2)`); in ask mode a clash that appears after a "free" check is renamed without asking again (asking would break "the choice is made before the Worker runs"). "Apply to all" lives in the rule, made by the caller for one run, never stored.
- Tests: `NameClashTests` (19): default unchanged (the old tests are untouched; four test fakes only gained the optional parameter), no Worker before the answer, Apply to all per rule, the races, Source changed during the question, chosen folder (also missing and 260+ characters).

## 2026-12-22 — Ticket 13, checks before the push
- Build with warnings as errors, format check, whole suite (1098 tests, Release) and both publishes with warnings as errors, run on the last code commit before the push.
- Warm start on the PC, shipped App (trimmed, ReadyToRun) of `main` (820c4a1) and of this branch, interleaved, 10 rounds after one warm-up each, CPU load measured before every start (average 1 to 3 %, highest 8 %, under the 15 % asked): second frame median 466.0 ms on main (451.6 to 472.6), 458.1 ms on the branch (454.5 to 475.3): -7.9 ms, -1.7 %, under the limit (30 ms or 5 %). Nothing was added to the start path (`LateInspector` still builds its inspector at the first drop).
- Size of the shipped App folder without the Worker: 167,265,638 bytes on `main`, 167,273,298 on the branch (+7,660, +0.005 %).

## 2026-12-22 — Ticket 13, step 6: how long the newest file waits
- `InspectionLimitTests` measures what a burst costs the newest file when the older Workers ignore Cancel (3 runs): with one older inspection in its grace the newest file gets the free slot in 1 to 2 ms; with two older ones both holding a slot it waits 505 to 510 ms (the 500 ms grace), not the 3 s of a Conversion. Typical case: the debounce only (150 ms after the last drop).
- The plan said the superseded Workers are closed before new ones start; the code does not wait for them to end but relies on the limit of two, which gives the same: a cancelled request leaves the queue at once, a cancelled Probe starts no Preview, and a slot comes back only after its Worker has ended. Commit 41bb198 is the final newline of `CancelledLoadTests` (the format check), with no entry of its own.

## 2026-12-22 — Ticket 13, step 5: review (ponytail)
- Accepted: while a drop waits for the debounce the old card is still on screen, so Convert could start on it and the new card would then replace it under the running Conversion. `LoadAsync` now looks at `IsBusy` again after the wait and after the read (a test fails without it: the read of the new file started). Discarded: the tap stream of `InspectionLimitTests` (70 lines for one test; it is what puts the session past its Hello so the Cancel really goes through the grace, which is the figure the owner asked for).

## 2026-12-22 — Ticket 13, step 4: burst with the real sandbox
- `InspectionBurstTests` (real Windows sandbox, scripted Worker, 3 runs green, 0.5 s each): three drops in a row show the last file with its preview, 2 or 3 Workers were started (the Probe and the Preview of the last file, and perhaps the Probe of the first that began before the second drop came; none for the middle one), and every one of them has exited.

## 2026-12-22 — Ticket 13, step 3: debounce of the drops, the header off the UI thread
- `MainViewModel.LoadAsync(path, chosen)`: the first drop is read at once. A drop that comes while another is being read, or within 150 ms of the last one, cancels the older read (its Workers close at once) and waits until 150 ms pass with no newer drop (`Task.Delay` on the model clock), so a burst reads the first and the last file only. A release on a Slice (`chosen`) never waits; Remove during the wait reads nothing and does not throw. The delay sits before the read, so the card and the 12b release path are untouched in the normal case of one file.
- The read is started with `Task.Run`: `LateInspector` continues on the caller when the start-up is already done, so the header of the file (`ReadHeader`, a file read) used to run on the UI thread. A test fails if the inspector is called on the UI thread.
- Found by an existing test (`A_second_drop_replaces_the_first...`, failing 3 times in 3 in the whole App namespace): the lambda of `Task.Run` read `mine.Token` after a newer drop had disposed the source (ObjectDisposedException); the token is now read before. The test fake also answered by call order, which the pool thread no longer guarantees: it answers by path.
- Tests: `LoadDebounceTests` (8, `FakeTimeProvider`, no timers: a timer that is not moved cannot have fired, so "not started yet" is proved by the call list); `DragWindowTests` release on a Slice with a load in progress and a clock that never moves; `CancelledLoadTests` rewritten with events (a launcher that says when a Worker started) instead of two sleeps of 300 ms. `ConvertViewModelTests` moves its clock by the debounce before the reload. Checked: with the debounce set to 100 ms two tests fail; with `chosen` not passed from the window the window test fails (timeout).

## 2026-12-22 — Ticket 13, step 2: at most two inspection Workers
- `FileInspector` has a semaphore of 2 (`MaxWorkers`) round every Probe and Preview; the slot comes back when `WorkerSession.RunAsync` returns, that is after the Worker was ended, so it counts live processes. A request cancelled while it waits, or already cancelled, starts nothing and does not throw; a cancelled Probe no longer goes on to start a Preview Worker (it did before). `LateInspector` (App) used to build a new `FileInspector` for each file, which would have limited nothing: it now keeps one.
- Grace of Cancel for Probe and Preview: 500 ms (`FileInspector.CancelGrace`), passed through the `WatchdogTimes` that `WorkerSession` already takes, so `WorkerSession` is unchanged. They only read and write nothing, so there is nothing to clean up, and a new file must not wait 3 s for an old Worker. Measured in `InspectionLimitTests` (a Worker that answers heartbeats and ignores Cancel, in-process, 3 runs): the cancelled inspection is over in 502, 506 and 507 ms; with the 3 s of a Conversion it would take 3 s.
- `CA1001` is suppressed on `FileInspector` with the reason (a `SemaphoreSlim` whose wait handle is never read holds no operating-system resource).

## 2026-12-22 — Ticket 13, step 1: the test clock
- `Microsoft.Extensions.TimeProvider.Testing` 11.1.0 (test project only, MIT; recorded in the TRD). `ManualClock` of `ConvertViewModelTests` is replaced by `FakeTimeProvider` (same 20 tests, green); nothing in `src` references it.

## 2026-12-22 — Ring click test: the hit test needs a drawn frame (#79)
- The ring click test failed again in CI on `main` (run of the merge of #84, `hit ScrollContentPresenter at 491, 313 bounds of Cancel 422, 67, 90, 40, ring 256, 310, 48, 48`). Cause: `InputHitTest` answers for the last frame the compositor drew, not for the layout. The focus brings Cancel into view and the scroll area moves; the test did jobs and layout (`UpdateLayout`) but drew no frame, so on a slow runner the hit test saw the old positions and hit the scroll area. The input helpers (`MouseDown`, `DragDrop`) render by themselves, which is why only the direct hit test failed.
- Measured after the fix (Release): the ring test alone 200 runs, 0 failures; the whole suite 20 runs with all 16 cores kept busy by 16 spinning processes, the ring test never failed. Two of the 20 runs failed on `LoaderWhitelistTests.A_PNG_claimed_as_JPG_is_E_FORMAT` (`raw.out` still open: #79). Before the fix the failure could not be reproduced here; the cause is shown by the deterministic test instead.
- `HeadlessApp.Settle(window)` (jobs, layout and a rendered frame until nothing is left, fails after 10 rounds) with the reason in its comment; the ring test uses it in place of the three layout passes. `HeadlessAppTests` reproduces the cause with no timing (scroll, layout, hit test): it fails with the same message without `Settle` and passes with it. The ring test still fails if the click does not cancel (checked by removing the Cancel call). Production code untouched.

## 2026-12-22 — Ticket 12b: manual checks passed
- Criteria 6 and 9 on the Windows 11 PC (two monitors, scales 150 and 200 %, Reduce animations, Narrator): all steps ok. Criterion 7 on the VM (Windows 10 22H2, method of ticket 04): second frame median 37.3 ms, maximum 76.4 ms (limit 100), 10 of 10; first run after the copy 44.6 ms. Figures in the ticket.
- `build-kit.ps1` (startup kit and sandbox check): `-Target` is now required, no ticket number is written in the scripts.

## 2026-12-22 — VM kits move to `E:\Kalei\vm-<ticket>`
- The kits and their results now live under `E:\Kalei\vm-<ticket>` (from the VM: `\\tsclient\E\Kalei\vm-<ticket>`); old results are archived in `E:\Kalei\risultati-vm`. `build-kit.ps1` of the startup kit defaults to `E:\Kalei\vm-12b`, that of the sandbox check to `E:\Kalei\vm-07b`; the kit texts and `avvia.ps1` paths follow. Older HISTORY entries and ticket-0 keep the paths of their day. Nothing in `E:\Kalei` was touched.
- Warm start of 12b measured again on a quiet PC (CPU 8 to 19 % during the rounds, 10 alternating rounds): second frame median `main` 472.4 ms, branch 471.8 ms, difference -0.6 ms (-0.12 %), under the limit (30 ms, 5 %).

## 2026-12-21 — Ticket 12b, VM method decided, flaky ring test
- Owner decision for criterion 7: the method of ticket 04 (a new process for each of the 10 runs, no reboots), because it measures the reaction to the drag and not the cold start. `drag.ps1` now reports the first run after the copy (cold files, Defender) on its own, with the median of the other runs; the verdict is on all 10 valid runs. Kit text and the ticket note updated.
- The ring click test did not fail again: 0 failures in 50 runs alone, 10 of the App namespace and 10 of the whole suite (the suite also failed on other tests under load: see #79, comment added with the exact message and frequency). The test already settles the layout and says what it hit.
- Warm start not measured again: the CPU load was 55 to 66 % (another program), over the 15 % the owner asked for.

## 2026-12-21 — Ticket 12b, CI of PR #84: the ring click test
- The `build` check failed once on `A_click_on_the_ring_cancels_and_a_click_anywhere_else_goes_through_to_the_window_buttons`: the point at the centre of the Cancel button hit the scroll area, not the button. It passes alone and in the whole App namespace here (Debug and Release, 3 runs), so the cause is not known; the test now lets the layout settle (three passes: the focus brings the button into view) and its failure messages give the bounds and the element hit.

## 2026-12-21 — Ticket 12b, checks before the push
- Build with warnings as errors, format check, whole suite (1080 tests) and both publishes with warnings as errors, run on the last code commit before the push.
- Size of the shipped App folder (without the Worker), `main` against this branch: 167,144,913 against 167,264,722 bytes (+119,809, +0.07 %). `Kalei.Donut.dll` (28,672 bytes) is now in the build and `Kalei.App.dll` is 69,632 bytes larger: the trimmer keeps the Donut now that the window uses it.
- Warm start on the PC, shipped App of `main` and of this branch, interleaved, after one warm-up each. **The machine was loaded by another program (about 70 % CPU), so the whole-start figures do not settle the limit**: second frame, difference branch minus main: -15.1 ms (10 rounds, an earlier build), +79.6 ms (10 rounds) and +43.5 ms (20 rounds; -63 ms in its first half, +23 ms in its second), medians between 830 and 1,020 ms against 479 ms of 12a on a quiet machine. By phase (20 rounds, medians): window creation +7.9 ms, to the window open +4.3 ms, to the first frame +0.4 ms, to the second frame +1.4 ms: about +14 ms, under the limit (30 ms or 5 %). The overlay, the ring and their texts are built with the window; the Donut itself is made at the first drag. To be measured again on a quiet machine (and by the W7 method on the VM); if it is over, the overlay and the ring become code created at the first drag.
- Documents only in this commit.

## 2026-12-21 — Ticket 12b, step 5: advisor fixes (static state, a load during a drag, the start path)
- Found by the advisor: the window read the static `StartupMarks.DragFile` and marked every first drag, so parallel window tests could write into each other's report and fill the 16-mark table (the failure of #78). The marks file is now a constructor parameter (`App` passes `StartupMarks.DragFile`, the tests pass their own); a window with no file makes no `Mark` call at all.
- A card that finishes loading while a second file is over the window no longer clears the edge or fades the accent under the drag (the drag owns both until it ends, then they come back from the model). A test with a gated inspector fails without the guard.
- The window no longer builds an English `Localizer` in its field initialisers (it read and parsed `en.txt` for every window): the fields are set by the full constructor only.
- The copy test now also checks the Source (SHA-256 and last write) after a release. `drag.ps1` waits 3 seconds after the drag-enter before it closes the App, and the kit text says so.

## 2026-12-21 — Ticket 12b, step 4: review fixes
- Review (ponytail), accepted: a release on a file that will load no longer puts the old accent back before the fade to the new one (it flashed the neutral accent for a moment; a test records every colour of the brush and fails with the old code); the accent is set from the card once the load ends. Unused drag counter and id removed. Discarded: nothing.
- Left as it is, on purpose: `OnDrop` is `async void` as the handler before it was (`LoadAsync` and `ConvertAsync` catch what the Core throws); the two internal test seams of the window (`Reading`, `Sniffer`).

## 2026-12-21 — Ticket 12b, step 3: ring contrast, screenshots, W10 marks and kit, documents
- Ring: `ProgressRingTests` measure the pixels (arc and track at 3:1 or more against bg, both themes, the four Categories; the arc is the accent, the rest the track; without a progress the full track; complete the full arc). Screenshots of the hosted Donut (`DragShotsTests`, only with `KALEI_SHOTS`): analysing, a Slice hot, a refused drag, the ring with and without a progress, English and Italian, both themes; looked at in the session scratchpad, not in the repo.
- W10: `--drag-marks <file>` (`StartupMarks.DragFile`, `DragFileFrom`) writes one JSON line with `dragEnter`, `dragFrame1` and `dragFrame2` after the second frame of the first drag-enter of the process; with no argument the only cost at start is one pattern test of the arguments. `tests/startup-kit/drag.ps1` runs 10 new processes with the owner's hand (method of ticket 04, no reboots) and writes `report-12b`; `build-kit.ps1` copies it.
- Documents: notes in ticket 12b; a note in 14a and 14b (the refusals of several files and folders go with the Batch); design brief ("Progress ring", "Note while a drag is refused"); app-flow D6. Issue #83 (enhancement): the mark for the most common target, for when the Slice at twelve is no longer the preselected one.

## 2026-12-21 — Ticket 12b, step 2: the window hosts the Donut (drag, release, refusals, ring)
- `MainWindow.Drag.cs`: AllowDrop on the window only (the Drop zone no longer takes drops by itself, so the card, Done and Error accept a file too). The Donut is created at the first drag, opens where the drag came in (held 4 DIP inside the window, whole device pixels) and stays there; the Hub alone and "Analysing…" until the header has been read (`FileInspector.Sniff`, off the UI thread, once per drag) and the catalog is ready; then the Slices of `DonutFace.Layout(TargetFormats.For(...))`. The shared accent and the edge are `Other` until the header decides, then the Category, set at once (no `AccentTransition`: a drag that comes to nothing leaves no trace, the Bloom does not turn); a Leave or a Drop puts both back.
- Release on a Slice: `LoadAsync`, then the target, then `ConvertAsync`, only if the file is still what the Slices were made for (same Format, no message on the card, the target is in the list); otherwise it is the normal drop. Release anywhere else: the normal drop. Always Copy (S4); a Drop that arrives after a refused DragOver is checked again. A drag during Converting or Cancelling is refused; over Done and Error it is taken.
- Refusals (several files, a folder, a shortcut, busy): the reason in a note under the cursor during the drag; at the end of any refused drag (release, Esc, out of the window) `MainViewModel.Refuse(key)` and a polite live region; it goes at the next drag or the next change of state. Text, web links and files with no local path are ignored with no message.
- Ring (`ProgressRing`, 48 DIP): outside the overlay, so it takes the pointer while the rest of the overlay takes nothing; arc in the accent with progress, the full track without; never turns; Click and UIA Invoke call the same `Cancel` as the button, disabled while Cancelling, not focusable, not in the tab order.
- Tests (`DragWindowTests`, 33): no Donut before the first drag; analysing then fill-in; edge `Other` until the header (held by a gate, no timer); Leave and Esc leave no trace; the churn of Leave and Enter between elements (fails if the Leave is not deferred); hot Slice; release on a Slice, on the Hub and outside; Format changed; file gone; every refusal; busy; Done and Error; Copy and Move-only; Reduce animations; ring click, Invoke, hit-testing of the overlay; parity of the Donut and the list for the nine sample Formats; Slice 0 is the preselected target for every source Format of the catalog.

## 2026-12-21 — Ticket 12b, step 1: what a drag may carry, where the Donut goes, the header read of a file in the air
- Plan decisions: one header read per drag, in DragEnter, off the UI thread (criteria 1 and 7 need the Format before the drop; DragOver does no I/O); one file at a time, a folder, several files and a shortcut (`.lnk`, `.url`) refused with a message (one text key each, so ticket 14a can replace them); text, web links and virtual files (they do not advertise the file format) ignored.
- `FileInspector.Sniff`: first 64 KB with every share allowed, closed at once, any I/O or access error gives null ("Format unknown", no Slice, the drop takes the normal path). Tests: a locked file, a file open for writing, no lock left behind, a path over 260 characters with Unicode, a folder, a bad name, a host that does not exist.
- `DropCheck.Of` and `DropCheck.Place` (centred on the cursor, 4 DIP from the edges, limits rounded inwards to whole device pixels at 100, 125, 150 and 200%); `MainViewModel.Refuse(key)` (null clears; state and card untouched); strings in English and Italian.
- Step 0 on the headless platform: a drag with real files works (`window.DragDrop`), including a Unicode path. Found: Enter and Leave are raised again every time the cursor passes from one child element to another, even with AllowDrop on the root only, so a Leave must wait one dispatcher turn to tell a real exit; and a Drop is delivered even after a DragOver answered None, so the Drop checks the drag again.

## 2026-12-18 — Ticket 12a, checks before the push
- Warm start on the PC, shipped App (trimmed, ReadyToRun) of `main` and of this branch, interleaved, 10 rounds after one warm-up each: second frame median 479.1 ms on main (min 465.4, max 513.3), 477.3 ms on the branch (min 467.2, max 483.2): -1.9 ms, -0.4 %, under the limit (30 ms or 5 %). Complete start median 517.5 and 515.8 ms. Nothing creates the Donut at start, and the trimmer leaves `DonutView` out of the shipped build, so this figure and the trim check prove nothing about the control: the publish of 12b will.
- Build with warnings as errors, format check, whole suite (1008 tests) and both publishes with warnings as errors, run on the last commit before the push.

## 2026-12-18 — Ticket 12a, step 5: size in a larger container, pointer under the opening scale
- Found by the advisor and confirmed by a failing test: with Stretch alignment the view took the size of its container, so the opening scaled about the wrong point. The view now keeps its own size and is centred.
- The first plan said the hit-test would use the final geometry while the Donut opens. A test shows that the pointer is mapped through the scale (what is hit is what is drawn); the note in ticket 12a is corrected. The Slice index cannot jump, because the scale does not move the angles.
- A test paints a hot Slice, changes the shared accent, and sees the new accent (12b criterion 7 relies on it). Issues #17, #36 and #40 were updated to match the ticket files (12b criteria 8 and 9, ticket 41 as a blocker).

## 2026-12-18 — Ticket 12a, step 4: screenshots and review
- `DonutShotsTests` (writes PNGs only when `KALEI_SHOTS` names a folder): n = 1, 2, 3, 5, 8, both themes, 100/150/200%, rest and hot, English and Italian, and the opening half way and at its end. 94 files looked at in the session scratchpad, not in the repo.
- Review (ponytail), accepted: the test helper gives back the theme and the shared accent colours when its window closes; a test ties `OutlineBrush` of each theme to `Palette.Outline`; the screenshot test uses the existing `Middle` helper; the peer's name override was removed (the base class gives the same name, the test stays green). Discarded: nothing.
- Whole suite: 1005 tests green.

## 2026-12-18 — Ticket 12a, step 3: the Donut control (drawing, hover, opening, names)
- `DonutView` (a list for a screen reader) and `DonutSlice` (a list item, "Convert to WEBP", "n of N"; strings `donut.slice.a11y`). Geometry only from `Slice` and `DonutShape` of Kalei.Donut; radii 52 and 120, gap 4 degrees in one place (`DonutView.Shape`). Never focusable, not in the tab order. Not created by the App yet, so nothing changes at start.
- Tests: for n = 1, 2, 3, 5 and 8 every point of a 0.5 DIP grid is in the drawn Slice if and only if `HitTest` says so (a mutation of the geometry makes 14 of the 28 tests fail); hover; opening (instant with the flag off, a rising fade and scale from 0 with it on, hidden at once, no blink at the end); screen-reader tree; every label letter is in the font subset; pixels: the hot Slice is the exact accent and its label reads at 4.5:1 or more for every Category in both themes, the outline at 3:1 or more.
- Found: `FormattedText.DrawText` allocates 2.6 KB a call inside Avalonia; `TextLayout.Draw` allocates 96 bytes. The Slice uses `TextLayout`, and the allocation test compares it with the same bare Avalonia calls (the Slice adds nothing). Skia dims the single pixel at the top of a 1 px circle (2.3:1 on the light theme); the test measures the pixels on both sides of it.
- The dark outline is `#6D6D76` (3.56:1 on bg, 3.20 on surface): with `#6B6B74` the line pixel (anti-aliased about 3% toward the surface) fell below 3:1 on the surface.

## 2026-12-18 — Ticket 12a, step 2: outline token and one name for a Format
- `Palette.Outline` and `OutlineBrush` (light `#86868E`, dark `#6B6B74`): tested at 3:1 or more on bg and on surface in both themes, between 3.2 and 3.6 on bg, full colour. Light 3.32 on bg and 3.61 on surface; dark 3.45 and 3.11.
- `Localizer.FormatName` is the single place that turns a Format id into its label; the file card, the target list and the mismatch notice use it (same text as before), and the Donut will too.
- Whole suite: 974 tests green.

## 2026-12-18 — Ticket 12a, step 1: documents
- Ticket 12a: notes from the plan (no keyboard or focus in the control, by owner decision; values; hover during opening uses the final geometry; manual checks move to 12b). Ticket 12b: criteria 8 (keyboard reaches every Format in the main window) and 9 (by-eye, live animation and Narrator checks carried over from 12a).
- New ticket 41 (issue #81): Windows high-contrast themes for the whole App, before the 1.0 release; it blocks 29 and 33, and the README, the traceability and the issue are updated.
- Design brief: new `outline` token for the Slice border (light `#86868E`, dark `#6B6B74`), the Donut measures (52 and 120 DIP, gap 4 degrees), and the rule that Format labels are upper case because the Bricolage subset has only A-Z ("WebP" in the brief became "WEBP", as the App shows it).

## 2026-12-16 — Ticket 11, review and checks
- Review (ponytail): accepted the rename of one test whose name described the wrong case; left as they are, on purpose, the lists exposed behind `IReadOnlyList` (nobody casts them, the hit-test reads only the count) and the 10,000-file test (checks the answer, cannot prove linear cost; no timer by the owner's rule).
- Warm start on the PC, shipped App (trimmed, ReadyToRun) of `main` and of this branch, interleaved, 10 rounds: second frame median 475.9 ms on main, 481.2 ms on the branch (+5.3 ms, +1.1 %), under the limit (30 ms or 5 %). The App does not call Donut yet, and the trimmer leaves `Kalei.Donut.dll` out of both builds.
- Donut suite: 51 tests, 0.14 s of test time in total (the slowest, the property test, 55 ms); the whole host run takes 0.8 to 1.0 s of which most is start-up. The 10,000-file test builds its inputs once, so its time is the rule's own.
- Build with warnings as errors, format check, both publishes with warnings as errors and the whole suite, run on the last commit before the push.

## 2026-12-16 — Ticket 11, step 4: documents
- Ticket 11: notes from the work (inputs as plain data, angle and edge conventions, gap in degrees and closed ring for one Slice, what is an exception and what a result, what is left to 12a, 12b and 14a). No other document changes: the TRD has no new dependency, the glossary terms (Slice, Face, Hub) are used as they are.

## 2026-12-16 — Ticket 11, step 3: the Format rule for a Batch (criterion 4)
- `FormatRule.For(files, faceOrder)` and `Skipped(files, chosen)` (the library has no reference to Core: a file is its Source id plus its target list, which the caller takes from `TargetFormats.For`; files are named by position, never by name or path). Per Format a file converts (it is in its targets), is already in it (Source is the Format and it is not in its targets: skipped) or makes the Format invalid. Offered: no file invalid and at least one converts, in face order; none left is the `SplitBatch` result. TXT to TXT needs no special case: it works once the text Module's manifest declares the pair `txt` to `txt` (ticket 23, criterion 2; no such manifest exists yet, so the tests use a plain-data TXT file).
- One pass over the files (counts per Format), no loop over file pairs; the test runs 10,000 files with no timer. Ids compared ordinal (`PNG` and `png` stay two Formats, tested). No file, a repeated or empty id (in targets or in the face order), a null list: exception (a mistake of the caller). `Skipped` for a Format that is not offered: exception.
- Tests first (build failed, then 12 green); the PNG expectation comes from the real manifests, not a number. Whole Donut suite: 51 tests in under 1 s.

## 2026-12-16 — Ticket 11, step 2: hit-test (criterion 2)
- `DonutFace.HitTest(dx, dy)` returns the index or null. It divides the angle by the width of a Slice (no loop over Slices), so one Slice or none holds by construction; radius limits half-open (inner is in the ring, outer is outside); a Slice owns its start edge. Not Ready, NaN or infinite input: always null.
- The property test (fixed seed, 10,000 points per Donut of 1 to 8 Slices) builds each point from the Slice's own centre and width (inside, in the gap, in the Hub, outside) and never asks `HitTest` for the answer. A second one puts points on the edge of two Slices with no gap and requires exactly one of the neighbours.
- The edge test failed on the first version (red): with no gap, rounding gave an offset a hair below zero and the point was over no Slice. The offset is now held inside [0, step).

## 2026-12-16 — Ticket 11, step 1: layout of the Donut (criteria 1 and 3)
- `Kalei.Donut`: `DonutShape` (radii and an angular gap, validated: finite, 0 < inner < outer, 0 <= gap < 45), `DonutFace.Layout(formats, shape)` and the outcomes Ready, NoTargets, TooManyTargets (more than 8: nothing laid out, no exception). Angles are clockwise from twelve; Slice 0 is centred at twelve; start and sweep already exclude the gap, so the control of 12a draws what the hit-test will use. One Slice is a closed ring (effective gap 0). Gap in degrees: neither the design brief nor app-flow define it.
- Format ids are compared ordinal as the manifests give them (lower case): `PNG` and `png` are two formats; an empty or repeated id is an `ArgumentException`.
- Tests first: the test class did not compile before the types existed (red), 29 pass after.

## 2026-12-16 — Ticket 10b, final review: the window tests did not run to the end
- **The window tests of 10a and 10b verified nothing.** `HeadlessApp.RunAsync(Func<Task>)` returned as soon as the body reached its first await, so every window test passed whatever it asserted (an `Assert.Fail` as the first line passed). The helper now awaits the body; `HeadlessAppTests` fail on the old helper and pass on the new one (failure before and after an await, body finished, value form). No other helper of the suite has the defect (searched: `async void`, `Dispatcher.Post`, `Dispatch`, `Func<Task>`, fire-and-forget).
- With the tests real, 7 failed. Product: the Done state was taller than the minimum window (content 345 against 336 at 480x440; the output name now stops at two lines with a tooltip and the spacing is tighter, the 3 sizes in both languages fit) and after Dismiss the focus request went to the list, which is not a tab stop (it now goes to the chosen format). Tests of 10a that only passed because nothing ran: the keyboard test focused the list (it focuses the chosen item now, the arrow keys then move the choice) and "the check can fail" asked for a window smaller than its own minimum (it limits the room of the scroll area instead).
- Found by the advisor: the Source re-check never ran in the shipped App, because `LateInspector` gave no stamp and the interface had a default body that returned null. The default is gone (the compiler lists every implementer), `LateInspector.Stamp` is wired, `SourceStampTests` cover a rewrite, a touch, a Format change and a missing file. The size read of Done also tolerates access errors.
- Issue #79: tests with a real sandbox Worker fail now and then in the full suite.

## 2026-12-16 — StartupMarks table and the window tests
- The CI of #78 failed once in `StartupMarksTests.The_report_is_one_JSON_line_of_times_with_no_path_in_it`: every window a test opens adds three marks and the table holds 16, so with the new window tests of 10b the test's own mark could be dropped. `StartupMarks.Reset()` (tests only) clears the table first; the shipped App never calls it.
- Seen twice and not touched by this ticket: `LoaderWhitelistTests.A_valid_file_of_a_loader_that_is_not_on_the_list_is_refused(ppm)` fails now and then on a loaded machine (a real Worker in the sandbox, 4 s); passes on a rerun.

## 2026-12-16 — Ticket 10b, review fixes and the warm start
- Review (ponytail): an unexpected exception from the Core now ends in Error (E_CRASH, no path shown) instead of leaving the window in Converting; Retry shares the Convert handler. Test added.
- Warm start on the PC, shipped App (ReadyToRun) of `main` and of this branch, interleaved, 3 rounds of 11 starts with `tests/startup-kit/avvia.ps1 -DryRun`: second frame median 516.9 ms on main and 525.0 ms with 10b (+8.1 ms, +1.6 %; round medians 540.3/516.0/506.7 against 554.6/518.7/509.5). Under the limit set for this ticket (30 ms or 5 %), so the panels stay built with the window. Warm figures, not the cold criterion of 10a.

## 2026-12-16 — Ticket 10b, step 3: the window (Convert, bar, Cancel, Done, Error, edge) and Show in folder
- Convert is live. While converting: the status, an 8 px accent bar (indeterminate while no number arrives; with Windows "Reduce animations" on it is a still dimmed bar, never the looping animation) and Cancel (disabled while stopping). Done: check and "Converted" in the Category accent, the name and real size of the Output, Show in folder, Convert another; the Bloom takes one 120 degree step (instant with Reduce animations). Error: icon, message and code in the error colour, Retry, Dismiss.
- The window edge is a 2 px border inside the client area, set at once with the state (Done: accent, Error: `ErrorBrush`, which follows the theme), never animated. Two hidden live regions say the progress and Done (polite) and the error (assertive); focus moves to Cancel, Show in folder, Retry, the target list after Dismiss, Convert after Cancel, Choose files after Convert another.
- `LateConverter` builds the runner on the first Convert and runs it on the thread pool (the runner reads the header and opens the files before its first await); nothing is added to the start path. `WindowsShellReveal` calls `SHParseDisplayName` and `SHOpenFolderAndSelectItems` with the one path the Conversion returned and does nothing if the shell cannot.
- Tests: `ConvertWindowTests` (9), layout of the three states at the three sizes in both languages, `WindowsShellRevealTests`. Whole suite 908 of 908.

## 2026-12-16 — Ticket 10b, step 2: the states after Convert (ViewModel, error map, strings)
- `MainState` gains Converting, Cancelling, Done and Error; `EdgeSignal` (None, Done, Error) is what the window edge will show. Convert re-checks the Source (exists, length, last write, Format from the header) off the UI thread before the Conversion: a changed or missing file goes back to the Drop zone with a message; the Broker stays the authority. Cancel goes through Cancelling and back to the card, also when the Core had to kill the Worker (never an error); a Conversion that finished before the Cancel arrived shows Done.
- Progress is untrusted: clamped to 0..1, never backwards, not finite ignored, at most ten a second and at least one a second while it moves; a Worker with no number leaves the bar indeterminate. Every code of the catalogue has an English and an Italian text (limits from the same `ConversionLimits`, formatted by language, no "Settings" pointer until Settings exists); the card of a file over the limit names the limit too.
- Dismiss returns to the card with the format still chosen (app-flow updated in step 5). Tests: `ConvertViewModelTests` (18), no timers (a manual clock for the throttle).

## 2026-12-16 — Ticket 10b, step 1: progress through the runner, stamp of the Source, scripted Workers
- `ConversionRunner` takes an optional `IProgress<ProgressMessage>` (default null, existing callers unchanged) and implements `IFileConverter` (the one method the window needs). `IFileInspector.Stamp` (length, last write, Format from the header) lets the window notice a changed Source before a Conversion; the Broker stays the authority. `IShellReveal` is the Core side of Show in folder.
- FakeWorker: `write:progress` (three fractions, then the result) and `write:cancellable` (obeys Cancel). `ConversionRunnerTests` (real sandbox): success, Source hash unchanged, " (1)" name, E_IO, crash, Cancel obeyed and Cancel ignored (killed after the grace), no partial file or journal entry, no Worker left alive.

## 2026-12-16 — Ticket 10a, criterion 8: cold start of the real window on the VM
- Reference VM (Windows 10 22H2 build 19045.6456, 2 vCPU, 4 GB, Defender on), App ReadyToRun, W7 method, 10 cold starts: **second frame median 958.4 ms (918.8 to 1,107.4) against 1,300 ms: met.** Complete start median 1,124.4 ms; first start after the copy 1,247.4 ms (ready 1,487.2). 0 failed starts, about 76 MB, clean-up exit 0.
- Against W7 of 03c (968 ms) and #47 (1,122.7 ms): level with the spike window, no visible cost of the real view or the font. Longest phase `Main` to framework ready, about 390 ms (Avalonia initialisation): a pointer for later, no action now.
- Phases, comparison and conditions: [ticket-0](docs/ticket-0.md#w7--the-real-window-cold-on-the-reference-vm-ticket-10a-run-2026-12-16); ticket 10a notes updated. Documentation only, no code.

## 2026-12-16 — SessionTests no longer depend on short watchdogs
- `Canary_Normal_ReturnsTheCanaryResult(InProcess)` failed on the CI of main after #75 (6.9 s, `SessionTests.cs:92`), and `Preview_Normal` had failed once before: the in-process watchdog (Hello 1 s, heartbeat 500 ms) fired on a loaded runner before the scripted Worker wrote its first frame.
- Every test now runs with the watchdogs far away (60 s); a test that proves a timer shortens only that one (`OnlyShort`: Hello, Heartbeat, or the request's own timeout), and the cancel-grace test shortens only `CancelGrace`. The memory-cap test no longer uses the short times either. No test code outside `SessionTests` changed.
- Checked: the class five times in a row (95 of 95 each) and the whole suite five times in a row (867 of 867 each), locally. Not reproduced under a deliberately loaded machine.

## 2026-12-15 — Ticket 10a, closing fixes after the review
- CI: the Worker is published into `publish/app/worker` and the smoke steps use that path (the clean-up command works on `worker\`). `PublishedAppTests` now writes `kalei.portable` (data under its own folder, never the real one), publishes the Worker into `worker\` and asserts the clean-up exit code 0.
- Cancelling a load while the Worker is silent: tested with the real `FileInspector` (remove, and a second drop); no exception reaches the window and the Worker ends. No change needed.
- Accent: the fade now sets the end colour first and animates with `FillMode.None`, so nothing is held; three sequence tests (animated then instant, two in a row, overlapping).
- Window position: after the reduction to the work area it is centred again (`WindowSizing.Center`, tested at 1920x1080 at 200%).
- `FileInspector` applies the Limits of a Conversion (size and Worker memory); over the limit it is E_SIZE with no Worker started, and the card says "The file is too large." The unused `startup.working` text is removed.
- Criterion 9 on the real window: the recovery starts after the frames, off the UI thread (a posted job runs while the work waits), a drop waits for it, and the orphan and its entry are gone.
- ticket-0: the spike comparison is now by phase, from variant a of 03a published and run interleaved in one session.

## 2026-12-15 — Ticket 10a, step 6: the logotype font, Convert disabled, layout in tickets 30 and 31
- Font: static SemiBold TTF of the official repository (commit and SHA-256 in `assets/fonts/SOURCE.md`) cut by `build-font.py` (fontTools 4.69.1) to the TRD subset: 8,628 bytes, embedded as an Avalonia resource under the family `Bricolage Grotesque SemiBold` (fallback Segoe UI). Tests: the logotype resolves to the Bricolage family and holds the letters of "kalei"; a wrong family name does not (so the test can fail).
- Start-up impact, warm and interleaved (10 starts each): second frame 1018 ms with the font, 1021 ms without: no measurable difference (details and phases in ticket-0). Against the spike (variant a, same markers, interleaved in one session) the shipped App is 80 ms slower at the second frame: the platform start is the same (framework ready 498 against 504 ms), the real window costs about 66 ms more to build and the second frame comes about 40 ms later; the 418 ms of 03a was another session and cannot be compared. Not optimised.
- Owner decisions: Worker in `worker\` approved (tickets 30 and 31 and issues #37 and #38 now have the criterion: ZIP and installer keep the structure and the access goes to `worker\` only). Convert stays disabled until ticket 10b connects it (no active button that does nothing).

## 2026-12-15 — Ticket 10a, step 10: documents
- design-brief: window preferred 560x640, reduced to the work area, minimum 480x440. TRD: strings mechanism, language, logotype font recipe (static 600 instance), Reduce animations call, the test-only `Avalonia.Headless`, the file layout. release-pipeline: the Worker in `worker\` (to be confirmed by tickets 30 and 31). Ticket 10a: status needs-owner-hardware and notes; ticket 13: criteria 1 to 4 built in 10a; ticket index updated.

## 2026-12-15 — Ticket 10a, step 9: start-up marks and the VM kit (criterion 8)
- `StartupMarks` (port of the 03c markers): `Kalei.App.exe --startup-marks <file>` appends one JSON line (runtime, main, frameworkReady, windowCreated, opened, frame1, frame2, ready; ms from process creation) and the App closes by itself. Without the switch nothing is written, so the measured binary is the shipped one. `ready` is the end of the start-up work (journal recovery, manifests, sandbox set-up), after the second frame.
- **Layout decision for the owner:** the App and the Worker are both published self-contained and trimmed, and each trimming keeps only what its own program uses, so they cannot share one folder (the second publish overwrites `Kalei.Core.dll` and the framework libraries of the first). The Worker therefore lives in `worker\` next to the App (`WindowsInstallerLayout.WorkerDirectory`), the sandbox access is granted on that folder only, and `--remove-sandbox` uses it too. The release-pipeline text ("install folder", "files directly in it") assumed one folder; tickets 30 and 31 must follow this layout or choose another.
- Measured on the Windows 11 PC, published trimmed ReadyToRun build, **warm** (the file cache is full: not the criterion), logotype still in the system font: second frame median 603 ms (568 to 656, 6 starts), ready about 50 ms later. A dry run of the kit (3 starts back to back) gave 845 to 1000 ms with Defender busy: warm figures move a lot. Cold figures on the reference VM: not measured yet (the owner runs the kit).
- Kit `tests/startup-kit/` (builder, runner, readme in Italian), same method as 03c and 07b without automatic sign-in: first start after the copy as its own row, 10 cold starts (reboot, 150 s), median at the second frame against 1,300 ms, phases, clean-up with `--remove-sandbox`, sanitised report. Dry-run on the PC: works, clean-up confirmed. The builder was run into a scratch folder and works.
- Test `PublishedAppTests`: publishes the App as it ships, starts it with the switch (it closes itself, exit 0, second frame and ready present), and checks both string files are in the assembly; it then runs `--remove-sandbox`. Not verified: the same test on the CI runner (a window opens for a moment).

## 2026-12-15 — Ticket 10a, step 8: S10 on the window's flow
- Test: a path under `SecretClientFolder` with the name `private-holiday-photo.png` goes through the ViewModel and the real `FileInspector` with three Worker behaviours (normal, exits early, bad preview length); the log lines are scanned for the folder, the name and the temporary root and contain none. A companion test shows that a failing Worker does write log lines, so the scan reads real ones. The log types are unchanged: `LogEvent` has no text field, so a path cannot be given to it by construction. The App has no log writer yet (ticket 26): `NoLog`.
- Font (step 6) is prepared, not built: source file and licence from the official repository with their SHA-256 in `assets/fonts/SOURCE.md`, `build-font.py` committed. `fonttools` is not installed on the PC; the owner installs it.

## 2026-12-15 — Ticket 10a, step 5: the window (View, layout, accent, accessibility)
- Layout A "Quiet": header (Bloom, logotype, Settings disabled until ticket 24), dashed Drop zone with Choose files, file card (preview or neutral glyph, name with ellipsis and tooltip, Category glyph and name, Format, size, notices), target chips (the chosen one filled with the accent), Convert (enabled; its action is ticket 10b). Colour tokens in `App.axaml`, accents in `Palette` (contrasts computed in tests: every pair at least 4.5:1, both themes). Light or dark follows Windows. Focus ring 2 px accent, 2 px offset.
- Accent transition: 240 ms ease-out cross-fade plus one 120 degree step of the Bloom; with Windows "Reduce animations" on (read at each change through `WindowsAnimations`, `SPI_GETCLIENTAREAANIMATION`) the colour changes at once and no animation is made (test).
- Size: preferred 560x640, reduced to the work area when the window opens, never below 480x440. The brief said 560x640 and 480x560, which does not fit 1920x1080 at 200% (about 460 DIP of client); design-brief updated in the documents step.
- Layout tests (headless, real Skia layout): empty state, worst card (200-character name, mismatch and first-frame notices, preview) and an unconvertible file, in English and Italian, at 560x640, 560x460 and 480x440: nothing needs scrolling. A test shows the check fails at 560x200. Accessibility tests: names for Drop zone, Choose files, card, preview, remove, target list, Settings; keyboard focus and arrow keys on the targets.
- New test-only package `Avalonia.Headless` 12.1.6 (MIT), used with the session API (the xunit integration packages are not used).

## 2026-12-15 — Ticket 10a, step 4: the ViewModel of the main window
- `MainViewModel` (no window code): states Empty, FileDropped, TargetChosen; card (name, real Format, size in the language, Category, notices, preview or none), target list from the manifests with the preselected one, plain messages for an unknown file, an unreadable file, no sandbox and no manifests. Nothing is inspected before the start-up is ready; a newer drop replaces an older one still being read (the late answer is ignored).
- With the preselection the target is chosen at once, so a dropped picture goes straight to TargetChosen with Convert enabled (three actions: drop, check, Convert); FileDropped stays for a file with no target.
- Tests written first (15), all green. Choose files and the drop itself are View code (step 5).

## 2026-12-15 — Ticket 10a, step 3: English and Italian strings (criterion 5)
- Mechanism: `Strings/en.txt` and `it.txt`, key=text lines embedded in `Kalei.App`, read once by `Localizer` into a dictionary. No resource manager, no satellite assembly, no reflection over names: nothing for the trimmer to remove and nothing to load at a cold start. This differs from a table in C# because settings.md says text never appears in code. Language: Italian for any `it*` system culture, English otherwise; sizes and numbers follow it.
- Tests: same keys and same `{n}` places in both languages, no empty text, fallback to English, a missing key shows itself. The trimmed published build is checked in the closing steps (the published App test checks both resources are inside it; Italian text on screen is checked by the layout tests, not by starting the published App in Italian).

## 2026-12-15 — Ticket 10a, step 2: start-up work off the UI thread (criterion 9)
- `AppStartup`: recovery of the journal, loading of the manifests and preparation of the sandbox run on a thread-pool thread; `Ready` ends when all three are done and every Probe, Preview and Conversion awaits it. `ConversionJournal.In(paths)` is the one place that says the journal lives in `DataFolder/journal`. `Program.Main` builds nothing when there are no arguments.
- Tests: an orphan and its entry are gone when `Ready` ends; an entry held by a running Conversion is left alone; the work runs on another thread and the constructor does not wait for it (a gate, no timer); the catalog is loaded after the recovery. Not tested here: the UI thread itself (needs the headless session, step 5 on).

## 2026-12-15 — Ticket 10a, step 1: Core inspects a dropped file
- `FileInspector` (Core): Format and size from the header, then a Probe (frame count, for "first frame only") and a Preview (BGRA, 256 px) in a sandboxed Worker, each with a fresh Source handle; a failed Preview is no preview and no error. `FileBroker.OpenForInspection` opens the Source with the Broker's rules. `ReadHeader` is now shared with `ConversionRunner`.
- `TargetFormats`: targets from the manifests (Source out), in the Donut face order, preselection from the spec table (images now). `FormatDetection.FormatOfExtension` names the Format an extension claims, for "This looks like PNG, not JPG".
- Tests: 778 pass, including the real sandbox (pages of a TIFF, preview of a PNG). AVIF is not in the images manifest yet, so it has no row in the tests.

## 2026-12-15 — Ticket 09b, owner decisions after review
- **Memory of a turned picture: accepted and documented.** Written in the Limits section of architecture.md and in ticket-0; ticket 25 gets criterion 7 (the `E_MEM` message says the picture is too large for the memory available and suggests `maxSize`). The default Worker memory is not raised.
- **Date pattern** uses `[0-9]`, not `\d`: Arabic-Indic and full-width digits are now refused (test `ImageMetadataTests`, red before the fix).

## 2026-12-15 — Ticket 09b, closing checks
- **`maxSize` and transparency (fixed):** the resize averaged colour with the transparent neighbours, so a half-transparent edge came out dark (red at half alpha read R128, not R255). The resize now runs premultiplied when the picture has alpha (`Premultiply`, `Resize`, `Unpremultiply`); new test with stripes of opaque red and transparent black.
- **CMYK with its own profile:** a CMYK JPEG that carries a CMYK profile converts to PNG and WebP with no CMYK profile left on the RGB pixels (profile absent or RGB) and the right colour; test added. The earlier CMYK test had no profile and proved less than it seemed.

## 2026-12-15 — Ticket 09b, step 9: security audit of the metadata and Options
- Focused source review (guidance mode of the skill, not the full multi-agent run) of `ImageMetadata`, `ImagesEngine`, `OptionValidator`, `EngineRegistry`, `ConversionRunner` and the images manifest, plus one local experiment. **No finding of medium severity or higher, so no fix commit.**
- Checked and found sound: the EXIF block of the Source is never copied (a new one holds three validated dates); XMP, IPTC, text chunks and the other libvips text fields (`image-description`, `gif-comment`, `jpeg-comment`) do not reach any Output (experiment, four targets); both validators refuse a wrong key, type, range or enum value and the Worker never uses a value the manifest did not resolve; the pixel limit is checked before the picture is held for a turn, and the turn is bounded by the Worker memory cap (`E_MEM`); no new log line (S10), nothing decoded in the Core (S3), no temporary file (S7, tested at 250 MP).
- Low or informational, not fixed: (1) the date pattern uses `\d`, which in .NET also matches non-ASCII digits; they are written as `?` (ASCII), so nothing but digits-shaped text of 19 characters can leave; `[0-9]` would be tidier. (2) The colour profile is kept as it is by design, so free text inside a hostile profile (description, copyright) leaves with it; "strip all" removes it. (3) lcms parses a hostile profile inside the sandboxed Worker (S1, S5); a parser bug there is contained by the AppContainer, not prevented. (4) The pattern of a `string` Option is trusted until the manifest integrity checks of S8 (1.1), as in 09a.

## 2026-12-15 — Ticket 09b, step 8: documents
- conversion-matrix: the whitelist, the TIFF limit on dates, orientation and Probe/Preview, the memory of a turned picture, the Options with their ranges. ticket-0: peak memory of a turned 250 MP picture (PNG and TIFF 800 to 896 MB, WebP 1,984 to 2,048 MB) and the libvips metadata measurements. ipc-spec: Probe reports the upright size.
- **For the owner:** a turned 250 MP picture to WebP passes at the 2 GB default by less than 64 MB and can end with `E_MEM` on another PC. Options: accept it, raise the default Worker memory, or document it. No limit was changed.

## 2026-12-15 — Ticket 09b, step 7: transparency to JPG for 16-bit and grey pictures
- Checked, not assumed: a 16-bit RGBA PNG (transparent, opaque, half transparent) and a grey+alpha PNG converted to JPG land on white, with the opaque and half-transparent values right. libvips scales the white and the alpha range to the format by itself, so no code changed (a first attempt to pass 65,535 explicitly changed nothing under a mutation check and was removed); the six tests stay as regression tests.

## 2026-12-15 — Ticket 09b, step 6: the colour profile
- Default: the profile is kept byte for byte in PNG, JPEG, WebP and TIFF (`keep` Icc), and the numbers of the pixels do not move. "Strip all": a picture with a profile goes through `IccTransform("srgb")` (the embedded profile in, sRGB out), then the profile is dropped, so the colours stay right without it; a profile libvips cannot read leaves the colours as they are and the Conversion succeeds (a damaged profile is not the picture's fault, no `E_CORRUPT`).
- The Preview is colour-managed too (`outputProfile: "srgb"`), so Preview and Output show the same colours. Before, a picture tagged Adobe RGB was previewed with its raw numbers.
- Tests use a profile written byte by byte (Adobe RGB primaries, gamma 2.2: nothing licensed is committed) and an expected sRGB value computed by hand with matrices and gamma, not by libvips or lcms. A CMYK JPEG to PNG is converted by libvips itself (mutation check: my own CMYK branch changed nothing, so it is not in the code; the test stays as a regression test).

## 2026-12-15 — Ticket 09b, step 5: metadata whitelist, the GPS canary
- `ImageMetadata.Whitelisted`: every `exif-*`, `xmp-data`, `iptc-data`, `photoshop-data` and `png-comment-*` field is removed, orientation is set to 1, and a **new** EXIF block is built holding only the three dates (DateTime, DateTimeOriginal, DateTimeDigitized), each cut to its first 19 characters and accepted only if it matches `YYYY:MM:DD HH:MM:SS` (a date tag cannot carry anything else out). The EXIF block of the Source is never copied, so GPS in a maker note, the IFD1 thumbnail or a stale field cannot ride along. Saved with `keep` Exif and Icc (Icc only when there are no dates, because libvips writes a block with the resolution whenever Exif is kept); `stripMetadata` saves with `keep` none.
- Measured: a TIFF Output cannot hold the EXIF dates (libvips writes no EXIF IFD for TIFF), and a TIFF Source gives none (libvips shows no EXIF fields for it). The ICC profile is kept in every Format. Both written in the matrix at the documents step.
- Samples are built by hand (EXIF in both byte orders, XMP in JPEG; PNG with `eXIf`, XMP `iTXt` and the raw-profile `zTXt`; WebP with EXIF and XMP chunks; a TIFF with a native GPS IFD) and the canary looks for the coordinates as bytes in both orders and as XMP text, in every Source x target x strip case, plus the PNG chunk list. The 09a test of "no metadata at all" is replaced.

## 2026-12-15 — Ticket 09b, step 4: orientation applied to the pixels
- A Source with EXIF orientation 2 to 8 is held in memory (`CopyMemory`, never a temporary file) and turned with `Autorot`; the tag is gone from the result. Probe now reports the upright size (a picture stored on its side said 32 x 48 as 48 x 32), so Probe, Preview and Output agree.
- Tests with hand-built EXIF (no libvips involved in the metadata): all eight orientations in both byte orders, every target Format, PNG `eXIf`, JPEG Output without an orientation tag, Probe/Preview/Output coherence.
- Limit case (owner correction): a rotated 250 MP JPEG ends in success or `E_MEM`, never `E_CORRUPT` or a crash; with a 400 MB cap it is always `E_MEM`; 252.8 MP is `E_PIXELS` before anything is held. No file is written by the Worker. Peak memory measured by bisecting the Worker cap (15,811 x 15,811, RGB): PNG and TIFF Output need 800 to 896 MB; WebP Output between 1,984 and 2,048 MB, that is, at the 2 GB default it passes by less than 64 MB. The figures go to ticket-0 with the documents step.

## 2026-12-15 — Ticket 09b, step 3: the engine honours the Options
- `quality` (JPG, WebP), `lossless` (WebP), `pngCompression`, `tiffCompression` (none, lzw, deflate) and `maxSize` (longer side, scaled down only) are read from the resolved values; the hard-coded quality 82 is gone (the default now comes from the manifest). No value is read from a manifest by the Worker beyond its own defaults.
- The side limit of the target Format (WebP 16,383, JPEG 65,500) is checked on the picture after `maxSize`: a 20,000 px wide PNG with `maxSize` 4000 converts to WebP, without it ends with `E_PIXELS`. The pixel limit stays on the Source.
- Tests read every Output with the independent decoder: size by quality, lossless WebP exact, PNG levels same pixels, TIFF modes, resize keeps proportions and never enlarges.

## 2026-12-15 — Ticket 09b, step 2: Options in the manifest, one validator for Core and Worker
- `module.json` (images): `quality`, `lossless`, `pngCompression`, `tiffCompression`, `maxSize` (no `default`), `stripMetadata`, assigned per target Format.
- New `OptionValidator.Resolve` (Core): key belongs to the pair, type, range, enum value, pattern with a timeout; fills the manifest defaults, leaves out an Option with no default. `ConversionRunner` takes the values and refuses with `E_UNSUPPORTED_OPTION` before any file is opened; `EngineRegistry` checks again and hands the engine the defaults.
- Tests: loader accepts an Option with no `default` for every type; validator (range edges, wrong types, key outside the pair); Worker refuses and never calls the engine; Core refuses with nothing left behind. The engine ignores the values until step 3.

## 2026-12-15 — Ticket 09b, step 1: owner decisions written in the documents
- Metadata is a **whitelist**: by default only the EXIF dates and the ICC profile stay (the ticket said "GPS out, the rest kept"; a blacklist cannot promise that GPS never leaves, it also lives in XMP, maker notes, the IFD1 thumbnail and PNG raw-profile text). "Strip all metadata" converts to sRGB through the profile, then drops it. Orientation is applied to the pixels and the tag reset (grill Q14).
- `maxSize` has no `default` (no nulls in the spec): an omitted Option means no resizing. Rotation of an image at the pixel limit ends with `E_MEM` or `E_PIXELS`, never a crash or `E_CORRUPT`; the peak memory goes to ticket-0.
- Updated: ticket 09b, conversion-matrix, PRD, module-manifest.

## 2026-12-15 — Two more timing-dependent tests made event-based
- CI of the documents-only PR failed on two tests that assert time: `SessionTests.Convert_Normal_ReturnsTheResultAndReportsProgress` (a fixed 50 ms wait for `Progress<T>`) and `WorkerHostTests.SlowRequest_SendsPureHeartbeatsAtASteadyPace` (gap between two reads under 50 ms: a stalled reader finds frames queued and reads them together). The first now waits for the event (30 s bound), the second asserts that four heartbeats take at least 250 ms from the request (a frame cannot be read before it is written), not the gap between reads.

## 2026-12-15 — Ticket 09a: ReadyToRun Worker confirmed on the VM, kit label fixed
- VM (Windows 10 22H2), kit `E:\KaleiVM-09a-r2r`: 20 of 20 proofs pass; cold Hello after `Start` median 336.2 ms (330 to 386.5) against 720 ms of the 07b Worker; first start after the copy 589.8 ms; nothing above 2.5 s. Recorded in ticket-0 and ADR 0001.
- Kit: the report said "non ReadyToRun" whatever was published. It now reads the PE header of the published Worker (`Test-ReadyToRun` in `lib/common.ps1`) and prints ReadyToRun, non ReadyToRun or "non determinabile"; checked on a ReadyToRun and a plain publish.

## 2026-12-15 — Ticket 09a, review decisions on PR #72
- **E_MEM rule, narrow version** (owner decision: narrow if the Job message arrives for a libvips allocation): it does, 5 of 5 runs of the 200 MB test with the rule keyed only on the kernel message, plus every run logged earlier. `WorkerEndCause.MemoryLimit` is now the message (a fact); new `MemoryPeak` is the 70% peak inference, which can still turn a vanished Worker into `E_MEM` but never rewrites an honest `E_CORRUPT`/`E_IO`. Unit tests for both; the truncated 250 MP file stays `E_CORRUPT`. The 90% fallback was not needed. Written in architecture.md and ipc-spec.md.
- **ReadyToRun on for the Worker** (`PublishReadyToRun` in its csproj): ADR 0001, TRD, release-pipeline, CI step name and the weight budget in ticket-0 updated (Worker 20.1 MB zipped, with the App about 43.6 MB, under 45 MB). The VM kit now builds the Worker as shipped; `build-kit.ps1 -Target E:\KaleiVM-09a-r2r`. Cold start on the VM: the owner confirms.
- **Flaky `PreviewTooBig`** (CI gave Time, expected Protocol): cause, the in-process watchdog (0.5 s heartbeat) fired before a loaded runner let the scripted Worker write its first frame. A violation decided by a frame has no business depending on the watchdog: the violation tests (in-process and process) now use a 60 s watchdog unless the case is one of the three timing cases.
- **S7 test added**: `The_Worker_creates_no_file_during_Convert_Probe_and_Preview` on the 250 MP picture: no new file in the AppContainer folder of the profile or in the test folder beyond the Output file (the Core's journal excluded). Windows\Temp is not snapshotted: other processes write there.
- JPEG 65,500 px accepted by the owner (matrix and ticket 25 criterion 6 already carry it).

## 2026-12-15 — Ticket 09a, closing checks
- Corrected after review: the ReadyToRun figures are "total" (from before the process starts to the Hello, the metric of the 206 ms of 07b), now with the "after `Start`" figures beside them and a second run of the first-start sample (333 and 697 ms not ReadyToRun, 141 and 260 ms ReadyToRun: it varies). Removed a claim about 16-bit sources that was not measured. New test: a 250 MP PNG cut at 95% to WebP ends `E_CORRUPT`, not `E_MEM`.
- The security audit was one focused source pass, not the full multi-agent workflow of the skill.
- Not done as planned: no separate test that the Worker writes no temporary file (S7); the sandbox forbids it and the 250 MP runs did not need one.

## 2026-12-15 — Ticket 09a, step 9: security audit of the images Worker and the manifest loader
- Focused source review (ImagesEngine, LibVipsSetup, NotingStream, EngineRegistry, WorkerHost, ModuleManifestLoader, ModuleCatalog, ConversionRunner, the new `BlameTheSandbox` rule), no target code run beyond the existing tests. **No finding of medium severity or higher, so no fix commit.**
- Checked and found sound: loaders fail closed (unresolved name ends the set-up, tested by behaviour); pixel limit and target-side limits read from the header of the first page before any pixel; hard maximums compiled into the Worker, never from a manifest; Preview `maxSize` bounded by the validator on both sides; manifest cap 256 KB, depth 8, duplicate keys, unknown members and string-pattern regex timeout (100 ms); catalog refuses links and a folder name that is not the Module id; the Job-based E_MEM rule can only choose among failures, so a hostile Worker gains nothing.
- Low or informational, not fixed: (1) the Source is opened twice (header read, then the Broker), so a file swapped in between can differ in size from the checked one: the Worker re-checks format and pixels and the timeout bounds the rest; (2) a legitimate failure of a Worker whose peak reached 70% of the cap is labelled `E_MEM` (a label, not a boundary); (3) `Regex` built from a manifest pattern is safe only because the manifest is trusted until the integrity checks of S8 (1.1).

## 2026-12-15 — Ticket 09a, step 8: documents
- TRD: NetVips and libvips as run in the sandbox, the flat `libvips-42.dll` rule, WIC (interop) and SkiaSharp 3.119.4 as test-only decoders, libjpeg 65,500 px and WebP 16,383 px.
- module-manifest.md: where the built-in manifests live (disk copy for the Core, embedded copy for the `Hello`), what the loader refuses. ipc-spec.md: `Hello` from the embedded manifests, Preview pixel ceiling, measured Probe and Preview times, the ReadyToRun numbers. ticket-0.md: all the 09a measurements.
- conversion-matrix.md: the target Format limits (WebP 16,383, JPEG 65,500: the owner asked for 65,535, libjpeg refuses above 65,500), first-page-only loading, no metadata until 09b.
- Ticket 09b: criterion 1 done in 09a; the rule "GPS out, the rest kept" replaces `keep none`; two side effects of `keep none` to fix with tests (orientation not applied to a JPEG, ICC profile lost). Ticket 25: `E_PIXELS` message must cover "too large for the target Format".

## 2026-12-15 — Ticket 09a, step 7: ReadyToRun or not, measured (decision left to the owner)
- Measured on this PC (Windows 11, Defender on), the Worker as shipped (trimmed, self-contained, with libvips), in the real sandbox, from just before the launcher starts the process to the Hello ("total", the metric of the 206 ms warm of 07b; after `Start` alone is about 10 ms less when warm), medians of 10 warm starts after the first (measured twice: the second run gave the same warm figures):

  | | not ReadyToRun (now) | ReadyToRun |
  |---|---|---|
  | first start after the copy, total (one sample per run, two runs: 333 and 697 ms; 141 and 260 ms) | 333 to 697 ms | 141 to 260 ms |
  | Hello, warm, total, median (min to max) | 249 ms (245 to 260) | 101 ms (97 to 105) |
  | Hello, warm, after `Start` only, median | 238 ms | 90 ms |
  | one small conversion end to end (start, Hello, libvips, PNG to WebP, commit), median | 341 ms | 147 ms |
  | Worker folder | 38.6 MB | 44.1 MB |
  | Worker zipped | 17.5 MB | 20.1 MB (+2.6 MB) |

  So ReadyToRun takes about 60% off the start and off a small conversion, for 2.6 MB of zip. Not measured: the cold start on the reference VM (the 700 ms figure of 07b was a Worker with no libvips, on that VM). The kit builds both versions for it: `build-kit.ps1 -Target E:\KaleiVM-09a-plain` and `... -Target E:\KaleiVM-09a-r2r -ReadyToRun` (each is the 07b kit, about 45 minutes). The csproj is not changed.

## 2026-12-15 — Ticket 09a, step 6: limits with libvips' own allocations, 250 MP, Probe and Preview times
- **Memory ceiling with native allocations (postponed by 07b):** a 64 MP PNG to WebP under a 200 MB cap: libvips' allocation failed at the Job cap, the kernel posted `JOB_OBJECT_MSG_PROCESS_MEMORY_LIMIT` (9) in all 3 runs where the signal was logged (and `E_MEM` came out in 8 of 8 runs; not the 70% peak fallback), and the Worker answered with an ordinary error (`E_CORRUPT`): the Worker did not crash and the App was fine, but the label was wrong. New Core rule in `WorkerSession.BlameTheSandbox`: `E_CORRUPT` or `E_IO` from a Worker whose Job reached the cap is `E_MEM` (a success, `E_TIME`, `E_CANCELLED` and protocol events are untouched). Unit test written first (red), sandbox test now asserts `E_MEM`. Written in architecture.md ("Limits") and ipc-spec ("Error codes"). **Decision for the owner to confirm.**
- **Criterion 5, measured on this PC (Windows 11), a solid 15,811 x 15,811 picture (249,987,721 px) in the real sandbox with the default 2 GB:** PNG to WebP 5.9 s, PNG to JPG 0.6 s, PNG to TIFF 0.5 s, TIFF to PNG 0.6 s. All within the 2 minutes of the table. The Limits table does not change. Smallest cap that works, measured: WebP needs between 1 GB (`E_MEM`, clean) and 1.5 GB; JPG, PNG and TIFF pass at 256 MB. 2 GB leaves WebP a margin of a quarter; memory was measured on a solid picture only; a photograph or a 16-bit source may need more (not measured).
- Probe 0.2 s and Preview (512 px) 0.8 s on the same picture, against 10 s and 30 s: the initial timeouts stay. Caveat: a solid picture inflates fast; a photograph of the same size decodes slower (not measured here).
- S7 (temporary files only in Kalei's folder): the Worker's `TEMP` and `TMP` point to a folder the AppContainer cannot write, and access is sequential; the 250 MP runs, which are the ones that would spill, succeeded, so no spill was needed. There is no separate test of "no file written" (the sandbox is what stops one).
- A 250 MP PNG cut at 95% converted to WebP ends `E_CORRUPT`, not `E_MEM` (test): the new rule does not turn a large corrupt file into "not enough memory" on a solid picture; the 70% peak fallback of the sandbox could still do it for a file that needs 1.4 GB or more (to confirm with the owner: narrower option, remap only on the kernel message).
- Under a 128 MB cap (below what the runtime and libvips need to start) a JPG conversion ended with `E_TIME` after 10 s (heartbeat) instead of `E_MEM`: a limit no user is offered, noted only.

## 2026-12-15 — Ticket 09a, step 4: Probe and Preview for images
- Probe reads the header only (Format as libvips decoded it, width, height, pages, alpha, confidence `likely`); a file cut in the middle still probes, because nothing decodes. A side above 1,000,000 px is `E_PIXELS` (a ProbeResult cannot say more, IPC v1).
- Preview: the header is checked first (a loader outside the list is `E_FORMAT`; above the hard maximum of 500 MP, compiled into the Worker, `E_PIXELS`: the request has no `limits`), then libvips shrinks while it loads (`thumbnail`, sequential, never upscaled, at most 512 x 512), converts to sRGB 8 bit, and the host writes `PreviewData` plus raw BGRA, not premultiplied (`PreviewPixels` is the one answer that does not go through the JSON serializer). The EXIF orientation is applied to a preview (what the user sees).
- 16 tests in the real sandbox: every Format, alpha and pages, a file with cut data, a non-picture, size and proportions (640 x 480 to 256 x 192), orientation by corner colours, alpha not premultiplied, a damaged file.

## 2026-12-15 — Ticket 09a, steps 3 and 5: Convert with libvips, and the Conversion through the Core API
- `ConversionRunner` (Core, no OS API): header detection, pair from the manifests (`E_FORMAT` otherwise), size limit (`E_SIZE`), Broker, one Worker, `Commit` on success, `Abort` otherwise; returns the Output path and the notices (MISMATCH from the content, FIRST_FRAME_ONLY from the Worker). `ConversionLimits` holds the table's defaults (250 MP, 2 GB, 2 GB Worker memory, timeout 2 min + 1 min per 100 MB up to 15 min) and the hard maxima. No Queue (ticket 14a).
- Worker: the Source is read from its start by handle (`Image.NewFromStream`, sequential access so libvips opens no temporary file, `fail_on` truncated); only page 0 (n 1) is ever loaded, the pixel check is on that page, from the header (`E_PIXELS`) against the limit of the request and the hard maximum of 500 MP; the loader that ran must be the Format the Core detected (`E_FORMAT`). Saver chosen by target Format, `keep none` (no metadata of any kind leaves the Worker until 09b decides what to keep; EXIF orientation is therefore not applied yet either, 09b); transparency going to JPG lands on white; TIFF is written with Deflate. A failed write of the Output (disk full) is `E_IO`, not `E_CORRUPT`.
- **Measured:** a JPEG saved by libvips cannot be wider than 65,500 px (the libjpeg limit; the file format allows 65,535); WebP 16,383. Both are checked before anything is written and give `E_PIXELS` (no new error code: the catalogue of v1 stays as it is).
- Tests, all through the real sandbox and read back by independent decoders (WIC for PNG, JPG, TIFF, GIF; SkiaSharp for WebP): the 16 pairs of the set; a non-square gradient (size, orientation, colours); five formats cut in the middle, a PNG with damaged data, signature-only samples, wrong-extension samples (convert by content with MISMATCH); limit exactly at and one over; widths at and over the Format limits; 2-page TIFF and 2-frame GIF (first page only, notice, limit measured on the page); GPS in a JPEG leaves no EXIF/XMP/IPTC field in PNG, WebP or TIFF; a loader outside the list (SVG, PPM, HDR, matrix, native `.v`, FITS) is refused with `E_CORRUPT` (libvips found no loader), which a mutation check (blocks switched off) turns into failures. The shipped trimmed Worker itself converts PNG to WebP in the sandbox (trimming can break reflection without a warning).

## 2026-12-15 — Ticket 09a, steps 1 and 2: the manifest loader, and Hello from real manifests
- `ModuleManifestLoader` (Core): one loader for built-in and Optional modules (S8). Refused: a `limits` field, any unknown member at any depth, a duplicate key, a null or missing required member, `protocol` other than 1, ids and versions outside the Hello patterns, a pair from a Format that is not readable or to one that is not writable (or twice), a pair Option that is not defined, an Option that breaks the type system (int range, enum values, string `maxLength` above 256, pattern, default out of range, control that does not fit the type), a file over 256 KB. The message of a refusal names the rule, never the input (S10). 35 tests, written first.
- `ModuleCatalog` (Core): `LoadFolder` reads `<folder>/<id>/module.json` (folder name must be the id, links refused); `HasModule` needs id and exact version; `ModuleFor(from, to)` finds the Module of a pair. It is the real `IModuleCatalog`: the five test doubles (IPC session, sandbox launcher, Broker, SandboxCheck, built-in Worker) are gone; the scripted Workers use the real loader on a small test manifest (`FakeCatalog`).
- `Modules/images/module.json`: PNG, JPG, WebP, TIFF read and write, GIF read only; 16 pairs, no Options yet (09b), no AVIF, BMP, ICO or HEIC. Shipped twice on purpose: next to the exe (the Core reads it) and embedded (the Worker takes its Hello from it).
- `EngineRegistry` replaces the constant `BuiltinModules`: Hello declares the embedded manifests (`images` only: `data` and `text` have no engine, so they are no longer declared); a Module with no engine, or an engine with no manifest, is refused (tests both ways). A Hello that differs from the manifest the Core read from disk (version or id) ends the request with `E_PROTOCOL` (`BadValue`) before any request is sent (test with the real Worker).

## 2026-12-15 — Ticket 09a, step 0: libvips in the sandbox (smoke test)
- NetVips 3.2.0 and NetVips.Native.win-x64 8.18.7 join the Worker only (the dependency test now forbids `NetVips` in the Core and the App, S3). `LibVipsSetup`: untrusted loaders blocked, `VipsForeignLoad` blocked and only the five source loaders unblocked (class names found from the nicknames; a name that does not resolve ends the set-up with `E_NO_CODEC`, because `Block` ignores unknown names without a word), no operation cache. Done on first use, after Hello.
- **Measured:** in the real AppContainer a Worker reads an inherited handle through libvips (Probe of a PNG gives width and height). It first failed with `E_NO_CODEC`: the sandbox may read the files of the Worker folder but not its subfolders, and a plain build puts `libvips-42.dll` in `runtimes\win-x64\native`. A published Worker has it flat; the csproj now copies it flat in plain builds too.
- Test infrastructure: all the sandbox test classes now share one `SandboxFixture` (xunit collection). The grant on the Worker folder is one shared entry; a fixture per class removed it when the first class ended, and a W16 test of another class then saw its Worker crash (reproduced with a third class, green again with one fixture).
- First lines of `ImagesEngine`: Probe, the Source opened by handle (always read from its start) and the error mapping (libvips error `E_CORRUPT`, out of memory `E_MEM`, bad handle `E_IO`). Convert and Preview follow.

## 2026-12-15 — Ticket 10a: criterion 9, journal recovery at start-up (documents only)
- New acceptance criterion in `docs/tickets/10a-main-window-file-card.md`: the App runs `ConversionJournal.Recover` in the background (never on the UI thread) before the first Conversion, with a test that an orphaned temporary file and its entry disappear at start-up. Reason: ticket 08 proved the recovery at Core level only, because `Kalei.App` has no start-up path yet. Issue #13 text to be aligned by the owner.

## 2026-12-15 #10 — Ticket 08, audit fix 2 (low) and documents
- Removing a journal entry is now best effort: `Recover` no longer stops, nor throws an exception with a path in it, when one entry or the journal folder cannot be read or deleted; `JournalEntry.Complete` no longer turns a finished Conversion into `E_IO` after the rename. A leftover entry is harmless (the next start finds no temporary file). Two tests, red without the change.
- `ipc-spec`: the Worker seeks to the start of the Source itself and never trusts the offset; `E_IO` now covers a Source that is missing or in use (the Broker's reason picks the wording). `ticket-0` W16: the start-up call of `Recover` is handed to ticket 10a (`Kalei.App` has no start-up path yet).
- Audit, other points (no change): `CreateNew` over a dangling link created beforehand follows it (the temporary name is a random guid; the final rename never follows); on POSIX the Source can change during a Conversion (shortcut note in the code); the Broker does not cap the Output size (S2 limits, ticket 09a).

## 2026-12-15 #10 — Ticket 08, security audit fix 1 (medium): a Worker could block every clean-up
- Audit of the Broker and the journal (manual, focused; threat model: contents and Worker untrusted, other processes of the same user out of scope). Finding, proved in the real sandbox: the Output handle is read-write, so the Worker can mark its own file read-only and hidden through it (`SetFileInformationByHandle`); then `Abort` and `Recover` could not delete it (the partial file would stay for ever) and the final file kept the attributes. Fix: `TryDelete` clears ReadOnly on a file before deleting it (never on a link: that could reach its target); `Commit` resets the attributes of the temporary file before the rename. Two tests (Worker marks Output read-only then fails; then succeeds), written first and red before the fix; the "cannot delete" test now holds the file with a duplicated handle, as a lingering Worker or scanner would.

## 2026-12-15 #10 — Ticket 08, step 4: W16 Output half on the real sandbox
- Tests with the real launcher and a Worker that writes to the inherited Output handle (new `write:*` behaviours of the FakeWorker; it also reads the first 8 bytes of the Source with no Seek, so a moved offset would show as `E_CORRUPT`): success leaves one final file and the Source unchanged; `E_IO` after writing, Cancel in the middle and a Worker that exits leave no partial file and no entry. A `broker-crash` mode opens the files like the Broker and is killed: the next `Recover` removes the partial file and not a look-alike. 5 tests; `ticket-0` W16 row updated; ADR 0010 now lists what the Core may use (BCL `System.IO`, `SafeHandles`), the same as `DependencyRules`.

## 2026-12-15 #10 — Ticket 08, step 3: the Broker
- `FileBroker.Open` opens the Source read-only with `FileShare.Read` (no one can write, replace or delete it meanwhile), checks the Format from the header, writes the journal entry, then creates `.kalei-<guid>.tmp` with `CreateNew`; `BrokeredConversion.Commit(reportedBytes)` compares `Result.outputBytes` with the real length (a difference is `E_PROTOCOL`, as in ipc-spec; no final file), flushes, closes, and renames with `File.Move(overwrite:false)` over `name.ext`, `name (1).ext`, … up to 9999; a file, folder, junction or dangling link on a name only moves the number on. `Abort`/`Dispose` remove the temporary file and the entry; if the delete fails the entry stays for the next start. Failures are `BrokerException` (`E_FORMAT` or `E_IO`, plus a reason: source missing or in use, folder missing or not writable, disk full, path too long, no free name); no path in any message.
- **Measured:** on Windows a read by position (`RandomAccess.Read`) moves the file offset shared with the Worker through the inherited handle (the Worker read from byte 65,536). Fix: the header is read through a second, short-lived handle; the test opens a stream on the Source handle without Seek and gets byte 0. Also measured: `CreateNew` over a dangling symbolic link creates the target, so safety rests on the random temporary name (122 bits); the final rename does not follow links (tested with junction, file link and dangling link).
- 26 tests, written first. Not covered: a real full disk (the mapping of the OS codes is tested), POSIX (no mandatory sharing: a Source can change there, see the note in the code).

## 2026-12-15 #10 — Ticket 08, step 2: the journal
- `ConversionJournal`: one `<guid>.entry` file per Conversion in `<data>/journal`, holding the Output folder, written with write-through and kept open with no sharing until `Complete`. It is written before the temporary file exists. `Recover` deletes exactly `.kalei-<guid>.tmp` in the recorded folder (the guid comes from the entry name: no wildcard, nothing recursive); a link or junction with that name is removed and never followed; a real folder with that name is left; an entry that cannot be opened belongs to a running Kalei and is skipped; a relative path or a name that is not a guid deletes nothing. 11 tests, written first (crash, decoy files, live entry, hostile entries, junction and symbolic link: both ran).

## 2026-12-15 #10 — Ticket 08, step 1: safe Output names
- `OutputName.Stem` keeps only the last path segment, turns `<>:"/\|?*` and control characters into `_`, drops trailing dots and spaces, prefixes device names (CON, PRN, AUX, NUL, COM0-9, LPT0-9 with the superscript digits, with or without extension) with `_`, cuts at 200 characters without splitting a surrogate pair, and falls back to `output`. `OutputName.Candidate` gives `stem.ext`, then `stem (n).ext`; the extension must be a Format id (1 to 8 of a-z, 0-9), never taken from the Source. 32 tests, written first.

## 2026-12-15 #68 — UX ideas from FLIP: evaluation and placement (documents only)
- Window edge (2 px solid border: accent while dragging, accent + check + "Converted" in Done, error colour + icon in Error): **1.0**, as criteria in tickets 10b, 12b (W10 measured again with the edge on, frame2 ≤ 100 ms), 14b and 29. No glow, no DWM border attribute (Windows 11 only), no green (it equals the Spreadsheet accent). Screen edge only with the global Donut (1.2, note in ticket 34).
- Space preview: **1.1**, new ticket 40 (issue #68), reuses the 512 px `PreviewData` already held (no new Worker, S1–S3 unchanged); larger needs IPC v2, not planned.
- Back Face stays tied to the first Module with more than 8 targets (`av`). **Open conflict with ADR 0008:** Tab may never reach Kalei during an OLE drag (focus stays with the drag source); W11 in ticket 34 now measures Tab and wheel, fallback mouse-only. ADR 0008 unchanged until measured.
- Not planned, with reasons in the PRD: hiding sensitive data, palette, local AI background, Whisper, Tobii eye tracking. FLIP credited in the README (EN, IT); no code or assets copied.

## 2026-11-16 #67 — Ticket 06, step 2: reader, MISMATCH, robustness tests and samples
- `HeaderReader.Read` stops at 64 KB (tested on a synthetic 200 GB stream: exactly 65,536 bytes read; partial reads and empty streams handled). `FormatDetection.Classify` gives Format, Category (`image` or `other`) and the MISMATCH flag; the extension never changes the Format.
- Fuzz: 10,000 inputs, seed `0x060006`, length 0 to 70,000, half with a mutated signature and extreme `ftyp` sizes: no exception, result always one of the nine ids or null. Same for empty, 1-byte, 64 KB, 64 KB + 1 and 1 MB inputs.
- Samples in `tests/samples/<format>/` (valid, truncated, wrong extension; all under 650 bytes, generated with Pillow, HEIC header hand-made); `.gitattributes` keeps them byte-exact (`autocrlf` would otherwise touch the PNG signature). Full suite: 413 tests green.

## 2026-11-16 #67 — Ticket 06, step 1: header detector and the ftyp brand rule
- `HeaderDetector.Detect` (Core, pure, allocation-free) recognises PNG, JPG, GIF, WebP, BMP, TIFF, ICO, AVIF and HEIC from at most 64 KB; everything else is unknown. Tests first: with `Detect` stubbed to `null`, 44 of the 87 detection tests failed; with the real code all 87 pass.
- New rule in `format-detection.md`, deterministic: a known major brand (`avif`/`avis`, `heic`/`heix`/`hevc`/`hevx`) decides; only `mif1`/`msf1` read the compatible brands, and if both `avif` and `heic` are there **AVIF wins** (confirmed in 1.0, readable and writable by the engine; HEIC is input-only and out of 1.0). `avis` is a major brand only, `heis` is not in the table (owner confirmed).
- Hostile box sizes (0, 1 with 64-bit size, too small, beyond the data) are covered by tests.

## 2026-11-15 #57 — Ticket 07b: VM report, handshake timeout 15 s, results in the documents
- Report of the kit on the Windows 10 22H2 VM: 20 of 20 sandbox proofs pass; cold `Hello` after `Start`: 8 of 10 between 634 and 796 ms (median 720 ms), but two consecutive starts at 4,835 and 5,387 ms with `Start` itself ten times slower (the whole VM was slow after those reboots). The 5 s handshake would have failed the second one.
- Owner decision: **handshake timeout 15 s** (`WatchdogTimes.Hello`, test first; heartbeat 10 s, request timeouts and the 3 s after `Cancel` unchanged). Reason: the Worker is already confined, so a longer wait costs no safety, and 15 s is 2.8 times the worst case measured. Future option, not now: a ReadyToRun Worker (to be measured with the engines, ticket 09a).
- Documents: `ticket-0` (W16 Worker part and the cold `Hello` table), ADR 0003 (launcher verified on Windows 11 and 10 22H2), `ipc-spec` (Watchdog and the margin), `architecture` (how the Worker limits are enforced: job CPU cap as a safety net, `E_MEM` deduced from the peak), `release-pipeline` (`--remove-sandbox`, narrower grant). Not verified: firewall-off states (07c, #47), native allocation at the cap (09a), the journal half of W16 (08).

## 2026-11-15 #56 — Ticket 07b: first CI run, folder owner of an elevated administrator
- The first CI run failed in every sandbox test: on the runner the folders belong to the Administrators group (the token's default owner), so the set-up answered `FolderNotOwned`. This was one of the "low" notes of the audit; it is a real defect, so it is fixed: a folder counts as the user's if its owner is the user or the token's default owner. Ticket 07b's known limit is reworded. Not provable locally (this PC's token owner is the user); the CI is the check.

## 2026-11-15 #55 — Ticket 07b: known limits and an installer criterion
- Ticket 31 (issue #38) gets criterion 8: the clean-up must not remove a folder access the installer created (shared marker, or remove only what the app added). Ticket 07b gets a "Known limits" section with the other two low findings of the audit (pipe-handle inheritance window, Administrators-owned folder). No code change.

## 2026-11-14 #54 — Ticket 07b, step 8: security audit of the IPC and the launcher, one fix
- Focused review (not the full six-phase workflow) of `src/Kalei.Core/Ipc`, `ISandboxLauncher` and `src/Kalei.Platform.Windows/Sandbox`, threat model: the Worker is untrusted, the Core is trusted. IPC framing, caps, validation, watchdog and session: no confirmed finding. Launcher: job limits, handle list, environment and kill-on-close as designed.
- **Medium, fixed:** the first-run grant to ALL APPLICATION PACKAGES was inherited by every subfolder, so in portable mode a compromised Worker could read `data\` (settings, logs) and any folder placed next to the executable. Now the grant is "this folder and the files directly in it" (`ObjectInherit` + `NoPropagateInherit`); the built-in Worker has no subfolders. Test first (red, then green); the real-process sandbox tests still pass. A grant already made by an installer is still accepted.
- Left as notes (low): `Remove()` deletes every explicit AAP allow rule on the folder, also one an installer made; the inheritance window of the pipe handles is closed only against other Kalei launches, not against another `CreateProcess` in the host; `FolderNotOwned` when the folder is owned by the Administrators group.

## 2026-11-14 #53 — Ticket 07b, step 6: SandboxCheck tool and the kit for the reference VM
- `tests/Kalei.SandboxCheck` (test-only, never shipped) now has `hello` (one start of the Worker, timed: set-up, `Start`, launcher-returns-to-Hello, total), `proofs` (the 20 sandbox proofs of the tests, each with its control outside the sandbox, PASS / FAIL / INCONCLUSIVE, for a machine with no SDK), `remove` and `host`. Run here on the Windows 11 PC from the tool: 20 of 20 PASS; warm Hello 182.6 ms after `Start` (233 ms in total, `Start` itself 50 ms).
- Kit in `tests/Kalei.SandboxCheck/kit/` (sources) and built into `E:\KaleiVM-07b\` by `build-kit.ps1` (97 MB, the Worker published trimmed as CI does, tools and test Worker untrimmed in their own folder; never touches `stato\` or `risultati\`). `LEGGIMI.txt` in Italian. Order: environment, first start after the copy (set-up of the sandbox included), 20 proofs, 10 cold starts (reboot, 150 s settle, one start), report. No automatic sign-in, UAC or secret (the VM signs in without a password). State written before each step that can fail or reboot, data only appended, report sanitised (not written if a user name, computer name or personal path is left) and copied to `\\tsclient\E` if the enhanced session is on, otherwise the manual copy is explained. The report says whether the worst case passes 2.5 s (both "after Start", which is what the 5 s timer measures, and "total").
- Tried on the PC with Windows PowerShell 5.1, without rebooting: a dry run, and a simulated sequence (`-NoReboot`, `-FakeUptime`, `-SettleSeconds`: first run, resume after a reboot, manual rerun while the reboot never happened, resume, finish): state, RunOnce removal, report and clean-up (profile and folder access gone) behave; those runs are marked "not valid" in the data. A bug found there: Windows PowerShell 5.1 hands a JSON array to the pipeline as one object (the proofs counted as one); fixed with `| ForEach-Object { $_ }`. **Not verified: the real reboot and the RunOnce resume on the VM** (they need the VM).

## 2026-11-14 #52 — Ticket 07b, step 5: clean-up command and first-run set-up
- `Kalei.App.exe --remove-sandbox` (`SandboxCommandLine`, Kalei.Platform.Windows): removes the AppContainer profile and the folder access, opens no window, exit code 0 or 1; any other arguments start the app as before. Windows only (`OperatingSystem.IsWindows()`). The first-run set-up is the launcher's: its first Start runs `SandboxSetup.Prepare()` once; anything but Ready gives `E_SANDBOX` and starts nothing (tested in step 4). The wiring of the launcher into the main window is ticket 10b.
- Tests first (5, all pass; 297 in the solution). The published App (ReadyToRun + trimmed) was run with the argument: exit 0. A first publish crashed with FileNotFoundException for `Kalei.Platform.Windows`: the incremental trim cache of the local `obj` was older than the code that now uses the assembly (its `deps.json` did not list it); after deleting `bin` and `obj` it works, as on a clean CI checkout. So that this cannot come back unseen, `ci.yml` gets a smoke step that runs the published App with `--remove-sandbox` and requires exit 0. **The CI change can only be tried by running CI.**

## 2026-11-14 #51 — Ticket 07b, step 4: tests on the real process in the sandbox
- `tests/Kalei.FakeWorker` gains probes (`probe:<name>`: TCP, raw UDP DNS, DNS lookup, read and write by path, read through an inherited handle, child process, environment) and two resource misbehaviours that exist only as real processes (`AllocateForever`, `SpinAfterHandshake`). `tests/Kalei.SandboxCheck` (test-only exe) is the separate "launcher" process for the kill-on-close tests. Every "must be blocked" test first runs the same probe outside the sandbox and fails as INCONCLUSIVE if that control does not succeed; the three that need the Internet for their control are skipped, not passed, when it is missing (none skipped on the Windows 11 PC).
- On the Windows 11 PC (Windows 10.0.26300): TCP to a local listener, TCP to the Internet, a UDP DNS query and a DNS lookup are blocked in the sandbox and work outside; a file by path, the user profile, the temp folder and the install folder (write) are denied; a listed handle is read and seeks, an unlisted one is not inherited; a child process is refused; the Worker has no user variables; a hung Worker (no heartbeat) is killed within 12 s of its start (10 s of silence); Cancel ends a Worker that ignores it; the Worker is gone within 5 s of its launcher being killed and of its launcher ending normally; a missing Worker or a missing set-up gives `E_SANDBOX`, is logged, and starts nothing.
- Measured, and changed the design: the memory cap does not post a job message for a .NET Worker, because the GC reads the job's cap and throws the OutOfMemoryException itself at 75% of it (the spike's Worker stopped at 72% of 2 GB). The cause is therefore read from the job's peak memory (at least 70% of the cap after the Worker ended: `E_MEM`), plus the job message for a native allocation that fails at the cap. A wrong constant (the "end of job time" message is 1, not 4) was caught by the memory test.
- 292 tests in the solution, all pass. Not verified: the Windows 10 reference VM (kit, step 6); a native (libvips) allocation hitting the cap, which needs the image Module (ticket 09a).

## 2026-11-14 #50 — Ticket 07b, step 3: the Windows sandbox launcher
- `WindowsSandboxLauncher` and `SandboxedWorker` (Kalei.Platform.Windows/Sandbox), written again from the spike's sequence, not copied: set-up once on the first Start (anything but Ready: no Worker, `E_SANDBOX`); two anonymous pipes created non-inheritable; the pipe ends and the Source/Output handles are made inheritable only while `CreateProcess` runs (one launch at a time) and are the only handles in `PROC_THREAD_ATTRIBUTE_HANDLE_LIST`; AppContainer with no capabilities; process created suspended, put in the Job Object (kill-on-close, one process, per-process memory cap, CPU time cap, die on unhandled exception, completion port for the cause), then resumed. Any failure ends the new process and throws `SandboxStartException` (a closed list of failures and the OS error number, never text); `WorkerSession` logs it as `SandboxStart`.
- Measured: with a minimal environment (no profile variable) `CreateProcess` fails with error 203 for an AppContainer; the Worker now gets `LOCALAPPDATA`, `TEMP`, `TMP` pointing to the Windows temp folder (which the sandbox cannot use), `PATH` (system32 only), `SystemRoot` and `windir`, and nothing of the user's environment.
- Test first: the real Kalei.Worker.Builtin in the sandbox sends its Hello and answers `E_FORMAT` (the first launcher test; 271 in the solution, all pass).

## 2026-11-14 #49 — Ticket 07b, step 2: AppContainer profile and sandbox set-up
- `Kalei.Platform.Windows/Sandbox`: `Native` (LibraryImport, so trimming and AOT safe; the SID is a `SafeHandle` freed with FreeSid), `AppContainerProfile` (no capabilities; created or taken if it exists), `SandboxSetup`: `Prepare()` creates the profile and, only if read-and-execute for ALL APPLICATION PACKAGES is missing and the folder's owner is the current user, adds that one access rule (inherited by folders and files); a folder that is not the user's and has no grant gives `FolderNotOwned` and is left untouched; `Remove()` deletes the profile and the explicit grant, and can be repeated.
- Tests first (6, all pass, on a temporary folder and a profile name of their own; no profile left behind, checked in the registry).

## 2026-11-14 #48 — Ticket 07b, step 1: the launcher seam in the Core
- `ISandboxLauncher.Start(WorkerStart)`: handles to inherit (SafeHandle, never paths), memory cap and CPU time cap. `IWorkerProcess.EndCause` (`None`, `MemoryLimit`, `TimeLimit`): when the sandbox ended the Worker for a limit and the channel closed, `WorkerSession` answers `E_MEM` or `E_TIME` instead of `E_CRASH`. `RequestOptions` carries `Handles` and `MemoryLimitBytes` (default 2 GB, the Limits table); the CPU cap is the request timeout times the logical processors, a safety net the wall-clock watchdog always beats.
- Tests first (4 new, 262 in the solution, all pass); the test launchers follow the new signature.

## 2026-11-14 #47 — Ticket 07b: criterion 6 moved to ticket 08
- W16 splits in two: ticket 07b proves the Worker half (a hung Worker killed, Cancel ends the Worker, nothing left running); ticket 08 owns the partial Output file and the journal (its criteria 3 and 4). 07b is no longer blocked by 08. Tickets 07b and 08 and the README table updated; issues #9 and #10 get the same text. Documents only.

## 2026-11-14 #46 — Ticket 07a merged (#64); criterion 6 added to ticket 09a
- PR #64 squash-merged after a green `build`, issue #8 closed. Ticket 09a (issue #11) gets criterion 6: the constant Module declarations of the Worker (images, data, text 1.0.0) are replaced by the manifests' when the engines arrive, and no Module is declared without an engine. Issue body updated with the same text. Documents only.

## 2026-11-13 #45 — Ticket 07a, step 3: Worker host, real Worker over real pipes, Hello latency
- `Kalei.Worker.Builtin`: `WorkerHost` (Hello first, before any engine; one request; pure heartbeat every second while it runs; Cancel stops it; any broken frame from the Core ends it with code 2, unanswered), `UnavailableHandler` (every request answers `E_FORMAT` until the Modules exist), `BuiltinModules` (images, data, text, 1.0.0, constants of the build). Started with two handle numbers; without them it exits 2. CI smoke step now expects exit 2.
- Tests: 258 in the solution, all pass. The Worker host in-process (Hello first, heartbeats at most 10 per second, Cancel, 8 kinds of broken Core), the real Worker executable through `WorkerSession` over anonymous pipes, and the Worker **published trimmed** by the test itself (`PublishedWorkerTests`, `-p:TreatWarningsAsErrors=true`).
- **Hello latency, published trimmed Worker, process creation to the Hello frame read, WARM on the Windows 11 PC, 10 starts after one to fill the cache: min 202 ms, median 206 ms, max 220 ms** (the spike Worker: 46 ms, a text line). Not a cold start; to repeat cold on the reference VM in ticket 07b. Against the 5 s handshake timeout: 24 times the median, 22 times the maximum.
- Checked locally like CI: `dotnet build -warnaserror`, `dotnet test`, `dotnet format --verify-no-changes`, Worker and App published trimmed with warnings as errors (no warning). Not verified: the sandbox (07b), cold start of the Worker, CI of the PR (see the PR).
- First CI run of the PR failed on one test (race: the Worker host returned on Cancel before the engine had seen the cancellation). Fix: the host waits up to 1 s for the engine to unwind; the in-process timers of the session tests were also loosened (Hello 1 s, heartbeat 500 ms; process transport heartbeat 2 s) against slow runners. Whole suite run twice in Release locally: 258 of 258.
- Second CI run: the heartbeat test counted heartbeats in a fixed half second and saw 1 on the slower runner. Rewritten to depend on events, not on speed: the handler finishes only when the test releases it, and the test checks four heartbeats arrive at least 50 ms apart (interval 100 ms).
- Third CI run: tests green; the smoke step failed because PowerShell ends a step with the exit code of the last native command (the expected 2). The step now resets `$LASTEXITCODE` after checking it. The change to the CI file can only be tested by running CI.
- Spec v1 clarified in the same PR: the size-cap row applies to known types (an unknown type or a missing `{"type":"` prefix is case 5 or 4: no cap can be chosen, the body is never read in full); `IPC_END` is logged only for channel failures.

## 2026-11-13 #44 — Ticket 07a, step 2: Core session, watchdog, fake launchers
- `WorkerSession` (Core): one request per Worker; state machine `AwaitHello` → `Open` → `Done`; watchdog (Hello 5 s, no frame 10 s, request timeout, Cancel 3 s, 3 s after the final frame); Progress checked (not decreasing, not above the Source size); answer must match the request; a frame after the final one is `OutOfSequence`; the Worker is always ended before the call returns; a launcher that throws is `E_SANDBOX`. `ISandboxLauncher`/`IWorkerProcess` defined (streams, `Kill`, `WaitForExitAsync`); `IModuleCatalog` is the seam for the manifest loader. `LogEvent` carries typed `Error`, `Reason`, `Phase` (enums only) and the new code `IpcEnd`, written only when the channel failed.
- Tests first, 83 pass: honest paths for the four requests and every row of the spec table (cases 1–15), each on two transports: in-process (in-memory pipes, timers of 300 ms) and a real process (`tests/Kalei.FakeWorker`, anonymous pipes, no sandbox). The scripted behaviours are one file shared by both (`Behaviours.cs`).

## 2026-11-13 #43 — Ticket 07a, phase 2, step 1: IPC messages and framing (branch feat/07a-ipc)
- PR #63 (spec v1) merged after a green `build`. Code in `src/Kalei.Core/Ipc`: the 12 messages as records with the discriminator `type` (System.Text.Json source generator, `UnmappedMemberHandling.Disallow`, `RespectNullableAnnotations`, strict enums), `FrameWriter`, `FrameReader` (length, cap of the type read from the first 32 bytes, strict UTF-8, `JsonDocument` with depth 4 and no duplicate keys, no nulls, unknown/missing field found from the generated metadata, ranges and patterns), `FrameRateLimiter` (100 frames per second). Tests first: 124 pass (cases 1–8 and 12 of the spec table, caps, round trips).
- Options checked on Context7 (/dotnet/docs) before writing: `JsonSourceGenerationOptions.UnmappedMemberHandling`, `JsonDocumentOptions.AllowDuplicateProperties` (.NET 10), `JsonPolymorphic` discriminator that must come first unless `AllowOutOfOrderMetadataProperties`, `RespectNullableAnnotations` (null throws, a missing property does not: `required` does that).

## 2026-11-13 #42 — Ticket 07a, phase 1: IPC specification v1 (PR, not merged)
- `docs/ipc-spec.md` is v1: every message with fields, limits and a JSON example (all examples parsed); version negotiation (exact match, `1`); framing with unsigned length, 1 MB protocol maximum, a size cap per message type (only the `PreviewData` payload reaches 1 MB) and a rate cap of 100 frames per second; session state machine; watchdog table; case table for malformed, unknown, oversized and out-of-sequence frames, each with a closed log reason and an error code. New code `E_CRASH`. Decisions D1–D9 recorded as taken by the owner.
- Handshake margin written with the measured data: the Worker's cold start was never measured (warm 46–48 ms); against the UI's cold figures on the VM the 5 s timeout is 18 times `Main` (278 ms) and 3.1 times the slowest full-window start (1,614.8 ms), an inference. Ticket 07b must measure `Hello` cold.
- `architecture.md` and `module-manifest.md` aligned (string options at most 256 bytes). Documents only, no code.

## 2026-11-13 #41 — Ruleset on main: PR and green CI required
- PR #61 (ticket 39) squash-merged, issue #52 closed. Ruleset `main` created on the default branch and active, with an empty bypass list: pull request required (0 approvals, solo owner), required status check `build`, force push and branch deletion blocked, branch not required to be up to date. Checked with `gh api` (rules listed for `main`: deletion, non_fast_forward, pull_request, required_status_checks).
- `CLAUDE.md`: no direct push to `main`, every change goes through a branch and a PR. Not tested by an actual rejected push (the agent did not push to `main` on purpose).

## 2026-11-13 #40 — Ticket 39 (issue #52): CI on GitHub Actions
- `.github/workflows/ci.yml`: on push to `main`, on pull requests and on manual dispatch; one job `build` on `windows-latest`. Steps: restore, `dotnet build -warnaserror`, `dotnet test`, `dotnet format --verify-no-changes`, Worker published trimmed with warnings as errors plus smoke test (exit 0), App published ReadyToRun + trimmed with warnings as errors, then `build/Assert-RuntimeVersion.ps1` (fails below runtime/ILCompiler 10.0.14, or if it finds none).
- Security: actions pinned to full SHA (checkout v7.0.1, setup-dotnet v6.1.0, cache v6.1.0), `permissions: contents: read`, no secret, no `pull_request_target`, no untrusted input in scripts, `persist-credentials: false`, SDK from `global.json`, NuGet cache keyed on `Directory.Packages.props`, `.csproj` and `global.json`, no artefact upload.
- Cost, checked 2026-11-13 on https://docs.github.com/en/billing/concepts/product-billing/github-actions: standard runners in public repositories are free; larger runners are billed and not used. The repository is public. First run on PR #61 (https://github.com/AndreaAzzarello/kalei/actions/runs/43438906646): green, job 1 min 35 s (about 2 billable minutes, rounded up per job; nothing charged on a public repository). Longest steps: Set up .NET 23 s, App publish 15 s, Restore 11 s, format 6 s, Worker publish 5 s; tests 30 of 30 in 1 s; cache was empty on this first run. SDK 10.0.404, runtime 10.0.15, published runtime pack 10.0.15 (check passes). Image windows-2025 version 20261103.629. The account billing page (web login) is not read by the agent: the owner checks it.
- Whole sequence run locally first: 30 tests pass, format clean, both publishes without warnings, Worker exit 0, runtime 10.0.15. Merge protection is only a recommendation (`docs/tickets/README.md`).

## 2026-11-13 #39 — Graphify rule: code-only updates
- `CLAUDE.md`: the graph is updated only with `/graphify . --code-only --update` (AST, free). Document extraction only on the owner's explicit request.
- Reference cost: the full graph of 2026-11-13 used 547,410 tokens, all on documents; code cost 0.

## 2026-11-13 #38 — Ticket 05 merged (#60); no .pdb in releases; Graphify index
- PR #60 squash-merged (ticket 05, issue #6 closed). Tickets 30 (criterion 6, ZIP) and 31 (criterion 7, installer) now require that the release publish contains no `.pdb` file, in particular the native ones of SkiaSharp and HarfBuzzSharp (about 100 MB in a plain publish); checked by listing the files; issues #37 and #38 updated.
- Graphify run on the repository (129 files: 36 code, 82 documents, 11 images skipped to save tokens): 533 nodes, 788 edges, 35 communities. Code (AST) 212 nodes and 324 edges at no token cost; documents 316 nodes and 535 edges from 4 Haiku subagents, 547,410 tokens in total (input and output together). Health: 68 edges with an endpoint that is not a node, 25 collapsed same-endpoint edges. `graphify-out/` is local and ignored by git.

## 2026-11-13 #37 — Ticket 05: samples, publish checks, documents
- `tests/samples/README.md` (rules; large samples generated, `tests/samples/generated/` ignored by git). A guard test keeps `InvariantGlobalization` out of `Directory.Build.props`, off in the App and unset in Core and Donut.
- Publish checked locally with warnings as errors: App (ReadyToRun + trimmed, self-contained win-x64) and Worker (trimmed) both succeed with no trimming warning; the published Worker exits 0; App assemblies carry the ReadyToRun header, the Worker's do not (as decided). App folder 55.0 MB without `.pdb` files, but the publish also copies two native `.pdb` (libSkiaSharp 80 MB, libHarfBuzzSharp 20 MB) that the release pipeline must leave out (tickets 30 and 31).
- Measured in invariant mode (TRD): `it-IT` cannot be created and `1.234,56` fails with the invariant culture, while an explicit `NumberFormatInfo` in code parses and formats it. Not verified: cold start of the window (ticket 10a), the CI (ticket 39), other machines.

## 2026-11-13 #36 — Ticket 05: logging abstraction without paths (criterion 7, S10)
- `IKaleiLog.Write(LogEvent)`; `LogEvent` holds only a level, a code and an optional duration (no string, object, Uri, FileSystemInfo or Exception). A shape test reads every public member of the logging types and fails on any free-text or path-like type; eight deliberately bad sample types prove that each way of smuggling a path in is caught.
- The file writer with rotation and the log scan are ticket 26.

## 2026-11-13 #35 — Ticket 05: adapter interfaces and Windows paths (criteria 2 and 3)
- Core.Platform: `IPlatformPaths` and `IInstallerLayout` complete (`InstallMode`, `DataFolderStatus`); `ISandboxLauncher`, `IPlatformImageCodec` and `IFileOrigin` are empty and name the ticket that defines their members (07a/07b, 09a/18, 27). No hook or shell interface.
- Platform.Windows: `WindowsInstallerLayout` (marker `kalei.portable`) and `WindowsPlatformPaths` (installed `%LOCALAPPDATA%\Kalei`, portable `data` next to the executable; logs, settings.json, temp). `CheckDataFolder` reports a folder that cannot be written. Tests written first cover both modes and the not-writable case.

## 2026-11-13 #34 — Ticket 05: dependency test (criterion 4)
- Metadata scanner (System.Reflection.Metadata, nothing loaded) with one rule per assembly: Core (no System.Net.*, Process, Pipes, Microsoft.Win32.* except SafeHandles, native calls), App (no System.Net.*), Donut (no UI or OS API, no other Kalei project). A fixture that breaks every rule proves the scanner sees each one; the three real assemblies pass.
- Tests run on Microsoft.Testing.Platform (xunit.v3), which .NET 10 requires for `dotnet test` (set in `global.json`).

## 2026-11-13 #33 — Ticket 05: solution, projects and build settings
- Kalei.slnx with Kalei.App (Avalonia 12.1.6, empty window), Kalei.Core, Kalei.Donut, Kalei.Platform.Windows, Kalei.Worker.Builtin and tests/Kalei.Tests (xunit.v3); all net10.0, central package versions, `global.json` pins SDK 10.0.404 (runtime 10.0.15 installed, above the 10.0.14 floor).
- Build settings: warnings as errors, analyzers at latest-recommended, NuGet audit on, no solution-wide InvariantGlobalization (App explicitly off, Worker on with the TRD constraint). Build and format check pass.

## 2026-11-13 #32 — Ticket 05 preparation: decisions recorded before the skeleton
- Ticket 03d: the meaning of "smooth" is confirmed (at most 1% of frames over 33 ms, median within 10% of the refresh period).
- Spec and ticket 05 aligned: no interface for the global pointer hook or shell integration in 1.0; the Core ban on `Microsoft.Win32.*` excepts `Microsoft.Win32.SafeHandles` (file handles for the Broker, ticket 08).
- Globalization decided: `InvariantGlobalization` is not set solution-wide. App off (Italian formatting); Core and Donut never use the OS culture; the Worker may use the invariant mode only with explicit `NumberFormatInfo` in code, with a test of `1.234,56` on the published Worker (tickets 20a, 20b, 22; TRD with the Microsoft sources and what they do not state).

## 2026-11-12 #31 — Ticket 03d (issue #58): software rendering or GPU
- New ticket 03d (group:1.0, size S, needs-owner-hardware, issue #58): on the Windows 11 PC with a GPU compare the default (GPU) with software rendering on warm start-up, Donut latency at 100% and 300%, smoothness of the ring rotation and colour change (frame times over 5 s) and CPU use. Software rendering is adopted only if the Donut stays at 100 ms or less and the animation is smooth; the automatic choice (software only without a usable GPU) is evaluated with Avalonia's documentation (default list `AngleEgl`, then `Software`; automatic fallback when no GPU).
- The meaning of "smooth" (at most 1% of frames over 33 ms, median within 10% of the refresh period) is a proposal in the ticket, to be confirmed before the run.
- Ticket 10a gets a criterion: cold start of the real window within 1.3 s on the reference machine, with the font risk recorded. Tickets are now 49 (index, `CLAUDE.md` and the labels page updated); links and ticket structure checked (0 errors).

## 2026-11-12 #30 — W7 decision: threshold 1.3 s, ReadyToRun + trimming ships, AOT optional
- Owner decision after ticket 03c. **Threshold revised from 1 s to 1.3 s** (median of 10 cold starts, second frame, reference VM with 2 vCPU, 4 GB, SATA SSD, Defender). Reason: the cold start is the worst case, and the measured values go from about 970 ms (files already scanned) to about 1120 ms (first start after copy, #47), both inside with a headroom of 332 and 177 ms; the 1 s was an initial value not derived from data. Revised after the measures, with the figures recorded in ticket-0. No warm target existed in the documents (418 ms is a measurement).
- ADR 0001 now says the UI ships with ReadyToRun + trimming; Native AOT is **not mandatory**, an opportunistic trial after the CI (ticket 38) with numbers to beat on the VM (968 ms; 811 ms with software rendering) and the same kit without the automatic sign-in. PRD, TRD, architecture, 1.0 spec, release pipeline, tickets 03a, 03c and 38 follow.
- Software rendering is not adopted yet (ticket 03d, issue #58): GPU against software on the Windows 11 PC. Open risk: the Bricolage Grotesque font is not in the spike and may raise the start-up time; measured again with the real window (ticket 10a).

## 2026-11-12 #29 — W7 cold-start breakdown on the reference VM (ticket 03c, issue #56)
- 45 valid cold starts of six variants of the spike window (ReadyToRun + trimming, same measure as #47, reboot + 150 s before each start, unmeasured warm-up, order rotated; a, b, d x10, c, e, f x5). Baseline **968 ms** median (925–993), 10 of 10 under 1 s, where #47 gave 1122.7 ms: the method differs and the data cannot say which factor weighs; the baseline also rises about 7 ms per round.
- Where the time goes (baseline): first managed code 210 ms, up to Main 278 ms (29%), builder + Avalonia/Skia platform 375 ms (39%), theme + window + layout + second frame about 300 ms. About two thirds of the start is waiting (CPU 313 ms of 968), cause not measured.
- Variants: window first (b) 918 ms but complete content 986 ms, no real gain; lean start (c) +23 ms; runtime options with ReadyToRun composite (d) **+578 ms**, worse in every phase; b + c + d (f) +530 ms; software rendering (e) **811 ms, −150 ms** (platform services 280 → 153 ms).
- Not verified: Native AOT, software rendering on a PC with a GPU, the cause of the drift and of the gap to #47, the real font in the window. Raw data and report stay out of the repository; code and kit on `spike/03a-build` (`92efe87`, `8abb070`).

## 2026-11-11 #28 — Reference VM results (issue #47): W1–W4, W8, W10 pass, W7 fails
- Hyper-V VM, Windows 10 Pro 22H2 build 19045.6456, 2 vCPU, 4 GB, host disk a SATA SSD; firewall services and profiles on, Defender only, no third-party firewall. **W1–W4 pass** (15 pass, 0 fail): the sandbox converts PNG to AVIF and WebP, TCP, UDP, DNS and loopback fail inside and succeed outside, handles are seekable, no admin needed; **W8 pass** (trimmed Worker 10 of 10). ADR 0003 and 0006 are now accepted for Windows 11 and Windows 10 22H2; the stopped-firewall states stay open (W19, W20).
- **W7 fails** with ReadyToRun + trimming: median 1122.7 ms over 10 cold starts (min 1020.8, max 1614.8) against 1000 ms. ADR 0001 unchanged, decision open: new ticket 03c (issue #56) breaks the start into phases and tries optimisations without AOT before the owner chooses between AOT (ticket 38), a revised threshold and optimisation. Tickets are now 48.
- **W10 passes** (criterion 1 of ticket 04): 10 valid cold rows, frame2 median 32.2 ms, max 53.5 ms, 10 of 10 under 100 ms, drops Copy and source unchanged 10 of 10. One file per drop and one screen at 100%; the first round (31.4 ms by eye) was lost when the kit restarted the phase. Issue #5 closes.
- The kit's final script hung in the W10 phase: `Get-Content` lines in the JSON expand to a huge object tree in Windows PowerShell 5.1 (`PSPath`, `PSDrive`), so `w10.json` was never written and a restart repeated W10. Reproduced on the host; the sanitised report was composed there from the raw files. The firewall kit (W19) does not use that code.
- The temporary automatic sign-in was removed by the system task (reported `ok`); the report's own registry check did not run because the VM was already back at its checkpoint.

## 2026-11-10 #27 — Donut scaling proof (ticket 04, criterion 3 passes)
- Second run on the Windows 11 dev PC with the fixed log: 150% (10 valid cold rows, frame2 median 36.0 ms, max 43.5), 200% (5 rows, 28.2 ms), and the window across the edge of two screens at 150%/100% (28.0 ms) and 200%/100% (26.3 ms), 5 rows each. 25 of 25 under 100 ms, ring inside the window 25 of 25, drops Copy and source unchanged 25 of 25, ring whole and centred by eye. The 150% series is the slowest, well under the limit; cause not measured.
- The recorded screen index differs between series because the straddling window sits half on each screen; the ring is placed from the cursor in the window's own units, not from the screen. One pair (index 2, scale 2.00) is not explained.
- Criterion 3 of ticket 04 passes; issue #5 stays open for criterion 1 only (latency on the reference VM, #47). ADR 0008 unchanged.
- Ticket 10a (#13) gets a new criterion: initial and minimum window size fit 1366×768 at 100% and 1920×1080 at 200% with no clipped content (the 900×620 DIP spike window did not fit the latter).

## 2026-11-10 #26 — In-app Donut spike (ticket 04, W10)
- Windows 11 dev PC, three monitors (100%, 300%, 100%), warm: overlay on the second frame after the first drag-enter in 24.5–30.2 ms median (max 31.4), 15 of 15 valid cold rows under the 100 ms limit; ring inside the window in 15 of 15, also with the window across two 100% screens. Not 10 valid runs per series, and not the reference VM.
- Format known before the drop: file list and extension at drag-enter, header sniff of 16 bytes in 1–2 ms; unknown extension shows "analysing". Drop reported as Copy, source unchanged: 27 of 27.
- Missing rows were a log bug, not the first run: a 1 s timer wrote the row and the window closed first after a quick drop. Fixed on `spike/04-donut` (row at the second frame, `enter` column, runs repeated until valid); re-entries had also lowered the first medians.
- Open: VM (#47), 150% and 200%, window across screens with different scaling. ADR 0008 unchanged (no fallback); #5 stays open.

## 2026-11-10 #25 — Canary without Internet probes; CI ticket
- Owner decision: the network canary makes no outbound connection to the Internet. Removed the probes to 1.1.1.1 and example.com and the DNS probe. Two TCP probes remain: `local` (the Core's listener on 127.0.0.1) and `net` (192.0.2.1:443, TEST-NET-1, RFC 5737). The verdict follows the Winsock code: `WSAEACCES` is blocked, timeout or unreachable is `unproven`, a connection is `leaked`; at most 1.2 s. Sources: RFC 5737 §3–4, Windows Sockets error codes, WFP ALE layer pages.
- Not stated by Microsoft (so W20 measures it, also offline and with the adapter disabled): which layer gives which code, and whether the connect filter runs before route selection. Our reading that DNS is done by the DNS Client service is not stated in a page we read, so it is marked as such. The notice `NETWORK_ISOLATION_UNPROVEN` is neutral, at most once per session, and says that Conversions work normally.
- New ticket 39 (issue #52): CI on GitHub Actions (build, test, format, trimming warnings; actions pinned by SHA; `contents: read`; SDK 10.0.14 or later). Tickets 30 and 38 now depend on it. Tickets are now 47. Remote branches `docs/01-sandbox-results` and `docs/03a-build-results` deleted (owner authorisation).

## 2026-11-10 #24 — Build spike (ticket 03a, W7–W9)
- Native AOT could not be tried: no MSVC linker on the dev PC (owner decision: not installed). It will be tried on a GitHub Actions Windows runner (ticket 38, issue #51); ADR 0001 stays unchanged until then. The ILCompiler advisory (patched in 10.0.14) also covers the .NET runtime that app and Worker ship: release builds must use 10.0.14 or later. ReadyToRun + trimming works: window start-up median 418 ms warm, app 23.5 MB zipped (Windows 11 dev PC, to repeat cold on the VM, #47).
- W9: the trimmed Worker passes with warnings as errors and a smoke test on the trimmed binary. Replacements: MiniExcel (3 trim warnings) by Sylvan.Data.Excel reader + own XLSX writer; YamlDotNet only through `YamlStream`. CSV library is Sep.
- W8 first estimate: app + Worker 42.7 MB zipped (target 45). Spike code stays on branch `spike/03a-build`.

## 2026-11-10 #23 — Network canary (S5) and the firewall dependency
- Microsoft's pages (WFP sublayer "Windows Application Isolation", "UWP default" and "AppContainer loopback" block filters, BFE) show the AppContainer network block is done by WFP filters; none says what happens with the Windows Firewall service or BFE stopped, profiles off, or an allow rule. ADR 0003 now says so, with the quotes.
- New: architecture section "Network canary" (three fixed probes, verdicts, when it runs, at most 1.5 s, promise shown only if `isolated`, log event without personal data), ipc-spec messages `Canary` and `CanaryResult` and notice `NETWORK_ISOLATION_UNPROVEN`, glossary term, proofs W19 (VM, five firewall states) and W20 (canary notices it), ticket 07c (issue #50). The two external probes need the owner's confirmation before they ship.
- ADR 0003 and 0006 read "accepted per Windows 11; Windows 10 22H2 pending #47". New ticket 38 (issue #51): Native AOT trial on a GitHub Actions Windows runner, with the analysis of the ILCompiler advisory first. Tickets are now 46.

## 2026-11-10 #22 — Sandbox spike (ticket 01, W1–W4)
- On the owner's Windows 11 PC (to repeat on the reference VM, issue #47): AppContainer with no capabilities + Job Object + inherited handles converts PNG to AVIF and WebP; TCP, UDP, DNS and loopback all fail inside, all succeed outside (S5 holds here); filesystem by path denied; handles are seekable (TIFF, AVIF); memory cap, timeout, no child process and kill-on-close work; the install-folder ACL for ALL APPLICATION PACKAGES needs no admin.
- ADR 0003 and ADR 0006 now accepted for Windows 11; Windows 10 22H2, cold timings, a stopped firewall service and HEIC through WIC in the sandbox not verified. Spike code stays on branch `spike/01-sandbox`.

## 2026-11-10 #21 — Ticket 03b criterion 4 marked superseded
- Criterion 4 (original Mayenne Sans licence) now carries a "superseded" note: owner decision, only Bricolage Grotesque (OFL 1.1) is cited, Mayenne Sans is not needed. Issue #4 stays closed.

## 2026-11-10 #20 — Image engine content (ticket 02, W5 and W6)
- Prebuilt libvips 8.18.7 writes AVIF (AV1) and GIF, plus WebP and TIFF; it has no BMP, ICO or HEVC. SVG loading can be disabled and BlockUntrusted works (checked by behaviour).
- HEIC: WIC decoded a HEIC on the owner's Windows 11 PC, libvips could not. Required extensions, decode in the sandbox and Windows 10 not verified.
- Matrix: BMP, ICO and HEIC leave 1.0 until tickets 17 and 18 (confirmed by the owner). Spike code stays on branch `spike/02-image-engine`, only results are in main.

## 2026-11-10 #19 — Licence and signing checks (ticket 03b, W18)
- Inno Setup 7.1.1: licence permits use for any purpose at no cost; the site only asks commercial users to pay. Suitable.
- SignPath Foundation: free for OSS but needs a public release, MFA, manual approval per release and a code signing policy page; the Foundation is the publisher. Owner decision: applies after the first public release, 1.0 may ship unsigned; requirements added to the TRD and ticket 32. Apply form and supported CI not verified.
- Owner decision: the installer counts as binary redistribution, so Inno Setup's copyright and web address go into THIRD-PARTY-NOTICES (ticket 30).
- Mayenne Sans original OFL.txt not found and not needed: only Bricolage Grotesque (OFL 1.1) is cited, no mention in README or notices.

## 2026-11-10 #18 — Tickets published as issues
- The 44 tickets are GitHub issues #1–#44 in ticket order, with labels for status, size and group; "Blocked by" and the links between tickets use real issue numbers, links to the spec and feasibility document are absolute.
- docs/tickets/README.md now lists the issue number next to each ticket file.

## 2026-11-10 #17 — Public repository and issue tracker setup
- Commit authors rewritten to the GitHub noreply address before the first push; the public repository holds main only (the prototype branch stays local).
- Private vulnerability reporting enabled; GitHub Issues chosen as tracker, with labels for triage roles, status, size and group (docs/agents/).
- The 44 tickets are not published as issues yet.

## 2026-11-10 #16 — Raw-pixel previews and term clean-up
- Previews travel as raw BGRA pixels (length checked as width x height x 4), so the app has no image decoder and S3 has no exception; preview size added to Limits.
- "Ticket 0" in ADRs, TRD, PRD, matrix and architecture now says "the feasibility spike"; CLAUDE.md index lists spec and tickets.

## 2026-11-10 #15 — Repository setup files
- Added LICENSE (MIT), README (English with an Italian section; every claim marked planned or conditional on the S5 release gate), SECURITY.md (private vulnerability reporting, scope, SHA256SUMS check) and .gitignore (.NET, Avalonia, backups, generated samples).
- Branch renamed master to main (local only; no remote, no push).
- GitHub Actions free plan for public repositories with standard runners checked on the primary source and recorded in the TRD and the release pipeline; Windows runners are not named on that page, so the first run is checked on the billing page.

## 2026-11-10 #14 — Review fixes to spec and tickets
- Five reviewers read spec, tickets and the feasibility document with empty context; every finding was checked against the text (none false; three partial). The owner approved all fixes and eight product choices.
- Product choices: XLSX "all sheets" moves to 1.1; no back Face or wheel flip in 1.0; no saved conversion defaults; no "Treat as…"; the releases button lives in Settings as "Open Releases page"; Cancel is cooperative with a kill after 3 s; watchdog 10 s with progress every 2 s; UTF-16 accepted as input.
- Batch rule is now by Format (a file already in the target is skipped); TXT → TXT is the only same-Format pair; limits table gained editable and hard-maximum columns; notices are separate from error codes.
- Tickets regenerated: 44 (03, 07, 09, 10, 12, 14, 20 split into a and b, new ticket 37 for the Advanced panel); each has stories, manual-check line and numbered criteria; the README has a story-to-ticket table.

## 2026-11-10 #13 — Tickets for 1.0
- docs/tickets: 36 local tickets as vertical slices with blocking edges, size, rules S1–S12 and numbered acceptance criteria; index with starting points and critical path.
- Groups: Windows spike 01–04, core and first flow 05–12, rest of 1.0 13–29, release 30–33, non-blocking spikes 34–36 (global gesture, Linux, macOS).
- Checked: no dependency cycles, every S rule and every W/L/M proof assigned to a ticket, links and anchors valid.

## 2026-11-10 #12 — Settings and release pipeline specs
- docs/spec/settings.md: data locations (installed and portable), settings schema with atomic write, migration and corrupt-file handling, Limits page rules, localisation rules, error catalogue test, log format and rotation.
- docs/spec/release-pipeline.md: build to draft release in order, sandbox set-up at install time, portable behaviour, uninstall, CI cost check.

## 2026-11-10 #11 — 1.0 Windows spec
- docs/spec/1.0-windows.md: problem, solution, 65 user stories, implementation decisions (components, formats and defaults, preselected targets, Batch rules), three test seams, out of scope.
- Test seams: Core pipeline through the sandbox-launcher interface, the Worker IPC boundary, the pure Donut library.

## 2026-11-10 #10 — Reference machines and Baton note
- Reference machines recorded: Hyper-V Windows 10 22H2 (2 vCPU, 4 GB) as the worst case, owner's Windows 11 desktop (two monitors) for Donut and DPI, Mac mini M1 for macOS, Ubuntu and Fedora VMs for Linux.
- W12–W15 (global hook, Sentinel, false triggers, UIPI) moved out of the 1.0 blocking proofs into a 1.2 spike.
- ADR 0001 now says what Baton is (the author's earlier WPF download manager).

## 2026-11-10 #9 — Brief, TRD and terminology cleanup
- design-brief: decisions first, options not chosen moved to an appendix; accent steps now 120° (Bloom), Donut faces table, accents marked used/reserved.
- TRD: one font-subset definition, BMP/ICO codec row, SignPath and Inno Setup checks moved before 1.0. Earlier corrections kept here: NetVips.Native is LGPL-3.0+; PDFsharp MIT only up to 6.2.x; resvg is Apache-2.0 OR MIT; only BtbN has an LGPL FFmpeg build; libvips web vs all build to check.
- Worker executable renamed Kalei.Worker.Builtin; Module/Worker/Worker executable defined in the glossary; links between documents checked (no broken link or anchor).

## 2026-11-10 #8 — Ticket 0 plan and spec drafts
- docs/ticket-0.md: 18 Windows proofs (blocking 1.0) with numeric pass/fail and fallbacks, plus Linux and macOS spikes (not blocking).
- docs/ipc-spec.md: inherited anonymous pipes, framed JSON, messages including Probe/Preview, watchdog, error codes.
- docs/module-manifest.md: manifest schema with typed Options, no limits and no hashes inside.
- docs/format-detection.md: signature table, header stage in the Core (64 KB), probe stage in a Worker.

## 2026-11-10 #7 — Multiplatform architecture, Windows first
- ADR 0010: no OS API in the Core; Platform adapters per OS; 1.0 Windows only, Linux and macOS in 1.x, each after its own spike and with the no-network gate.
- Sandbox proposed per OS with primary sources: Windows AppContainer; Linux seccomp + Landlock (bubblewrap/Flatpak as extra layer); macOS App Sandbox (works ad-hoc signed per Apple DTS; network block still to prove).
- macOS plan B without an Apple account: ad-hoc build, Open Anyway, same sandbox; notarisation is distribution only.
- Capability table per OS added to architecture; future distribution options added to the TRD; glossary: Platform adapter, Capability table.

## 2026-11-10 #6 — Security: one source of truth, no-network release gate
- architecture.md now holds the only copy of the security rules (S1–S12); CLAUDE.md keeps a one-line checklist with the same numbers.
- S5: no network for Workers is a release gate per OS; if not proved, the promise is removed, no fallback is sold as equivalent.
- New rules: Core reads headers only (64 KB), previews/thumbnails/structure detection in a Worker; per-file module hashes at every load; limits never from module.json.
- Output hygiene: CSV formula neutralising, HTML CSP, explicit XLSX strings, temp-file exception with journal, origin mark without URLs.
- Limits table, inherited anonymous pipes instead of named pipes, PDFsharp rule made precise (6.5+ banned, 6.2.x pinned fallback).

## 2026-11-10 #5 — Narrow 1.0 scope after the EGM review
- Review by five fresh reviewers gave 24 findings; all accepted and checked against the real text (none false).
- 1.0 now: Windows 10 22H2/11 x64, in-app Donut kept, only formats confirmed by the spike, one target format per Batch, no size Estimate, no module installer.
- Module installer, per-Category targets, Explorer menu, CLI and recent conversions move to 1.1; Linux/macOS to 1.x; global Donut stays 1.2.
- Formats now map to one Category each (JSON/YAML/XML count as document); PRD Release order is the single source for version numbers.

## 2026-11-10 — Icon contrast fix and .ico
- App icon container changed from #4B3FD1 (2.27:1 on a dark taskbar) to #6C5FF1 (worst case 3.06:1 over a taskbar sweep; petals 4.62:1).
- The accent dot now sits on a container-coloured halo (it had only 1.68:1 against white petals).
- Added assets/icon: two SVG sources, kalei.ico (16/24/32/48/256) and its build script.
- PDF/hook/font research recorded in the TRD (SKDocument does not subset fonts; Mayenne Sans licence still unverified).

## 2026-11-10 — Round 4 decisions recorded
- After studying Filee (read only, nothing copied): Kalei stays independent (ADR 0007).
- Donut in 1.0 as an in-app overlay (ADR 0008); global Donut in 1.2, opt-in, signed build (ADR 0009).
- Global gesture: mouse hook only, modifier polled, no keystroke recording; minimal Sentinel process (≤ 20 MB target, to measure).
- Release order: 1.0 window + in-app Donut, 1.1 Explorer menu + CLI, 1.2 global Donut. Layout A Quiet confirmed.
- Ticket 0 spike extended: in-app Donut, Sentinel RAM, Native AOT with Avalonia + Skia.

## 2026-11-10 — Brand choices and prototype
- Chosen: logotype "kalei" in Bricolage Grotesque (OFL 1.1, embedded subset); icon Bloom (bare in app, in rounded container for app icon), centre dot follows the category accent.
- PDFsharp: MIT only up to 6.2.x, AGPL/commercial from 6.5.0; latest stable stays excluded (see TRD).
- Prototype (variants Quiet/Prism + icon sheet) lives on branch `prototype/ui-variants`; screenshots in `prototype-screenshots/`.
- Layout A vs B still to be chosen.

## 2026-11-10 — Phase 1 documents
- Added GLOSSARY.md and ADRs 0001–0006 (stack, module = process, sandbox, module hashes, licensing, libvips).
- Added PRD, app flow, architecture, design brief (palette contrast verified), TRD, conversion matrix.
- Licence research found: PDFsharp is AGPL (rejected), NetVips.Native is LGPL-3+, gyan.dev FFmpeg is GPL-only (use BtbN LGPL build).
- Added CLAUDE.md with security requirements. No app code yet.
- Next: UI prototype (two variants), EGM review, spec and tickets.
