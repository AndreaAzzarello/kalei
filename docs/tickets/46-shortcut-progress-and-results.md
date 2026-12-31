# 46 — Shortcut: progress, results and name clashes

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [45](45-shortcut-donut-popup.md), [24](24-settings-and-persistence.md)
- **Rules**: S4, S10
- **Stories**: none yet (1.1 feature; stories are added with the 1.1 spec)
- **Release**: 1.1, not blocking 1.0
- **Manual check**: Narrator; a large Batch.
- **Spec**: [app-flow, File Explorer shortcut](../app-flow.md#from-11-file-explorer-shortcut), [ADR 0011](../adr/0011-resident-app-for-the-file-explorer-shortcut.md)

## What to build
The Batch of the shortcut runs on a second `MainViewModel` (same inspector, converter and limits), with the windows of states K4–K6.

## Acceptance criteria
1. A card open in the main window is not replaced; a press during a Conversion is refused, nothing is queued.
2. Progress, Cancel (window and notification-area menu), counts, catalogue messages, Show in folder.
3. Output folder and name clash follow Settings; the clash dialog belongs to the progress window.
4. Errors stay until closed; the window closes by itself only with no failure and no skip and without the focus.
5. Details expands the progress window to the failed and skipped rows, reusing the Batch row and its template (moved where both windows can use it); Retry runs the failed and cancelled rows. Keyboard operable. No second main window. The model is released when the progress window is closed and nothing runs.
6. Narrator reads the result from the non-activating window (manual check).
