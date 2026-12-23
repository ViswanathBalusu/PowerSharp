# Raster golden images

The golden images of the conformance scenes (spec 25, RR-RAS-014, TR-RAS-009): the managed raster backend defines them.

| Path | What |
|---|---|
| `<dpi>/<scene>.png` | The scene of [`../scenes.json`](../scenes.json) rendered at that resolution with `RasterBackground.Page` as `Rgba32`. |
| `hashes.json` | The SHA-256 of the premultiplied RGBA8 surface of each render, before post-processing. |

Only the tool writes these files; no test does:

    dotnet run tools/RegenerateRasterGoldens/RegenerateRasterGoldens.cs

With `--check` it writes nothing and fails when a file would change.

## When a regeneration is right

Only after a reviewed change to the raster rules (spec 25 section 6), to the display-list semantics (spec 03 section 6) or to the
scene itself. A difference that appears without such a change is a bug of the rasterizer: fix it and keep the images.

## Review

Look at every changed image next to its previous version, for example with `git difftool` on the PNG files, and check that the
change is the one that the rule change asks for, at every resolution of the scene. Commit the images together with the change that
caused them.
