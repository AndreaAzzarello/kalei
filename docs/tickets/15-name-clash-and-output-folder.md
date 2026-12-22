# 15 — Name clash choice and Output folder choice

- **Status**: ready-for-agent
- **Size**: S
- **Blocked by**: [08](08-broker-and-output-writing.md), [10b](10b-main-window-convert.md)
- **Rules**: S4
- **Stories**: 35, 36, 37 ([user stories](../spec/1.0-windows.md#user-stories))
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
The user can choose where results go and, if they want, decide each name clash instead of the automatic rename.

## Acceptance criteria
1. The Output folder can be "next to the source" or a chosen folder with a picker.
2. "Ask every time" shows Keep both or Skip with "Apply to all"; Replace is never offered; "Apply to all" covers the current Batch only.
3. The choice is made before the Worker runs.
4. The default (automatic name (1).ext) is unchanged.
5. The dialog is operable by keyboard and screen reader.

## Done in the first implementation (2026-12-22)
Criteria 1, 3, 4 and 5 are met and tested. Criterion 2 is met for one file and for the logic of "Apply to all" (tested in the Core with one rule per run, and in the dialog: the box is shown only when more files follow, and ticking it is returned with the answer). **Still to prove by hand with a real Batch: "Apply to all" covers the current Batch only** (tickets 14a and 14b; the Queue makes one `ClashRule` per Batch and sets `Remaining`).

- The mode ("rename" or "ask") has no control yet: the start argument `--ask-on-conflict` sets "ask" for trying it by hand. Ticket [24](24-settings-and-persistence.md) connects its Settings selector to `MainViewModel.AskOnClash`. Neither the mode nor the chosen folder is saved.
- The Output row is on the card (states 2 and 4). The dialog is a modal window: Keep both is the default (Enter) and has the focus; Tab goes checkbox, Keep both, Skip; Esc, the X and Alt+F4 are Skip for this file only (never "skip all"). There is no Replace.
- The question is put in `ConversionRunner`, after the header, pair, option and size checks and before the Broker opens anything: Skip leaves no Worker, temporary file or journal entry, and is not an error (`ConversionResult.Skipped`, no new `ErrorCode`, IPC v1 unchanged). The checks run again after the answer, so a Source that was deleted, moved, changed or grown while the window was open ends as E_IO, E_FORMAT or E_SIZE.
- A file created by someone else after the answer is never replaced: Keep both may become `name (2).ext`, and in "ask" mode a clash that appears after the check is renamed without asking again (asking again would break criterion 3).
- Skip on one file returns to the card with the format still chosen and the line "Nothing converted: name.ext already exists." (announced politely by a screen reader).
