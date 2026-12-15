# Kalei — Module manifest (draft v0)

Every Module, built-in or optional, is described by a `module.json`; the Core builds the [Conversion matrix](conversion-matrix.md) from the manifests at run time. Built-in Modules go through exactly the same loader as Optional ones (from 1.1).

## What a manifest may and may not say
- It declares: identity, version, protocol, Formats it reads and writes, the pairs it supports, and the **Options** each pair offers.
- It **never** declares limits (size, pixels, memory, time): the Core takes them from its own table ([Limits](architecture.md#limits)). A manifest with a `limits` field, or any unknown field, is rejected (S8).
- Hashes are not in the manifest: the hash of every file of an Optional module is compiled into the app, keyed by module id and version, and checked at install and at every load.

## Shape
```json
{
  "id": "images",
  "version": "1.0.0",
  "protocol": 1,
  "worker": "Kalei.Worker.Builtin",
  "formats": {
    "png":  { "category": "image", "read": true, "write": true },
    "heic": { "category": "image", "read": true, "write": false }
  },
  "pairs": [
    { "from": "png", "to": "webp", "options": ["quality", "maxSize", "stripMetadata"] }
  ],
  "options": {
    "quality":       { "type": "int", "min": 1, "max": 100, "default": 82, "control": "slider", "label": "option.quality" },
    "maxSize":       { "type": "int", "min": 16, "max": 16384, "control": "number", "label": "option.maxSize" },
    "stripMetadata": { "type": "bool", "default": false, "control": "toggle", "label": "option.stripMetadata" }
  }
}
```

## Where the built-in manifests live, and how they are read (ticket 09a)
- Source: `src/Kalei.Worker.Builtin/Modules/<id>/module.json`, one folder per Module, the folder named as the Module `id`. The build ships each file **twice**: next to the Worker executable as `modules/<id>/module.json`, which the Core reads with the loader (`ModuleCatalog.LoadFolder`, `ModuleManifestLoader`), and embedded in the executable, which the Worker reads to build its `Hello`. A manifest changed on disk after the build therefore gives a `Hello` the Core refuses (`E_PROTOCOL`, `BadValue`), and no request is sent.
- A Module is declared in `Hello` only if the Worker has an engine for it; a manifest with no engine, or an engine with no manifest, stops the Worker from starting.
- The loader refuses: a `limits` field, any unknown member at any depth, a duplicate key, a null or missing required member, `protocol` other than 1, an `id`, `version` or `worker` outside the `Hello` patterns, a file over 256 KB, a pair from a Format that is not `read` or to one that is not `write` (or listed twice), a pair Option that the manifest does not define, and any Option that breaks the type system below. The message of a refusal names the rule, never the input.
- An `enum` Option lists `values` as `{ "value": "a", "label": "option.mode.a" }`; `default` is one of the values or `null`.

## Options type system
`type` is one of `bool`, `int` (with `min`, `max`), `enum` (with `values`, each with a `label` key), `string` (with `pattern` and `maxLength`, at most 256: the IPC caps a `Convert` frame, see [ipc-spec](ipc-spec.md)). `control` is a hint for the Advanced panel (`toggle`, `slider`, `number`, `dropdown`, `text`). `label` and enum labels are resource keys, never display text (English and Italian live in the app's string tables). An Option with no `default` (or `default: null`) is "not set": the Worker then does nothing for it, and the Core omits it from `Convert` (IPC has no `null`). The Advanced panel shows only the options listed for the selected pair and a "Reset to defaults". The Core validates every value against the type before sending `Convert`; the Worker validates again.

## `.kmod` layout (from 1.1)
A ZIP-like package with `module.json` at the root and the files under `files/`. Nothing else is read. Extraction rules and the whole-package hash check are S8; the file list in the manifest must match the content exactly.
