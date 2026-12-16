# 11 — Donut library: geometry, hit-testing, Format intersection

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [05](05-solution-skeleton.md)
- **Rules**: none
- **Stories**: 20 ([user stories](../spec/1.0-windows.md#user-stories))
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
A UI-free library that decides everything about the Donut except drawing: where the Slices are, which one the cursor is over, and which Formats are valid for a mix of files.

## Acceptance criteria
1. Slice layout and angles are correct for 1 to 8 targets, with the source Format excluded, except TXT → TXT.
2. Hit-testing returns exactly one Slice or none, for the hub, the gaps and outside the ring (also checked by property tests).
3. More than 8 targets are not laid out and the library reports the case (no Module in 1.0 has it; the back Face comes with the first Module that does).
4. For several files it returns the Formats that every file can be converted to or already is, lists the files already in the chosen Format as skipped ("already in this format"), and returns a "split the Batch" result when the set is empty or leaves no file to convert.
5. The library has no reference to UI or operating-system code (dependency test of ticket [05](05-solution-skeleton.md)), and its tests were written first.

## Notes from the work (2026-12-16)
- All five criteria are built and tested (`tests/Kalei.Tests/Donut/`, 51 tests, under 1 s). Branch `feat/11-donut-library`. Written test first: each step began with a build that failed because the types did not exist.
- **TXT → TXT** is not written into the library: it appears when the text Module's manifest declares the pair `txt` to `txt` (ticket [23](23-text-module.md), criterion 2). Today only the images manifest exists, so the tests use a plain-data TXT file. If the pair is missing, TXT silently drops out of the offer.
- **Inputs are plain data** because the library may not reference Core (dependency rule of ticket 05): a file is `FileFormats(Source, Targets)`, the caller takes the targets from `TargetFormats.For` and the face order from `TargetFormats.FaceOrder`; files come back as positions in the list, never as paths or names. Format ids are the canonical lower-case ones of the manifests and are compared ordinal (`PNG` and `png` are two Formats).
- **Angles:** degrees, clockwise from twelve o'clock, screen y pointing down. Slice 0 is centred at twelve (its start is negative); each Slice's start and sweep already exclude the gap, so the control of [12a](12a-donut-control.md) draws exactly what the hit-test uses. A Slice owns its start edge, not its end edge; the inner radius is in the ring, the outer radius is outside.
- **Gap:** an angle in degrees, 0 <= gap < 45; neither the design brief nor app-flow defines it, so the value is the control's to choose in 12a. With one Slice the ring is closed (effective gap 0), by owner decision: a cut at the top would look like a fault. A gap of constant width in pixels would need a different formula and is not planned.
- **Not a result but a mistake of the caller (exception):** a shape that cannot be drawn, no file, a repeated or empty Format id, a null list, `Skipped` for a Format that `For` does not offer. Results (not exceptions): `NoTargets`, `TooManyTargets` (more than 8, nothing laid out) and `SplitBatch`.
- The Format rule assumes the caller passes only files that can be converted at all; the other skip reasons (unsupported, over a limit, hidden, link, unreadable) are decided before, by the Batch engine ([14a](14a-batch-engine.md)).
- Found by the property test: with no gap, rounding left a point on a Slice edge over no Slice; the offset is now held inside [0, step).
- Left out, by ticket: connecting the library to Core and the App (12b, 14a); the "most common" mark on a Slice (12b); drawing, names for the screen reader and the opening animation (12a); the back Face (the first Module with more than 8 targets).
