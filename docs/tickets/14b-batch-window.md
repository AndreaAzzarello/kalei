# 14b — Batch window: list, status, Cancel all, Retry failed, mixed files

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [14a](14a-batch-engine.md), [10b](10b-main-window-convert.md), [12b](12b-in-app-donut-host.md)
- **Rules**: S2, S4
- **Stories**: 21, 23, 24, 25, 28, 29 ([user stories](../spec/1.0-windows.md#user-stories))
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
The user drops many files or a whole folder, sees one status per file and converts them in one go with a single target Format.

## Acceptance criteria
1. Several files and folders can be dropped; the Batch state lists each file with its status (queued, converting, done, error, skipped with its reason) and shows overall progress.
2. With 10,000 rows the window stays responsive: the UI thread is never blocked for more than 100 ms (frame-time probe) on the main reference machine (initial threshold; virtualised list).
3. The Batch has one target Format; Cancel all and Retry failed buttons work.
4. With mixed files the target list and the Donut offer the Format rule set; with none, "These files have no format in common. Convert them in separate groups." appears, the Donut does not open and nothing starts. If the drag holds a folder or a file kept only in the cloud, the Donut does not open: the Formats are chosen in the window after the drop.
5. A Batch with at least one failed file ends with the window edge in the error colour, an error icon and the text "N failed" ([design brief](../design-brief.md#window-edge)); with none failed it ends with the Done edge.

## Note from ticket 12b (2026-12-21)
The window refuses several files and folders today (`DropCheck.Of`, keys `drop.refused.many` and `drop.refused.folder`; see the note in [14a](14a-batch-engine.md)). This ticket removes both refusals, lets the Donut open for a Batch with the Format rule (criterion 4), and replaces the tests of 12b that expect the refusal (`DragWindowTests`, `DropCheckTests`).

## Note from ticket 15 (2026-12-22)
Criterion 2 of ticket [15](15-name-clash-and-output-folder.md) ("Apply to all covers the current Batch only") was proved with automatic tests only, because there is no Batch yet. Check it by hand here, with `--ask-on-conflict` or the Settings selector: a Batch with three taken names, tick Apply to all on the first, the other two follow without a question; a second Batch asks again.

## Note from ticket 14a (2026-12-22)
- Engine: `BatchScanner.Scan` (blocking: off the UI thread), `BatchRunner.Offer` and `RunAsync` (`progress` is called from several threads; `previous` is Retry).
- **Check by hand on the published App** that "Apply to all" covers the current Batch only (the note of ticket 15; in 14a it is proved with automatic tests and the real sandbox only).
- Retry must be available also with no failed file and only cancelled ones: the label has to fit both, propose it in the plan of this ticket.
- The window has its own check of the file after the question (`MainViewModel`, stamp); a Batch has none beyond the Core's. Decide whether it needs one.
- A Batch (2 Workers) can run beside the inspections (2 Workers): decide whether that sum is fine.

## Progress: PR 1 (2026-12-23)
The window part is in: files and folders, list, status, Convert all, Cancel all, Retry, edge. Still to do in PR 2: the Donut for a drag of loose files (criterion 4, Donut part).

Decided by the owner: a drag that holds a folder is not looked at until the drop (no Donut); loose files kept only in the cloud (RecallOnDataAccess or Offline) are not read before the drop.

Criterion 2, measured on the reference VM with `--batch-marks <file>` (2026-12-23): **met for folders, not met for loose files** (see the known limit below). Accepted by the owner for 1.0; the criterion stays unticked.

"No format in common" cannot happen with the image manifest of today: it is proved with a made-up catalog (`BatchViewModelTests`).

## Progress: PR 2 (2026-12-31)
The Donut for a drag of loose files (criterion 4, Donut part). The search for the files starts at DragEnter and the drop uses it; leaving, a refused drop or closing end it, and a late answer is dropped. Cloud-only means Offline, RecallOnOpen or RecallOnDataAccess. Not tried: a real OneDrive placeholder. While the files are being looked for, another program may briefly be unable to write one of them (the header is read with `FileShare.Read`, as at the drop).

## Known limit: dragging many loose files (2026-12-23)
Criterion 2 is not met for a drag of many loose files. Reference VM (Windows 10, 2 vCPU), worst stop of the UI thread: 3,000 files 112 ms, 10,000 files 1,095 ms. A folder of 10,000 files is within the limit (16 ms at the drop, 34 ms to load, 36 ms while converting). The time is spent inside Avalonia 12.1.6 (`TryGetFiles`): it asks Windows for each name by index (`DragQueryFile`, so the total grows with the square of the count) and checks each path on disk. Kalei's own code takes a few ms. Not fixed: Avalonia offers no other way to read the files, and Kalei adds no Windows-only reading code. Workaround: drag the folder. Follow-up: issue #91.
