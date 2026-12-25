# 25. Managed raster backend and image outputs

Status: Draft 0.1 · Area code: RAS · Epic: [E25](../backlog/E25-raster-backend.md) · Depends on: [01](01-architecture.md), [02](02-platform-build-packaging.md), [03](03-display-list.md), [05](05-diagnostics-limits-resources.md), [12](12-fonts-text-layout.md), [14](14-pictures-imaging.md), [24](24-scene-construction.md), [26](26-native-core.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- The managed rasterizer: the reference implementation of the raster semantics of [03](03-display-list.md) §6, implementing `IDisplayListBackend` and `IRasterIslandRenderer`, with every `BackendCapabilities` flag.
- Surfaces and pixel memory, path flattening, analytic coverage, fill rules, clip masks, glyph rendering from outlines, strokes (hairlines, thin strokes, dashes), paints (solid, linear, radial, rectangle, shape, pattern and image paints), image sampling (nearest, bilinear, bicubic, mip-mapped high quality), layers, the 16 blend modes, isolation, soft masks and the effects of 03 §4.5 (Gaussian blur, morphology, shadows, glow, soft edges, reflection, fill overlay).
- Raster islands for vector backends.
- Raster outputs: `RasterOptions` (size, DPI, background, pixel format, colour post-processing), `RenderedImage`, PNG, JPEG, BMP, GIF and TIFF files including multi-page TIFF with `TiffOptions`, WebP as P2, pixel-format conversion with quantization, dithering and black-and-white conversion.
- Enhancements: colour-vision-deficiency and grayscale preview post-processing for vision and accessibility renders, a WebAssembly browser rendering path with a demo sample.
- Performance budgets, memory limits, single-threaded behaviour on WebAssembly, determinism, and conformance with 03 §6 and parity with the native core ([26](26-native-core.md)).

Out of scope: display-list types and binary encoding ([03](03-display-list.md)); scene construction ([24](24-scene-construction.md)); codec internals, resampling kernels, quantization and dithering kernels ([14](14-pictures-imaging.md), used here); the Rust core ([26](26-native-core.md)); animated GIF and frame-sequence exports ([30](30-web-exports.md)); PDF, XPS and SVG ([27](27-pdf-export.md)–[29](29-svg-emf-export.md)), which use the raster island renderer defined here.

## 2. Normative references

| Reference | Clauses used |
|---|---|
| [03](03-display-list.md) §6, §7 | raster semantics and parity tolerance (binding for this chapter) |
| W3C Compositing and Blending Level 1 | group compositing, separable blend modes, non-separable blend modes (`Lum`, `ClipColor`, `SetLum`, `Sat`, `SetSat`) |
| Porter and Duff, "Compositing Digital Images" (1984) | source-over |
| ISO 32000-2:2020 §8.7.4.5 | axial (type 2) and radial (type 3) shading semantics and extend |
| ISO 32000-2:2020 §11.4, §11.6.5 | transparency groups, soft masks |
| W3C Filter Effects Module Level 1 | Gaussian blur and its three-box approximation |
| Felzenszwalb and Huttenlocher, "Distance Transforms of Sampled Functions" (2012) | exact Euclidean distance transform |
| ITU-R BT.601, ITU-R BT.709 | luma weights for grayscale output and luminosity masks |
| TIFF Revision 6.0; W3C PNG Specification (Third Edition); ITU-T T.81; GIF89a; RFC 9649 | output formats (encoders in chapter 14) |
| Machado, Oliveira and Fernandes (2009) | colour-vision-deficiency simulation |
| Otsu (1979); Floyd and Steinberg (1976); Bayer (1973) | black-and-white conversion |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Device space | Pixel coordinates; pixel (i, j) covers [i, i + 1) × [j, j + 1) (03 §6.1) |
| Surface | Premultiplied RGBA, 8 bits per channel, row-major |
| Coverage | Fraction of a pixel square inside a shape, in 1/65,536 units, reduced to 8 bits for compositing |
| Span | A run of pixels in one row with coverage, shaded and composited together |
| Layer surface | An offscreen surface for `PushLayer`, sized to its bounds |
| Raster island | A raster image of one layer subtree produced for a vector backend (03 §5.1) |
| Post-processing | Whole-image colour operations after rendering (simulation, pixel-format conversion) |

### 3.2 Pipeline

`Render(page, options)`: (1) compute the device transform and surface size (section 6.1); (2) allocate the surface and fill the background; (3) execute commands in order with the state stack (transform, clip, layer); (4) post-process; (5) return a `RenderedImage`, which encodes to a file on request.

### 3.3 API sketch (`PowerSharp.Rendering`)

```csharp
namespace PowerSharp.Rendering.Raster;

public sealed class ManagedRasterBackend : IDisplayListBackend, IRasterIslandRenderer
{
    public ManagedRasterBackend(RasterBackendOptions? options = null);   // limits, pools, materializer, glyph cache
    public BackendCapabilities Capabilities { get; }                     // all flags
    public RenderedImage Render(DisplayList page, RasterOptions? options = null, CancellationToken ct = default);
    public RasterImage RenderIsland(RasterIslandRequest request, CancellationToken ct = default);
}

public sealed record RasterOptions
{
    public int? Width { get; init; }                          // pixels
    public int? Height { get; init; }
    public float? Scale { get; init; }                        // pixels per point
    public float Dpi { get; init; } = 96;                     // used when no size or scale is given
    public int? MaxLongEdge { get; init; }
    public bool PreserveAspectRatio { get; init; } = true;    // with Width and Height both set
    public RasterFormat Format { get; init; } = RasterFormat.Png;           // Png, Jpeg, Bmp, Gif, Tiff, WebP
    public RasterPixelFormat PixelFormat { get; init; } = RasterPixelFormat.Rgba32;
    public RasterBackground Background { get; init; } = RasterBackground.Page; // Page, Transparent, Color
    public ColorF? BackgroundColor { get; init; }
    public bool Antialias { get; init; } = true;
    public ImageInterpolation? InterpolationOverride { get; init; }
    public BlackWhiteConversion BlackWhite { get; init; } = BlackWhiteConversion.Auto;   // chapter 24 enum
    public DitherKind IndexedDither { get; init; } = DitherKind.FloydSteinberg;
    public VisionSimulation Simulation { get; init; } = VisionSimulation.None;           // Enhancement
    public int JpegQuality { get; init; } = 90;
    public CompressionLevel PngCompression { get; init; } = CompressionLevel.Optimal;
    public TiffOutputCompression TiffCompression { get; init; } = TiffOutputCompression.Default;
    public RasterBackendKind Backend { get; init; } = RasterBackendKind.Auto;           // Auto, Managed, Native
}

public enum RasterFormat { Png, Jpeg, Bmp, Gif, Tiff, WebP }
public enum RasterPixelFormat { Indexed1, Indexed4, Indexed8, Gray8, Rgb24, Rgba32 }   // replaces ImagePixelFormat
public enum TiffOutputCompression { Default, None, PackBits, Lzw, Deflate, CcittRle, CcittGroup3, CcittGroup4 } // replaces TiffCompressionTypes; maps onto chapter 14 TiffCompression
public enum RasterBackground { Page, Transparent, Color }
public enum VisionSimulation { None, PowerPointGrayscale, Luminance, Protanopia, Deuteranopia, Tritanopia, Achromatopsia }
public enum RasterBackendKind { Auto, Managed, Native }

public sealed record TiffOptions                              // replaces ITiffOptions/TiffOptions
{
    public RasterOptions Raster { get; init; } = new() { Format = RasterFormat.Tiff, Dpi = 96 };
    public RenderOptions Render { get; init; } = new();       // page layout, hidden slides, ink, fonts (chapter 24)
    public TiffOutputCompression Compression { get; init; } = TiffOutputCompression.Default;
    public RasterPixelFormat PixelFormat { get; init; } = RasterPixelFormat.Rgb24;
    public BlackWhiteConversion BlackWhite { get; init; } = BlackWhiteConversion.Auto;
    public bool WritePageNames { get; init; } = true;         // slide titles in PageName
}

public sealed class RenderedImage : IDisposable
{
    public int Width { get; } public int Height { get; }
    public float Dpi { get; }
    public RasterImage Pixels { get; }                        // chapter 14 type, straight alpha after post-processing
    public ReadOnlyMemory<byte> Palette { get; }              // R, G, B, A of each index of an indexed image, else empty
    public long PresentationVersion { get; }
    public void Save(Stream output, RasterFormat? format = null);
    public void Save(string path);                            // format from options, else from the extension
    public ReadOnlyMemory<byte> Encode(RasterFormat? format = null);
}

public static class RasterExportExtensions
{
    public static void SaveAsTiff(this Presentation presentation, Stream output, TiffOptions? options = null, PageSelection? pages = null, CancellationToken ct = default);
    public static void SaveAsImages(this Presentation presentation, Func<PageRef, Stream> output, RasterOptions? options = null, RenderOptions? render = null, CancellationToken ct = default);
}

public sealed record RasterIslandRequest(DisplayList Page, int LayerCommandIndex, RectangleF BoundsPoints,
    float Dpi = 300, bool IncludeBackdrop = false);

public sealed record RasterLimits(                            // view of the chapter 05 ResourceLimits (section 8)
    long MaxRenderPixels = 268_435_456, int MaxRenderDimension = 32_768, long MaxRasterIslandPixels = 67_108_864,
    int MaxRasterLayerDepth = 64, long MaxRasterLayerPixels = 1_073_741_824, float MaxEffectRadiusPoints = 500)
{ public static RasterLimits Default { get; } = new(); }

[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IRasterBackendFactory                        // implemented by PowerSharp.Rendering.Native (chapter 26)
{
    RasterBackendKind Kind { get; }
    bool IsAvailable { get; }                                 // library loaded and ABI accepted
    bool IsEnabledForCurrentPlatform { get; }                 // chapter 26 gate decision
    string? UnavailableReason { get; }                        // diagnostics of the load attempt
    IRasterEngine CreateEngine(RasterBackendOptions options); // renders pages and raster islands
}
public sealed record RasterBackendRegistry                    // immutable value, no static state (01 §7, AP6)
{
    public static RasterBackendRegistry ManagedOnly { get; }
    public RasterBackendRegistry WithNative(IRasterBackendFactory factory);
}
// RasterOptions.BackendOptions (RasterBackendOptions, not serialized) carries RasterBackendRegistry Backends.
```

## 4. Functional requirements

### 4.1 Backend contract

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-001 | `ManagedRasterBackend` MUST implement `IDisplayListBackend` and `IRasterIslandRenderer` and declare every `BackendCapabilities` flag. | P0 | M2 | U |
| FR-RAS-002 | Every command of 03 §4.1 MUST be executed with the semantics of 03 and this chapter; `BeginTag`, `EndTag`, `BeginArtifact`, `EndArtifact` and `Link` MUST draw nothing. | P0 | M2 | U |
| FR-RAS-003 | `DrawList` MUST execute the referenced sub-list with the given transform pre-multiplied, inheriting clip and layer state, with recursion bounded by `MaxRasterLayerDepth`. | P0 | M2 | U |
| FR-RAS-004 | The backend MUST reject display lists with unbalanced scopes or unknown resource IDs with `ArgumentException` before drawing (FR-DLS-010 holds for built lists; this protects decoded ones). | P0 | M2 | U |
| FR-RAS-005 | `BeginDocument`/`RenderPage`/`EndDocument` MUST render each page to a `RenderedImage` delivered to the caller's sink; `Render` MUST be usable without a document. | P0 | M2 | U |
| FR-RAS-006 | Rendering MUST check cancellation at least every 64 rows of a span loop and between commands. | P0 | M2 | U |

### 4.2 Surfaces and memory

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-020 | Surfaces MUST be premultiplied RGBA8 with rows aligned to 64 bytes, allocated from the chapter 05 pooled allocator under the session budget. | P0 | M2 | U |
| FR-RAS-021 | Filter and effect intermediates MUST use at least 16 bits per channel (03 §6.2). | P0 | M2 | U |
| FR-RAS-022 | Surfaces above `MaxRenderPixels` MUST be handled before allocation as chapter 05 RR-DIA-004 requires (fail with `PS0511`, or scale down uniformly when the limit's action is `Clamp`), and sides above `MaxRenderDimension` MUST be scaled down uniformly with `PS2501`, else `ResourceLimitExceededException` is thrown. | P0 | M2 | U |
| FR-RAS-023 | Layer surfaces MUST be sized to the layer's bounds hint intersected with the clip and the parent surface, rounded outward to whole pixels; layers beyond `MaxRasterLayerDepth` or `MaxRasterLayerPixels` MUST render their content directly into the parent without effects, with `PS2502`. `MaxRasterLayerPixels` counts the stored pixels of all layers that are open in a render, those in its pattern tiles included; a layer in a surface that stores a part of its pixels MUST store that part only, grown by the reach of its effects. | P0 | M2 | U |
| FR-RAS-024 | All pooled buffers MUST be returned when rendering finishes, fails or is cancelled. | P0 | M2 | U |

### 4.3 Path rasterization

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-040 | Paths MUST be transformed to device space and flattened with Wang's formula at a tolerance of 0.1 device pixel (section 6.2). | P0 | M2 | U |
| FR-RAS-041 | Antialiased coverage MUST be the exact area of the pixel square inside the flattened path, computed by signed-area cell accumulation in 24.8 fixed point (section 6.3), so it has at least 8 fractional bits (03 §6.1). | P0 | M2 | U |
| FR-RAS-042 | `NonZero` MUST use min(1, abs(accumulated area)) and `EvenOdd` the triangle-wave fold of the accumulated area (section 6.3). | P0 | M2 | U |
| FR-RAS-043 | With `Antialias = false` (output option) or a non-antialiased clip, coverage MUST be 0 or 1 by the winding number at the pixel centre. | P0 | M2 | U |
| FR-RAS-044 | Paths with NaN or infinite coordinates MUST be skipped with `PS2503`; coordinates beyond ±2^23 device pixels MUST be clipped before fixed-point conversion. | P0 | M2 | U, F |
| FR-RAS-045 | Empty and degenerate paths (zero area) MUST draw nothing for fills. | P0 | M2 | U |
| FR-RAS-046 | Spans MUST be composited with coverage multiplied into the paint alpha, skipping fully transparent runs and using a fill fast path for full-coverage opaque runs. | P0 | M2 | U, B |

### 4.4 Clipping

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-070 | `PushClip` MUST intersect the current clip with the path under its fill rule and antialias flag; `PopClip` MUST restore the previous clip exactly. | P0 | M2 | U |
| FR-RAS-071 | Axis-aligned rectangular clips on pixel boundaries (after the transform) MUST be kept as rectangles without masks. | P0 | M2 | B |
| FR-RAS-072 | Other clips MUST be 8-bit coverage masks over the clip bounds; nested clips MUST multiply coverage with exact rounding (div255). | P0 | M2 | U |
| FR-RAS-073 | `PushClipGlyphs` MUST build the mask from the union (non-zero) of the run's glyph outlines. | P0 | M2 | U |
| FR-RAS-074 | Clip masks MUST be allocated lazily and only over their bounds. | P1 | M2 | B |

### 4.5 Glyph runs

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-090 | `DrawGlyphRun` MUST fill glyph outlines from the shared `PowerSharp.Text` outline cache, transformed by the run matrix (em size, origin, per-glyph offset, vertical rotation, synthetic oblique skew), with the non-zero rule. | P0 | M2 | U, V |
| FR-RAS-091 | Synthetic bold MUST add a stroke of the run's synthetic-bold width around each outline in the fill paint. | P0 | M2 | V |
| FR-RAS-092 | Glyph strokes MUST use the run's stroke style and paint after the fill. | P0 | M2 | V |
| FR-RAS-093 | Glyph coverage masks MUST be cached by (face identity, glyph ID, device em size rounded to 1/64 pixel, 2×2 transform rounded to 1/4096, subpixel origin rounded to 1/4 pixel); cached and uncached rendering MUST be identical. | P1 | M2 | U, B |
| FR-RAS-094 | Glyphs MUST be rendered unhinted with linear coverage (no gamma or contrast adjustment). | P0 | M2 | V |
| FR-RAS-095 | Glyph runs with neither fill nor stroke MUST draw nothing. | P0 | M2 | U |

### 4.6 Strokes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-110 | Strokes MUST be converted to outlines by `PathGeometry` stroke and dash (S03.03) in user space and the outline transformed to device space, with the flattening tolerance scaled by the inverse of the largest transform scale. | P0 | M2 | U |
| FR-RAS-111 | Hairlines (width 0) MUST be rendered as one-device-pixel-wide centred strokes with flat caps and miter joins regardless of the transform. | P0 | M2 | V |
| FR-RAS-112 | Strokes whose device width is below one pixel MUST be rendered one pixel wide in their full colour, as PowerPoint 16.0 build 20625 draws lines and table borders. | P1 | M2 | V |
| FR-RAS-113 | Dashes MUST start at the dash offset along the flattened centreline and get caps when `CapsOnDashes` is true (03 §6.3). | P0 | M2 | U |
| FR-RAS-114 | Miter joins beyond the miter limit MUST fall back to bevel joins. | P0 | M2 | U |
| FR-RAS-115 | Stroke outlines for the same path, style and transform class MUST be cached within a page. | P2 | M2 | B |

### 4.7 Paints and gradients

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-130 | `SolidPaint` MUST composite its colour (straight alpha converted to premultiplied) with source-over. | P0 | M2 | U |
| FR-RAS-131 | `LinearGradientPaint` MUST evaluate t = ((p − s) · (e − s)) ÷ ‖e − s‖² at pixel centres in paint space with pad, repeat and reflect extends (ISO 32000-2 §8.7.4.5 axial semantics). | P0 | M2 | U |
| FR-RAS-132 | `RadialGradientPaint` MUST follow two-circle radial semantics (type 3 shading): for each pixel the largest s with r(s) ≥ 0 whose circle contains the point, with the extend mode. | P0 | M2 | U |
| FR-RAS-133 | `RectGradientPaint` MUST compute t as the maximum of the per-axis normalized distances from the focus rectangle to the bounds (section 6.5). | P0 | M2 | U, V |
| FR-RAS-134 | `ShapeGradientPaint` MUST compute t = d_focus ÷ (d_focus + d_boundary) from exact Euclidean distance transforms at device resolution (section 6.5). | P0 | M2 | U, V |
| FR-RAS-135 | Gradient colours MUST come from a 1,024-entry premultiplied lookup table built by interpolating the stops in the paint's interpolation space (`Srgb` default, `LinearSrgb` when requested), indexed by round(t × 1023). | P0 | M2 | U |
| FR-RAS-136 | Stops with equal offsets MUST produce a hard edge (the later stop wins after the offset); a single stop MUST produce a solid colour. | P0 | M2 | U |
| FR-RAS-137 | `PatternPaint` MUST render its tile sub-list (or tile image) into a tile surface of whole device pixels and repeat it with the pattern transform, adjusting the tile scale by at most half a pixel per tile so repetition is seamless. Of a tile of more than 2^20 pixels only the parts that the surface shows MUST be rendered where they take at most half of its pixels, with the pixels of the whole tile. A tile that must be rendered whole (a layer in it has a scaled or skewed shadow or a reflection, or has effects and is not isolated, or its effects reach too far) and has more than 2^24 pixels and more than four times the shaded pixels MUST be rendered at that lower resolution and sampled, with `PS2502`. A tile counts as a sub-list for `MaxRasterLayerDepth`. | P0 | M2 | V |
| FR-RAS-138 | `ImagePaint` MUST support tile modes none, tile, flip X, flip Y and flip XY with alignment, scale and transform, sampling with the image interpolation. | P0 | M2 | V |
| FR-RAS-139 | Gradient evaluation MUST NOT dither, so outputs stay deterministic and comparable with the native core. | P0 | M2 | U |
| FR-RAS-140 | Every transcendental function in a result-defining path MUST come from `DeterministicMath` (section 6.4), verified against golden tables on every RID. | P0 | M2 | U |
| FR-RAS-141 | `SweepGradientPaint` (FR-DLS-038) MUST evaluate t from the angle `atan2` of the pixel centre about the centre in paint space, normalized to [0, 2π), mapped linearly from the start to the end angle, with the extend mode; the centre pixel itself MUST take θ = 0. | P1 | M3 | U |

### 4.8 Images and sampling

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-170 | `DrawImage` MUST map each destination pixel centre through the inverse of the unit-square-to-destination matrix into the normalized source rectangle and sample the materialized image. | P0 | M2 | U |
| FR-RAS-171 | Images MUST be materialized through `IImageMaterializer` at the device size of the destination (capped by the source size), so decoding and effects happen once per size bucket. | P0 | M2 | U, B |
| FR-RAS-172 | `Nearest` MUST take the texel containing the sample point; `Bilinear` MUST interpolate the four nearest texel centres with 8-bit weights; `Bicubic` MUST use Catmull–Rom on 4×4 texels with 14-bit fixed-point weights and clamping. | P0 | M2 | U |
| FR-RAS-173 | `HighQuality` MUST pre-filter with a box-filtered mip level when the scale is below 0.5 (level ⌊log2(1 ÷ s)⌋ for the smaller axis scale s) and then sample bicubically. | P0 | M2 | U |
| FR-RAS-174 | Sampling MUST clamp to the part of the source rectangle inside the picture, so that pixels outside it never bleed in; the part of the source rectangle beyond the picture is transparent. | P0 | M2 | U |
| FR-RAS-175 | Image edges MUST be antialiased by the exact coverage of the destination parallelogram (03 §6.4). | P0 | M2 | V |
| FR-RAS-176 | Image opacity MUST multiply the sampled premultiplied colour. | P0 | M2 | U |
| FR-RAS-177 | Vector image resources MUST be drawn as their sub-lists (`DrawList` semantics), not rasterized first, unless the resource has image effects: those work on pixels, so the sub-list is then rasterized at the device size and drawn like a raster image. | P0 | M2 | U |
| FR-RAS-178 | A materialization failure MUST draw the chapter 14 placeholder in the destination with `PS2504`. | P0 | M2 | U |

### 4.9 Layers, blending and soft masks

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-200 | `PushLayer` MUST redirect drawing to a layer surface; `PopLayer` MUST apply, in order, effects, soft mask, opacity and the blend mode, then composite onto the parent (section 6.6). | P0 | M2 | U |
| FR-RAS-201 | Isolated layers MUST start transparent; non-isolated layers MUST start with the backdrop and composite per W3C group compositing; a non-isolated Normal layer with opacity 1 and no mask or effects MUST draw straight into the parent. | P0 | M2 | U |
| FR-RAS-202 | The separable blend modes (Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn, HardLight, SoftLight, Difference, Exclusion) MUST follow the W3C Compositing Level 1 formulas on unpremultiplied colours in float32. | P0 | M2 | U |
| FR-RAS-203 | The non-separable blend modes (Hue, Saturation, Color, Luminosity) MUST use the W3C `Lum`, `ClipColor`, `SetLum`, `Sat` and `SetSat` functions. | P0 | M2 | U |
| FR-RAS-204 | Blend results MUST be combined with the general W3C formula (backdrop and source alpha) and rounded half up to 8 bits. | P0 | M2 | U |
| FR-RAS-205 | Alpha soft masks MUST multiply the layer by the mask sub-list's alpha; luminosity masks by the BT.709 luminance (integer weights of section 6.4) of the mask sub-list composited on the mask's backdrop colour (black when none, FR-DLS-042), passed through the mask's transfer function when it has one. | P0 | M2 | U |
| FR-RAS-206 | Layer opacity MUST multiply the layer result on `PopLayer` (03 §6.2). | P0 | M2 | U |
| FR-RAS-207 | Layers whose bounds are empty after clipping MUST skip drawing their content while still balancing state. | P1 | M2 | U, B |
| FR-RAS-208 | `LayerParams.Composite` (FR-DLS-047, FR-DLS-048) MUST apply the Porter–Duff operator (Clear, Copy, Destination, DestinationOver, SourceIn, DestinationIn, SourceOut, DestinationOut, SourceAtop, DestinationAtop, Xor, PlusLighter; SourceOver default) when compositing the layer, over the whole layer bounds for operators that affect the backdrop outside the source, with div255 integer arithmetic. | P1 | M3 | U |

### 4.10 Effects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-230 | Effect stacks MUST compose in the order of 03 §4.5: soft edge, blur, inner shadow, fill overlay on the content, then reflection, outer shadow and glow beneath the content. | P0 | M2 | U, V |
| FR-RAS-231 | Gaussian blur MUST use σ = radius ÷ 2 with a kernel to 3σ in 16-bit fixed point, separably; for σ above 8 device pixels it MAY use the three-box approximation of the Filter Effects specification within the 03 §7 parity tolerance. | P0 | M2 | U |
| FR-RAS-232 | Soft edges MUST erode the area of the content (alpha above 0) by 0.885 of the radius with the exact distance transform, feather it with a Gaussian of σ = radius ÷ 3 and multiply the content by it (section 6.7; measured in PowerPoint 16.0 build 20625, T24.02.08). | P0 | M2 | V |
| FR-RAS-233 | Glow MUST dilate the alpha by 0.46 times the radius, blur it with σ = radius ÷ 6, colourize it with the glow colour and composite it under the content. | P0 | M2 | V |
| FR-RAS-234 | Outer shadows MUST blur the content alpha, scale and skew it about the alignment point of the content bounds, offset it by distance and direction, colourize it and composite it under the content. | P0 | M2 | V |
| FR-RAS-235 | Inner shadows MUST blur the inverted alpha offset by distance and direction, colourize it and composite it inside the content alpha. | P0 | M2 | V |
| FR-RAS-236 | Reflections MUST mirror the content about the alignment edge, apply the alpha ramp from start opacity at the start position to end opacity at the end position along the fade direction, blur, scale, skew and offset it, and composite it under the content. | P0 | M2 | V |
| FR-RAS-237 | Fill overlays MUST blend the paint over the content with the given blend mode inside the content alpha. | P0 | M2 | V |
| FR-RAS-238 | `Blur` without grow MUST clip the result to the original content bounds; with grow it MUST extend them by the kernel extent 3σ = 1.5 × radius. | P0 | M2 | U |
| FR-RAS-239 | Effect radii above `MaxEffectRadiusPoints` MUST be clamped with `PS2502`. | P1 | M2 | U |
| FR-RAS-240 | Effects MUST be processed in 256 × 256 tiles with borders for cache locality, giving the same result as untiled processing. | P2 | M7 | U, B |

### 4.11 Raster islands

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-260 | `RenderIsland` MUST rasterize the layer at `LayerCommandIndex` and its subtree, within the bounds and at the requested DPI (default 300), into a premultiplied RGBA image with transparency. | P0 | M3 | U |
| FR-RAS-261 | With `IncludeBackdrop`, the island MUST also contain the page content drawn before the layer within the bounds (for blend-mode fallbacks, 03 §5.2). | P0 | M3 | U |
| FR-RAS-262 | Islands above `MaxRasterIslandPixels` MUST be rendered at the highest DPI that fits, reporting `PS0510` (chapter 05 RR-DIA-002) with the island bounds and the DPI used. | P0 | M3 | U |
| FR-RAS-265 | `RenderIsland` with `LayerCommandIndex = −1` MUST render the whole page (background and every command) within the bounds, so exporters and importers can use it for full-page raster fallbacks (for example chapter 31 page images). | P0 | M3 | U |
| FR-RAS-263 | Islands MUST be pixel-aligned to the island grid derived from the page origin and DPI, so adjacent islands meet without seams. | P1 | M3 | V |
| FR-RAS-264 | Islands MUST be deterministic and identical across RIDs. | P0 | M3 | U |

### 4.12 Output sizing and background

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-280 | Pixel size MUST be resolved in this order: `Width` and `Height` (fitted inside, or stretched when `PreserveAspectRatio` is false), one of them (the other from the aspect ratio), `Scale` (pixels per point), `Dpi` ÷ 72 pixels per point; then `MaxLongEdge` caps both. | P0 | M2 | U |
| FR-RAS-281 | Pixel dimensions MUST be computed as round(page size × scale) with a minimum of 1, and the device transform MUST map the page exactly onto the pixel grid. | P0 | M2 | U |
| FR-RAS-282 | `RasterBackground.Page` MUST draw the display-list background (white when the list has none and the format has no alpha); `Transparent` MUST start transparent and draw the page content only; `Color` MUST fill `BackgroundColor` first. | P0 | M2 | U |
| FR-RAS-283 | Formats or pixel formats without alpha MUST flatten onto the background colour (white by default) after rendering. | P0 | M2 | U |
| FR-RAS-284 | `RenderedImage.Dpi` MUST be the effective DPI (72 × scale) and MUST be written to the file's resolution metadata. | P0 | M2 | U |

### 4.13 Colour post-processing and pixel formats

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-300 | `Rgba32` output MUST unpremultiply with rounding (chapter 14 §6.11.1); `Rgb24` MUST flatten first. | P0 | M2 | U |
| FR-RAS-301 | `Gray8` MUST use L = (77 R + 150 G + 29 B + 128) >> 8 after flattening. | P0 | M2 | U |
| FR-RAS-302 | `Indexed8` and `Indexed4` MUST quantize with Wu's method to 256 or 16 colours and dither with `IndexedDither` (chapter 14 FR-IMG-590..593). | P0 | M2 | U |
| FR-RAS-303 | `Indexed1` MUST convert luminance to black and white with `BlackWhite`: `Threshold25`, `Threshold50`, `Threshold75` at L ≥ 64, 128, 192 for white; `Otsu` at Otsu's threshold; `OrderedDither` with the 8×8 Bayer matrix; `FloydSteinberg` by error diffusion; `Auto` per section 6.8. | P0 | M2 | U |
| FR-RAS-304 | Enhancement: `Simulation` MUST be applied before pixel-format conversion: `PowerPointGrayscale` re-renders in chapter 24 grayscale colour mode, `Luminance` maps to BT.709 luminance, and the deficiency kinds use the chapter 14 simulation kernel (FR-IMG-597) at full severity. | P1 | M2 | U, V |
| FR-RAS-305 | Post-processing MUST be identical for the managed and native backends, being performed by managed code on the rendered surface. | P0 | M2 | U |

### 4.14 Encoders and TIFF

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-320 | `RenderedImage.Save` MUST encode with the chapter 14 encoders: PNG (all pixel formats), JPEG (`Gray8`, `Rgb24`; others converted), BMP (`Indexed1`, `Indexed4`, `Indexed8`, `Rgb24`, `Rgba32`), GIF (indexed, with a transparent index for transparent pixels), TIFF (all pixel formats) and WebP (`Rgb24`, `Rgba32`, P2). | P0 | M2 | U |
| FR-RAS-321 | Unsupported combinations MUST convert to the nearest supported pixel format (alpha flattened for JPEG with `PS2505`, `Indexed1`/`Indexed4` widened for formats lacking them). | P0 | M2 | U |
| FR-RAS-322 | `JpegQuality` (1–100) and `PngCompression` MUST be passed to the encoders. | P0 | M2 | U |
| FR-RAS-323 | `TiffOutputCompression.Default` MUST mean CCITT Group 4 for `Indexed1` and LZW with horizontal predictor otherwise; the other values MUST map to the chapter 14 `TiffCompression` of the same name. | P0 | M2 | U |
| FR-RAS-324 | A CCITT compression with a pixel format other than `Indexed1` MUST convert the page to `Indexed1` with `BlackWhite` and report `PS2507`. | P0 | M2 | U |
| FR-RAS-325 | `SaveAsTiff` MUST write one TIFF page per output page of the selection and page layout (slides, notes pages or handout pages), in order, through `TiffWriter` (chapter 14 FR-IMG-342), with per-page resolution and PageNumber tags. | P0 | M2 | U |
| FR-RAS-326 | `SaveAsTiff` MUST render pages one at a time (or in parallel up to `MaxDegreeOfParallelism` while writing in order), never holding more than the in-flight pages in memory. | P0 | M2 | B |
| FR-RAS-327 | `SaveAsImages` MUST render each selected page and write it to the stream the callback returns, in page order. | P1 | M2 | U |
| FR-RAS-328 | WebP output MUST use the chapter 14 WebP encoder (lossless for `Rgba32` unless `JpegQuality` below 100 is set explicitly for WebP). Lossy WebP holds one color sample for four pixels (RFC 6386), so its limit of PSNR ≥ 40 dB at quality 90 applies to the luma of every page and to all channels of a page without colored edges. | P2 | M6 | U |

### 4.15 Platforms and backend selection

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-350 | The managed backend MUST run on every RID of 02 §3, never creating threads within a page (01 §8). | P0 | M2 | U |
| FR-RAS-351 | On browser-wasm the backend MUST run single-threaded with `Vector128` (PackedSimd) or scalar kernels giving identical output. | P0 | M2 | U |
| FR-RAS-352 | Enhancement: a sample Blazor WebAssembly app MUST render slides in the browser with the managed backend and display them on a canvas, documented as the browser rendering path. | P2 | M6 | M |
| FR-RAS-353 | The native backend MUST be reachable only through an `IRasterBackendFactory` that the caller passes explicitly in `RasterOptions.BackendOptions` (an immutable `RasterBackendRegistry`), never through static state, reflection or module initializers (01 §7, AP6); `RasterBackendKind.Auto` MUST use it when supplied, available and enabled by the chapter 26 gate, else the managed backend; `Native` MUST use it whenever supplied and available and fall back to managed with `PS2601` otherwise; `Managed` MUST never use native code. | P0 | M2 | U |
| FR-RAS-354 | Raster outputs MUST be identical within the 03 §7 parity tolerance whichever backend renders them, and byte-identical for the same backend. | P0 | M7 | V |

## 5. Serialization mapping

The backend reads display lists, not documents. The rows below fix the metadata written into raster output files (encoders in chapter 14).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-RAS-001 | PNG output MUST contain IHDR, an sRGB chunk (rendering intent 0), pHYs with round(DPI ÷ 0.0254) pixels per metre, PLTE and tRNS for indexed images with transparency, IDAT and IEND, and no time or text chunks. | P0 | M2 | U |
| SR-RAS-002 | JPEG output MUST contain JFIF APP0 with density unit 1 and the rounded DPI, and MUST use 4:4:4 subsampling when `JpegQuality` ≥ 90 and 4:2:0 otherwise. | P0 | M2 | U |
| SR-RAS-003 | BMP output MUST use BitmapInfoHeader up to 24 bits and BitmapV5Header for `Rgba32`, with pels per metre from the DPI. | P0 | M2 | U |
| SR-RAS-004 | GIF output MUST be GIF89a with a global palette, a Graphic Control Extension only when a transparent index is needed, and no loop extension. | P0 | M2 | U |
| SR-RAS-005 | TIFF pages MUST carry NewSubfileType (0 for single-page, 2 for multi-page), ImageWidth, ImageLength, BitsPerSample, Compression, PhotometricInterpretation (WhiteIsZero for CCITT, BlackIsZero for gray, RGB, palette), StripOffsets, SamplesPerPixel, RowsPerStrip, StripByteCounts, XResolution, YResolution, ResolutionUnit 2, Predictor 2 for LZW and Deflate on 8-bit samples, ExtraSamples 2 for RGBA, ColorMap for palettes, T4Options or T6Options 0 for CCITT, PageNumber for multi-page files, and Software "PowerSharp" with the package version. | P0 | M2 | U |
| SR-RAS-006 | With `WritePageNames`, TIFF pages MUST carry PageName with the slide title encoded as UTF-8 (control characters removed, at most 255 bytes). | P1 | M2 | U |
| SR-RAS-007 | Raster outputs MUST NOT contain timestamps, host names or other environment-dependent metadata. | P0 | M2 | U |
| SR-RAS-008 | WebP output MUST use VP8L for lossless and VP8X with ALPH for lossy images with alpha. | P2 | M6 | U |

## 6. Behaviour and algorithms

### 6.1 Device transform

The pixel scale k (or k_x, k_y when the aspect ratio is not preserved) is pixel width ÷ page width in points. Device coordinates are page coordinates × S(k_x, k_y). Raster islands use k = DPI ÷ 72 and an offset that puts the island's bounds origin, snapped down to the island grid, at (0, 0).

### 6.2 Flattening

A quadratic Bézier P0 P1 P2 is split into n = ⌈√(‖P0 − 2P1 + P2‖ ÷ (4 τ))⌉ equal parameter steps and a cubic P0…P3 into n = ⌈√(3 max(‖P0 − 2P1 + P2‖, ‖P1 − 2P2 + P3‖) ÷ (4 τ))⌉ (Wang's formula), with τ = 0.1 device pixel, n clamped to [1, 1024]. Lines pass through unchanged.

### 6.3 Coverage accumulation

1. Convert device coordinates to 24.8 fixed point (x × 256, rounded half to even).
2. Clip edges vertically to the clip bounds; edges left of the clip contribute their vertical extent to the first column.
3. Walk each edge through the cells (pixels) it crosses. For each piece inside a cell, add its signed height dy (1/256 pixel units, positive downward) to the cell's `cover`, and dy × (x_entry + x_exit) (x within the cell in 1/256 units) to its `area`.
4. Per row, visit cells left to right with a running cover C (sum of `cover` of the cells visited so far, including the current one). The signed coverage of the cell pixel is (C × 512 − area) ÷ 131,072; pixels after it up to the next cell have C ÷ 256.
5. `NonZero`: coverage = min(1, |signed coverage|). `EvenOdd`: f = |signed coverage| mod 2, coverage = f ≤ 1 ? f : 2 − f.
6. 8-bit coverage = round(coverage × 255).

For self-overlapping sub-paths under `NonZero`, partially covered edge pixels are approximated by the clamped sum; the native core uses the same algorithm, so both agree exactly.

### 6.4 Composition arithmetic

All premultiplied 8-bit products use div255(x) = (x + 128 + ((x + 128) >> 8)) >> 8. Source-over: d = s + div255(d × (255 − α_s)). Coverage applies as s' = div255(s × coverage). Blend modes run in float32 on unpremultiplied values in a fixed operation order without fused multiply-add, combined with the W3C general formula c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B(C_b, C_s), α_o = α_s + α_b (1 − α_s), and rounded half up. Gradient tables interpolate stops in float32 and round to 8 bits. These rules are binding for the native core too (chapter 26).

Further fixed conventions:

- Luminance for luminosity masks and the `Luminance` simulation: Y = (54 R + 183 G + 19 B + 128) >> 8 (BT.709 weights scaled to 256); grayscale output keeps the BT.601 weights of FR-RAS-301.
- Bilinear sampling: the sample position u (in texels, minus 0.5) is converted to 24.8 fixed point; the integer part selects texel i and the low 8 bits f give weights (256 − f) and f; the two-dimensional result is ((row₀ × (256 − f_y) + row₁ × f_y) + 32,768) >> 16 per channel.
- Non-antialiased coverage uses the top-left rule: a pixel centre exactly on an edge is inside when the edge is a left edge or a horizontal top edge.
- Transcendental functions in result-defining paths (Gaussian weights, `pow` for transfer functions and `LinearSrgb` interpolation, `atan2` for sweep gradients, `sin` and `cos` for transforms built from angles) come from `PowerSharp.Primitives.Geometry.DeterministicMath` ([04](04-core-primitives.md)): fixed-coefficient polynomial and range-reduction routines evaluated in double precision without fused multiply-add, whose bit-exact results are pinned by golden tables and reproduced identically in the native core. Platform `Math` functions MUST NOT be used in these paths.

### 6.5 Rectangle and shape gradients

`RectGradientPaint`: with focus rectangle F and bounds B in paint space, t_x = (F.left − x) ÷ (F.left − B.left) when x < F.left, (x − F.right) ÷ (B.right − F.right) when x > F.right, else 0 (likewise t_y); t = clamp(max(t_x, t_y), 0, 1); a zero denominator gives 1. `ShapeGradientPaint`: rasterize the boundary path (non-zero) over its device bounds; d_boundary = exact Euclidean distance from each inside pixel centre to the nearest outside pixel centre; d_focus = distance to the focus rectangle (0 inside it); t = d_focus ÷ (d_focus + d_boundary) (0 when both are 0). Distances use the Felzenszwalb–Huttenlocher transform.

### 6.6 Layers

`PushLayer`: compute the device bounds (hint ∩ clip ∩ parent), allocate, initialize (transparent, or a copy of the backdrop when not isolated), push state. `PopLayer`: (1) effects on the layer content (section 6.7) into an effect surface whose bounds include the effect extents; (2) soft mask: render the mask sub-list, placed by the transform of the layer also where effects grew the bounds, into a mask surface over the same bounds and multiply; (3) opacity; (4) composite onto the parent with the blend mode and the current clip.

### 6.7 Effects

Let C be the layer content (premultiplied), A its alpha, r radii in device pixels, and Gσ a Gaussian blur.

- Soft edge: M = 1 where the distance between the centres of the pixel and of the nearest pixel with A = 0 exceeds 0.885 r + 0.5 pixel, else 0; M' = G_{r÷3}(M); C ← C × M'. Every pixel with A > 0 in the 8 bits of the layer counts as content, however transparent it is, and keeps its own alpha apart from M'. The managed and the native core share these constants.
- Blur: C ← G_{r÷2}(C).
- Inner shadow: S = G_{blur÷2}(shift(1 − A, distance, direction)) × colour; C ← C + S × A ÷ 255 composited source-atop.
- Fill overlay: C ← blend(C, paint) within A.
- Outer shadow: S = colourize(transform(G_{blur÷2}(A))), with transform = scale (s_x, s_y) and skew (k_x, k_y) about the alignment point of the content bounds, then translation by distance along direction.
- Glow: D = 1 where the distance to the nearest pixel with A > 0 is below 0.46 r, else 0; S = colourize(G_{r÷6}(D)). Measured in PowerPoint 16.0 build 20625 with radii of 5, 10, 20, 40 and 60 pt: half of the colour is reached 0.450 r to 0.467 r from the edge (mean 0.459) and σ is 0.166 r.
- Reflection: R = mirror(C) about the alignment edge (bottom edge for `b`), multiplied by the alpha ramp from start opacity at start position to end opacity at end position along the fade direction, blurred with G_{blur÷2}, scaled, skewed and translated by distance along direction.
- Output: reflection, then outer shadow, then glow, then C, composited source-over in that order.

These formulas are the 03 §4.5 defaults refined for raster; chapter 10 may replace them with measured PowerPoint behaviour (open question 3).

### 6.8 Automatic black-and-white conversion

Compute the luminance histogram of the page. When fewer than 10% of the pixels have 32 ≤ L ≤ 223 (line art and text), use `Threshold50`; otherwise use `FloydSteinberg`.

### 6.9 Multi-page TIFF

`SaveAsTiff` enumerates pages through a chapter 24 `RenderSession`, renders up to `MaxDegreeOfParallelism` pages ahead, converts each to the TIFF pixel format, and appends it to a `TiffWriter` in page order; `Complete` writes PageNumber totals. A failure on one page aborts the file (the stream is left incomplete) and throws, because partial TIFFs are invalid.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-RAS-001 | Pixel (i, j) MUST cover the device square [i, i + 1) × [j, j + 1) and every sample point MUST be a pixel centre (03 §6.1). | P0 | M2 | U |
| RR-RAS-002 | Antialiased fills MUST equal the exact covered area within one 8-bit step for non-self-overlapping paths. | P0 | M2 | U |
| RR-RAS-003 | Compositing MUST happen in gamma-encoded sRGB on premultiplied values; linear-light compositing MUST NOT be used (03 §6.2). | P0 | M2 | U |
| RR-RAS-004 | The default operator MUST be source-over and layer opacity MUST apply at `PopLayer`. | P0 | M2 | U |
| RR-RAS-005 | Stroke outlines MUST follow 03 §6.3: Minkowski-style offset, miter-to-bevel fallback, dashes from the offset along the flattened centreline, caps on dashes when requested. | P0 | M2 | U, V |
| RR-RAS-006 | Hairlines MUST be one device pixel wide under every transform. | P0 | M2 | V |
| RR-RAS-007 | Image interpolation MUST default to `Bilinear` and honour each command's interpolation unless `InterpolationOverride` is set. | P0 | M2 | U |
| RR-RAS-008 | Linear and radial gradients MUST follow ISO 32000-2 axial and radial semantics with the paint's extend mode (03 §6.5). | P0 | M2 | U |
| RR-RAS-009 | Blend modes MUST follow the W3C Compositing Level 1 formulas for all 16 modes. | P0 | M2 | U |
| RR-RAS-010 | Effects MUST follow 03 §4.5 order with Gaussian σ = radius ÷ 2 evaluated to 3σ. | P0 | M2 | U, V |
| RR-RAS-011 | Non-antialiased clips MUST use pixel-centre sampling. | P0 | M2 | U |
| RR-RAS-012 | Rendering the same display list with the same options MUST produce byte-identical surfaces on every RID and SIMD width. | P0 | M2 | U |
| RR-RAS-013 | The managed and native rasterizers MUST agree within the 03 §7 tolerance on the parity corpus (RR-DLS-002). | P0 | M7 | V |
| RR-RAS-014 | The conformance scenes of S03.12 MUST render to their golden images exactly with the managed backend, which defines the golden images. | P0 | M2 | U |

## 8. Errors, limits and security

| Code | Name | Severity | Meaning |
|---|---|---|---|
| PS2501 | RenderDimensionReduced | warning | Output size above `MaxRenderDimension`, or above `MaxRenderPixels` when its action is `Clamp`, scaled down uniformly; the message gives the requested and the used size (with the `Fail` action a limit is exceeded with PS0511 of chapter 05) |
| PS2502 | RasterLayerLimitReached | warning | Layer or effect limit reached; layer flattened or radius clamped |
| PS2503 | NonFiniteGeometrySkipped | warning | Non-finite geometry skipped |
| PS2504 | ImageMaterializationFailed | warning | Image materialization failed; placeholder drawn |
| PS2505 | OutputAlphaFlattened | info | Alpha flattened for an output without alpha |
| PS2507 | PageConvertedToBilevel | info | Page converted to 1-bit for a CCITT compression |
| PS2508 | OutputPixelFormatAdjusted | info | The file format does not hold the requested pixel format; the message gives the file format and the requested and used pixel formats |
| PS2509 | RasterFormatNotSupported | error | The images cannot be written in the requested file format yet |

Raster-island clamping reports `PS0510` and render-size failures `PS0511` (chapter 05). This chapter enforces the chapter 05 catalog limits `MaxRenderPixels` (default 256 Mi pixels), `MaxRasterIslandPixels` (64 Mi pixels) and `MemoryBudgetBytes`, and registers the limits below.

| Limit | Default |
|---|---|
| `MaxRenderDimension` | 32768 |
| `MaxRasterLayerDepth` | 64 |
| `MaxRasterLayerPixels` | 1 Gi |
| `MaxEffectRadiusPoints` | 500 |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-380 | The backend MUST enforce `MaxRenderPixels`, `MaxRasterIslandPixels`, `MemoryBudgetBytes`, `MaxRenderDimension`, `MaxRasterLayerDepth`, `MaxRasterLayerPixels` and `MaxEffectRadiusPoints` (`RasterLimits` is their view), each named in the diagnostics and exceptions it raises. | P0 | M2 | U |
| FR-RAS-381 | The rasterizer MUST NOT throw for any display list the builder accepts; problems MUST become diagnostics. | P0 | M2 | U, F |
| FR-RAS-382 | Integer arithmetic on sizes and offsets MUST be overflow-checked. | P0 | M2 | F |
| FR-RAS-383 | The backend MUST perform no I/O; images come from the materializer and glyphs from the outline cache. | P0 | M2 | A |

## 9. Non-functional requirements

Single-threaded on the reference Tier 1 x64 runner (AVX2) after warm-up unless stated; the typical slide is that of NFR-DLS-001.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-RAS-001 | Rendering a typical slide at 1920 × 1080 MUST take under 25 ms on x64 and under 40 ms on the Tier 1 arm64 runner. | P0 | M2 | B |
| NFR-RAS-002 | Rendering a typical slide at 3840 × 2160 MUST take under 90 ms. | P1 | M2 | B |
| NFR-RAS-003 | An effects-heavy slide (10 shapes with 10 pt blurred shadows and glow) MUST render at 1920 × 1080 in under 60 ms. | P1 | M2 | B |
| NFR-RAS-004 | A vision render with a 1,568-pixel long edge MUST take under 30 ms. | P1 | M2 | B |
| NFR-RAS-005 | Render plus encode at 1920 × 1080 MUST take under 110 ms for PNG (`Optimal`) and under 45 ms for JPEG quality 90. | P1 | M2 | B |
| NFR-RAS-006 | Peak memory for a typical slide MUST stay below 3× the surface size plus 16 MiB, and managed allocations below 256 KB per page excluding pooled buffers. | P1 | M2 | B |
| NFR-RAS-007 | Rendering the 100-slide benchmark deck to 1920 × 1080 PNG files with 4 threads MUST take under 3 s. | P1 | M2 | B |
| NFR-RAS-008 | A 2 × 2 inch raster island at 300 DPI MUST render in under 30 ms. | P1 | M3 | B |
| NFR-RAS-009 | `Vector256` span compositing and gradient fills MUST be at least 2.5× faster than the scalar path. | P2 | M7 | B |
| NFR-RAS-010 | A typical slide at 1920 × 1080 SHOULD render in under 400 ms on browser-wasm in headless Chromium (trend tracked). | P2 | M6 | B |
| NFR-RAS-011 | Re-rendering a text-heavy page with a warm glyph cache MUST be at least 30% faster than the first render. | P2 | M2 | B |
| NFR-RAS-012 | All backend code MUST be NativeAOT and trimming compatible with zero warnings. | P0 | M2 | C |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-RAS-001 | Coverage tests MUST compare antialiased coverage of random polygons with double-precision exact areas (Sutherland–Hodgman clipping per pixel), with at most one 8-bit step of error for non-self-overlapping polygons. | P0 | M2 | U |
| TR-RAS-002 | Fill-rule, clip, hairline, thin-stroke, dash and join tests MUST have golden images and analytic checks. | P0 | M2 | U |
| TR-RAS-003 | Gradient tests MUST compare every paint type and extend mode with a double-precision reference within one 8-bit step. | P0 | M2 | U |
| TR-RAS-004 | Blend-mode and soft-mask tests MUST compare all 16 modes, isolated and non-isolated groups, with a double-precision W3C reference within one 8-bit step. | P0 | M2 | U |
| TR-RAS-005 | Effect tests MUST compare each effect with a double-precision reference implementation (SSIM ≥ 0.995) and the composition order with golden images. | P0 | M2 | U |
| TR-RAS-006 | Image tests MUST check exact sample values for each interpolation mode, edge coverage and source-rectangle clamping. | P0 | M2 | U |
| TR-RAS-007 | Island tests MUST cover backdrop inclusion, DPI reduction and seamless adjacency. | P0 | M3 | U |
| TR-RAS-008 | Output tests MUST decode every format and pixel-format combination with chapter 14 decoders, check metadata (section 5), dithering goldens, black-and-white modes and multi-page TIFF structure through a tag dump. | P0 | M2 | U |
| TR-RAS-009 | The S03.12 conformance scenes MUST render exactly to their golden images. | P0 | M2 | U |
| TR-RAS-010 | The chapter 24 visual corpus MUST be rendered by this backend in the visual regression harness (S36.04). | P0 | M2 | V |
| TR-RAS-011 | SIMD equivalence tests MUST force scalar, `Vector128`, `Vector256` and `Vector512` kernels and compare surfaces byte for byte. | P0 | M2 | U |
| TR-RAS-012 | A fuzzer MUST generate random valid and invalid display lists (S36.06) with no crash, hang or allocation over the limits. | P0 | M2 | F |
| TR-RAS-013 | A headless-browser test MUST render a slide on browser-wasm and compare it with the x64 output byte for byte. | P1 | M2 | U |
| TR-RAS-014 | Benchmarks MUST cover NFR-RAS-001..011 in the nightly performance suite. | P1 | M2 | B |
| TR-RAS-015 | Cross-RID determinism tests MUST hash rendered surfaces on every Tier 1 RID. | P0 | M2 | U |

Exit criteria for E25: TR-RAS-001..012 and TR-RAS-015 pass; NFR-RAS-001 is met; all P0 requirements are done.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Export.ITiffOptions`, `Export.TiffOptions` | `TiffOptions` with `SaveAsTiff` | FR-RAS-320..327 | P0 | Image size and DPI are in `TiffOptions.Raster`; hidden slides, page layout and ink options in `TiffOptions.Render` (chapter 24); `BwConversionMode` is `BlackWhite` |
| `Export.ImagePixelFormat` | `RasterPixelFormat` | FR-RAS-300..303 | P0 | 1, 4 and 8 bpp indexed, 24 bpp RGB and 32 bpp ARGB map one to one; `Gray8` added |
| `Export.TiffCompressionTypes` | `TiffOutputCompression` | FR-RAS-323..324 | P0 | `Default`, `None`, `CCITT3`, `CCITT4`, `LZW` map one to one; `RLE` is `CcittRle`; `PackBits` and `Deflate` added |

## 12. AI surface

Rendering does not change a deck, so this chapter adds no operations, `DeckView` fields or lint rules; agents reach its outputs through vision renders ([38](38-ai-agent-interface.md) §8) and the `render_slide` and `export_presentation` tools ([39](39-ai-services-mcp.md)). It contributes the option contracts those surfaces use.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-RAS-400 | `RasterOptions` and `TiffOptions` MUST have source-generated JSON contracts and JSON schemas published with the chapter 38 schemas, so tools accept them as parameters. | P0 | M3 | C |
| FR-RAS-401 | Invalid raster parameters from agents MUST be rejected with PSA2501 (size or scale out of range or over the pixel limit), PSA2502 (pixel format not valid for the format when strict conversion is requested), PSA2503 (compression not valid for the format) or PSA2504 (invalid background colour), with expected and found values. | P0 | M3 | U |
| FR-RAS-402 | Vision renders MUST accept `Simulation` so agents can review colour-vision-deficiency and grayscale appearance (FR-RAS-304). | P1 | M2 | U |
| FR-RAS-403 | Tool results with raster images MUST report pixel size, DPI and the backend used. | P1 | M3 | U |

## 13. Open questions

1. Thin strokes as one pixel with scaled alpha versus PowerPoint's rendering of sub-pixel lines. Resolved: PowerPoint 16.0 build 20625 does not fade them (FR-RAS-112). It also moves the lines of shapes, but not table borders, onto whole pixels, which the raster backend does not do.
2. Text rendering without gamma or contrast adjustment (FR-RAS-094) may look lighter than PowerPoint's. E25 decides after visual tests.
3. Glow formula (section 6.7). Resolved (T24.03.07): measured at five radii and adopted; PowerPoint takes every pixel with alpha above 0 as content. The soft edge is measured (T24.02.08).
4. Thresholds of the automatic black-and-white heuristic (section 6.8). E25 tunes on the corpus.
5. JPEG subsampling rule (4:4:4 at quality 90 and above). Owner decides. Tracked as D-060.
6. Default PNG compression level for servers (`Optimal` versus `Fastest`). Owner decides with benchmark data. Tracked as D-061.
7. Raster-island default DPI (300) and pixel cap. Lead decides with E27.
8. Three-box blur approximation above σ = 8 pixels and its parity impact. E25 and E26 decide together Measured by T25.05.06 on an edge-heavy scene: the largest difference from the exact kernel is 5/255, within the 16/255 rule, but only 95.0% (σ just above 8) to 99.8% (σ = 8.3) of pixels are within 2/255, short of the 99.9% of [03 §7](03-display-list.md). Either raise the switch point (`GaussianBlur.BoxApproximationThreshold`) or relax the 2/255 share for the box path. Measured by T25.14.05 against the exact double-precision kernel over a slanted shape with a hole at 96 dpi: with the exact kernel every effect has an SSIM of at least 0.999 at every measured σ from 6 to 30. The boxes give 0.982 to 0.998 for the alpha of blur, outer shadow and glow with σ from 8 to 30, worst at σ = 8.24, and only 52% to 100% of pixels within 2/255. They therefore miss TR-RAS-005 and the tolerance that FR-RAS-231 sets for their use. Both cores have to change together: a higher switch point with vector code, and a better approximation above it.
9. Luminosity soft masks with BT.709 coefficients versus the PDF blending-space luminosity. E25 and E27 decide.
10. Lossless WebP by default. Owner decides. Tracked as D-062.
11. Soft-edge extent: a soft edge needs about 1.25r of content beyond a clipped edge to fade correctly. The glow is resolved (T24.03.07): the measured formula (dilation by 0.46r, then a Gaussian with sigma = r/6 reaching 3 sigma) reaches 0.96r, so `EffectBounds` ([03 §4.5](03-display-list.md), FR-DLS-044) grows it by r. Still open for the soft edge: let the layer allocator (T25.05.08) keep 1.25r beyond the clip. E25 decides.
12. Effect formulas, found by T25.05.08. FR-RAS-236 and §6.7 mirror the reflection and then scale it, while chapter 03, the Graphics model and EffectBounds already express the mirror as ScaleY = -1, so doing both cancels out; the raster applies the negative scale once as the mirror. Reflection ramp positions are fractions of the reflection's extent along the fade direction over the scaled and skewed content bounds. The §6.7 inner-shadow formula `C <- C + S x A / 255` omits the (1 - alpha_S) factor on C; the raster composites true source-atop. Without a bounds hint the content bounds are the box of non-zero alpha before any effect runs. Soft edge and inner shadow treat a clip-cut edge as a content edge, because layers keep no margin beyond the clip.
13. Raster island scope, found by T25.06.01. §4.11 does not say what an island does with the opacity, blend mode, effects or masks of layers that enclose its range; the renderer leaves them off. Islands accept any balanced range rather than only one starting at a layer, because FallbackRewriter sends ranges starting at a transform or a drawing command, so the IRasterIslandRenderer example of an invalid range is too narrow. Byte equality with a full-page render assumes the full-page pipeline (T25.09.02) uses the same device scale `(float)(dpi/72.0)` as a plain scale transform.
14. Island grid and backdrops, found by T25.06.02 and T25.06.03. IslandGrid lives in Rendering as the backlog says, while IslandBounds in Graphics cannot reference it and keeps its own copy of the arithmetic; sharing one would move IslandGrid to `PowerSharp.Graphics.Backends`. Islands meet without gap or overlap only where an edge lies on a grid line; bounds meeting between grid lines share one cell holding the same bytes in both, which FR-RAS-263 could state. IslandRequest carries no backdrop ranges, so the renderer recomputes the backdrop from the bounds. §4.11 does not say what a sub-list request's backdrop is (the page background alone).
15. Island DPI reduction, found by T25.06.04. The PS0510 descriptor is internal to PowerSharp.Primitives and ResourceBudget.Check names only limit, configured and observed, so Rendering builds the diagnostic itself to add the bounds and DPIs FR-RAS-262 and RR-DIA-002 require; a public helper in Primitives taking extra arguments would remove that. Bounds beyond 2^24 pixels from the origin at the requested DPI still throw before any reduction. FR-RAS-262 does not say that the 1/100 DPI step and 64-step cap come from FR-DLS-075 (spec 03 §5.1).
16. Island determinism, found by T25.06.05. LayerParams.Bounds is documented as page space, but the composite and outer-shadow scenes write the hint in local space inside PushTransform, so IslandBounds.ForCommand gives empty or truncated islands; the test applies the hint under the open transforms. Either the scene hints (S03.12) or spec 03's definition should change. Only scalar and 128-bit kernels exist, so 256 and 512 fall back to 128 and the hash file must grow with wider kernels.
17. The validator rejects cycles that run through a vector image. A background colour replaces the background of the display list but keeps its artifacts, and a translucent `BackgroundColor` is flattened onto white. The display-list text form cannot write `Link` commands.
