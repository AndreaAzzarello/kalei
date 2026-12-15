# 09b — Images Module behaviours: GIF as source, TIFF, options, metadata, flattening

- **Status**: ready-for-agent
- **Size**: M
- **Blocked by**: [09a](09a-images-module-core.md)
- **Rules**: S2, S3
- **Stories**: 32, 33, 34 ([user stories](../spec/1.0-windows.md#user-stories))
- **Spec**: [1.0 Windows spec](../spec/1.0-windows.md)

## What to build
The image behaviours the user can see: more formats, the options that matter, and privacy-friendly metadata handling.

## Acceptance criteria
1. ~~TIFF reads and writes with PNG, JPG and WebP; GIF is read as a source only (first frame) and converts to each of them~~: **done in ticket [09a](09a-images-module-core.md)** (decided with the owner, 2026-12-15, together with the first frame notice FIRST_FRAME_ONLY for GIF, animated WebP and multi-page TIFF, and the flattening of transparency onto white for JPG, each with its test). GIF as a target is ticket [16](16-images-avif-gif.md).
2. Options work: quality, maximum size, strip all metadata; GPS is removed by default and **the rest of the metadata is kept**; orientation is applied to the pixels. Ticket 09a writes **no metadata at all** (`keep none`) so that no GPS can leave in an intermediate build; this ticket replaces that with the real rule and its test (a JPEG with GPS, orientation and an ICC profile: GPS gone, the others kept).
3. Two effects of the `keep none` of ticket 09a must be gone: a JPEG with EXIF orientation other than 1 converts sideways (the tag is dropped and the pixels are not rotated; a Preview already shows it upright), and the ICC profile is dropped, so Adobe RGB or Display P3 sources shift colour. Tests cover both.
4. Every Output file is read back by the independent decoder of ticket [09a](09a-images-module-core.md) (WIC, SkiaSharp for WebP).
