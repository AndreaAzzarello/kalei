# 44 — Shortcut and File Explorer selection

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [43](43-resident-lifecycle.md)
- **Rules**: S3, S10, S11
- **Stories**: none yet (1.1 feature; stories are added with the 1.1 spec)
- **Release**: 1.1, not blocking 1.0
- **Manual check**: several tabs and the desktop on Windows 10 and 11; a taken combination; a real OneDrive placeholder; the Italian keyboard (`@ # [ ] €`).
- **Spec**: [app-flow, File Explorer shortcut](../app-flow.md#from-11-file-explorer-shortcut), [ADR 0011](../adr/0011-resident-app-for-the-file-explorer-shortcut.md)

## What to build
The Windows adapters behind `IExplorerShortcut` and `IShellSelection`, and the cloud check of the scan.

## Acceptance criteria
1. The combination is registered only while Explorer or the desktop is in front; a taken one is reported, also when it fails later, never replaced. The foreground-window events (`SetWinEventHook`, not an input hook) read only the window class; nothing is logged.
2. The selection is read only at the press, on a thread of its own, apart from the one that receives the hotkey. After a time limit the result is dropped and said; further presses are refused until that read ends.
3. A tab that cannot be told apart, items with no path, an empty selection, an elevated File Explorer window and a name being edited convert nothing. Paths never reach a log.
4. The scan takes a new option, used only by the shortcut: attributes are checked before a file is read or a folder listed, and one cloud-only item ends the search. Drop and "Choose files" are unchanged.
5. Tests first: tab choice as a pure function (one, none, several); cloud items (Offline attribute, file locked so that any read shows).
