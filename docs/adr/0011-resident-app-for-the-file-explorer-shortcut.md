---
status: accepted
---
# Resident App for the File Explorer shortcut

For the 1.1 File Explorer shortcut the whole `Kalei.App` stays running, only if the user turns it on. No second process: a cold start takes about 958 ms ([ticket-0](../ticket-0.md)), too long to start at the key press. The shortcut is a registered hotkey (not a hook), registered only while File Explorer or the desktop is in front, so it takes no keys from other programs. To do that Kalei receives the foreground-window change events (`SetWinEventHook`, not an input hook): it reads only the class of the active window and records nothing. Behaviour: [app-flow](../app-flow.md#from-11-file-explorer-shortcut). Requirement: S11.

## Thresholds (provisional, never measured; ticket 42)
- Private working set after 10 minutes at rest: 60 MB or less if no window was ever opened, 90 MB or less after opening and closing it.
- CPU: 0.1 s of processor time or less in 10 minutes; no timer.
- Popup visible within 300 ms of the press, search excluded.

Above 120 MB, fall back to a small separate process that starts the App, and revise this ADR.

## Consequences
- Start with Windows is a separate opt-in, not offered in the portable build.
- Reading the selection of a Windows 11 tab relies on behaviour Microsoft does not document; if the tab cannot be told apart, nothing is converted.
- No code signing is required for this feature; the antivirus check of ticket 42 can reopen that.

## Rejected
- A small resident process from the start: a second executable and protocol before knowing the App is too heavy.
- A permanently registered hotkey: takes the combination from every program.
- Ctrl+Alt (it is AltGr), Windows-key and Alt+Shift combinations.
