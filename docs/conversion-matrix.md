# Kalei — Conversion matrix

Every supported *from → to* pair and the Module that handles it. Terms: [GLOSSARY.md](../GLOSSARY.md). Engines and licences: [TRD](TRD.md).
Status: **1.0** = built into the first release · **Later** = planned Optional module (1.1 onwards) · ✗ = not supported. Release numbers: [PRD](PRD.md#release-order-the-single-source-for-version-numbers-other-documents-point-here).
Pairs not listed are not offered in the UI. Input is recognised from content, not extension.

## Images — Module `images` (1.0, built-in, libvips + WIC)

Category: **image**. Format status after the engine check (ticket 02, W5 and W6, run 2026-11-10 on the owner's Windows 11 PC, outside the sandbox; details in [ticket-0.md](ticket-0.md#results)):

| Format | Read | Write | Status for 1.0 |
|---|---|---|---|
| PNG, JPG, WebP, TIFF | libvips | libvips | **confirmed** |
| GIF | libvips | libvips (`gifsave`, written and read back) | **confirmed** (palette output: colours are quantised) |
| AVIF | libvips | libvips (`heifsave` with AV1, brand `avif`, written and read back) | **confirmed** |
| BMP | not in libvips | not in libvips | **leaves 1.0** unless ticket [17](tickets/17-images-bmp-ico.md) delivers own codecs with fuzz tests |
| ICO | not in libvips | not in libvips | **leaves 1.0** unless ticket [17](tickets/17-images-bmp-ico.md) delivers own codecs with fuzz tests |
| HEIC | **not** libvips (its libheif has no HEVC decoder); WIC decodes it here | – (input only) | **leaves 1.0** until ticket [18](tickets/18-images-heic-via-wic.md) shows WIC works inside the sandbox and which Windows extensions are required (not verified) |

The table below is the target list; a pair that involves a Format marked **leaves 1.0** is not offered until its ticket confirms it.

| From ↓ / To → | PNG | JPG | WebP | GIF | BMP | TIFF | ICO | AVIF |
|---|---|---|---|---|---|---|---|---|
| PNG | – | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| JPG | ✓ | – | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| WebP | ✓ | ✓ | – | ✓ | ✓ | ✓ | ✓ | ✓ |
| GIF | ✓ | ✓ | ✓ | – | ✓ | ✓ | ✓ | ✓ |
| BMP | ✓ | ✓ | ✓ | ✓ | – | ✓ | ✓ | ✓ |
| TIFF | ✓ | ✓ | ✓ | ✓ | ✓ | – | ✓ | ✓ |
| ICO (read) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – | ✓ |
| AVIF | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – |
| HEIC (read only, best effort via WIC) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |

Decided behaviour: animated inputs (GIF, WebP, AVIF) convert their first frame only, and the Donut/target list shows a note "first frame only" for them; transparency converted to JPG/BMP is flattened onto white; ICO output holds the sizes 16, 32, 48 and 256 px (smaller ones are not upscaled; an image smaller than 16 px is stored once, at its own size; an input larger than 256 px is scaled down), and as an input the largest image of the ICO is used; HEIC is input only and works when the user's Windows has the required WIC extensions (which extensions are needed is checked in the feasibility spike), otherwise a clear message is shown. Options: quality, max size/resolution, metadata (GPS removed by default; orientation applied to pixels; option to strip all).

**Limits of the target Format** (checked from the header before anything is written, `E_PIXELS`; ticket 09a): WebP at most 16,383 px per side; JPEG at most 65,500 px per side (libjpeg inside libvips; the file format allows 65,535). A 250 MP picture (about 15,811 px a side) therefore fits both. Only the first page or frame of a Source is loaded (GIF, WebP, multi-page TIFF), and the pixel limit is measured on it. **Metadata** (ticket 09b, a whitelist): an Output keeps only the three EXIF dates (each checked to be a date) and the colour profile; GPS and everything else (XMP, IPTC, maker data, thumbnail, text chunks, camera model) is removed, in every Format. A TIFF Output cannot hold the EXIF dates and a TIFF Source gives none (libvips); the profile is kept in all four. "Strip all metadata" removes the dates too and first converts the pixels to sRGB through the profile, so the colours do not move. **Orientation** is applied to the pixels and the tag reset; Probe reports the upright size and the Preview is upright and in sRGB, like the Output. A picture to be turned is held whole in memory: at the 250 MP default a WebP Output needs about 2 GB, so it can end with `E_MEM` (peaks in [ticket-0](ticket-0.md)). **Options** (module.json): `quality` 1-100 (JPG, WebP), `lossless` (WebP), `pngCompression` 0-9, `tiffCompression` none/lzw/deflate, `maxSize` 16-16,384 (longer side, never enlarges, the target limit is checked after it), `stripMetadata`; a value out of range is `E_UNSUPPORTED_OPTION`. Transparency to JPG is flattened onto white for 8-bit, 16-bit and grey pictures.

## Data — Module `data` (1.0, built-in)

Two groups. Within a group every pair is supported.

| Group | Formats | Category (accent, icon) | Within group |
|---|---|---|---|
| Tabular | CSV, TSV, XLSX | spreadsheet | all pairs ✓ |
| Tree | JSON, YAML, XML | document | all pairs ✓ |

Across groups: **JSON ↔ CSV / TSV / XLSX** only (JSON must be an array of objects when going to tabular; nested values flattened with dot notation, arrays as `a.0`, `a.1` or joined with a configurable separator). YAML and XML to tabular are not offered in v1.

Rules: CSV separator (`,` `;` tab) and encoding (UTF-8 with or without BOM, Windows-1252; UTF-16 with a BOM is read too, output is UTF-8 or the chosen encoding) auto-detected, overridable in Advanced; Italian numbers (`1.234,56`) understood when converting to JSON/XLSX; XLSX uses the first sheet only (the "all sheets" option, one CSV per sheet, needs Conversions with several Output files and comes in 1.1); XLSX formulas export the cached value; anything written into XLSX is a value or text, never a formula; XML convention `@attribute` / `#text`; XML DTD and external entities rejected. JSON going to tabular must be an array of objects (an array of plain values becomes one column named `value`; a ragged set of objects gives the union of keys with empty cells); CSV/TSV output neutralises text cells starting with `=`, `+`, `-` or `@`, while number cells are left as they are (default on, switch in Options, see S9 in [architecture](architecture.md)); Windows-1252 output replaces characters it cannot hold with `?` and warns.

## Text — Module `text` (1.0, built-in)

Category: **document** for TXT, MD and HTML.

| From ↓ / To → | TXT | MD | HTML |
|---|---|---|---|
| TXT | ✓ (encoding, line endings) | ✗ | ✗ |
| MD | ✓ | – | ✓ (full page, minimal CSS, sanitised) |
| HTML | ✓ | ✓ | – |

## Donut faces

The Donut ([ADR 0008](adr/0008-radial-donut-component.md)) takes its targets from the tables above, excluding the Source format (the one exception is TXT → TXT, re-encoding and line endings: the only same-Format pair). The split between front and back Face is a UI decision and lives in the [design brief](design-brief.md#donut-faces).

## Later modules (not in v1; not final)

| Module | Formats | Notes |
|---|---|---|
| `pdf` | PDF ↔ images, text → PDF | engines and open choices: see the PDF section of the [TRD](TRD.md) |
| `av` | MP3, WAV, FLAC, OGG/Opus, AAC, MP4, WebM, MKV, GIF | FFmpeg LGPL build |
| `documents` | DOCX, ODT, RTF, EPUB, MD, HTML | pandoc; LibreOffice only if already installed |
| `archives` | ZIP, TAR, GZ, 7Z (create/extract) | ratio and size limits |
| `vector` | SVG → PNG/PDF | resvg |
| `3d` | OBJ, STL, GLB, FBX… | Assimp |
| `fonts` | TTF, OTF, WOFF, WOFF2 | to be defined |

Each Module's `module.json` declares its pairs; this document is regenerated from those manifests when a Module is added.
