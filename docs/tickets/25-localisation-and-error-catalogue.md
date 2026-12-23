# 25 — Localisation completeness and the message catalogue

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [10b](10b-main-window-convert.md), [14b](14b-batch-window.md), [15](15-name-clash-and-output-folder.md), [24](24-settings-and-persistence.md), [27](27-browser-drops-and-origin-mark.md), [28](28-limits-page.md)
- **Rules**: S10
- **Stories**: 40, 53 ([user stories](../spec/1.0-windows.md#user-stories))
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
Every word in the app exists in English and Italian, and every error and notice has a plain message in both.

## Note from ticket 14b (2026-12-23)
An exception inside the App itself (not in a Worker) is shown as `E_CRASH`, "the converter stopped unexpectedly", in the card and in a Batch: it hides the real cause (2026-12-23: a missing assembly of the App looked like a crashing converter). Give it a message of its own.

A file of a Batch that is gone before its turn ends as `E_IO`, whose text speaks of writing the file. Give it a message of its own or a neutral one. The plural-free forms "Files: {0}", "Retry ({0})" are on purpose.

## Acceptance criteria
1. Every UI string is a keyed resource with English and Italian text; the system language is used by default, English if it is neither.
2. A test fails if a key is missing in either language, or if an error code or notice of the IPC spec has no message.
3. No message contains a path, a file name or a placeholder for one.
4. Number, date and size formats follow the chosen language.
5. The owner has reviewed the Italian text (recorded in HISTORY).
6. The message of `E_PIXELS` covers both "too many pixels" and "too large for the target Format" (a picture over 16,383 px for WebP or 65,500 px for JPEG, [conversion matrix](../conversion-matrix.md)), because the Worker uses that one code for both.
7. The message of `E_MEM` says "the picture is too large for the memory available" and suggests reducing it with the `maxSize` Option (owner decision, ticket [09b](09b-images-module-behaviours.md): a picture turned by its EXIF orientation near the pixel limit can end this way, [Limits](../architecture.md#limits)).
