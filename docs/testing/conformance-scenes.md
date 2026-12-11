# Conformance scene catalog

The scenes of `tests/scenes` ([README](../../tests/scenes/README.md)) are the pages that every rasterizer, exporter and the fallback rewriter are judged on (spec 03 section 7, TR-DLS-002). This catalog says what each scene checks and which rule it targets, so that the visual tests of E25 (S36.04) and the parity runs of E26 (S36.07) know what a difference means. The sections below are by area; this page lists the sweep-gradient and composite-operator scenes of T03.14.06 (TR-DLS-008, RR-DLS-003), and the catalog of the other scenes (T03.12.08) is added to it as separate sections.

## How the consumers use the scenes

- **E25 visual tests.** For every entry of `scenes.json`, `ConformanceScenes.Load(name)` returns the display list and the bytes of its images. The managed rasterizer renders the list at each resolution of the entry's `dpis` (72, 96 and 300 unless the entry lists fewer), and the result is compared with `golden/<dpi>/<name>.png`.
- **E26 parity runs.** The managed and the native rasterizer render the same scene at the same resolutions, and the two images are compared with the parity tolerance of spec 03 section 7 (at least 99.9% of the pixels within 2/255 per channel, none beyond 16/255, SSIM at least 0.995), which every scene of this page uses (`tolerance: parity`).
- **Reference evaluators.** The colors the scenes expect are those of the reference evaluators of spec 03 sections 6.2 and 6.5 (`PaintEvaluator`, `Compositor`). `SweepCompositeSceneTests` evaluates the paints and layers of the scenes on this page with them and compares the results with values that the test computes from the OpenType and W3C definitions on its own.
- **Backends without the capability.** A backend without `SweepGradients` or `CompositeOperators` receives raster islands from the fallback planner (spec 03 section 5.2). The same scenes, rendered through the fallback, must still be within the parity tolerance of the direct rendering.

## Sweep gradients

A sweep gradient measures the angle of a sample point about its center, in radians from the positive x axis toward the positive y axis of the paint space, so the angle grows clockwise on the page (FR-DLS-038). The color line begins at `startAngle` and ends at `endAngle`; the extend mode maps the parameter outside [0, 1]. All scenes use opaque stops, so the interpolation space and alpha mode do not matter here (they are covered by `paint-gradient-interpolation`). The sample angle is compared with the start and end angle as a number in [0, 2 pi), not as a turn count, which is what the OpenType `PaintSweepGradient` definition draws. The text form keeps numbers to a multiple of 1/4096, so the angles in the table are the nearest such values (45 degrees is 0.7854004 radians) and all consumers see the same ones.

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `paint-sweep-extend-modes` | 180 x 60 | One range from 45 to 225 degrees with pad, repeat and reflect: the wedge before the start angle and the wedge after the end angle take the first color, the repeated ramp or the mirrored ramp. | FR-DLS-038, RR-DLS-003 |
| `paint-sweep-full-range` | 180 x 60 | A full turn: a color wheel whose seam on the positive x axis is continuous, a disc whose ramp has a sharp seam there, and four hard-edged quadrants that show the direction of the angle (red below and right of the center, then clockwise). | FR-DLS-038, RR-DLS-003 |
| `paint-sweep-partial-range` | 180 x 120 | Partial ranges: 45 to 135 degrees with pad, the reversed range (135 to 45 degrees), a range that begins below 0 (-90 to 90 degrees: the angle of a sample is a number in [0, 360) degrees, so the samples from 90 degrees on are past the end angle and take the last color, with no wrap-around through the seam), a 30 degree range repeated and reflected twelve times, and a range of two turns of which only the first half of the ramp is visible. | FR-DLS-038, RR-DLS-003 |
| `paint-sweep-equal-angles` | 180 x 60 | Start angle equal to end angle on a gray ground: pad paints the first color on one side of the ray and the last color on the other (the ray at 180 degrees points left and splits the square into a lower half with the first color and an upper half with the last color), repeat and reflect paint nothing (the ground shows). | FR-DLS-038 |
| `paint-sweep-transform` | 240 x 60 | One 270 degree ramp with its center at the paint-space origin under four transforms: the translation only, a rotation of 30 degrees, a non-uniform scale (2 by 0.5) and a skew. The transform maps paint space to the page, so the wedges rotate, stretch and shear with it. | FR-DLS-038, FR-DLS-037 |
| `paint-sweep-center-position` | 180 x 60 | A center at the corner of the shape, a center outside the shape (to its left), and a ring (even-odd) whose center is in the unpainted hole. | FR-DLS-038, RR-DLS-003 |

## Composite operators

Every operator scene has the same two panels on a gray page (138 x 72 points), so the scenes differ only in the operator and a rasterizer's failure points at one operator. Each panel is a 60 x 60 point square holding an isolated group (`PushLayer opacity 1 isolated`), so no operator reads the page:

1. A backdrop: a rectangle (x 6 to 42, y 6 to 54 inside the panel) with a horizontal gradient from opaque blue to a translucent green (alpha 0.4).
2. A layer with the operator (`composite <Operator>`) that fills the whole panel with a diagonal gradient (top left to bottom right) from fully transparent orange (alpha 0 up to a fifth of the way along) to opaque magenta.

Because the source covers the whole panel, the operator is evaluated at every point of the panel, and the panel holds all four situations: neither source nor backdrop (the top left corner), only the backdrop (the upper left part of the backdrop rectangle, where the source alpha is 0 or small), both (most of the backdrop rectangle, with alphas varying continuously) and only the source (the strip to the right of the backdrop and the strip below it). The left panel has layer opacity 1; the right panel has layer opacity 0.625, which scales the source before the operator (spec 03 section 6.2). Compositing is in gamma-encoded sRGB on premultiplied colors (FR-DLS-047).

| Scene | Operator | The result in a panel |
|---|---|---|
| `composite-operator-source-over` | `SourceOver` | The source over the backdrop; the default operator, as a baseline. |
| `composite-operator-clear` | `Clear` | Nothing: the page shows through the whole panel. |
| `composite-operator-copy` | `Copy` | The source alone; the backdrop is gone, also where the source is transparent. |
| `composite-operator-destination` | `Destination` | The backdrop alone. |
| `composite-operator-destination-over` | `DestinationOver` | The backdrop over the source. |
| `composite-operator-source-in` | `SourceIn` | The source where the backdrop is, weighted by the backdrop alpha. |
| `composite-operator-destination-in` | `DestinationIn` | The backdrop where the source is, weighted by the source alpha. |
| `composite-operator-source-out` | `SourceOut` | The source where the backdrop is absent, weighted by one minus the backdrop alpha. |
| `composite-operator-destination-out` | `DestinationOut` | The backdrop where the source is absent, weighted by one minus the source alpha. |
| `composite-operator-source-atop` | `SourceAtop` | The source over the backdrop, limited to the area of the backdrop. |
| `composite-operator-destination-atop` | `DestinationAtop` | The backdrop weighted by the source alpha, plus the source where the backdrop is absent. |
| `composite-operator-xor` | `Xor` | The source where there is no backdrop and the backdrop where there is no source; where both overlap, the parts cancel in proportion to the alphas. |
| `composite-operator-plus-lighter` | `PlusLighter` | The sum of the premultiplied colors, clamped at 1 (white where both are opaque and bright). |

These scenes target FR-DLS-047 and RR-DLS-003: a rasterizer that gets the factors of an operator wrong, composites in linear light, or applies the layer opacity after the operator differs from the reference compositor in the region where the alphas vary.

## Adding a scene

Follow the steps of [tests/scenes/README.md](../../tests/scenes/README.md) (write the scene, add its entry to `scenes.json`, run `SceneLibraryTests` once with `POWERSHARP_UPDATE_SNAPSHOTS=1`), then add a row to the table of this page. `SweepCompositeSceneTests` checks that every scene of this page is named in the catalog.
