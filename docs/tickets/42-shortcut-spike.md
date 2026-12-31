# 42 — Spike (1.1): File Explorer shortcut

- **Status**: needs-owner-hardware
- **Size**: S
- **Blocked by**: [14b](14b-batch-window.md)
- **Rules**: S10, S11
- **Stories**: none yet (1.1 feature; stories are added with the 1.1 spec)
- **Release**: 1.1, not blocking 1.0
- **Manual check**: every criterion, on the reference VM and the Windows 11 PC.
- **Spec**: [app-flow, File Explorer shortcut](../app-flow.md#from-11-file-explorer-shortcut), [ADR 0011](../adr/0011-resident-app-for-the-file-explorer-shortcut.md)

## What to build
Prove on the published, trimmed App, with throwaway code, that the shortcut can be built. Blocks 43–47.

## Acceptance criteria
1. The selection is read from File Explorer (Windows 10; Windows 11 with several tabs) and from the desktop with `[GeneratedComInterface]` (built-in COM is off under trimming). The active tab is told apart, or the cases where it cannot be are recorded.
2. A hotkey registered only while Explorer or the desktop is in front works, gives the popup the foreground, and Explorer uses none of the three combinations.
3. The popup opens at the cursor on two screens at different scales (100, 150, 200%), negative coordinates included.
4. The thresholds of ADR 0011 are measured on the reference VM.
5. Recorded: whether listing a cloud placeholder folder (real OneDrive) downloads anything; Microsoft Defender's result.
6. Results go in HISTORY and ADR 0011 is updated.
