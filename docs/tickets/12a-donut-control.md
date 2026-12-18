# 12a — Donut control: drawing, hover and Reduce animations

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [10a](10a-main-window-file-card.md), [11](11-donut-library.md)
- **Rules**: S3
- **Stories**: 13, 18 ([user stories](../spec/1.0-windows.md#user-stories))
- **Manual check**: AC 1 and 2 are checked by eye on the main reference machine.
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
The Avalonia control that draws the Donut from the library, ready to be hosted by the window.

## Acceptance criteria
1. An Avalonia control draws the Slices and the hub with the Bloom in the Category accent; the Slice under the cursor takes the accent, the others stay neutral.
2. Opening is a 160 ms scale and fade; with Windows "Reduce animations" on, or Kalei's "Colour transition" off (the switch arrives in ticket [24](24-settings-and-persistence.md)), it is instant.
3. Text contrast is at least 4.5:1 and graphics contrast at least 3:1 in both themes (measured).
4. Every Slice has a screen-reader name.

## Notes from the plan (2026-12-18)
- **No keyboard in the control, by owner decision.** The control and its Slices are never focusable and not in the tab order, so the Donut cannot trap the keyboard (during an OLE drag the focus stays with the source anyway). The keyboard and screen-reader way to every Format is the main window's list ([12b](12b-in-app-donut-host.md) criterion 8). Each Slice is still a UIA `ListItem` with a localised name ("Convert to WEBP") and "n of N", for people who explore with a screen reader. States: rest, hot (hover) and opening; pressed, selected, focused and disabled are out (disabled arrives in 1.1, D4).
- **Values** (design brief, Donut): radii 52 and 120 DIP, gap 4 degrees, labels 16 px SemiBold; new token `outline` for the 1 px Slice border (the brief's old line colour is 1.3:1 on bg).
- **Hover while opening:** the pointer is mapped through the scale (`e.GetPosition(view)`), so for the 160 ms of the opening what is hit is what is drawn (the ring is up to 15% smaller); the Slice index never jumps because the scale does not move the angles. Found by a test: the first plan said the final geometry would be used, which is not what Avalonia does.
- **High contrast** is not in this ticket: it is ticket [41](41-high-contrast.md) for the whole App. Here the Donut never relies on colour alone: every Slice has its text label and its outline.
- **Manual checks move to [12b](12b-in-app-donut-host.md)** (criterion 9), where the control has a host: by eye, the live animation, Narrator. Here: headless screenshots (n = 1, 2, 3, 5, 8, both themes, 100/150/200%, mid-opening and final frames) and measured contrast.
