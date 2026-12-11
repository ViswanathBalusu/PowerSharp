# Analytic paint fixtures

These JSON files list, for every paint kind of the display list (spec 03 §4.3), a paint definition and the colors that it must have at sample points. The expected colors are derived from closed forms (below) and never from an implementation, so they are the common yardstick of every implementation of paints:

| Consumer | Where | How it uses the files |
|---|---|---|
| Display list library (E03, T03.04.06) | `tests/PowerSharp.Graphics.Tests/Paints/PaintFixtureTests.cs` | evaluates each sample with the managed reference evaluators and asserts the color within the tolerance of the sample |
| Managed rasterizer (E25) | its paint tests | **must read these same files** through `PaintFixtureLoader` (`tests/PowerSharp.Graphics.Testing`), render the paint and compare the pixel at each sample (see "Using a sample in a rasterizer") |
| Native core (E26) | its Rust tests | **must read these same files** as JSON (the format below is plain JSON, no C# type is needed) and compare the result of its evaluator or rasterizer |

The files are the contract: a change to an expected value is a change to the spec, and needs the same review as a change to a requirement row (TR-DLS-005). Do not copy the files; read them from here.

## Files

| File | Paint kind | Covers |
|---|---|---|
| `solid.json` | solid | opaque, translucent (straight alpha), transparent |
| `linear-gradient.json` | linear gradient | stop boundaries, pad / repeat / reflect before the first and after the last stop, a hard stop, a first stop above 0, a single stop, linear-light interpolation, premultiplied and straight alpha, diagonal and offset axes, paint transforms (scale, translate, rotate, singular), a degenerate axis |
| `radial-gradient.json` | radial (two-circle) gradient | concentric circles, an inner (focal) radius, a focal point inside, on and outside the end circle, uncovered regions, circles that grow while moving, extend modes, three stops with alpha, linear light, a paint transform, degenerate circles |
| `sweep-gradient.json` | sweep gradient | a full turn and the four axis directions, stop boundaries and the pad regions on both sides, a partial range (45 to 135 degrees) in pad, repeat and reflect, a start angle above the end angle, ranges below 0 and above a full turn, equal angles in every extend mode, an off-origin center and the center itself, the hard stop on the seam at the positive x axis, translucent stops in both alpha modes, linear light, a single stop, paint transforms (translate, non-uniform scale, quarter turn, singular) |
| `rect-gradient.json` | rect gradient | the max-norm distance, the focus rectangle and the bounds, a point focus, linear light, a paint transform |
| `shape-gradient.json` | shape gradient | a rectangle and a triangle boundary, the focus rectangle, a point focus, linear light |
| `image-paint.json` | image paint | every tile mode (none, tile, flipX, flipY, flipXY, including negative tile indexes), every alignment, scale, paint transform, nearest and bilinear sampling (wrap and mirror addressing), a translucent image |
| `pattern-paint.json` | pattern paint (image tile) | the tile rectangle at and away from the origin, scale and translate transforms |

## Format (version 1)

```json
{
  "format": "powersharp-paint-fixtures",
  "version": 1,
  "description": "…",
  "images": { "<name>": { "width": 4, "height": 2, "dpi": 72, "pixels": ["rrggbbaa", …] } },
  "cases": [
    {
      "name": "two-stops-pad",
      "description": "…",
      "paint": { "kind": "linear", … },
      "fillBox": [x, y, width, height],
      "interpolation": "nearest",
      "tolerance": 1e-6,
      "samples": [ { "at": [x, y], "expect": [r, g, b, a], "tolerance": 1e-6, "boundary": true, "note": "…" } ]
    }
  ]
}
```

* A case name is unique within its file. A reader must reject unknown properties (the C# loader does), so a typo cannot silently weaken a test.
* `images` (optional) holds the small images that `image` and `pattern` paints use: row-major, top row first, each pixel `rrggbbaa` in hexadecimal with **straight** alpha. An image materializer returns them premultiplied (`round(c * a / 255)`) at their own size, whatever size is asked for.
* `fillBox` (image paints, optional) is the bounds of the painted area in tiling space, which the alignment refers to. `interpolation` (image and pattern paints) is `nearest` or `bilinear` (default `bilinear`).
* `at` is a point in the space of the command that uses the paint, which the paint transform maps into paint space. `expect` is the color there: **straight alpha, gamma-encoded sRGB, components in 0..1**. A transparent sample is `[0, 0, 0, 0]`.
* `tolerance` is the largest absolute difference per component for an implementation in floating point; a sample may override it. It is `1e-6` except where the interpolation goes through the sRGB transfer functions (`1e-5`).
* `boundary: true` marks a sample exactly on a discontinuity (a hard stop, the seam of the repeat mode). The expected color is what the reference evaluator returns there (the later stop wins; at an integer `t` the repeat mode keeps `t` in `[0, 1]` unchanged, so `t = 1` is the end of the ramp); a rasterizer or a different implementation may legitimately return the color of the other side, so such tests **skip** boundary samples (the managed reference evaluator tests do not).

### Paint kinds

Colors are `[r, g, b, a]`, points `[x, y]`, rectangles `[x, y, width, height]`, transforms `[m11, m12, m21, m22, m31, m32]` (row vectors, `p' = p × M`; absent means identity). A gradient has `stops` (`[{ "offset", "color" }]`, offsets non-decreasing), `extend` (`pad`, `repeat`, `reflect`; not for rect and shape gradients), `space` (`srgb`, `linear-srgb`) and `alpha` (`premultiplied`, `straight`).

| `kind` | Properties |
|---|---|
| `solid` | `color` |
| `linear` | `start`, `end`, gradient properties |
| `radial` | `focalCenter`, `focalRadius`, `center`, `radius`, gradient properties |
| `sweep` | `center`, `startAngle`, `endAngle` (radians), gradient properties |
| `rect` | `focus`, `bounds`, `stops`, `space`, `alpha` |
| `shape` | `boundary` (`{ "polygon": [[x, y], …] }`, a closed polygon in paint space), `focus`, `stops`, `space`, `alpha` |
| `image` | `image` (a name in `images`), `tileMode` (`none`, `tile`, `flipX`, `flipY`, `flipXY`), `alignment` (`topLeft`, `top`, `topRight`, `left`, `center`, `right`, `bottomLeft`, `bottom`, `bottomRight`), `scale` (`[sx, sy]`) |
| `pattern` | `image`, `tileRect` |

All paints take an optional `transform`.

## Closed forms behind the expected values

* **Ramp.** With stops `(o_i, c_i)`: the stop with the largest offset `o_i <= t` is the lower one (a later stop wins at exactly its offset), the color is linear between it and the next stop, `t` below the first offset gives the first color, `t` at or beyond the last offset the last color. Interpolation happens in the working space of the paint: premultiplied alpha means the components are multiplied by alpha before and divided after, and `linear-srgb` decodes the sRGB components to linear light (`c / 12.92` for `c <= 0.04045`, else `((c + 0.055) / 1.055)^2.4`), interpolates and encodes again. Linear-light midpoint of black and white: 0.7353569830524495.
* **Extend.** `pad` clamps `t` to `[0, 1]`, `repeat` uses `t - floor(t)` (`t` in `[0, 1]` is unchanged), `reflect` has period 2 (`t` mod 2, then `2 - t` above 1).
* **Linear** (ISO 32000-2 §8.7.4.5.3): `t = ((p - s) · (e - s)) / |e - s|²`. Start equal to end has no direction, so the last stop color holds everywhere.
* **Radial** (ISO 32000-2 §8.7.4.5.4, the two-circle family): circle `s` has center `c0 + s (c1 - c0)` and radius `r0 + s (r1 - r0)`. A point has the largest `s` with a radius `>= 0` whose circle passes through it; `t` is that `s` mapped by the extend mode. A point on no circle of the family is transparent black (outside the cone, or beyond the focal point when it lies on or outside the end circle). Identical circles with radius 0 give the last stop everywhere; identical circles of positive radius paint nothing.
* **Sweep** (OpenType 1.9.1 `PaintSweepGradient`, FR-DLS-038, FR-RAS-141): `θ = atan2(y - cy, x - cx)` of the paint-space point, with `2π` added when it is negative, so θ is in `[0, 2π)` and measured from the positive x axis toward the positive y axis; the center itself takes θ = 0. `t = (θ - start) / (end - start)` (a start angle above the end angle runs the ramp the other way), then the extend mode. OpenType draws one ray for each angle of `[0°, 360°)` and no other, so the angles are not wrapped: with start -π/2 the angle 3π/2 is `t = 2`, not `t = 0`. Equal start and end angles paint nothing for `repeat` and `reflect` (OpenType); for `pad` (not specified there) they paint the first stop color where θ is below the angle and the last stop color where θ is at or above it. The seam at θ = 0 is a discontinuity unless the ramp is continuous there; the angle of the sample is rounded to float, so a seam sample is marked `boundary`.
* **Rect:** per axis, the distance of the point from the focus rectangle divided by the room between the focus rectangle and the bounds on that side (0 inside the focus rectangle, clamped to 1); `t` is the larger of the two (max-norm, not Euclidean).
* **Shape:** `t = d_focus / (d_focus + d_boundary)`, with `d_focus` the Euclidean distance to the focus rectangle and `d_boundary` the exact distance to the nearest boundary segment; 0 inside the focus rectangle and 1 on the boundary.
* **Paint transform.** A sample point is mapped back through the inverse of the transform into paint space; a transform that cannot be inverted draws nothing (transparent black, FR-DLS-037).
* **Image tiling.** The image has its natural size in layout units (`pixels × 72 / dpi`, 96 dpi when the file says 0) times `scale`. The tile at index (0, 0) has its top-left corner at `box.left + (box.width - tileW) × fx`, `box.top + (box.height - tileH) × fy`, with `fx` and `fy` the alignment (0, 0.5 or 1). `tile` repeats the tile in both directions, the flip modes mirror every tile whose index is odd on the flipped axis (index -1 is odd), and `none` paints only tile (0, 0). Nearest sampling takes the pixel that contains the point (a pixel edge belongs to the pixel that it starts); bilinear sampling interpolates between the four nearest texel centers (`10 i + 5` for pixels of size 10) with wrap addressing in `tile` mode and mirror addressing in the flip modes.
* **Pattern.** The tile grid starts at the origin of `tileRect`; the tile image is stretched over `tileRect` (the same for every tile, never flipped), and a point takes the pixel of its position in its tile.

## Using a sample in a rasterizer

A sample point is a point of the command's space, not a pixel. To check a rasterizer, fill a rectangle that covers one pixel with the paint under the translation `translate(0.5 - x, 0.5 - y)` (so that the center of pixel (0, 0) is the sample point), read pixel (0, 0) and convert it to straight alpha. Compare with a tolerance of at least `2 / 255` per component for an 8-bit target (spec 03 §7); a float target may use the tolerance of the sample. Skip `boundary` samples. Samples that lie exactly on a pixel-grid edge of an image paint (a sample at a tile seam) belong to the pixel that they start, as in the reference evaluator; if a rasterizer's texel rule differs there, the sample's neighbours still test the same behaviour.

## Reading the files from C#

```csharp
foreach (PaintFixtureCase fixture in PaintFixtureLoader.LoadAll())   // PowerSharp.Graphics.Testing
{
    Paint paint = fixture.Paint;          // a real Paint; shape gradients refer to path 0, images to image 0
    Path? boundary = fixture.Boundary;    // path 0 of a shape gradient
    PaintFixtureImage? image = fixture.Image;   // image 0 of an image or pattern paint; image.CreateMaterializer(pool)
    foreach (PaintFixtureSample sample in fixture.Samples) { /* sample.Point, sample.Expected, sample.Tolerance, sample.IsBoundary */ }
}
```

`PaintFixtureLoader.FixtureDirectory` finds this folder from the repository root (`PowerSharp.slnx`).
