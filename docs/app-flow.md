# Kalei — App flow

One main window (from 1.1 the [File Explorer shortcut](#from-11-file-explorer-shortcut) adds two small ones). The **Drop zone** is the centre of every state of the main window. Terms: see [GLOSSARY.md](../GLOSSARY.md).

## States

| # | State | User sees | User can |
|---|---|---|---|
| 1 | **Empty** | Neutral Kalei icon, Drop zone with "Drop files or folders here", **Choose files** (several at once) and **Choose folder…** buttons (keyboard reachable), gear (Settings). | Drop, Choose files or a folder (Enter/Space), open Settings. |
| 2 | **File dropped** | Icon and Accent switch to the file's Category; file name, detected real Format, size, preview; target Format list with the most common preselected. If the extension disagrees with the content, a notice "This looks like PNG, not JPG". Animated images (GIF, WebP, AVIF) show the note "first frame only". | Pick target Format, open Advanced, change Output folder, Convert, remove file, add more files. |
| 3 | *(reserved: Module missing, from 1.1, see below)* | – | – |
| 4 | **Target chosen** | Same as 2, with Convert enabled. | Convert, change anything. |
| 5 | **Advanced options** | Panel with only the Options valid for this Format pair (quality, maximum size, metadata, CSV separator and encoding…) and a "Reset to defaults". | Edit, reset, close. |
| 6 | **Converting** | Progress bar in the Accent colour; Cancel. | Cancel (the Worker is asked to stop and is killed after 3 s if it does not; the partial Output file is removed). |
| 7 | **Done** | "Converted", output name and real size (there is no size estimate before converting), **Show in folder**, **Convert another**. | Show in folder, open file, convert another. |
| 8 | **Error** | Plain-language message and short code (e.g. "The file is damaged", "File too large (limit 2 GB)", "Out of memory limit"); no partial output left behind. | Retry, change options (from the Advanced panel), dismiss (back to the card), Open log folder (ticket 26). |
| 9 | **Batch** | List of files with per-file status (queued, converting, done, error, cancelled, skipped with its reason), **one target Format for the whole Batch** (1.0, the first offered is preselected), overall progress "12 of 40", then the count of converted, failed, cancelled and skipped ("No file converted" when none was). If the files share no target Format: "These files have no format in common. Convert them in separate groups."; if none can be converted: "None of these files can be converted." A file already in the chosen target Format is skipped with the reason "already in this format". Above the Batch limit, or with no file found, the window stays Empty and says so. | Change the target, Convert all, Cancel all, **Retry (N)** (the failed and cancelled ones, only while the target is the one that ran), Show in folder (the chosen row, else the first Output), Remove files. |
| 10 | **Name clash** (only when "ask every time") | Modal dialog with two choices, **Keep both** (saves as `name (1).ext`; the default, Enter) or **Skip**, plus "Apply to all remaining files" only when more files follow. Replace is never offered. The question comes before the Worker starts. Esc, the X and Alt+F4 are Skip for this file only. After Skip with one file the card returns with the format still chosen and the line "Nothing converted: name.ext already exists." | Choose, tick "Apply to all". Tab: checkbox, Keep both, Skip. |

## In-app Donut states ([ADR 0008](adr/0008-radial-donut-component.md))

| # | State | User sees | User can |
|---|---|---|---|
| D1 | **Dragging over the window** | The Donut opens at the cursor with the target Formats for the files (source Format excluded; TXT keeps TXT, the only same-Format pair), the most common marked; the hub (centre of the ring) shows the Bloom in the Category accent. There is no back Face in 1.0 (at most 8 targets exist), so no flip hint. If the file list or Format is not yet known when the Donut opens, it shows an "analysing" state and fills in. With several files the Donut opens once their Formats are known ("Analysing…" until then; a release before that is a normal drop); with no common Format or above the Batch limit it does not open. If the drag holds a folder or a file kept only in the cloud, the Donut does not open: the Formats are chosen in the window after the drop. | Move over a Slice (it takes the accent); move away or press Esc to close. The window edge takes the Category accent (`Other` until the Format is known); see the [design brief](design-brief.md#window-edge). |
| D2 | **Release on a Slice** | Donut closes; a small progress ring appears where it was, then the normal toast/Done state. No window needed. | Cancel from the ring or the toast. |
| D3 | **Release outside the Slices** | Donut closes; normal "File dropped" state (2). | Continue as usual. |
| D4 | *(reserved: disabled Slice, from 1.1, see below)* | – | – |
| D5 | **Mixed files** | Donut offers only the Formats that every file can be converted to or already is (those files are skipped); with none, the Donut does not open and the Batch state (9) shows the "separate groups" message. | As in 9. |
| D6 | **Refused drag** (a shortcut alone, a Conversion in progress) | No Donut; one line under the cursor says why. At the end of the drag (release, Esc or out of the window) the same sentence is shown in the window and announced by a screen reader; it goes at the next drag or the next change of state. State and card do not change. | Drop another file. |

Keyboard and screen-reader users reach the same Format list in the main window (state 2) and, from 1.1, in the Explorer menu; the Shortcut Donut takes the focus and is operable itself (K2). When Kalei's "Colour transition" is off or Windows "Reduce animations" is on, colour changes are instant (the stricter setting wins). The Donut honours Windows "Reduce animations" and Kalei's "Colour transition" switch (the hub dot changes colour instantly when off).

## From 1.1: File Explorer shortcut
Off by default ([ADR 0011](adr/0011-resident-app-for-the-file-explorer-shortcut.md)). The combination (Ctrl+Shift+K; or Ctrl+Shift+Y, Ctrl+Shift+Space) works only while File Explorer or the desktop is in front.

| # | State | User sees | User can |
|---|---|---|---|
| K1 | **Analysing** | A popup at the cursor with the Hub, "Analysing…". | Esc (stops the search). |
| K2 | **Choose** | The Shortcut Donut with the Formats every file can be converted to or already is; below it the count ("12 files, 1 skipped") and the Category. | Arrows, Enter or Space, 1–8, click; Esc or a click elsewhere closes. The focus returns to the previous window. |
| K3 | **Message** | One sentence in the popup: nothing selected, items with no file-system path, a shortcut file alone, no common Format, above the Batch limit, a Conversion already running (nothing is queued), File Explorer not answering, the tab cannot be told apart, an elevated File Explorer window, a name being edited. With a file or folder kept only in the cloud: no Donut, and **Open in Kalei (downloads the files)**: with a Conversion running in the main window it says so and downloads nothing; otherwise the click replaces the card there. | Close; Open in Kalei. |
| K4 | **Converting** | A small non-activating window, bottom right of the same screen: progress ring, "12 of 40", Cancel (also in the notification-area menu). With "ask every time", the Name clash dialog (state 10) belongs to it. | Cancel. |
| K5 | **Result** | Converted, failed and skipped counts, error messages from the catalogue, Show in folder and, with a failed or skipped row, **Details**. It closes by itself only with no failure and no skip, and never while it has the focus. | Show in folder, Details, close. |
| K6 | **Details** | The same window expands to the failed and skipped rows with their reasons (the rows of the Batch state, 9) and **Retry (N)** for the failed and cancelled ones. | Retry, Show in folder, close. |

Folders are accepted. Only here (not for a drop or "Choose files"), attributes are checked before a file is read or a folder is listed, so nothing kept only in the cloud is downloaded before "Open in Kalei". Output folder and name clash follow Settings.

**Resident behaviour.** While the shortcut is on, closing the main window hides it (said once) and the notification-area menu offers Open Kalei, Settings, Cancel conversion and Exit; Exit stops the Workers and removes partial files.

## Window edge
The window edge ([design brief](design-brief.md#window-edge)) follows the states: accent while dragging (D1), accent with check and "Converted" in Done (state 7), error colour with icon and message in Error and in a Batch with failures ("N failed"). A Batch with no failure ends with the accent edge, also when every file was skipped; a cancelled one with no failure has no edge. It is cleared by the next action.

## From 1.1: Optional modules and per-Category targets
Not in 1.0. States added with the first Optional module ([PRD](PRD.md#release-order-the-single-source-for-version-numbers-other-documents-point-here)):
- **Module missing**: card "Video needs the Video module (80 MB). Install?" with source and size; nothing downloaded yet. Install (consent), Install from file (.kmod), Cancel.
- **Installing module**: progress, then "Hash verified". On hash mismatch: error, nothing installed.
- **Disabled Slice (D4)**: a Slice whose Module is missing is shown disabled with the reason; releasing on it opens the Module-missing card, never a silent download.
- **Batch with several Categories**: one target Format per Category.
- **Space preview** (ticket [40](tickets/40-space-preview.md)): Space on the file card or a Batch row opens a larger view of the preview already received (never a new Worker); Space or Esc closes it and the focus returns to where it was.

## Transitions
Empty → (drop) → File dropped (or Batch if several files/a folder) → (Convert) → Converting → Done | Error. While the Worker stops after Cancel the state is **Cancelling** ("Stopping…", Cancel disabled); it ends on the card, never in Error, also when the Core had to kill the Worker. Done returns to Empty via "Convert another". Error returns to the card via "Dismiss" (the chosen Format stays chosen, the focus goes to the Format list); Retry converts again. Before every Convert the Source is looked at again (exists, size, last write, Format): if it changed or is gone, the window returns to Empty with the message "The file changed or was moved. Drop it again."

## Settings (single page)
Language (System/English/Italiano), Theme (System/Light/Dark), Colour transition on/off, Output folder (next to source / chosen), Name clash behaviour (rename / ask), Limits (the editable limits; per-Conversion Options stay in the Advanced panel of a Conversion), Installed modules (from 1.1: size, uninstall), Open log folder, Open Releases page (opens the project's GitHub Releases page in the browser; the only manual network-related action), About and licenses. *From 1.1 only:* File Explorer shortcut (off by default), its combination (one of three; a taken one is said here and in the notification-area menu, never replaced silently), start with Windows (off by default, not in the portable build). *From 1.2 only:* Global Donut (off by default), modifier key; enabling the Global Donut explains the resident Sentinel and the mouse-only hook before turning it on.

## Accessibility
Full keyboard operation; visible focus; screen-reader names for the Drop zone, states and progress; colour is never the only signal (Category name and icon always shown); WCAG AA contrast in both themes; respects Windows "Reduce animations".
