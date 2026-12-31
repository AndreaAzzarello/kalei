# 47 — Shortcut settings and start with Windows

- **Status**: ready-for-agent
- **Size**: S
- **Blocked by**: [46](46-shortcut-progress-and-results.md), [24](24-settings-and-persistence.md)
- **Rules**: S6, S10
- **Stories**: none yet (1.1 feature; stories are added with the 1.1 spec)
- **Release**: 1.1, not blocking 1.0
- **Manual check**: restart with start with Windows on; uninstall.
- **Spec**: [app-flow, File Explorer shortcut](../app-flow.md#from-11-file-explorer-shortcut), [ADR 0011](../adr/0011-resident-app-for-the-file-explorer-shortcut.md)

## What to build
The Settings controls that replace the test start argument.

## Acceptance criteria
1. Turn the shortcut on and off (off by default) and pick one of three combinations; a taken one is said here.
2. Start with Windows (off by default, `--background`), not offered in the portable build.
3. Uninstall and `--remove-sandbox` remove the start value; an upgrade or uninstall closes a resident Kalei first.
4. Texts in English and Italian; README updated.
