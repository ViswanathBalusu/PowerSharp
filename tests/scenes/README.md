# Conformance scenes

The conformance-scene library (spec 03, TR-DLS-002) is a set of named display lists in PSDL text form
([docs/formats/psdl-text.md](../../docs/formats/psdl-text.md)). Every rasterizer (the managed one of E25, the native core of E26),
every exporter and the fallback rewriter read the same scenes, so they are all judged on the same pages. A scene is a plain
text file, so a change to a scene is a reviewable diff.

## Layout

| Path | What |
|---|---|
| `scenes.json` | The manifest: one entry per scene. |
| `<category>/<name>.dl.txt` | A scene, in the canonical text that `DisplayListTextWriter` writes. Categories: `fill`, `stroke`, `paint`, `image`, `composite`, `effects`, `glyph`, `structure`. |
| `assets/` | The images that scenes name with `@name`. |
| `golden/` | The golden images and their hashes, written by the tool of T25.13.01 (not by hand). |

## Manifest

`scenes.json` is an object with `format` (`powersharp-conformance-scenes`), `version` (`1`), `description` and `scenes`. Every
scene has these properties, and no others (the reader rejects a typo):

| Property | Meaning |
|---|---|
| `name` | Lowercase words of letters and digits joined by single hyphens. Unique in the library, and the name of the golden images (`golden/<dpi>/<name>.png`). |
| `category` | The folder of the scene file; same spelling rules as `name`. |
| `file` | Exactly `<category>/<name>.dl.txt`. |
| `pageSize` | `[width, height]` in points. It must equal the `size` line of the scene. |
| `dpis` | Optional. The resolutions at which the scene is rendered and compared: a non-empty ascending subset of `72`, `96`, `300`. All three when omitted; a scene whose raster at 300 DPI would be too large (the 56-inch page) lists fewer. |
| `tolerance` | `parity`: the parity tolerance of spec 03 section 7 (at least 99.9% of the pixels within 2/255 per channel, none beyond 16/255, SSIM at least 0.995). `integer-exact`: byte-identical on every rasterizer, for scenes that use only constructs without rounding differences. |
| `purpose` | One sentence: what a rasterizer gets wrong when the scene fails. |

## Loading

```csharp
ConformanceScene scene = ConformanceScenes.Load("some-scene-name");   // a name listed in scenes.json
DisplayList list = scene.List;               // the display list
IReadOnlyDictionary<BlobId, ReadOnlyMemory<byte>> images = scene.Assets;   // bytes of the images the scene names
```

`ConformanceScenes` is in `tests/PowerSharp.Graphics.Testing` (namespace `PowerSharp.Graphics.Testing`). `All` lists the manifest,
`Find(name)` returns one entry, `Load(name)` reads the scene. Loading throws `InvalidDataException` with the file and, for a
text error, the line and column.

- **Faces.** A `Face` definition resolves to the `BoxGlyphFontFace` with the family, weight, style and face index of the
  definition, provided the `hash` of the definition is the hash of that face. Copy the `Face` line from the output of
  `DisplayListTextWriter` instead of computing the hash.
- **Images.** `blob @name` refers to the one file `assets/<name>.<extension>` (the name is letters, digits and `_`); the display
  list holds its SHA-256, and `scene.Assets` holds its bytes. A scene file that is committed has the digest written out
  (`blob sha256:...`), because that is what the canonical text contains.

## Adding a scene

1. Write the scene in any text the reader accepts (indentation, comments, `#rrggbb` colors, `@name` blobs).
2. Add its entry to `scenes.json`.
3. Run the tests of `SceneLibraryTests` once with `POWERSHARP_UPDATE_SNAPSHOTS=1`: the file is rewritten in canonical form.
   Review the result like code.
4. The tests check that every listed scene exists, parses, is canonical (re-serializes to the identical text, with the identical
   hash), has the page size of its entry, and that every `*.dl.txt` file below this folder is listed.

Golden images are not made by hand. When a scene or a rule of the spec changes on purpose, regenerate them with the tool of
T25.13.01 and review the image diff.

## License of the assets

Everything in this folder, the scenes and the files in `assets/`, is authored by the PowerSharp team for this library and is
licensed under the MIT license of the repository (ADR-0009). No asset is taken from a photograph, a font, a clip-art collection or any
third-party source; images are generated patterns (gradients, checkerboards, color charts) that the scenes of S03.12 add. The box-glyph font face that glyph scenes use is synthetic as well (`BoxGlyphFontFace`), so no font
license applies.
