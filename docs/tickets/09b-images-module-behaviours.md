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
2. Options (per pair, in the manifest, validated by the Core loader and again by the Worker; an out-of-range value ends with `E_UNSUPPORTED_OPTION`): `quality` (1-100, default 82; JPG, WebP), `lossless` (WebP), `pngCompression` (0-9, default 6), `tiffCompression` (`none`, `lzw`, `deflate`; default `deflate`), `maxSize` (16-16384; **no `default`**: an omitted Option means no resizing; never upscales; the target-side limit is checked on the resized size) and `stripMetadata`.
3. **Metadata rule (owner decision, 2026-12-15): a whitelist.** By default only the EXIF dates and the ICC profile are kept; **everything else goes**: GPS (also in XMP, maker notes, the IFD1 thumbnail, PNG raw-profile text), IPTC, XMP, comments, camera data. Orientation is applied to the pixels and the tag is reset (grill Q14), so the Output is upright even in Formats that ignore EXIF. `stripMetadata` removes everything: the pixels are first converted to sRGB through the profile, then the profile is dropped (colours do not shift). Ticket 09a writes **no metadata at all** (`keep none`); this ticket replaces that. Tests: a JPEG with GPS (EXIF in both byte orders, and XMP), orientation and an ICC profile; PNG, WebP and TIFF sources that carry GPS in their own ways. The GPS bytes never appear in any Output.
4. Two effects of the `keep none` of ticket 09a are gone: a JPEG with EXIF orientation other than 1 converts sideways, and the ICC profile is dropped so Adobe RGB or Display P3 sources shift colour. Tests cover both. Rotating an image needs random access: a source at the pixel limit with orientation 2-8 ends with `E_MEM` or `E_PIXELS`, never a crash or `E_CORRUPT`, and no temporary file is written (S7); the peak memory is measured and recorded in [ticket-0](../ticket-0.md).
5. Transparency going to JPG is flattened onto white also for 16-bit and grey+alpha sources.
6. Every Output file is read back by the independent decoder of ticket [09a](09a-images-module-core.md) (WIC, SkiaSharp for WebP).
