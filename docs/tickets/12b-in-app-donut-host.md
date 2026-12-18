# 12b — In-app Donut host: drag over the window, release on a Slice

- **Status**: ready-for-agent
- **Size**: L
- **Blocked by**: [04](04-in-app-donut-spike.md), [07a](07a-ipc-protocol-and-worker-host.md), [10b](10b-main-window-convert.md), [12a](12a-donut-control.md)
- **Rules**: S3, S4
- **Stories**: 12, 14, 15, 16, 17, 19 ([user stories](../spec/1.0-windows.md#user-stories))
- **Manual check**: AC 6 is checked on the Windows 11 PC with two monitors.
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
The signature gesture: drag files over Kalei, a ring of target Formats opens at the cursor, release on one and the conversion starts with no further window.

## Acceptance criteria
1. Dragging files over the window opens the overlay at the cursor with the Slices from the Donut library; if the files are not yet known it shows "analysing" (using the Probe) and fills in.
2. Releasing on a Slice starts the Conversion with no window; a progress ring and then the Done notice appear.
3. Releasing outside the Slices gives the normal drop flow; the drop is never lost.
4. Esc or moving away closes the Donut without effect.
5. The same Format list stays reachable by keyboard and screen reader in the main window (ticket [10a](10a-main-window-file-card.md)).
6. The source files are unchanged after a drop, which is reported as Copy; the overlay is correct on both monitors of the Windows 11 PC at 100%, 150% and 200% scaling.
7. While files are dragged over the window the window edge shows the Category accent (`Other` until the Core's header sniff has decided the Format, never from the extension alone); W10 is measured again with the edge on: frame2 median and maximum 100 ms or less on the main reference machine.
8. With the keyboard every Format the Donut offers is reachable in the main window's list (the Donut control of [12a](12a-donut-control.md) is never focusable and is not in the tab order).
9. Checked by eye on the Windows 11 PC, with the control now hosted (carried over from 12a, which has no host): the Slice under the cursor takes the accent and the others stay neutral; the opening (160 ms scale and fade) is seen live, and is instant with "Reduce animations" on; each Slice is read by Narrator as "Convert to X, n of N" (the headless test reads only the attached property: Narrator settles it); sharp at 100%, 150% and 200% on both monitors.
