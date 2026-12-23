# 03. Display list and rendering contract

Status: Draft 0.1 · Area code: DLS · Epic: [E03](../backlog/E03-display-list.md) · Depends on: [01](01-architecture.md), [04](04-core-primitives.md)

## 1. Scope

The backend-neutral drawing representation produced by scene construction ([24](24-scene-construction.md)) and consumed by every backend: managed rasterizer ([25](25-raster-backend.md)), Rust core ([26](26-native-core.md)), PDF ([27](27-pdf-export.md)), XPS ([28](28-xps-export.md)), SVG/EMF ([29](29-svg-emf-export.md)) and HTML ([30](30-web-exports.md)). Also: backend capabilities, raster islands, the binary encoding used across the native boundary, and the pixel semantics both rasterizers must share.

Out of scope: how model objects become commands (that is [24](24-scene-construction.md)), and font parsing ([12](12-fonts-text-layout.md)).

## 2. Normative references

- ISO 32000-2:2020 §8.5 (path construction and painting), §8.7 (patterns and shadings), §11 (transparency model).
- W3C Compositing and Blending Level 1 (separable and non-separable blend modes, Porter-Duff compositing operators and the general compositing formula).
- SVG 1.1 Second Edition §11.3 (fill rules), §11.4 (stroke properties).
- Porter, Duff: "Compositing Digital Images" (1984), the compositing operators.
- OpenType 1.9.1, `COLR` table version 1 (`PaintSweepGradient` and `PaintComposite`), which defines the colour-glyph paints that sweep gradients and composite operators exist for.

## 3. Coordinate system and numeric types

- Page space is measured in points (1/72 inch), origin at the top-left corner of the page, x to the right, y downward.
- Coordinates and lengths are `float` (32-bit). Scene construction converts EMU to points with `pt = emu / 12700.0` computed in `double` and rounded to `float` once (`ToPagePoints`, [04](04-core-primitives.md) FR-CORE-025).
- Transforms are `System.Numerics.Matrix3x2` (row-vector convention, `p' = p × M`); the shared helpers are `Affine` in [04](04-core-primitives.md).
- Colors are `ColorF` from `PowerSharp.Primitives` ([04](04-core-primitives.md)): four `float` components (R, G, B in non-linear sRGB encoding, A straight/unpremultiplied), each in [0, 1].
- Sizes and rectangles are the `SizeF` and `RectangleF` types of [04](04-core-primitives.md); command payloads store points as `System.Numerics.Vector2`. The display list defines no colour or geometry value types of its own except `PremultipliedColorF` and the integer pixel size `Size2I`.
- Angles in the display list are radians (`float`).
- Transcendental functions in geometry and paint evaluation come from `DeterministicMath` ([04](04-core-primitives.md)), never `System.Math` or `MathF`, so results are bit-identical on every platform (FR-DLS-103).

## 4. Structure

```csharp
public sealed class DisplayList            // immutable once built
{
    public SizeF PageSize { get; }          // points
    public ColorF? Background { get; }      // null = transparent
    public PageInfo Info { get; }           // kind (Slide, NotesPage, HandoutPage, ShapeThumbnail), index, label, language
    public ReadOnlySpan<Command> Commands { get; }
    public DisplayListResources Resources { get; } // paths, paints, strokes, images, glyph runs, sub-lists, links, tags
}
```

Builders (`DisplayListBuilder`) intern resources: identical paths, paints and images get the same resource ID, which backends use for reuse (PDF XObjects, SVG `<use>`, glyph caches).

### 4.1 Commands

Scoped commands MUST be balanced; the builder enforces it.

| Command | Fields | Meaning |
|---|---|---|
| `PushTransform` | `Matrix3x2` | Pre-multiply the current transform |
| `PopTransform` | — | |
| `PushClip` | path ID, fill rule, antialias flag | Intersect clip with path |
| `PushClipGlyphs` | glyph-run ID | Intersect clip with glyph outlines (text with picture or gradient fill) |
| `PopClip` | — | |
| `PushLayer` | `LayerParams` (section 4.5) | Start an offscreen group composited on pop |
| `PopLayer` | — | |
| `FillPath` | path ID, paint ID, fill rule | Fill |
| `StrokePath` | path ID, stroke ID, paint ID | Stroke with center alignment (section 6.3) |
| `DrawImage` | image ID, `Matrix3x2` mapping the unit square to the destination, source rect (normalized), interpolation, opacity | Draw a raster or vector image resource |
| `DrawGlyphRun` | glyph-run ID, fill paint ID or none, stroke ID + paint ID or none | Draw text |
| `DrawList` | sub-list ID, `Matrix3x2` | Draw a reusable sub-list (master content, pattern tiles, metafile content) |
| `BeginTag` / `EndTag` | `StructureTag` | Logical structure for PDF/UA and HTML |
| `BeginArtifact` / `EndArtifact` | artifact kind (background, pagination, layout) | Content that is not part of the logical structure |
| `Link` | region path ID, `LinkTarget` | Clickable region; draws nothing |

### 4.2 Paths

- Verbs: `MoveTo`, `LineTo`, `QuadTo`, `CubicTo`, `Close`. Arcs are converted to cubic Béziers by the producer with at most 90° per segment (maximum radial error 0.03% of the radius).
- Fill rules: `NonZero`, `EvenOdd`.
- Each path caches its bounds. Paths are immutable.
- `PathGeometry` utilities in `PowerSharp.Graphics`: transform, bounds, flatten (tolerance in points), stroke-to-outline, dash, boolean union of outlines (needed for compound lines and glow), point-in-path. These are shared by every backend that needs them so results match.

### 4.3 Paints

| Paint | Fields | Notes |
|---|---|---|
| `SolidPaint` | `ColorF` | |
| `LinearGradientPaint` | start, end, stops, extend (pad/repeat/reflect), interpolation space, transform | OOXML `lin` gradients after scene resolves `ang`/`scaled` |
| `RadialGradientPaint` | focal center, focal radius, center, radius, stops, extend, transform | OOXML `path="circle"` |
| `SweepGradientPaint` | center, start angle, end angle, stops, extend (pad/repeat/reflect), interpolation space, transform | `COLR` v1 `PaintSweepGradient` and its variable form ([12](12-fonts-text-layout.md)). Angles are radians measured from the positive x axis toward the positive y axis of the paint space (clockwise on the y-down page); scene construction converts the counter-clockwise, y-up `COLR` convention |
| `RectGradientPaint` | focus rectangle, bounds, stops | OOXML `path="rect"`: color is a function of the max-norm distance from the focus rectangle to the bounds |
| `ShapeGradientPaint` | boundary path ID, focus rectangle, stops | OOXML `path="shape"`: color is a function of normalized distance from the focus region to the shape boundary |
| `PatternPaint` | tile sub-list ID or tile image ID, tile rect, transform | OOXML `pattFill` (the 54 `ST_PresetPatternVal` presets rendered from hatch definitions in [10](10-fill-line-effects-3d.md)) and EMF hatch brushes |
| `ImagePaint` | image ID, tile mode (none/tile/flip X/flip Y/flip XY), alignment, scale, transform | OOXML `blipFill` with `tile` |

Stops are `(float offset in [0,1], ColorF color)`, sorted, at least one. Interpolation space defaults to `Srgb` (gamma-encoded, which is how PowerPoint blends most stops; the scene builder adds stops for the ramps that it blends in light, [24](24-scene-construction.md) FR-SCN-094); `LinearSrgb` exists for SVG/metafile sources that require it.

### 4.4 Strokes

`StrokeStyle`: width (points, > 0; hairline is 0 and means one device pixel), cap (`Flat`, `Square`, `Round`), join (`Miter`, `Round`, `Bevel`), miter limit (ratio, default 10), dash array (absolute points, even count, all > 0) and dash offset, `CapsOnDashes` (true: apply caps to every dash, PowerPoint behaviour).

Scene construction resolves everything OOXML-specific before emitting a stroke: dash patterns relative to line width, compound lines (`dbl`, `thickThin`, `thinThick`, `tri`) expanded into fills of offset outlines, inset alignment (`algn="in"`) turned into a double-width stroke clipped to the path, arrowheads into separate fill/stroke paths.

### 4.5 Layers and effects

```csharp
public readonly record struct LayerParams(
    float Opacity,                 // [0,1]
    BlendMode Blend,               // Normal, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn,
                                   // HardLight, SoftLight, Difference, Exclusion, Hue, Saturation, Color, Luminosity
    CompositeOperator Composite,   // SourceOver (default), Clear, Copy, Destination, DestinationOver, SourceIn,
                                   // DestinationIn, SourceOut, DestinationOut, SourceAtop, DestinationAtop, Xor, PlusLighter
    bool Isolated,
    int? ClipPathId,
    SoftMask? Mask,                // alpha or luminosity mask from a sub-list
    EffectStack? Effects,          // ordered image-space effects (below)
    RectangleF? Bounds);           // conservative bounds hint in page space
```

Effect primitives (all lengths in points, measured in page space after the layer's transform):

| Effect | Fields |
|---|---|
| `OuterShadow` | color, blur radius, distance, direction, scale X/Y, skew X/Y, alignment, rotate-with-shape |
| `InnerShadow` | color, blur radius, distance, direction |
| `Glow` | color, radius |
| `SoftEdge` | radius |
| `Reflection` | blur radius, start/end opacity, start/end position, distance, direction, fade direction, scale X/Y, skew X/Y, alignment, rotate-with-shape |
| `Blur` | radius, grow bounds |
| `FillOverlay` | paint ID, blend mode |

Composition order for an `EffectStack` applied to the layer content C (the default; where [10](10-fill-line-effects-3d.md) §6.12 refines it from the E10 calibration renders, chapter 10 governs and this section is updated to match, RR-FMT-032):

1. `SoftEdge`: erode C's alpha by the radius and feather it.
2. `Blur`: Gaussian blur of the result (σ = radius / 2; PowerPoint has a third of its radius, so producers pass two thirds of that).
3. `InnerShadow`: composited inside the content's alpha.
4. `FillOverlay`: blended over the content within its alpha.
5. Output = Reflection (bottom) → OuterShadow → Glow → content (top), each computed from the content after steps 1 to 4. In PowerPoint the glow casts a shadow and both are reflected; the scene builder nests layers for that ([10 §6.12](10-fill-line-effects-3d.md)).

Blur kernels are Gaussian with σ = radius / 2 evaluated to 3σ. Backends that approximate with box blurs (three passes) MUST stay within the parity tolerance in section 7.

### 4.6 Images

`ImageResource`: source (`BlobId`, format, intrinsic pixel size, DPI, color space, optional ICC profile), crop rectangle, ordered image-effect chain ([10](10-fill-line-effects-3d.md) image effects such as duotone, grayscale, bi-level, recolor, brightness/contrast, alpha modulation; the paint of a fill overlay is laid out in the pixels of the whole picture, before the crop), and a vector flag (EMF/WMF/SVG sources, which carry a sub-list instead of pixels).

Backends obtain pixels through `IImageMaterializer.Materialize(ImageResource, targetPixelSize)`, which decodes, crops, applies effects and caches. A backend MAY pass the encoded source through unchanged (PDF DCT, SVG/HTML data URIs) only when `ImageResource.IsPassThroughEligible` is true: no effects, no crop, supported codec, no color-profile conversion needed.

### 4.7 Glyph runs

`GlyphRun`: font face reference (`IFontFaceRef`: identity, outlines via `GetOutline(glyphId)`, metrics, font program for embedding), em size in points, glyph IDs, per-glyph advance and offset (points), baseline origin, orientation (horizontal or vertical-rotated), bidi level, synthetic bold (stroke width) and oblique (skew angle) flags, language tag, and the source text with a cluster map (glyph index ↔ UTF-16 range).

Backends that embed fonts (PDF, XPS, SVG with font embedding) use the font program and cluster map (ToUnicode, ActualText). Rasterizers use outlines from a shared glyph-outline cache in `PowerSharp.Text`. Decorations (underline, strikethrough, highlight) are separate paths emitted by scene construction, never implicit in the glyph run.

### 4.8 Links and structure

`LinkTarget`: `Uri`, `Page(index)`, `NamedAction` (NextPage, PreviousPage, FirstPage, LastPage, EndShow), `Email(address, subject)`. `StructureTag` roles: Document, Part, Sect, H1–H6, P, Span, L, LI, Lbl, LBody, Table, TR, TH, TD, Figure, Caption, Formula, Note, Link, Annot; attributes: alternate text, actual text, language, title, bounding box, the scope of a header cell (row, column or both), the row and column spans of a cell, the numbering of a list, an optional reading-order index (FR-DLS-104), and associated content (zero or more payloads of media type and bytes, for example the MathML of a `Formula`, which PDF 2.0 writes as an associated file and HTML inlines; FR-DLS-101).

## 5. Backends

```csharp
public interface IDisplayListBackend
{
    BackendCapabilities Capabilities { get; }
    void BeginDocument(DocumentInfo info);
    void RenderPage(DisplayList page, CancellationToken ct);
    void EndDocument();
}

[Flags] public enum BackendCapabilities
{
    None = 0, BlendModes = 1, SoftMasks = 2, Effects = 4, RectGradients = 8, ShapeGradients = 16,
    PatternPaint = 32, ImageTiling = 64, TextAsGlyphs = 128, Links = 256, StructureTags = 512, Isolation = 1024,
    SweepGradients = 2048, CompositeOperators = 4096,
}
```

### 5.1 Raster islands

When a backend lacks a capability a layer needs (for example `Effects` in PDF, or `ShapeGradients` in XPS), it asks `IRasterIslandRenderer` to rasterize just that layer's subtree at the backend's chosen resolution (default 300 DPI in page space, capped by limits in [05](05-diagnostics-limits-resources.md)) and draws the result as an image with an alpha channel. Islands keep surrounding content vector. The managed rasterizer implements `IRasterIslandRenderer`; the native core may replace it.

### 5.2 Fallback rules per capability

| Missing capability | Fallback |
|---|---|
| `Effects` | Raster island for the layer |
| `ShapeGradients`, `RectGradients`, `SweepGradients` | Raster island for the fill only (clipped to the path), outline stays vector |
| `BlendModes` | Raster island for the layer and its backdrop region |
| `CompositeOperators` | Raster island for the nearest isolated ancestor group (for a `COLR` v1 glyph, the colour glyph's own group), or for the layer and its backdrop region when there is no isolated ancestor |
| `SoftMasks` | Raster island |
| `PatternPaint` | Pattern expanded into clipped tile drawing |
| `TextAsGlyphs` | Glyph outlines as filled paths |
| `StructureTags`, `Links` | Ignored |

## 6. Raster semantics (shared by managed and native rasterizers)

### 6.1 Coverage and sampling

- Antialiased coverage is the exact area of the pixel square covered by the shape (analytic coverage), accumulated with at least 8 fractional bits; non-antialiased clip uses pixel-center sampling.
- Pixel (i, j) covers the device square [i, i+1) × [j, j+1).
- Device transform = page transform × scale (DPI / 72) and optional user transform.

### 6.2 Compositing

- Surfaces are premultiplied RGBA, 8 bits per channel at rest, at least 16 bits per channel inside filters.
- Compositing happens in the gamma-encoded sRGB space (matching PowerPoint and PDF viewers). Linear-light compositing is not used.
- Default operator is source-over; a layer with another `CompositeOperator` follows FR-DLS-047. Blend modes follow W3C Compositing Level 1 formulas.
- Layer opacity multiplies the layer's result on `PopLayer`.

### 6.3 Strokes

- Stroke outline = Minkowski-style offset of the centerline by width/2 with the given joins and caps; miter joins fall back to bevel past the miter limit.
- Dashes are measured along the flattened centerline starting at the dash offset; each dash gets caps when `CapsOnDashes`.
- Hairlines (width 0) render one device pixel wide regardless of transform.

### 6.4 Images

- Interpolation: `Nearest`, `Bilinear` (default), `Bicubic` (Catmull-Rom), `HighQuality` (bicubic with mip-mapped pre-filtering when downscaling more than 2×).
- Image edges are antialiased by the destination parallelogram's coverage.

### 6.5 Gradients

- Linear and radial gradients follow ISO 32000-2 §8.7.4.5 axial/radial shading semantics with the given extend mode.
- `RectGradientPaint`: t = max(|dx| / hx, |dy| / hy) normalized between focus rectangle and bounds (max-norm distance).
- `ShapeGradientPaint`: t = d_focus / (d_focus + d_boundary), where d_focus is the distance from the point to the focus region and d_boundary the distance to the shape boundary. Implementations may approximate with a distance field at device resolution.

## 7. Parity between rasterizers

The managed and native rasterizers MUST agree on the parity corpus ([36](36-testing-conformance.md)):

- On every page, at least 99.9% of pixels differ by at most 2/255 per channel, and no pixel differs by more than 16/255.
- SSIM between the two outputs ≥ 0.995 per page.

## 8. Binary encoding

Used to hand display lists to the Rust core and for caches.

- Little-endian. Header: magic `PSDL`, major and minor version (`u16` each), flags, section offsets.
- Sections: strings (UTF-8), paths (verb bytes + `f32` point pairs), paints, strokes, images (handles; pixel buffers are supplied by the managed side on request through a callback table), glyph runs (converted to outline-path references plus per-glyph transforms; the native side never parses fonts), commands (opcode `u8` + payload).
- A reader MUST reject a different major version and ignore unknown trailing fields of a known minor version.
- The managed encoder and the native decoder are tested with the same golden byte files.

## 9. Debug serialization

`DisplayListTextWriter` produces a stable, human-readable text form (invariant culture, floats with `R` format rounded to 1/4096 point) used for snapshot tests of scene construction. Two structurally equal display lists MUST serialize identically.

## 10. Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-DLS-001 | `PowerSharp.Graphics` MUST define the types in section 4 as immutable public types. | P0 | M2 | A |
| FR-DLS-010 | The builder MUST reject unbalanced scoped commands and resource IDs that do not exist. | P0 | M2 | U |
| FR-DLS-011 | The builder MUST intern structurally equal paths, paints, strokes and images. | P1 | M2 | U |
| FR-DLS-020 | Paths MUST support the verbs and fill rules in section 4.2; arcs MUST be converted within the stated error. | P0 | M2 | U |
| FR-DLS-021 | `PathGeometry` MUST provide transform, bounds, flatten, stroke-to-outline, dash and hit test; boolean union is FR-DLS-100. | P0 | M2 | U |
| FR-DLS-030 | All paints in section 4.3 MUST be representable, including `RectGradientPaint` and `ShapeGradientPaint`. | P0 | M2 | U |
| FR-DLS-040 | Layers MUST support opacity, all 16 blend modes, isolation, clip, soft masks and effect stacks. | P0 | M2 | U |
| FR-DLS-041 | Effect stacks MUST compose in the order of section 4.5 unless chapter 10 specifies otherwise. | P0 | M2 | V |
| FR-DLS-050 | Image resources MUST carry crop and effect chains and expose pass-through eligibility. | P0 | M2 | U |
| FR-DLS-060 | Glyph runs MUST carry the cluster map and source text. | P0 | M2 | U |
| FR-DLS-070 | Backends MUST declare capabilities and apply the fallbacks in section 5.2. | P0 | M3 | U |
| FR-DLS-071 | Raster islands MUST be confined to the bounds of the layer that needs them. | P0 | M3 | V |
| RR-DLS-001 | Rasterizers MUST implement section 6 semantics. | P0 | M2 | V |
| RR-DLS-002 | Rasterizers MUST meet the parity tolerance in section 7. | P0 | M7 | V |
| RR-DLS-003 | Rasterizers MUST evaluate sweep gradients at each sample point (the angle of the sample about the center) and apply composite operators to premultiplied colours exactly as the W3C formulas define, within the parity tolerance of section 7. | P1 | M3 | V |
| FR-DLS-080 | The binary encoding MUST follow section 8 and be versioned. | P0 | M3 | U |
| FR-DLS-090 | The debug serializer MUST be stable across runs and platforms. | P0 | M2 | U |
| NFR-DLS-001 | Building a display list for a typical slide (40 shapes, 2 images, 500 glyphs) MUST allocate under 512 KB and take under 2 ms after warm-up. | P1 | M2 | B |
| TR-DLS-001 | Golden binary files MUST be shared by the managed encoder tests and the native decoder tests. | P0 | M3 | U |

### 10.1 Detailed requirements

Added with the E03 backlog so each task cites a precise rule. They refine the rows above and do not change their meaning. Diagnostics of this chapter use codes `PS0301`–`PS0399`.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-DLS-002 | `ColorF` MUST store straight (unpremultiplied) non-linear sRGB components and alpha as `float` in [0, 1], reject NaN and infinities at construction, and provide `FromRgba8`, `ToRgba8` (rounding with the tie rule of FR-CORE-198 in chapter 04, so the display list and every 8-bit backend quantize alike; this replaced an earlier "round half to even") and premultiplication helpers. | P0 | M2 | U |
| IR-DLS-003 | Resource references MUST be typed `readonly record struct` IDs (`PathId`, `PaintId`, `StrokeId`, `ImageId`, `GlyphRunId`, `SubListId`, `LinkId`, `TagId`) indexing into `DisplayListResources`, so one kind cannot be passed where another is expected. | P0 | M2 | A |
| IR-DLS-004 | `Command` MUST be an unmanaged struct (opcode plus payload indices into side tables) so a display list's command array holds no object references and enumerates without allocation. | P1 | M2 | B |
| IR-DLS-005 | `PageInfo` MUST carry page kind (`Slide`, `NotesPage`, `HandoutPage`, `ShapeThumbnail`, `Other`), zero-based page index, label, BCP 47 language tag and the source element ref used by vision marks ([38](38-ai-agent-interface.md) section 8). | P0 | M2 | U |
| IR-DLS-006 | Display lists and their resources MUST be immutable after `Build()` and safe to read concurrently from multiple threads. | P0 | M2 | U |
| IR-DLS-007 | Conversion from EMU to page points MUST go through one helper that computes `emu / 12700.0` in `double` and rounds to `float` once. | P0 | M2 | U |
| IR-DLS-008 | Display-list public types MUST use `System.Numerics.Vector2` for points and PowerSharp-defined float size and rectangle value types, and MUST NOT expose `System.Drawing` types (API12). | P0 | M2 | A |
| FR-DLS-012 | `DisplayListBuilder` MUST keep a scope stack for transforms, clips, layers, tags and artifacts, MUST reject a pop that does not match the innermost open scope, and `Build()` MUST fail while any scope is open. `CloseScopesTo(depth)` MUST close the innermost scopes until `depth` are open, so that a caller can repair the builder after drawing code failed. | P0 | M2 | U |
| FR-DLS-013 | The builder MUST reject non-finite coordinates, matrices and colors, negative stroke widths, dash arrays with an odd count or a non-positive entry, opacity outside [0, 1] and empty gradient stop lists, with an `ArgumentException` naming the field. | P0 | M2 | U |
| FR-DLS-014 | Interning MUST compare resources structurally with exact float bit equality and no tolerance, so interning can never change output. | P1 | M2 | U |
| FR-DLS-015 | Sub-lists MUST be built with nested builders that share the parent's resource tables, MUST be acyclic, and `DrawList` nesting depth MUST be limited (default 32). | P0 | M2 | U |
| FR-DLS-016 | The builder MUST compute conservative page-space bounds for every drawing command and every scope, available to backends for culling and raster-island sizing. | P1 | M2 | U |
| FR-DLS-017 | Builder size limits (commands, path points, resources, sub-list depth) MUST come from the resource limits of [05](05-diagnostics-limits-resources.md) and fail with `ResourceLimitExceededException` naming the limit. A builder MAY have a `CommandBudget`: it MUST keep room for the closing commands of the open scopes, MUST drop the first command that does not fit and every later one without failing, MUST count them as dropped, and MUST set `IsCommandBudgetSpent`; sub-lists have no budget. | P0 | M2 | U |
| FR-DLS-018 | The builder MUST drop drawing commands that cannot change any pixel (empty paths, fills whose clip is empty, layers with opacity 0) while keeping `Link`, tag and artifact commands, and MUST count dropped commands. | P2 | M2 | U |
| FR-DLS-019 | The builder MUST record element annotations (`BeginElement(ref)`/`EndElement`, carrying the canonical element ref of [38](38-ai-agent-interface.md) section 4 as a string) that draw nothing, nest for groups, survive interning and sub-lists, and yield per-element page-space bounds for vision marks, hit testing and render diffs. | P0 | M2 | U |
| FR-DLS-022 | `PathBuilder` MUST implement `MoveTo`, `LineTo`, `QuadTo`, `CubicTo` and `Close`, start the next subpath at the closed subpath's start point after `Close`, and keep zero-length subpaths because stroking draws caps for them. | P0 | M2 | U |
| FR-DLS-023 | `ArcTo` (center, radii, rotation, start angle and sweep, plus the SVG endpoint form with large-arc and sweep flags) MUST produce cubic segments of at most 90° with maximum radial error 0.03% of the radius, treat a zero radius as a line, and clamp sweeps to ±360°. | P0 | M2 | U |
| FR-DLS-024 | Flattening MUST approximate quadratic and cubic segments by polylines within a tolerance given in the target space (default 0.1 device pixel), choose the subdivision count from the control-point deviation, and produce identical points on every platform. | P0 | M2 | U |
| FR-DLS-025 | Path bounds MUST be tight (from curve extrema, not control points); bounds of a transformed path MUST be computed from the transformed geometry. | P0 | M2 | U |
| FR-DLS-026 | Stroke-to-outline MUST produce a nonzero-fillable outline for width w with `Miter`, `Round` and `Bevel` joins, fallback from miter to bevel when 1/sin(θ/2) exceeds the miter limit, `Flat`, `Square` and `Round` caps, closed subpaths joined at their start point, and curve offsets within the flattening tolerance. | P0 | M2 | U |
| FR-DLS-027 | Dashing MUST measure arc length along the flattened centerline from the dash offset (taken modulo the pattern length, negative offsets allowed), split at dash boundaries, keep joins inside a dash, restart the pattern for each subpath, and cap every dash when `CapsOnDashes` is true. | P0 | M2 | U |
| FR-DLS-028 | Hairline strokes (width 0) MUST stay hairlines and never be converted to outlines by the shared stroker; backends render them one device pixel wide. | P0 | M2 | U |
| FR-DLS-029 | Hit testing MUST answer point-in-fill for both fill rules and point-on-stroke within a tolerance, for vision marks, link regions and lint. | P1 | M2 | U |
| FR-DLS-031 | Gradient stops MUST be normalized at build time: offsets clamped to [0, 1], stable-sorted by offset with input order kept for equal offsets (hard stops), and a single stop treated as a solid color. | P0 | M2 | U |
| FR-DLS-032 | Gradients MUST record interpolation space (`Srgb` default, `LinearSrgb`), alpha interpolation (`Premultiplied` default, `Straight`) and extend mode (`Pad`, `Repeat`, `Reflect`). | P0 | M2 | U |
| FR-DLS-033 | `PowerSharp.Graphics` MUST provide a reference evaluator that returns the color of every paint kind at a page-space point; the managed rasterizer, raster islands and tests MUST use it as ground truth. | P0 | M2 | U |
| FR-DLS-034 | Linear and radial evaluators MUST follow the axial and radial shading geometry of ISO 32000-2 §8.7.4.5, including focal points on or outside the end circle, with the paint's extend mode. | P0 | M2 | U |
| FR-DLS-035 | `RectGradientPaint` and `ShapeGradientPaint` evaluators MUST implement the t formulas of section 6.5 with t clamped to [0, 1] and t = 0 inside the focus region; a distance-field approximation of the shape gradient MUST stay within 0.5 device pixel of the exact distance. | P0 | M2 | U |
| FR-DLS-036 | `PatternPaint` MUST support tile sub-lists and tile images with a tile rectangle and transform, and `ImagePaint` MUST support tile modes none, tile, flip X, flip Y and flip XY with alignment and scale. | P0 | M2 | U |
| FR-DLS-037 | A command whose paint transform is not invertible MUST draw nothing, and the builder MUST drop it and report diagnostic `PS0304`. | P1 | M2 | U |
| FR-DLS-038 | `SweepGradientPaint` MUST define a center, start and end angles in radians (measured from the positive x axis toward the positive y axis of the paint space), stops, extend (pad, repeat, reflect), interpolation space and a transform; the gradient parameter at a point, angle wrap-around and the equal-angle case MUST follow `PaintSweepGradient` in OpenType 1.9.1 (`COLR` table), with scene construction converting its counter-clockwise, y-up angles. | P1 | M3 | U |
| FR-DLS-042 | `BlendMode` MUST define the 16 modes of W3C Compositing and Blending Level 1, and `SoftMask` MUST support alpha and luminosity masks from a sub-list with a backdrop color (luminosity masks) and an optional transfer function. | P0 | M2 | U |
| FR-DLS-043 | `EffectStack` MUST hold an ordered list of the effect primitives of section 4.5 with validated fields: non-negative radii and distances, opacities and positions in [0, 1], finite angles in radians, non-zero scale factors. | P0 | M2 | U |
| FR-DLS-044 | Each effect MUST report its output bounds (outer shadow and reflection: transformed content bounds offset by distance and grown by 3σ of the blur; glow: content bounds grown by the radius, which is the reach of the formula of [25 §6.7](25-raster-backend.md); blur: grown by 3σ when it grows bounds; soft edge, inner shadow and fill overlay: content bounds), and a layer's effect bounds MUST be the union of the content bounds and every effect's output bounds. | P0 | M2 | U |
| FR-DLS-045 | A layer with opacity 1, `Normal` blend, no mask, no clip and no effects MUST be reported as pass-through so backends MAY flatten it. | P1 | M2 | U |
| FR-DLS-046 | Effect lengths MUST be page-space points after the layer transform; builder helpers MUST convert shape-space lengths with the geometric mean of the transform's axis scale factors. | P0 | M2 | U |
| FR-DLS-047 | `LayerParams.Composite` MUST select a `CompositeOperator` from W3C Compositing and Blending Level 1 (`Clear`, `Copy`, `Destination`, `SourceOver`, `DestinationOver`, `SourceIn`, `DestinationIn`, `SourceOut`, `DestinationOut`, `SourceAtop`, `DestinationAtop`, `Xor`, `PlusLighter`), default `SourceOver`; the layer result MUST be blended with `Blend` and then composited with the operator using the W3C general compositing formula on premultiplied colours. | P1 | M3 | U |
| FR-DLS-048 | Producers of `COLR` v1 colour glyphs MUST express each composite mode as one (`BlendMode`, `CompositeOperator`) pair (Porter-Duff modes as `Normal` plus the operator, blend modes as the mode plus `SourceOver`) inside one isolated layer per colour glyph, so composites never read the page backdrop. | P1 | M3 | U |
| FR-DLS-051 | `ImageResource` MUST carry `BlobId`, format, intrinsic pixel size, DPI, color space, optional ICC profile, a normalized crop rectangle that may extend beyond [0, 1] (transparent padding), the image-effect chain, and for vector sources the sub-list with its intrinsic size. | P0 | M2 | U |
| FR-DLS-052 | Image-effect descriptors MUST cover the DrawingML blip effects (ECMA-376-1:2016, children of element `a:blip`): `alphaBiLevel`, `alphaCeiling`, `alphaFloor`, `alphaInv`, `alphaMod`, `alphaModFix`, `alphaRepl`, `biLevel`, `blur`, `clrChange`, `clrRepl`, `duotone`, `fillOverlay`, `grayscl`, `hsl`, `lum` and `tint`, each with validated parameters; pixel algorithms are specified in [14](14-pictures-imaging.md). | P0 | M2 | U |
| FR-DLS-053 | `IImageMaterializer.Materialize(ImageResource, targetPixelSize)` MUST return decoded, cropped and effect-processed premultiplied RGBA pixels, MUST cache results keyed by resource identity and target-size bucket (powers of two), and MUST be thread-safe. | P0 | M2 | U |
| FR-DLS-054 | `IsPassThroughEligible` MUST be true only when the image has no effects, a full-image crop, a codec in the backend's pass-through set, no ICC conversion requirement, and a raster (not vector) source. | P0 | M2 | U |
| FR-DLS-055 | `DrawImage` MUST carry interpolation (`Nearest`, `Bilinear`, `Bicubic`, `HighQuality`) and opacity, and its matrix MUST map the unit square to the destination parallelogram. | P0 | M2 | U |
| FR-DLS-061 | `IFontFaceRef` MUST expose a stable identity (family, style, content hash), units per em, `GetOutline(glyphId)` as a path in em units, horizontal and vertical metrics, and the font program bytes and format for embedding. | P0 | M2 | U |
| FR-DLS-062 | The cluster map MUST map every glyph to a UTF-16 range of the source text and support many-to-one (ligature) and one-to-many (decomposed) clusters; ranges MUST be monotonic in logical order within a run. | P0 | M2 | U |
| FR-DLS-063 | Synthetic bold MUST be expressed as an outline stroke width in em units and synthetic oblique as a skew angle about the baseline origin, so every backend applies them identically. | P0 | M2 | U |
| FR-DLS-064 | Glyph runs MUST support vertical orientation with per-glyph upright or rotated-90° flags and vertical advances and offsets, as produced by [12](12-fonts-text-layout.md) for vertical East Asian text. | P1 | M2 | U |
| FR-DLS-065 | Glyph runs MUST carry the bidi level and a BCP 47 language tag; text decorations MUST NOT be implicit in glyph runs. | P0 | M2 | U |
| FR-DLS-072 | Backends MUST receive pages in order between `BeginDocument` and `EndDocument`, MUST honour cancellation between commands, and MUST NOT retain a display list after `RenderPage` returns unless they document a cache. | P0 | M2 | U |
| FR-DLS-073 | A shared `FallbackPlanner` MUST rewrite a display list for a backend's capability set, return the input unchanged when every capability is present, and replace unsupported constructs per section 5.2, so that backends do not implement fallbacks themselves. | P0 | M2 | U |
| FR-DLS-074 | `IRasterIslandRenderer` MUST render a layer subtree to premultiplied RGBA at a requested resolution and clip, and return the pixels with their page-space placement rectangle aligned to the island's pixel grid. | P0 | M2 | U |
| FR-DLS-075 | Island resolution MUST default to 300 DPI, be configurable per backend, and be reduced so the island's pixel count stays within the pixel-buffer limit of [05](05-diagnostics-limits-resources.md), warning `PS0301` when reduced. | P0 | M2 | U |
| FR-DLS-076 | Island bounds MUST be the layer's effect bounds intersected with the active clip and the page, expanded to whole island pixels; blend-mode fallbacks MUST include the backdrop under the layer and render that backdrop into the island. | P0 | M2 | V |
| FR-DLS-077 | The planner MUST report each applied fallback (capability, page index, command index, island pixel size) as info diagnostic `PS0302` and as a `Meter("PowerSharp")` counter. | P1 | M2 | U |
| FR-DLS-078 | A recording backend and a null backend MUST exist for tests, capturing calls, capability negotiation and planner output. | P1 | M2 | U |
| FR-DLS-079 | Backends without `SweepGradients` MUST receive sweep-gradient fills as raster islands clipped to the path, and backends without `CompositeOperators` MUST receive each layer whose operator is not `SourceOver` as a raster island covering its nearest isolated ancestor group (the layer and its backdrop region when there is none). | P1 | M3 | V |
| FR-DLS-081 | The binary format MUST be documented byte by byte in `docs/formats/psdl.md` (header, section table, every section layout and every opcode payload) and versioned with the encoder. | P0 | M3 | M |
| FR-DLS-082 | The binary header MUST be magic `PSDL`, major `u16`, minor `u16`, flags `u32` and section count `u32`, followed by a section table of (kind `u32`, flags `u32`, offset `u64`, length `u64`) entries with 8-byte-aligned offsets. | P0 | M3 | U |
| FR-DLS-083 | Encoding MUST be deterministic (equal display lists give equal bytes), and decoders MUST validate every offset, length, count and resource index before use and reject malformed input without reading out of bounds. | P0 | M3 | F |
| FR-DLS-084 | Glyph runs MUST be encoded as outline-path references plus per-glyph transforms, and images as handles that the native side resolves through a callback table supplied by the managed side. | P0 | M3 | U |
| FR-DLS-085 | A managed decoder MUST round-trip encoder output to a structurally equal display list (identical debug text). | P0 | M3 | U |
| FR-DLS-086 | Each section kind MUST carry a required or optional flag; decoders of the same major version MUST skip unknown optional sections and reject unknown required ones. | P0 | M3 | U |
| FR-DLS-087 | The binary encoding and the debug text format MUST represent `SweepGradientPaint` and `LayerParams.Composite`, and the managed decoder MUST round-trip both. | P1 | M3 | U |
| FR-DLS-091 | `DisplayListTextWriter` MUST write one line per command with indentation per open scope, define resources on first use with stable local names (`path1`, `paint1`, `img1`), round floats to 1/4096 point with invariant formatting, and never print hash codes, addresses or file paths. | P0 | M2 | U |
| FR-DLS-092 | `DisplayListTextReader` MUST parse the text form back into a structurally equal display list so conformance scenes and tests can be written by hand. | P1 | M2 | U |
| FR-DLS-093 | Snapshot helpers MUST compare a display list's text form with a committed `.dl.txt` file, print a unified diff of the first differences on mismatch, and rewrite snapshots only when `POWERSHARP_UPDATE_SNAPSHOTS=1` is set. | P0 | M2 | U |
| FR-DLS-094 | A structural comparer MUST report the first differing command with its scope path and the differing field. | P2 | M2 | U |
| FR-DLS-095 | `DisplayList` MUST expose a stable 128-bit content hash computed over the same canonical traversal as the debug text (resource order by first use, rounded floats, element annotations included), so render caches and render diffs can detect unchanged pages. | P1 | M2 | U |
| FR-DLS-100 | `PathGeometry` SHOULD provide a boolean union of outlines with a nonzero result for compound lines and glow: each input path is filled with the nonzero rule on its own and the filled areas are united, so paths of opposite direction do not cancel. The result is canonical (outer contours of positive signed area in y-up terms, holes negative, each contour starting at its smallest vertex, contours sorted, winding 1 inside) and its coordinates lie on a power-of-two grid no coarser than tolerance/16. Until it exists, producers MUST fill overlapping outlines with the nonzero rule in one `FillPath`, which gives the same coverage for opaque paints. | P2 | M4 | U |
| FR-DLS-101 | `StructureTag` MUST carry optional associated content items (media type and bytes, within the limits of [05](05-diagnostics-limits-resources.md)); scene construction MUST attach the MathML of each equation to its `Formula` tag, PDF 2.0 export MUST write it as an associated file and HTML export MUST inline it, and backends without `StructureTags` MUST ignore it. | P1 | M3 | U |
| FR-DLS-102 | The builder MUST import an existing `DisplayList` as a sub-list (`ImportSubList`), copying its commands and resources into the parent's tables with remapped typed IDs and interned identical resources, so interpreted metafiles ([14](14-pictures-imaging.md)) and imported PDF pages ([31](31-import.md)) can be drawn with `DrawList`. | P1 | M2 | U |
| FR-DLS-103 | Geometry and paint evaluation in `PowerSharp.Graphics` MUST compute transcendental functions (sin, cos, tan, atan2, exp, log, pow) with `DeterministicMath` of [04](04-core-primitives.md) instead of `System.Math` or `MathF`, so flattening, arcs, gradients and effects are bit-identical across platforms. | P0 | M2 | U |
| FR-DLS-104 | `StructureTag` MUST support the roles `Link` and `Annot` (the PDF/UA link and annotation structure elements) and an optional reading-order index; exporters MUST order sibling structure elements by the index and fall back to drawing order when it is absent. | P1 | M3 | U |
| NFR-DLS-002 | Encoding or decoding the binary form of the typical slide of NFR-DLS-001 MUST each take under 0.5 ms after warm-up. | P2 | M3 | B |
| NFR-DLS-003 | Flattening, stroking and dashing MUST allocate no managed memory per call beyond their outputs when the caller supplies pooled buffers. | P1 | M2 | B |
| NFR-DLS-004 | Debug-text serialization of the typical slide of NFR-DLS-001 MUST take under 1 ms after warm-up. | P2 | M2 | B |
| TR-DLS-002 | A conformance-scene library MUST provide named display lists for fill rules, antialiased edges at subpixel offsets, strokes (every join, cap, miter limit, hairline), dashes (offsets, caps on dashes), every paint kind and extend mode, images (crop, interpolation, transforms), all 16 blend modes, isolation, soft masks, each effect, clips, nested layers and glyph runs, each with a committed debug-text snapshot. | P0 | M2 | V |
| TR-DLS-003 | Path algorithms MUST have property-based tests (random paths and transforms with fixed seeds) for bounds containment, flattening tolerance, stroke-outline distance and dash lengths. | P0 | M2 | U |
| TR-DLS-004 | The binary decoder MUST be fuzzed with the harness of [36](36-testing-conformance.md), seeded with the golden files. | P1 | M3 | F |
| TR-DLS-005 | Reference evaluators MUST be checked against analytic values at stop boundaries, extend regions and focus regions for each paint kind. | P0 | M2 | U |
| TR-DLS-006 | Golden binary files MUST be regenerated only by an explicit tool command, and CI MUST fail when encoder output differs from the committed files. | P0 | M3 | U |
| TR-DLS-007 | A precision test MUST measure coordinate error on a 56-inch page after eight nested transforms in `float` and settle open question 1. | P1 | M2 | U |
| TR-DLS-008 | The conformance scenes MUST include sweep gradients (each extend mode, full and partial angle ranges, a transformed paint) and every composite operator over a gradient backdrop inside an isolated group, checked against the reference evaluators. | P1 | M3 | V |

### 10.1 Limits

Registered in the chapter 05 limit registry; exceeding one throws `ResourceLimitExceededException` naming the limit (FR-DLS-017).

| Limit | Default |
|---|---|
| `MaxDisplayListCommands` | 1,000,000 |
| `MaxDisplayListPathPoints` | 10,000,000 |
| `MaxDisplayListResourcesPerKind` | 100,000 |
| `MaxSubListDepth` | 32 |

## 11. Open questions

1. ~~Whether to keep `float` everywhere or use `double` for path coordinates in very large pages (custom slide sizes up to 56 inches).~~ Decided in T03.03.08: keep `float`. The measured worst page-space error on a 56-inch page under eight nested transforms is 0.00147 pt (0.0123 device px at 600 DPI), within 1/64 px; `double` path coordinates remove under 10% of it, because the error comes from the float matrices and the final rounding. See [docs/rendering/determinism.md](../rendering/determinism.md) section 4.
2. Exact PowerPoint effect composition order. Measured by S10.10 and recorded in chapter 10 section 6.12; the study over all pairs is T10.10.06.
