# 13 — Probe and Preview in the Worker: safe previews and thumbnails

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [07a](07a-ipc-protocol-and-worker-host.md), [10a](10a-main-window-file-card.md)
- **Rules**: S2, S3
- **Stories**: 48, 49 ([user stories](../spec/1.0-windows.md#user-stories))
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

> **Progress (2026-12-15)**: criteria 1 to 4 were built in ticket [10a](10a-main-window-file-card.md) (`FileInspector`, the file card, no decoder in the App, a neutral glyph when the preview fails). What is left here is criterion 5 (debounce of 150 ms, at most 2 Preview Workers) and the text and data previews of the later Module tickets.

> **Done (2026-12-22), criterion 5**, with these decisions of the owner:
> - **"Preview requests" covers the Probe too**: the Probe also starts a Worker for every drop, so with a burst of drops it would start as many as the Preview. The limit of 2 counts the inspection Workers (Probe and Preview) together; a Conversion has its own Worker and is not counted.
> - **The debounce acts on the first event**: the first drop is read at once. A drop that comes while another is being read, or within 150 ms of the last one, ends the older read (its Workers close) and waits until 150 ms pass with no newer drop; only the last file is read. A release on a Slice is an explicit choice and never waits. The card, the target list and the Conversion path of 12b are unchanged in the normal case.
> - **The limit lives in one `FileInspector`** that the window keeps for its whole life; a slot is given back only after the Worker has ended. A request cancelled while it waits starts nothing.
> - **Cancel of a Probe or Preview gives the Worker 500 ms, not the 3 s of a Conversion** (they only read, so there is nothing to clean up); measured 502 to 507 ms with a Worker that ignores Cancel. `WorkerSession` was not changed.
> - The header of the dropped file is read off the UI thread (it used to be read on it).

## What to build
The user sees a preview of the file on the file card, produced by a sandboxed Worker.

## Acceptance criteria
1. Probe and Preview are answered as specified in IPC v1; the preview is returned as raw BGRA pixels whose width and height do not exceed the maximum preview size declared in the Limits table.
2. Images show a thumbnail on the file card (the first lines of text and data files are added by tickets [20a](20a-data-csv-tsv.md), [21](21-data-tree.md) and [23](23-text-module.md)).
3. The app checks that the length equals width × height × 4 (otherwise the Worker is ended with E_PROTOCOL) and shows the pixels with no decoder; the dependency test of ticket [05](05-solution-skeleton.md) shows that the app references no image or document decoder or parser.
4. Previews run under the same sandbox and Limits as a Conversion; a failed preview shows a neutral icon, not an error.
5. Preview requests are debounced by 150 ms and at most 2 Preview Workers run at once; the others wait.
