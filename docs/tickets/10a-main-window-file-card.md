# 10a — Main window: Drop zone, file card, target list and Category accent

- **Status**: needs-owner-hardware (criterion 8 on the reference VM; the rest is done on branch `feat/10a-main-window`)
- **Size**: L
- **Blocked by**: [09a](09a-images-module-core.md)
- **Rules**: S3, S6, S10
- **Stories**: 1, 2, 3, 4, 5, 6, 7, 54, 60 ([user stories](../spec/1.0-windows.md#user-stories))
- **Manual check**: AC 4 (colours, icon, Reduce animations) is checked by eye on the main reference machine; AC 6 (size) is also looked at by eye at 1366×768 and 1920×1080 at 200%.
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
A user drops one file and sees what it is, which target Format is proposed and which others are possible, in a window that takes the colour of the file.

## Acceptance criteria
1. The states Empty, File dropped and Target chosen of the app flow work for a single file, including Choose files reachable by keyboard.
2. The file card shows the real Format, the size and the mismatch notice; animated images show the note "first frame only".
3. The target list offers the valid Formats (the source Format excluded, except TXT keeping TXT) with the preselected default from the spec; the preselection table is tested for the Formats that exist now (images), and each later Module ticket adds its own.
4. The accent and the Kalei icon in the window take the Category colour; the Category name and icon are always shown next to the colour; light and dark follow Windows; with Windows "Reduce animations" on, colour changes take 0 ms (no animation frames).
5. Every string is a keyed resource with English and Italian text, and the mechanism works in a trimmed published build.
6. The initial size and the minimum size of the window fit a 1366×768 screen at 100% and a 1920×1080 screen at 200% (usable area about 960×540 DIP, less the taskbar), with no clipped content in any state; tested by layout at both sizes. Reason: the spike window (900×620 DIP) did not fit the second case ([ticket-0, W10](../ticket-0.md#w10--in-app-donut-spike-ticket-04-run-2026-11-10)).
7. The window never decodes untrusted content (the dependency test of ticket [05](05-solution-skeleton.md)) and contains no network or update-check code (S6).
8. (Met 2026-12-16, see the notes.) Cold start of the real window on the main reference machine: median of 10 cold starts at the second frame is 1.3 s or less ([W7](../ticket-0.md#w7--decision-after-ticket-03c-2026-11-12)), measured with the same method as ticket [03c](03c-w7-cold-start-breakdown.md) (reboot before each start, 150 s settle time). Open risk recorded on 2026-11-12: the embedded Bricolage Grotesque font was not in the spike window and may raise the time; if it does, ticket [03d](03d-software-rendering-vs-gpu.md) and the other levers of 03c are reconsidered before the threshold is touched.
9. At start-up the App runs `ConversionJournal.Recover` (ticket [08](08-broker-and-output-writing.md)) in the background, never on the UI thread, and a Conversion cannot start before it has finished. A test starts the App's start-up with an orphaned `.kalei-<guid>.tmp` and its journal entry (no process holds the entry) and checks that the file and the entry are gone, that the UI thread is not blocked, and that an entry held by a running Conversion is left alone. The journal folder comes from the paths adapter (`DataFolder`/journal), in one place in the Core.

## Notes from the work (2026-12-15)
- Criteria 1 to 7 and 9 are done and tested (ViewModel, headless layout at 560x640, 560x460 and 480x440 in both languages, accessibility, Palette contrasts, journal recovery off the UI thread, strings in the published build).
- Criterion 6: the brief's 560x640 and 480x560 did not fit 1920x1080 at 200%; the window now opens at 560x640 reduced to the work area, minimum 480x440 (design brief updated).
- Criterion 8: **met on 2026-12-16**: median of 10 cold starts at the second frame 958.4 ms against 1,300 ms (min 918.8, max 1,107.4), complete start 1,124.4 ms; first start after the copy 1,247.4 ms (ready 1,487.2). Reference VM, kit `tests/startup-kit/`. Figures, phases and comparison: [ticket-0](../ticket-0.md#w7--the-real-window-cold-on-the-reference-vm-ticket-10a-run-2026-12-16). Warm figures on the PC are not the criterion.
- The Convert button stays disabled until ticket 10b connects the action (owner decision); the ViewModel already has `CanConvert` for it.
- Preview: criteria 1 to 4 of ticket [13](13-probe-and-preview.md) were built here (owner decision); criterion 5 stays there.
