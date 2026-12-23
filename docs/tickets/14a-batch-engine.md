# 14a — Batch engine: folder walk, skip reasons, scheduling

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [07b](07b-windows-sandbox-launcher.md), [08](08-broker-and-output-writing.md), [15](15-name-clash-and-output-folder.md)
- **Rules**: S2, S4
- **Stories**: 22, 26, 27 ([user stories](../spec/1.0-windows.md#user-stories))
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
The Core takes many files or folders, decides what to convert, runs the Conversions in parallel and reports each result, without any window.

## Acceptance criteria
1. Dropped folders are walked down to the folder depth limit; deeper folders are skipped with the reason "too deep" (E_DEPTH); symbolic links and junctions are not followed; hidden and system files are skipped.
2. Every skipped file has one reason: unsupported format, over a limit, system or hidden file, symbolic link or junction, too deep, already in this format, unreadable, clash declined.
3. With a chosen Output folder a dropped folder is recreated inside it under its own name with its subfolders; with "next to the source" each Output file is written beside its Source file.
4. Parallel Workers follow the formula of the Limits table; one failing file never stops the others.
5. The offered target set follows the Format rule of the Donut library (ticket [11](11-donut-library.md)); above the Batch limit the whole Batch is refused with E_COUNT.
6. Cancel all and Retry failed work at engine level; a Batch of 10,000 generated small files is scheduled with a working set under 500 MB on the main reference machine (initial threshold).

## Note from ticket 12b (2026-12-21)
Ticket 12b refuses a drag of several files, a folder or a shortcut with a message (`drop.refused.many`, `drop.refused.folder`, `drop.refused.shortcut`, in `DropCheck.Of` and `MainWindow.Drag.cs`). When the Batch arrives those refusals must go: the many and folder cases become a Batch (ticket [14b](14b-batch-window.md) changes the window); the shortcut one stays unless the Batch follows `.lnk` and `.url` as the engine's "symbolic link" rule does. Remove the keys and their tests with them.

## Note from ticket 15 (2026-12-22)
`ConversionRunner.ConvertAsync` takes an optional `ClashRule` and returns `ConversionResult.Skipped` when the user declines a clash: that is the reason "clash declined". The Queue makes **one `ClashRule` per Batch** (so "Apply to all" covers that Batch only and is never stored) and keeps `ClashRule.Remaining` equal to the number of files still to come: the dialog shows "Apply to all" only when it is above zero. The rule puts its questions one at a time, so parallel Conversions can share it. The manual check of "Apply to all" with a real Batch moves here and to 14b.

## Rules decided (owner, 2026-12-22)
- What the user drops by hand is converted even if hidden, system or a link; inside a folder those are skipped. A dropped link writes its Output beside the link.
- A dropped junction is walked, the ones inside are not.
- The same file counts once, whatever the spelling of its path (no case); a file dropped by hand wins over the same file found in a folder. Not seen: hard links, a mapped drive against its UNC path.
- The Batch limit counts every row, the skipped ones included (a folder that is not walked is one row). The scan stops at the first row over it, `E_COUNT`, nothing is converted.
- The dropped folder is depth 0: folder 32 is walked, folder 33 is "too deep".
- Two dropped folders of one name share one tree in a chosen Output folder. A dropped drive root has no folder of its own. Folders with nothing to convert are not recreated.
- Retry takes the failed and the cancelled rows, never the converted or skipped ones, with a new `ClashRule`. Cancelled rows are `E_CANCELLED` and do not count in "N failed".

## Done (2026-12-22, VM measure 2026-12-23)
`BatchScanner` and `BatchRunner` in the Core; no window code. Criteria 1 to 6 are met.

**Criterion 6, reference VM** (Windows 10 22H2, 2 vCPU, so 1 Worker; kit `vm-14a` built from 5b06b1c, `Kalei.SandboxCheck batch`): 10,000 small PNGs to WebP, all done; **Core peak working set 79 MB** (limit 500); Worker 28 MB; scan 0.6 s; 0 journal entries and 0 temporary files left. Three 8000 x 8000 pictures: all done, 1.7 s each, Core 36 MB, Worker 388 MB. Cancel all and Retry are proved by the tests.

**Time per file: about 160 to 170 ms, an estimate from the progress lines, not the report's figure.** The VM stood still between file 500 (21:48:34) and file 1,000 (08:28:35), so `runSeconds` (7,600) and `millisecondsPerFile` (760) of the report hold that pause and are not a measure. From the log: the first 500 files took 134 s, files 1,000 to 10,000 took 1,452 s (161 ms each).

- "Ask every time": when two Conversions of the same Batch want one free name at the same moment, the second may get `(1)` without a question (the choice of ticket 15: asked before the Worker runs, never twice).
- A Conversion that fails in a chosen folder may leave the empty subfolder made for it.
- Starting Workers at the same moment failed (`ParallelStartTests`); the launcher now starts one at a time. Not covered: two Kalei processes starting at once.
- Deferred: the Preview measure with real photographs ([ipc-spec](../ipc-spec.md), Probe and Preview timeouts): it is not about the engine and needs real files.
- Not tried: files kept only in the cloud (OneDrive). Windows downloads them when the header is read, as today for a single file.
