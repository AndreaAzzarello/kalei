# 41 — Windows high-contrast themes for the whole App

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [12b](12b-in-app-donut-host.md), [14b](14b-batch-window.md)
- **Rules**: none
- **Stories**: 17, 59, 60 ([user stories](../spec/1.0-windows.md#user-stories))
- **Priority**: before the 1.0 release; blocks [29](29-accessibility-pass.md) and [33](33-final-verification.md).
- **Manual check**: AC 4 is checked on the main reference machine with a real Windows high-contrast theme.
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
Today no part of the App reacts to a Windows high-contrast theme (found while planning [12a](12a-donut-control.md)): the tokens of the design brief are fixed colours. Make the whole App follow the system colours when high contrast is on, the Donut included.

## Acceptance criteria
1. The App reads the system contrast preference (`ContrastPreference` of the platform settings) at start and when it changes, and switches the token set without a restart.
2. With high contrast on, surfaces, text, borders, focus ring, buttons, progress bar, window edge and the Donut use the system colours; no Category tint carries information.
3. Text and borders are readable in every Windows high-contrast theme (Aquatic, Desert, Dusk, Night sky), in every state of the [app flow](../app-flow.md): checked with screenshots of each state.
4. The Donut stays legible: every Slice keeps its text label, the borders between Slices are visible, the hot Slice is told apart without a Category tint (checked with a screenshot of the control on each theme).
5. With high contrast off nothing changes (the existing contrast tests still pass).

## Notes
- Opened from the owner's decision of 2026-12-18 in ticket 12a: the Donut does not handle high contrast alone, because doing it in one control would be inconsistent. Until this ticket the 12a control relies on its text labels and its outline token (3:1 or more), never on colour alone.
- The checklist of [29](29-accessibility-pass.md) criterion 5 stays there as the verification; this ticket is the implementation.
