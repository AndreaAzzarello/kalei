# 45 — Shortcut Donut popup

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [44](44-shortcut-and-selection.md)
- **Rules**: S3
- **Stories**: none yet (1.1 feature; stories are added with the 1.1 spec)
- **Release**: 1.1, not blocking 1.0
- **Manual check**: two screens at different scales; keyboard only; Narrator.
- **Spec**: [app-flow, File Explorer shortcut](../app-flow.md#from-11-file-explorer-shortcut), [ADR 0011](../adr/0011-resident-app-for-the-file-explorer-shortcut.md)

## What to build
The popup of states K1–K3, reusing the Donut control. High contrast follows ticket [41](41-high-contrast.md).

## Acceptance criteria
1. It opens at the cursor, whole on that screen, at its scale.
2. Keyboard: arrows, Enter or Space, 1–8, Esc (also during the search, which stops); closing returns the focus to the previous window.
3. Slices are focusable and invocable here only; Narrator reads the count and "Convert to WEBP, 1 of 6" (manual check).
4. Its accent does not recolour the main window.
5. "Open in Kalei" says that it downloads the files. With a Conversion running in the main window it says so and downloads nothing; otherwise this explicit click replaces the card there.
6. "Reduce animations" is honoured. Headless tests for keyboard, invoke and placement.
