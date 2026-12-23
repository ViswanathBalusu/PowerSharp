# Conformance scene catalog

The scenes of `tests/scenes` ([README](../../tests/scenes/README.md)) are the pages that every rasterizer, exporter and the fallback rewriter are judged on (spec 03 sections 6 and 7, TR-DLS-002). This catalog lists every scene of `scenes.json` with what it checks and which rule of spec 03 it targets, so that the consumers below know what a difference means. A test (`SceneLibraryTests`) fails when a scene of the manifest is missing from this page, when a row names a scene that the manifest does not list, or when a row disagrees with the manifest on the page size, the tolerance class or the resolutions.

## Contents

- [How the consumers use the scenes](#how-the-consumers-use-the-scenes)
- [Rule index](#rule-index)
- [Fills](#fills) (`fill`)
- [Strokes](#strokes) (`stroke`)
- [Paints](#paints) (`paint`): [solid and gradients](#solid-and-gradient-paints), [sweep gradients](#sweep-gradients), [patterns and image paints](#pattern-and-image-paints)
- [Images](#images) (`image`)
- [Layers, masks and clips](#layers-masks-and-clips) (`composite`) and [composite operators](#composite-operators) (`composite`)
- [Effects](#effects) (`effects`)
- [Glyph runs](#glyph-runs) (`glyph`)
- [Links and structure](#links-and-structure) (`structure`)
- [Adding a scene](#adding-a-scene)

## How the consumers use the scenes

Every consumer reads a scene the same way: `ConformanceScenes.All` lists the manifest, and `ConformanceScenes.Load(name)` returns the display list and the bytes of the images that it names (`scene.Assets`). The manifest says at which resolutions a scene is rendered (`dpis`: 72, 96 and 300 unless the entry lists fewer, as `fill-large-page-far-corner` does) and in which tolerance class it is compared. The pixel size of a raster is the page size in points times DPI / 72 (FR-RAS-280); a 120 x 120 point page is 120, 160 and 500 pixels wide.

- **E25 raster backend (T25.13.01, T25.13.02).** The tool of T25.13.01 renders every scene with the managed backend at each of its DPIs and writes `tests/scenes/golden/<dpi>/<name>.png` with the SHA-256 of each surface in `golden/hashes.json`. These images are the definition of the correct output (RR-RAS-014). The exact conformance test of T25.13.02 renders each scene again and compares it byte for byte with the golden, so a scene fails the E25 tests whenever the managed output changes by one value. The tolerance class of the manifest does not matter to this test; it matters to the native core below. Goldens are regenerated only by the tool and only for a reviewed change of the scene or of a rule of spec 03 section 6 (see the README of `golden/`).
- **S36.04 visual harness.** The scenes carry no PowerPoint reference renders, so a scene has no truth baseline (FR-TST-145); its regression baseline is its golden. When a scene fails, the harness reports the metrics of FR-TST-141 to FR-TST-143 (SSIM, per-channel statistics, the share of pixels beyond 2/255 and 16/255, the largest difference) and writes the heatmap and the side-by-side image. The column "What it checks" of the tables below tells what a difference in a given region of the scene means.
- **E26 and S36.07 parity runs.** The managed and the native rasterizer render the same scene at the same resolutions, and the two images are compared with the parity tolerance of spec 03 section 7 (RR-DLS-002): at least 99.9% of the pixels within 2/255 per channel, no pixel beyond 16/255, SSIM at least 0.995 per page. A scene of class `integer-exact` (only `fill-rings-rects`) must be byte-identical on every rasterizer, because it uses only constructs without rounding differences (RR-NAT-003). The native core is also compared with the golden at the same tolerance. On a failure the harness bisects the command list and reports the first command after which the outputs differ (FR-TST-262), so a scene has one command per feature wherever it can.
- **Exporters.** The PDF, XPS and SVG exporters export each scene and compare the content-stream operators or the markup with golden text files (TR-PDF-002, TR-XPS-003, TR-SVG-002). They use the scene and its category only; the rule columns here do not apply to them.
- **Reference evaluators.** The colors that the paint scenes expect are those of the reference evaluators of spec 03 sections 6.2 and 6.5 (`PaintEvaluator`, `Compositor`, FR-DLS-033). `SweepCompositeSceneTests` evaluates the sweep and operator scenes with them and compares the results with values that the test computes from the OpenType and W3C definitions on its own.
- **Backends without a capability.** A backend without `SweepGradients`, `CompositeOperators`, `Effects`, `BlendModes`, `SoftMasks`, `ShapeGradients`, `RectGradients` or `PatternPaint` receives raster islands or expanded content from the fallback planner (spec 03 section 5.2). The same scenes, rendered through the fallback, must still be within the parity tolerance of the direct rendering.

## Rule index

The "Rule" column of the tables names the rule of spec 03 that the scene targets, in the form "section, requirement".

| Rule | Text |
|---|---|
| 6.1 | Antialiased coverage is the exact area of the pixel square, accumulated with at least 8 fractional bits; a non-antialiased clip samples the pixel center; pixel (i, j) covers the device square [i, i+1) x [j, j+1). |
| 6.2 | Surfaces are premultiplied RGBA; compositing is in gamma-encoded sRGB, never in linear light; the default operator is source-over; blend modes follow W3C Compositing Level 1; layer opacity multiplies the layer result on `PopLayer`. |
| 6.3 | A stroke is the offset of the centerline by half the width with the given joins and caps; miter joins become bevels past the miter limit; dashes are measured along the flattened centerline from the dash offset and get caps when `CapsOnDashes`; a hairline (width 0) is one device pixel wide whatever the transform. |
| 6.4 | Interpolation is `Nearest`, `Bilinear`, `Bicubic` (Catmull-Rom) or `HighQuality` (bicubic, mip-mapped pre-filtering when shrinking by more than 2x); image edges are antialiased by the coverage of the destination parallelogram. |
| 6.5 | Linear and radial gradients follow ISO 32000-2 section 8.7.4.5; a rectangle gradient uses the max-norm distance between the focus rectangle and the bounds; a shape gradient uses `d_focus / (d_focus + d_boundary)`. |
| 4.5 | Effects compose in a fixed order whatever the order in the list (FR-DLS-041). |

## Fills

Every fill scene is a solid fill on a white page. The first two are the baseline; the later ones pin the coverage rule of section 6.1 at positions where an approximation shows. All are `parity` class except `fill-rings-rects`, which is `integer-exact`.

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `fill-star-nonzero` | 120 x 120 | A self-intersecting pentagram with the nonzero rule: the central pentagon is filled. | 6.1, FR-DLS-020 |
| `fill-star-evenodd` | 120 x 120 | The same pentagram with the even-odd rule: the central pentagon stays empty. | 6.1, FR-DLS-020 |
| `fill-star-heptagram-rules` | 240 x 120 | A {7/3} star with both rules side by side, whose regions have winding numbers 1 and 2, so a wrong count shows in the layered regions. | 6.1, FR-DLS-020 |
| `fill-rings-rects` | 240 x 120 | Nested pixel-aligned rectangles of both winding directions under both rules. `integer-exact`: no coverage rounding is involved, so every rasterizer must agree to the byte. | 6.1, FR-DLS-020, RR-NAT-003 |
| `fill-rings-circles` | 240 x 120 | Nested curved rings (cubic circles) of both directions under both rules; also shows an uneven flattening of the circles. | 6.1, FR-DLS-020, FR-DLS-024 |
| `fill-subpixel-vertical-edges` | 120 x 88 | Rectangles whose vertical edges sit at offsets 0 and 1/8 to 7/8 of a pixel: horizontal partial coverage is exact area. | 6.1 |
| `fill-subpixel-horizontal-edges` | 88 x 120 | The same at horizontal edges: vertical partial coverage is exact area. | 6.1 |
| `fill-subpixel-diagonal-edges` | 120 x 64 | Triangles whose corners sit at offsets 0 and 1/8 to 7/8: coverage of diagonal edges needs at least 8 fractional bits and is order independent. | 6.1 |
| `fill-slivers` | 120 x 118 | Vertical and horizontal bars 0.05 to 0.99 points wide at an offset of 0.3, and two thin triangles: their coverage is their area, so they neither vanish nor flicker nor come out too dark. | 6.1 |
| `fill-tiny-shapes` | 72 x 64 | Shapes smaller than a pixel: the sum of the coverage equals the area, with no snapping and no discarding. | 6.1 |
| `fill-near-horizontal-edges` | 120 x 100 | Edges that rise by less than a pixel over their whole length: coverage is neither lost nor counted twice. | 6.1 |
| `fill-near-vertical-edges` | 100 x 120 | Edges that lean by less than a pixel over their whole length. | 6.1 |
| `fill-shared-edges` | 128 x 64 | Adjacent shapes that share an edge at a fractional position, and a fan of triangles around one point: the seam is part of the contract (each shape composites with its own coverage) and the fan opens no gaps. | 6.1, 6.2 |
| `fill-large-page-far-corner` | 4032 x 4032 | Content at the far corner of a 56-inch page: edges stay exact where page coordinates, tile offsets and accumulators are large. Only DPIs 72, 96 (a 300 DPI raster of this page would be too large). | 6.1, TR-DLS-007 |

## Strokes

Strokes are drawn with the shared stroker (FR-DLS-026 to FR-DLS-028); a thin hairline over the shape often marks the centerline.

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `stroke-joins-caps-matrix` | 210 x 210 | The nine combinations of join (miter, round, bevel) and cap (flat, square, round) on a chevron; the hairline marks the centerline. | 6.3, FR-DLS-026 |
| `stroke-join-angles` | 288 x 144 | Miter, round and bevel joins at sharp, right and nearly straight corners. | 6.3, FR-DLS-026 |
| `stroke-miter-limit-switch` | 144 x 280 | Corners at angles on both sides of the limit: a miter becomes a bevel when 1/sin(angle/2) exceeds the limit, not by the angle or the half angle. | 6.3, FR-DLS-026 |
| `stroke-hairline-rotation` | 160 x 160 | A fan of hairlines at many angles: one device pixel wide at every angle, so the width does not depend on the rotation. | 6.3, FR-DLS-028 |
| `stroke-hairline-scale` | 160 x 100 | Hairlines under strong, weak and unequal scales: still one device pixel wide. | 6.3, FR-DLS-028 |
| `stroke-zero-length-caps` | 192 x 256 | Zero-length subpaths (a lone move, a line to the same point, the same closed) with flat, square and round caps: a flat cap draws nothing, square and round caps draw a square and a dot; a hairline cross marks each point. | 6.3, FR-DLS-022, FR-DLS-026 |
| `stroke-closed-open` | 240 x 160 | Closed subpaths get a join at the start point, open ones get caps and no join. | 6.3, FR-DLS-026 |
| `stroke-dash-offsets` | 220 x 178 | Dash offsets that are positive, negative, a whole period or more, and fractional: the pattern starts at the right place. | 6.3, FR-DLS-027 |
| `stroke-dash-caps` | 220 x 196 | `CapsOnDashes` true (every dash gets caps) and false (flat ends), for each cap kind. | 6.3, FR-DLS-027 |
| `stroke-dash-joins` | 150 x 332 | A zigzag: a dash that covers a corner keeps the join inside it, and the pattern does not restart at a corner. | 6.3, FR-DLS-027 |
| `stroke-dash-subpaths` | 200 x 150 | The pattern restarts with each subpath; dash arrays of four entries; closed curves and curves with an offset. | 6.3, FR-DLS-027 |
| `stroke-wide-tight-curves` | 200 x 210 | Strokes wider than the radius of curvature of the path: no loops, gaps or missing fill. | 6.3, FR-DLS-026 |

## Paints

### Solid and gradient paints

Gradients follow ISO 32000-2 section 8.7.4.5 (FR-DLS-034) and the interpolation settings of FR-DLS-032; the stops are normalized by FR-DLS-031.

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `paint-solid-alpha` | 120 x 104 | Translucent solid fills over black, white and each other: alpha is applied once, on premultiplied values, in gamma-encoded sRGB. | 6.2 |
| `paint-linear-extend-modes` | 120 x 120 | A linear gradient with pad, repeat and reflect: the bands left and right of the axis take the first color, the repeated ramp or the mirrored ramp. | 6.5, FR-DLS-034 |
| `paint-linear-angled-transform` | 120 x 120 | Diagonal axes, a paint transform, a reversed axis and a gradient on a curved shape. | 6.5, FR-DLS-034 |
| `paint-radial-extend-modes` | 180 x 60 | A radial gradient with pad, repeat and reflect beyond the end circle. | 6.5, FR-DLS-034 |
| `paint-radial-focal-points` | 180 x 120 | A focal point inside, on and outside the end circle (the cone case): nothing is painted where the shading is undefined. | 6.5, FR-DLS-034 |
| `paint-radial-two-circle` | 180 x 120 | A focal circle with a radius: nested, equal radii, shrinking cone, tangent, reversed, and a point end circle. | 6.5, FR-DLS-034 |
| `paint-gradient-hard-stops` | 120 x 140 | Stops of equal offset make hard edges and keep their input order (bands of four colors, three stops at one offset), a smooth three-stop control row, a single stop (a solid color) and a radial gradient with hard stops. | 6.5, FR-DLS-031 |
| `paint-gradient-interpolation` | 160 x 150 | The same stops in gamma-encoded and linear-light space, with premultiplied and straight alpha; stripes behind show the alpha. | 6.2, FR-DLS-032 |
| `paint-rect-gradient-focus` | 180 x 120 | A rectangle gradient with the focus rectangle a point, a thin bar, off center, touching and beyond the bounds: contours of the max-norm distance. | 6.5, FR-DLS-035 |
| `paint-shape-gradient-convex` | 180 x 60 | A shape gradient on a circle, a hexagon and an ellipse: `d_focus / (d_focus + d_boundary)` with the true distance to the boundary. | 6.5, FR-DLS-035 |
| `paint-shape-gradient-concave` | 180 x 120 | A shape gradient on concave shapes: the nearest boundary point lies in the notches, not at the bounding box. | 6.5, FR-DLS-035 |

### Sweep gradients

A sweep gradient measures the angle of a sample point about its center, in radians from the positive x axis toward the positive y axis of the paint space, so the angle grows clockwise on the page (FR-DLS-038). The color line begins at `startAngle` and ends at `endAngle`; the extend mode maps the parameter outside [0, 1]. All scenes use opaque stops, so the interpolation space and alpha mode do not matter here (they are covered by `paint-gradient-interpolation`). The sample angle is compared with the start and end angle as a number in [0, 2 pi), not as a turn count, which is what the OpenType `PaintSweepGradient` definition draws. The text form keeps numbers to a multiple of 1/4096, so the angles in the table are the nearest such values (45 degrees is 0.7854004 radians) and all consumers see the same ones.

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `paint-sweep-extend-modes` | 180 x 60 | One range from 45 to 225 degrees with pad, repeat and reflect: the wedge before the start angle and the wedge after the end angle take the first color, the repeated ramp or the mirrored ramp. | FR-DLS-038, RR-DLS-003 |
| `paint-sweep-full-range` | 180 x 60 | A full turn: a color wheel whose seam on the positive x axis is continuous, a disc whose ramp has a sharp seam there, and four hard-edged quadrants that show the direction of the angle (red below and right of the center, then clockwise). | FR-DLS-038, RR-DLS-003 |
| `paint-sweep-partial-range` | 180 x 120 | Partial ranges: 45 to 135 degrees with pad, the reversed range (135 to 45 degrees), a range that begins below 0 (-90 to 90 degrees: the angle of a sample is a number in [0, 360) degrees, so the samples from 90 degrees on are past the end angle and take the last color, with no wrap-around through the seam), a 30 degree range repeated and reflected twelve times, and a range of two turns of which only the first half of the ramp is visible. | FR-DLS-038, RR-DLS-003 |
| `paint-sweep-equal-angles` | 180 x 60 | Start angle equal to end angle on a gray ground: pad paints the first color on one side of the ray and the last color on the other (the ray at 180 degrees points left and splits the square into a lower half with the first color and an upper half with the last color), repeat and reflect paint nothing (the ground shows). | FR-DLS-038 |
| `paint-sweep-transform` | 240 x 60 | One 270 degree ramp with its center at the paint-space origin under four transforms: the translation only, a rotation of 30 degrees, a non-uniform scale (2 by 0.5) and a skew. The transform maps paint space to the page, so the wedges rotate, stretch and shear with it. | FR-DLS-038, FR-DLS-037 |
| `paint-sweep-center-position` | 180 x 60 | A center at the corner of the shape, a center outside the shape (to its left), and a ring (even-odd) whose center is in the unpainted hole. | FR-DLS-038, RR-DLS-003 |

### Pattern and image paints

Tiles come from a sub-list or from an image of `assets/`; both are drawn at the tile rectangle of the paint, under the paint transform (FR-DLS-036).

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `paint-pattern-sublist` | 168 x 112 | A pattern whose tile is a sub-list: tile origin and size (also fractional), a rotation, translucent content and content that crosses the tile edge; no seams between tiles. | 6.2, FR-DLS-036 |
| `paint-pattern-image` | 180 x 60 | A pattern whose tile is an image: the image is stretched to the tile rectangle, the grid starts at the tile origin, a transform applies. | 6.4, FR-DLS-036 |
| `paint-image-tile-modes` | 300 x 152 | An image paint with no tiling, plain tiles, flip X, flip Y and flip XY: the tile grid and the mirror seams. | 6.4, FR-DLS-036 |
| `paint-image-alignments` | 192 x 192 | The nine alignments: where the first tile is anchored (a corner, an edge or the center of the shape). | 6.4, FR-DLS-036 |
| `paint-image-scale-transform` | 200 x 200 | An unequal scale, shrinking, a rotated or skewed tiling space, and a single untiled image aligned to a corner. | 6.4, FR-DLS-036 |

## Images

Images are generated patterns (`assets/imgs_*.png` and `imgs_logo.svg`), so a wrong filter, offset or orientation is visible. Interpolation is compared at the pixel size and at fractions of it, because the modes of section 6.4 differ only when the destination is not whole pixels of the source. A scene names an image by the SHA-256 of its file. The loader looks for the file with that hash in `assets/` and fails when there is none, and the golden generator fails when an image cannot be decoded, so a golden never holds a placeholder.

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `image-crop-transparent-padding` | 560 x 240 | Crops that extend beyond the image (through the crop of the image resource and through the source rectangle of the command) show transparent padding, not clamped edge pixels; an inner crop shows only its part. | 6.4, FR-DLS-051 |
| `image-rotation-skew` | 600 x 300 | Rotated, skewed and mirrored destinations map the unit square exactly, sample with the right filter and antialias the parallelogram edges by coverage. | 6.4, FR-DLS-055 |
| `image-interpolation-quarter` | 168 x 64 | At a quarter of the pixel size: `HighQuality` mip-maps (pre-filters), `Nearest` aliases, `Bilinear` and `Bicubic` filter, at whole and at fractional offsets. | 6.4, FR-DLS-055 |
| `image-interpolation-identity` | 304 x 168 | At the pixel size: the image is reproduced exactly at whole-pixel offsets and is blurred as specified at fractional offsets, per mode. | 6.4, FR-DLS-055 |
| `image-interpolation-quadruple` | 540 x 540 | Magnified four times: `Nearest` gives hard pixels, `Bilinear` and `Bicubic` (Catmull-Rom) give their own ramps and overshoot, `HighQuality` does not pre-filter. | 6.4, FR-DLS-055 |
| `image-opacity` | 600 x 250 | Command opacity multiplies the image alpha (also an image with its own alpha) before source-over, also for a rotated image and for opacity 0. | 6.2, 6.4, FR-DLS-055 |
| `image-vector` | 580 x 420 | A vector image draws its sub-list in its intrinsic space scaled to the destination, with a crop and padding, rotation, opacity and an image effect. | 6.4, FR-DLS-051 |
| `image-effects-each` | 592 x 256 | Each image effect (grayscale, duotone, alphaModFix, biLevel, lum, hsl, tint) gives the colors of its formula on a chart of hues, grays and ramps, over a light and a dark backdrop. | 6.4, FR-DLS-052 |
| `image-effects-extremes` | 592 x 256 | Image effects at the ends of their parameters (threshold 0 and 1, full and negative brightness and contrast, full saturation and luminance, alpha factors 0 and 4) clamp and do not wrap or overflow. | 6.4, FR-DLS-052 |
| `image-effects-chains` | 592 x 256 | Effects apply in chain order (the same effects in the other order give another image) and alpha effects compose with color effects. | 6.4, FR-DLS-051, FR-DLS-052 |

## Layers, masks and clips

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `composite-blend-modes` | 508 x 508 | Each of the 16 blend modes (separable and non-separable) gives its W3C formula over a two-dimensional gradient backdrop, with a source that has a luminance ramp, a semi-transparent edge and saturated colors. | 6.2, FR-DLS-042 |
| `composite-groups-isolation` | 392 x 392 | A non-isolated group lets its children blend with the backdrop, an isolated group does not; group opacity and group blend modes apply to the group result, not to each child. | 6.2, FR-DLS-040 |
| `composite-soft-mask-alpha` | 544 x 192 | An alpha soft mask multiplies the layer by the mask alpha, including partial alpha, and applies a transfer table (identity, inverting, posterizing) to the 8-bit mask value first. | 6.2, FR-DLS-042 |
| `composite-soft-mask-luminosity` | 544 x 368 | A luminosity soft mask takes the luminance of its sub-list composited on the backdrop color (black, white, gray, red), so uncovered areas follow the backdrop; with a transfer table. | 6.2, FR-DLS-042 |
| `composite-nested-opacity` | 548 x 160 | Layer opacity applies to the group result, multiplies through nested layers, and differs from per-shape alpha where shapes overlap. | 6.2, FR-DLS-040 |
| `composite-clip-path-antialias` | 672 x 276 | A path clip cuts by exact area coverage when antialiased and by pixel-center sampling when aliased (including centers exactly on an edge), for curves, an even-odd star, a tilted polygon and a sub-pixel sliver. | 6.1 |
| `composite-clip-glyphs-gradient` | 420 x 300 | A glyph clip intersects with the glyph outlines (fractional coverage at their edges), also under a rotation, so that a gradient (linear, radial, sweep) shows through the letters only. | 6.1, 6.5, FR-DLS-060 |
| `composite-clip-nested` | 620 x 164 | Nested clips intersect under different transforms and antialias flags, compose with layers inside and outside them, honour the even-odd rule on a ring, and an empty clip removes everything. | 6.1, 6.2 |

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

These scenes target section 6.2, FR-DLS-047 and RR-DLS-003: a rasterizer that gets the factors of an operator wrong, composites in linear light, or applies the layer opacity after the operator differs from the reference compositor in the region where the alphas vary.

## Effects

Each scene is a grid of cells on a white page, each cell with a light gray ground; a cell is a layer with one effect at one parameter (mostly an extreme one) over a circle and a translucent rectangle, so the expected result follows from the effect formula alone. Effect lengths are page-space points after the layer transform (FR-DLS-046).

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `effects-outer-shadow` | 780 x 156 | An outer shadow offsets, blurs, scales, skews and mirrors a copy of the layer alpha below the content, at extremes: zero blur, a blur larger than the shape, a distance beyond the shape, a rotated layer with rotate-with-shape, a negative scale. | 6.2, FR-DLS-043 |
| `effects-inner-shadow` | 780 x 156 | An inner shadow stays inside the content alpha: no blur, a symmetric blur, an offset larger than the shape, no offset and no blur, and a blur much larger than the shape. | 6.2, FR-DLS-043 |
| `effects-glow` | 780 x 156 | A glow grows the content alpha by its radius in the glow color: radius 0, 1, larger than the shape and larger than the page cell. | 6.2, FR-DLS-043, FR-DLS-044 |
| `effects-soft-edge` | 780 x 156 | A soft edge erodes and feathers the content alpha by its radius, up to a radius that removes the whole shape; radius 0 leaves the content unchanged. | 6.2, FR-DLS-043 |
| `effects-reflection` | 780 x 200 | A reflection mirrors, skews, offsets, blurs and fades a copy of the content along the fade direction: full opacity ramp, diagonal direction, inverted ramp, mirror at the top, large blur. | 6.2, FR-DLS-043 |
| `effects-blur` | 780 x 156 | A layer blur is Gaussian with sigma of half the radius, leaves radius 0 unchanged, and clips at the layer bounds unless grow is set, up to a radius larger than the shape. | 6.2, FR-DLS-043, FR-DLS-044 |
| `effects-fill-overlay` | 780 x 156 | A fill overlay blends its paint over the content within the content alpha with the given blend mode (Normal, Multiply, Difference, Screen, Hue), for solid, linear and radial paints with alpha. | 6.2, FR-DLS-042, FR-DLS-043 |
| `effects-stack` | 570 x 230 | A stack of all effect kinds composes in the fixed order of section 4.5 whatever the order in the list (the first two cells are the same stack in opposite listing order and must render identically); effects of one kind apply in list order. | 4.5, FR-DLS-041 |

## Glyph runs

Glyph scenes use the synthetic box face (`BoxGlyphFontFace`), whose glyphs are boxes with notches, so every outline edge is known and no font license applies. A run draws one glyph per glyph entry at its stored position; the shaping (clusters, order, vertical advance) is the input, not something the rasterizer decides.

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `glyph-ligature-clusters` | 420 x 260 | One glyph per glyph entry whatever its cluster: a three-character ligature, a base with a mark glyph, a combining sequence in one glyph, a surrogate pair in one glyph, with offsets applied. | FR-DLS-060, FR-DLS-062 |
| `glyph-rtl-run` | 420 x 240 | Glyphs of a right-to-left run (bidi levels 1, 2 and 125) are drawn in the stored visual order from the run origin, not reordered by cluster. | FR-DLS-065 |
| `glyph-vertical-mixed` | 260 x 340 | A vertical run advances downward on the center line of the em box; upright glyphs stay upright, `Rotated90` glyphs turn a quarter turn clockwise; per-glyph offsets apply. | FR-DLS-064 |
| `glyph-synthetic-bold-oblique` | 480 x 340 | Synthetic bold (fill plus a round-joined stroke of width bold x em) and oblique (a skew about the baseline origin, leaning right and left) give the same outlines at two sizes. | 6.3, FR-DLS-063 |
| `glyph-stroked` | 492 x 290 | Stroked glyph outlines follow the stroke rules (hairline, miter, round and bevel joins, the miter limit, a dash, a gradient stroke); a fill with a stroke draws the stroke over the fill. | 6.3, FR-DLS-026 |
| `glyph-gradient-fill` | 480 x 330 | A glyph run filled with a gradient (linear with reflect, radial, sweep, alpha with straight interpolation) or a pattern evaluates the paint in the user space of the command, not per glyph. | 6.5, FR-DLS-036 |
| `glyph-size-tiny` | 160 x 56 | Glyphs at 4 pt (sub-pixel boxes at fractional origins, dark on light and light on dark) keep the coverage of their outlines and do not snap to pixels or drop out. | 6.1 |
| `glyph-size-huge` | 520 x 440 | Glyphs at 400 pt keep every notch of their outlines exact, fill with a gradient and stroke without precision loss or tiling artifacts. | 6.1, 6.3 |

## Links and structure

Links and structure tags mark content; they never draw.

| Scene | Page (pt) | What it checks | Rule |
|---|---|---|---|
| `structure-links-and-attributes` | 120 x 60 | Link regions, a screen tip, a header scope, cell spans and a list numbering change no pixel, and a decoder reads the fields of minor version 2 of the binary form; class `integer-exact`. | 4.8, FR-DLS-086 |

## Adding a scene

Follow the steps of [tests/scenes/README.md](../../tests/scenes/README.md): write the scene, add its entry to `scenes.json`, and run `SceneLibraryTests` once with `POWERSHARP_UPDATE_SNAPSHOTS=1` so the file is rewritten in canonical form. Then:

1. Pick the category (the folder) by the area of the rule: `fill`, `stroke`, `paint`, `image`, `composite`, `effects`, `glyph` or `structure`. The file is `<category>/<name>.dl.txt` and the name starts with the category (`paint-sweep-...`).
2. Keep one rule per scene or one feature per cell of the page, so that a failure points at one thing, and keep the page small; list `dpis` explicitly only when a raster at 300 DPI would be too large.
3. Choose the tolerance class: `parity` unless every pixel is free of rounding differences, which only a scene of pixel-aligned axis-parallel shapes can claim (`integer-exact`).
4. Add a row to the table of its area on this page, in the form ``| `name` | W x H | what it checks | rule |``: the page size must be the manifest's, a scene of class `integer-exact` says so, and a scene with fewer resolutions names them (`DPIs 72, 96`). `SceneLibraryTests` fails when the catalog and the manifest disagree.
5. Generate its golden images with the tool of T25.13.01 and review the images like code; the parity runs of E26 and S36.07 and the exporter snapshots pick the scene up from the manifest without further changes.
