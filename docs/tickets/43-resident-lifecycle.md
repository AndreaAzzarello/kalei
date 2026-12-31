# 43 — Resident App: single instance, notification area, Exit

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [42](42-shortcut-spike.md)
- **Rules**: S1, S7
- **Stories**: none yet (1.1 feature; stories are added with the 1.1 spec)
- **Release**: 1.1, not blocking 1.0
- **Manual check**: Exit during a Conversion; a second start.
- **Spec**: [app-flow, File Explorer shortcut](../app-flow.md#from-11-file-explorer-shortcut), [ADR 0011](../adr/0011-resident-app-for-the-file-explorer-shortcut.md)

## What to build
With the feature on, Kalei stays in the notification area. It is turned on by a test start argument until ticket 47.

## Acceptance criteria
1. With the feature off, behaviour is unchanged.
2. A second start of the same user and data folder shows the running window and exits; no data is passed. `--remove-sandbox` and the measuring arguments are excluded.
3. Closing the window hides it and says so once; the menu has Open Kalei, Settings, Cancel conversion, Exit.
4. Exit stops the Workers and removes partial files; a Windows shutdown is not held back.
5. `--background` creates no window and still completes the start-up (recovery, manifests, sandbox), which today starts only after the window's second frame.
6. Automatic tests: hide on close, Exit during a Conversion, second instance.
