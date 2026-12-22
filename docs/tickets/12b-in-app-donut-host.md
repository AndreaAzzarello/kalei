# 12b — In-app Donut host: drag over the window, release on a Slice

- **Status**: ready-for-agent
- **Size**: L
- **Blocked by**: [04](04-in-app-donut-spike.md), [07a](07a-ipc-protocol-and-worker-host.md), [10b](10b-main-window-convert.md), [12a](12a-donut-control.md)
- **Rules**: S3, S4
- **Stories**: 12, 14, 15, 16, 17, 19 ([user stories](../spec/1.0-windows.md#user-stories))
- **Manual check**: AC 6 is checked on the Windows 11 PC with two monitors.
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
The signature gesture: drag files over Kalei, a ring of target Formats opens at the cursor, release on one and the conversion starts with no further window.

## Acceptance criteria
1. Dragging files over the window opens the overlay at the cursor with the Slices from the Donut library; if the files are not yet known it shows "analysing" (using the Probe) and fills in.
2. Releasing on a Slice starts the Conversion with no window; a progress ring and then the Done notice appear.
3. Releasing outside the Slices gives the normal drop flow; the drop is never lost.
4. Esc or moving away closes the Donut without effect.
5. The same Format list stays reachable by keyboard and screen reader in the main window (ticket [10a](10a-main-window-file-card.md)).
6. The source files are unchanged after a drop, which is reported as Copy; the overlay is correct on both monitors of the Windows 11 PC at 100%, 150% and 200% scaling.
7. While files are dragged over the window the window edge shows the Category accent (`Other` until the Core's header sniff has decided the Format, never from the extension alone); W10 is measured again with the edge on: frame2 median and maximum 100 ms or less on the main reference machine.
8. With the keyboard every Format the Donut offers is reachable in the main window's list (the Donut control of [12a](12a-donut-control.md) is never focusable and is not in the tab order).
9. Checked by eye on the Windows 11 PC, with the control now hosted (carried over from 12a, which has no host): the Slice under the cursor takes the accent and the others stay neutral; the opening (160 ms scale and fade) is seen live, and is instant with "Reduce animations" on; each Slice is read by Narrator as "Convert to X, n of N" (the headless test reads only the attached property: Narrator settles it); sharp at 100%, 150% and 200% on both monitors.

## Notes from the work (2026-12-21)
- **Header read in DragEnter (the plan's conflict 1).** Criteria 1 and 7 need the Format before the drop, so the header (64 KB at most, Core code, no Worker) is read once per drag, off the UI thread, in DragEnter: `FileInspector.Sniff`, which opens with every share allowed and closes at once. DragOver reads nothing. A failure of any kind (locked, denied, gone, a share that does not answer) is "Format unknown": no Slice, and the drop takes the normal way. Until it answers the window shows "Analysing" and `Other`.
- **"Using the Probe" (criterion 1).** For the Formats of 1.0 (pictures) the header decides, so no Probe runs during a drag. The text-like Formats need it (tickets 20 to 23): they add it to `ReadAsync`.
- **One file at a time.** Several files, a folder or a shortcut (`.lnk`, `.url`) are refused with a message (one text key each, `drop.refused.*`); text, web links and virtual files (an Outlook attachment, something inside an open zip: they do not advertise the file format) are ignored. The Batch is ticket [14b](14b-batch-window.md); it removes these refusals. A refused drag shows its reason under the cursor, and at its end (release, Esc or out of the window: with OLE a refused release is a Leave) in the window (`MainViewModel.Refuse`, a polite live region); it goes at the next drag or the next change of state.
- **Esc.** During an OLE drag the source owns the loop: the window only sees a Leave, and the cursor is still inside the window. So a Leave is the end of the drag, and since the platform raises Leave and Enter again each time the cursor goes from one element to another, a Leave counts only if nothing follows it in the same turn of the dispatcher (found on the headless platform in step 0; a test fails without it).
- **Copy.** Every answer is Copy (a Move-only source is refused), also at the Drop; a Drop that arrives after a refused DragOver is checked again.
- **States.** The drag is refused while a Conversion runs (Converting, Cancelling); over Done and Error it is taken and the new file replaces the result. The edge and the shared accent are set at once (never through the accent transition, so a drag that comes to nothing leaves no trace and the Bloom does not turn) and put back at Leave or Drop.
- **Release on a Slice** loads the file, picks the target and converts, only if the file is still the Format the Slices were made for, the card has no message and the target is in the list; otherwise it is the normal drop (the drop is never lost).
- **Ring (criterion 2).** The progress ring (48 DIP) sits at the point of release, outside the overlay so that it takes the pointer while the rest of the overlay takes nothing. Click and UIA Invoke run the same `Cancel` as the button and are disabled with it; it is not focusable and not in the tab order. It never turns: an arc in the accent with a progress, the full track without. See the [design brief](../design-brief.md#progress-ring).
- **"Most common" mark (app-flow D1)** is left out: the control has no API for it. In 1.0 the Slice at twelve o'clock is the preselected target, and a test says so for every source Format of the catalog; when it fails the mark is needed: issue [#83](https://github.com/AndreaAzzarello/kalei/issues/83).
- **Criterion 8** is a test: for each sample Format the Slices of the Donut and the items of the window's list are the same, in the same order, and every item of the list is focusable.
- **Manual checks are 6, 7 and 9** (criterion 8 is automatic): 6 and 9 on the Windows 11 PC; 7 on the reference VM, with `Kalei.App.exe --drag-marks <file>` (marks `dragEnter`, `dragFrame1`, `dragFrame2`; the first drag of each new process creates the Donut, so it is the cold figure) through `tests/startup-kit/drag.ps1`. **Method (owner decision, 2026-12-21):** the method of ticket 04, a new process for each of the 10 runs and no reboots, because criterion 7 measures the reaction to the drag and not the cold start; the first run after the copy (cold files, Defender) is reported on its own, with the median of the others, and the verdict is on all 10 valid runs.

## Result of the manual checks (2026-12-22)
- **Criteria 6 and 9** (Windows 11 PC): steps 1 to 9 all passed, with two monitors, the window across both, scales 150 % and 200 %, Reduce animations and Narrator (Slices read "Convert to X, n of N", conversion and refusal announced).
- **Criterion 7** (reference VM, Windows 10 22H2, method of ticket 04, `drag.ps1`): second frame from the first drag-enter, median 37.3 ms, maximum 76.4 ms, limit 100 ms, 10 runs of 10 valid; first run after the copy 44.6 ms, median of the others 35.7 ms; first frame median 13.05 ms. In runs 6 to 9 the drag came 0.4 to 0.7 s after the start, while the App was still settling: second frame 36 to 48 ms against about 14 ms in runs 2 to 5. Under the limit, to keep in mind.
- Criterion 8 is the automatic parity test. All criteria are met.
