# 10b — Main window: Convert, progress, Cancel, Done and Error

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [10a](10a-main-window-file-card.md)
- **Rules**: S3, S4, S10
- **Stories**: 8, 9, 10, 11, 40, 42 ([user stories](../spec/1.0-windows.md#user-stories))
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
The user converts the file, sees progress, can cancel, and gets the result or a clear error.

## Acceptance criteria
1. Convert starts the Conversion; the progress bar updates at least once per second, and when the Worker reports no fraction an indeterminate bar is shown.
2. Cancel asks the Worker to stop (killed after 3 s) and removes the partial Output file; the window returns to the ready state.
3. Done shows the output name, the real size, Show in folder and Convert another; the Source file is unchanged.
4. Errors show a plain-language message and a short code from the catalogue, never a path; Retry works.
5. A limit error names the limit and points to Settings → Limits. *(Owner decision 2026-12-16: the pointer to Settings → Limits moves to tickets [24](24-settings-and-persistence.md) and [28](28-limits-page.md), because no Settings screen exists yet and the gear is disabled; here the error names the limit, taken from the limits in use.)*
6. The window edge shows Done (Category accent, check icon and "Converted") and Error (error colour, icon and message) as in the [design brief](../design-brief.md#window-edge); it changes in 0 animation frames with Windows "Reduce animations" on, and is cleared by "Convert another" or dismiss.

## Notes from the work (2026-12-16)
- All six criteria are built and tested (ViewModel, runner with the real sandbox and a scripted Worker, real window headless, layout of the three states in both languages at the three sizes). Branch `feat/10b-main-window-convert`.
- Added, with the owner's agreement: a Cancelling state (Cancel can take up to the 3 s grace plus the kill; the button cannot be pressed twice, a screen reader hears "Stopping…"); a kill at the end of the grace is still "cancelled" for the user, never an error; before every Convert the Source is looked at again (exists, length, last write, Format from the header) and a changed or missing file goes back to the Drop zone with a message. That look is for the user only: the Broker opens and checks the file again.
- Dismiss returns to the card with the format still chosen and the focus on the target list; Convert another returns to the Drop zone ([app-flow](../app-flow.md) updated).
- Disk full is `E_IO` (the Broker and the Worker both say it that way); its text fits every cause of `E_IO`.
- Left out, by ticket: the pointer to Settings → Limits (24, 28); Open log folder (26); "change options" (Advanced panel); Batch (14b); the name-clash dialog (15); the Output folder is the Source's folder until 15 and 24.
- Closing the window during a conversion: the Worker dies with the App (the Job Object kills it when the App goes) and the next start's recovery removes the temp file and the journal entry (tested for the Worker in `ConversionRunnerTests`).
- To look at by eye on the main machine: the real selection of "Show in folder" in Explorer (also from a slow network share), the edge colours in both themes, the still bar with Windows "Reduce animations" on, a screen reader reading the progress, Done and the error (not tried here).
