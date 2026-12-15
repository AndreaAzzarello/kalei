# 40 — Space preview (1.1)

- **Status**: ready-for-agent
- **Size**: S
- **Blocked by**: [13](13-probe-and-preview.md), [14b](14b-batch-window.md)
- **Rules**: S2, S3
- **Stories**: none yet (1.1 feature; stories are added with the 1.1 spec)
- **Release**: 1.1, not blocking 1.0
- **Spec**: [PRD, release order](../PRD.md#release-order-the-single-source-for-version-numbers-other-documents-point-here)

## What to build
The user presses Space on a selected file and sees a larger view of its preview, closed with Space or Esc. Inspired by the Space preview of file managers (and by FLIP, see the README); no code or asset copied.

## Acceptance criteria
1. Space opens the view only when the focus is on the file card or on a Batch row, never on a button (Space already activates "Choose files" and other buttons).
2. The view shows the preview the app already holds ([13](13-probe-and-preview.md)): raw BGRA pixels, at most 512 x 512 (Limits table), fitted to the window and never enlarged past 1:1 physical pixels. It starts no new Preview request and no new Worker, so S1 and S2 are unchanged and the app still decodes nothing (S3).
3. Space or Esc closes it and the focus returns to the element it came from; Esc does not cancel a Conversion while the view is open.
4. The view has an accessible name with the file name, the Format and the size, and is fully keyboard operable.
5. For text and data files it shows the first lines from tickets 20a, 21 and 23; when the preview failed it shows the neutral icon, not an error.
6. It opens and closes instantly with Windows "Reduce animations" on or "Colour transition" off, and its contrast is at least 4.5:1 for text and 3:1 for graphics in both themes.

## Known limit
A preview larger than 512 px needs IPC v2 (chunked `PreviewData`) and a new Limits value; not planned.
