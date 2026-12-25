# 29. SVG and EMF export

Status: Draft 0.1 · Area code: SVG · Epic: [E29](../backlog/E29-svg-emf-export.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [12](12-fonts-text-layout.md), [14](14-pictures-imaging.md), [24](24-scene-construction.md), [25](25-raster-backend.md), [27](27-pdf-export.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- The SVG writer of `PowerSharp.Export.Svg`: one SVG document per slide, per shape (shape export) or per page of a layout, from display lists ([03](03-display-list.md)).
- SVG structure: units and sizing, `viewBox`, `<defs>`, deterministic IDs, gradients, patterns, clip paths, masks, filter-based effects or raster islands, images as data URIs or external files through an output target, text as `<text>` with positioned glyphs or as outlines, WOFF2/WOFF subset embedding or external fonts, links, accessibility markup, opt-in sanitized event attributes, shape and text-span formatting callbacks, and the `SlideImageFormat` choice used by HTML export ([30](30-web-exports.md)).
- The EMF writer: one EMF per slide or shape in EMF+ dual mode (EMF+ records with GDI fallback records) or in EMF+-only or GDI-only mode, from the same display lists.
- The `svg` and `emf` parameters of the shared `exportPresentation` request ([27](27-pdf-export.md) §12) and their preflight rules.

Out of scope:

- SVG and metafile import and interpretation ([14](14-pictures-imaging.md)); WMF export (P3, open question 6).
- Scene construction options that SVG options historically carried (3D text flattening, line-end cropping under arrowheads, ligature switching): they are scene options in `RenderOptions` ([24](24-scene-construction.md)); this chapter only maps them (section 11).
- HTML pages that embed SVG slides ([30](30-web-exports.md)).
- Animated SVG (SMIL or CSS): HTML5 export covers animation ([30](30-web-exports.md)).

## 2. Normative references

Latest-standards policy (ADR-0008): SVG 2 (W3C Candidate Recommendation, 2018 and later drafts) is normative for the `Svg2` profile; SVG 1.1 Second Edition is the compatibility baseline (`Svg11` profile, default).

- W3C SVG 1.1 (Second Edition, 2011): §5 (document structure, `svg`, `g`, `defs`, `symbol`, `use`, `title`, `desc`), §7 (coordinate systems, `viewBox`, `preserveAspectRatio`, units), §8 (paths), §10 (text, `text`, `tspan`, `x`/`y` lists), §11 (painting: fill, stroke, markers, `color-interpolation`), §13 (gradients and patterns), §14 (clipping, masking, `clip-path`, `mask`), §15 (filter effects), §17 (linking, `a`), §18 (scripting and event attributes), §20 (fonts, `@font-face`).
- W3C SVG 2: `href` without XLink, `fr` on `radialGradient`, `paint-order`, `vector-effect`, WAI-ARIA attributes.
- W3C CSS Masking Module Level 1 (`mask-type`, luminance computation), Filter Effects Module Level 1 (`color-interpolation-filters`, `feBlend` modes), Compositing and Blending Level 1 (`mix-blend-mode`, `isolation`).
- W3C WOFF File Format 2.0 (Recommendation 2024 edition) and WOFF 1.0; CSS Fonts Module Level 4 (`@font-face`, `src`, `format()`).
- W3C WAI-ARIA 1.2 and WAI-ARIA Graphics Module 1.0 (`graphics-document`, `graphics-symbol`, `img`), SVG Accessibility API Mappings.
- RFC 2397 (data URIs), RFC 4648 §4 (base64).
- [MS-EMF] (current revision): §2.3.1 header records (`EMR_HEADER` with extensions), §2.3.2 bitmap records (`EMR_STRETCHDIBITS`, `EMR_ALPHABLEND`), §2.3.3 clipping, §2.3.4 comment records (`EMR_COMMENT`, EMF+ comments), §2.3.5 drawing, §2.3.7 object creation (`EMR_CREATEBRUSHINDIRECT`, `EMR_EXTCREATEPEN`, `EMR_EXTCREATEFONTINDIRECTW`), §2.3.8 object manipulation, §2.3.10 path bracket records, §2.3.11 state records, §2.3.12 transform records.
- [MS-EMFPLUS] (current revision): §2.3 records (header, object, drawing, fill, clipping, state, transform, terminal server records not used), §2.2 objects (brush, pen, path, image, font, image attributes), §2.1 enumerations; EMF+ dual files.
- ISO/IEC 14496-22 / OpenType 1.9.1 (`fsType`, outlines), IEC 61966-2-1 (sRGB).

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Profile | `Svg11` (SVG 1.1 Second Edition features only, plus `vector-effect`, which every current browser supports) or `Svg2` (adds `href`, `fr`, `mix-blend-mode`, `isolation`, `mask-type`, `paint-order`, all `feBlend` modes). |
| Element marker | Display-list metadata that names the model element (shape, paragraph, run) that produced a range of commands, as an `ElementRef` ([38](38-ai-agent-interface.md) §4). Required for shape groups, IDs, callbacks and accessibility; requested from [03](03-display-list.md) and [24](24-scene-construction.md) (open question 1). |
| Text mode | `Text`: runs are SVG `<text>` with per-cluster positions in an embedded or linked font. `Outlines`: runs are glyph outline paths (reused through `<use>`), with accessible text kept separately. |
| Hybrid text | In `Text` mode, runs that browsers cannot be trusted to shape identically (complex scripts, vertical text, OpenType features that change glyph selection) are written as outlines with an invisible overlay text (section 6.4). |
| Resource | An image or font written outside the SVG file through an `IExportOutput` ([27](27-pdf-export.md) §3.3) and referenced by URL. |
| Dual EMF | An EMF whose EMF+ records (inside `EMR_COMMENT` records) describe the drawing for EMF+ readers, followed by GDI records that describe it for GDI-only readers ([MS-EMFPLUS] dual mode). |

### 3.2 Invariants

1. All output comes from display lists, element markers, document properties and options (AP4).
2. Output is deterministic: IDs, attribute order, number formatting, resource names and font names derive from content and options (C8).
3. SVG output never contains `<script>`, `<foreignObject>`, external entity references, `javascript:` URLs or event attributes unless `AllowEventAttributes` is set and the handlers came from the typed API (section 8).
4. The `viewBox` is in points with the display-list origin (top-left, y down), so display-list coordinates are written unchanged.

### 3.3 SVG API sketch

```csharp
namespace PowerSharp.Export.Svg;

public static class SvgExport
{
    public static SvgExportResult SaveAsSvg(this Slide slide, Stream output, SvgExportOptions? options = null, CancellationToken ct = default);
    public static SvgExportResult SaveAsSvg(this Shape shape, Stream output, SvgExportOptions? options = null, CancellationToken ct = default);
    public static SvgDeckExportResult SaveAsSvg(this Presentation presentation, IExportOutput output, SvgDeckOptions? options = null, CancellationToken ct = default);
    public static string ToSvgString(this Slide slide, SvgExportOptions? options = null);   // convenience for inline HTML
}

public sealed record SvgExportOptions
{
    public static SvgExportOptions Default { get; }     // text with embedded WOFF2 subsets, filters, data URIs
    public static SvgExportOptions Simple { get; }      // maximum compatibility: no filters or masks (raster islands), system fonts
    public static SvgExportOptions Wysiwyg { get; }     // identical appearance everywhere: text as outlines, effects as islands

    public SvgProfile Profile { get; init; } = SvgProfile.Svg11;                // Svg11, Svg2
    public SvgSizing Size { get; init; } = new();
    public SvgTextMode Text { get; init; } = SvgTextMode.Text;                  // Text, Outlines
    public SvgFontMode Fonts { get; init; } = SvgFontMode.EmbedWoff2;           // EmbedWoff2, EmbedWoff, Link, SystemOnly
    public SvgEffectsMode Effects { get; init; } = SvgEffectsMode.Filters;      // Filters, RasterIslands, Drop
    public SvgResourceMode Images { get; init; } = SvgResourceMode.DataUri;     // DataUri, External
    public IExportOutput? Resources { get; init; }                              // required for External images and Link fonts
    public Func<SvgResource, string>? ResourceUrl { get; init; }                // href for a saved resource; default: relative path
    public int JpegQuality { get; init; } = 95;                                 // 1..100
    public float? SufficientResolution { get; init; } = 220f;                   // DPI at placed size, 36..2400; null = keep
    public bool DeleteCroppedAreas { get; init; } = true;                       // materialize crops instead of clipping
    public bool MetafilesAsImages { get; init; }                                // EMF/WMF as PNG instead of vector groups
    public float MetafileRasterDpi { get; init; } = 220f;                       // 72..1200
    public float RasterIslandDpi { get; init; } = 220f;                         // 72..1200
    public bool SplitRectGradients { get; init; } = true;                       // exact wedge decomposition; false = raster island
    public string IdPrefix { get; init; } = "";                                 // ^[A-Za-z][A-Za-z0-9_-]{0,31}$ or empty
    public int CoordinateDecimals { get; init; } = 3;                           // 0..6
    public bool Accessibility { get; init; } = true;                            // Enhancement: title, roles, labels (section 6.7)
    public bool Responsive { get; init; }                                       // width/height 100%, preserveAspectRatio xMidYMid meet
    public SvgShapeExportOptions ShapeExport { get; init; } = new();
    public SvgCallbacks? Callbacks { get; init; }
    public bool AllowEventAttributes { get; init; }                             // opt-in; handlers only from callbacks
    public RenderOptions Rendering { get; init; } = RenderOptions.Default;     // chapter 24 (ink, ligatures, 3D text, line-end cropping)
    public ExportRuntimeOptions Runtime { get; init; } = new();
    public void Validate();
}
public enum SvgProfile { Svg11, Svg2 }
public enum SvgTextMode { Text, Outlines }
public enum SvgFontMode { EmbedWoff2, EmbedWoff, Link, SystemOnly }
public enum SvgEffectsMode { Filters, RasterIslands, Drop }
public enum SvgResourceMode { DataUri, External }

public sealed record SvgSizing(SvgUnit Unit = SvgUnit.Pixel, float EmSizePoints = 12f, float PixelsPerInch = 96f);
public enum SvgUnit { Inch, Centimeter, Millimeter, Point, Pica, Em, Ex, Pixel, Percent }

public sealed record SvgShapeExportOptions(bool UseFrameSize = false, bool UseFrameRotation = true);

public sealed record SvgDeckOptions
{
    public SvgExportOptions Svg { get; init; } = SvgExportOptions.Default;
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;
    public PageLayoutOptions Layout { get; init; } = PageLayoutOptions.Slides;
    public string FileNamePattern { get; init; } = "slide-{0}.svg";             // {0} = slide number
    public bool SharedResources { get; init; } = true;                          // one image/font file per resource across slides
}

public sealed record SvgResource(SvgResourceKind Kind, string SuggestedPath, string MediaType, BlobId Content);
public enum SvgResourceKind { Image, Font }

// Callbacks: the PowerSharp design for shape and text-span formatting (replaces controller interfaces).
public sealed record SvgCallbacks(Action<SvgShapeContext>? OnShape = null, Action<SvgTextSpanContext>? OnTextSpan = null);

public sealed class SvgShapeContext
{
    public ElementRef Ref { get; }
    public Shape Shape { get; }                       // read-only use; mutating the model during export throws
    public string Id { get; set; }                    // validated XML name, unique per document
    public void AddClass(string className);           // CSS class token
    public void SetData(string name, string value);   // data-* attribute; name ^[a-z][a-z0-9-]*$
    public void SetAriaLabel(string label);
    public void SetEventHandler(SvgEvent svgEvent, string script);  // written only with AllowEventAttributes
}
public sealed class SvgTextSpanContext
{
    public ElementRef Ref { get; }                    // run ref (…/para:n/run:m)
    public TextRun Run { get; } public Paragraph Paragraph { get; } public TextBody TextBody { get; }
    public string Id { get; set; }
    public void AddClass(string className);
    public void SetData(string name, string value);
}

public enum SvgEvent
{
    OnFocusIn, OnFocusOut, OnActivate, OnClick, OnMouseDown, OnMouseUp, OnMouseOver, OnMouseMove, OnMouseOut,
    OnLoad, OnUnload, OnAbort, OnError, OnResize, OnScroll, OnZoom, OnBegin, OnEnd, OnRepeat,
}

// Slide image choice for HTML export (chapter 30).
public abstract record SlideImageFormat
{
    public static SlideImageFormat Svg(SvgExportOptions? options = null);
    public static SlideImageFormat Bitmap(float scale = 1f, RasterFormat format = RasterFormat.Png);  // chapter 25 formats
}

public sealed record SvgExportResult(ExportSummary Summary, string? Id, SvgExportStatistics Statistics);
public sealed record SvgDeckExportResult(ExportSummary Summary, IReadOnlyList<string> Files);
public sealed record SvgExportStatistics(int Elements, int Gradients, int Filters, int RasterIslands, int ImagesEmbedded,
    int ImagesExternal, int FontsEmbedded, int OutlinedRuns, int EventHandlersWritten, int EventHandlersDropped);
```

### 3.4 EMF API sketch

```csharp
public static class EmfExport
{
    public static EmfExportResult SaveAsEmf(this Slide slide, Stream output, EmfExportOptions? options = null, CancellationToken ct = default);
    public static EmfExportResult SaveAsEmf(this Shape shape, Stream output, EmfExportOptions? options = null, CancellationToken ct = default);
    public static EmfDeckExportResult SaveAsEmf(this Presentation presentation, IExportOutput output, EmfDeckOptions? options = null, CancellationToken ct = default);
}

public sealed record EmfExportOptions
{
    public EmfMode Mode { get; init; } = EmfMode.Dual;                          // Dual, EmfPlusOnly, GdiOnly
    public EmfTextMode Text { get; init; } = EmfTextMode.Outlines;              // Outlines, Glyphs
    public float ReferenceDpi { get; init; } = 600f;                            // reference device resolution, 72..600
    public float RasterIslandDpi { get; init; } = 220f;                         // 72..1200
    public EmfImageCompression Images { get; init; } = EmfImageCompression.Png; // Png, Jpeg (EMF+ bitmaps; GDI records are always DIBs)
    public int JpegQuality { get; init; } = 95;
    public float? SufficientResolution { get; init; } = 220f;
    public string? Description { get; init; }                                   // null = "PowerSharp" + slide title
    public SvgShapeExportOptions ShapeExport { get; init; } = new();
    public RenderOptions Rendering { get; init; } = RenderOptions.Default;
    public ExportRuntimeOptions Runtime { get; init; } = new();
}
public enum EmfMode { Dual, EmfPlusOnly, GdiOnly }
public enum EmfTextMode { Outlines, Glyphs }
public enum EmfImageCompression { Png, Jpeg }
public sealed record EmfDeckOptions   // init-only properties Emf, Pages (all) and FileNamePattern ("slide-{0}.emf"), like SvgDeckOptions
public sealed record EmfExportResult(ExportSummary Summary, int EmfPlusRecords, int GdiRecords, int RasterIslands);
public sealed record EmfDeckExportResult(ExportSummary Summary, IReadOnlyList<string> Files);
public sealed class EmfPageExporter : IPageExporter;                        // format "emf"; options and the position of the slide
public static class SvgImageEmfExtensions                                   // FR-IMG-572
{
    public static EmfExportResult WriteAsEmf(this SvgImage image, Stream output, EmfExportOptions? options = null, IFontProvider? fonts = null, CancellationToken ct = default);
}
```

## 4. Functional requirements

### 4.1 Entry points, options and presets

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-SVG-001 | `PowerSharp.Export.Svg` MUST provide the SVG methods of section 3.3 (slide, shape, deck to an `IExportOutput`, `ToSvgString`) and the EMF methods of section 3.4, each with at most one options parameter and a `CancellationToken`. | P1 | M3 | A |
| IR-SVG-002 | `SvgExportOptions.Validate()` MUST reject `JpegQuality` outside 1–100, `SufficientResolution` outside 36–2400, `MetafileRasterDpi` and `RasterIslandDpi` outside 72–1200, `CoordinateDecimals` outside 0–6, an `IdPrefix` not matching `^[A-Za-z][A-Za-z0-9_-]{0,31}$`, `EmSizePoints` outside 1–144, `PixelsPerInch` outside 24–1200, and `Images = External` or `Fonts = Link` without `Resources`, each with an `ArgumentException` naming the property. | P1 | M3 | U |
| IR-SVG-003 | The presets `Default`, `Simple` and `Wysiwyg` MUST have exactly the settings of section 6.1. | P1 | M3 | U |
| IR-SVG-004 | `SvgExportResult`, `SvgDeckExportResult`, `EmfExportResult` and `EmfDeckExportResult` MUST report the summary, file list and statistics of sections 3.3 and 3.4. | P1 | M3 | U |
| IR-SVG-005 | `SlideImageFormat.Svg(options)` and `SlideImageFormat.Bitmap(scale, format)` MUST exist for HTML export, with `scale` in 0.1–10 and `format` one of the raster formats of [25](25-raster-backend.md). | P1 | M3 | U |
| IR-SVG-006 | The SVG and EMF exporters MUST implement `IPageExporter` and be reachable from `PowerSharp.Conversion` without reflection; writer types MUST be internal. | P1 | M3 | U |
| FR-SVG-001 | Default options MUST produce documents that are well-formed XML, conform to SVG 1.1 Second Edition structure, and render in the conformance browser set within RR-SVG-001. | P1 | M3 | C, V |
| FR-SVG-002 | Exporting MUST NOT change the presentation; when `Presentation.Version` changes during an export (for example a callback mutates the model), the export MUST fail with `PS2901`. | P1 | M3 | U |
| FR-SVG-003 | Deck export MUST write one file per page named by `FileNamePattern` (with `{0}` the slide number, or the page number for notes and handout layouts) through the output, follow the page selection and hidden-slide rules of [27](27-pdf-export.md) §4.2, and return the file list in page order. | P1 | M3 | U |
| FR-SVG-004 | Identical display lists, options and fonts MUST produce byte-identical SVG and EMF files, including deck exports with any `MaxDegreeOfParallelism`. | P1 | M3 | U |
| FR-SVG-005 | Standalone SVG files MUST be UTF-8 without BOM with the declaration `<?xml version="1.0" encoding="UTF-8"?>` and no DOCTYPE; `ToSvgString` MUST omit the declaration so the result can be inlined in HTML. | P1 | M3 | U |
| FR-SVG-006 | Deck exports MUST report progress per page and honour cancellation between pages and inside font and image encoding. | P1 | M3 | U |

### 4.2 Document structure, sizing and identifiers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SVG-010 | The root `<svg>` MUST carry `xmlns`, `xmlns:xlink` when the profile writes `xlink:href`, `version="1.1"` (Svg11 only), `width` and `height` in the sizing unit, `viewBox="0 0 W H"` in points, and the document language as `xml:lang` (Svg11) or `lang` (Svg2). | P1 | M3 | C |
| FR-SVG-011 | Sizes MUST convert from points as: `in` = pt/72; `cm` = pt × 2.54/72; `mm` = pt × 25.4/72; `pt` = pt; `pc` = pt/12; `px` = pt × `PixelsPerInch`/72; `em` = pt/`EmSizePoints`; `ex` = pt/(`EmSizePoints`/2); `Percent` writes `100%` for both. | P1 | M3 | U |
| FR-SVG-012 | With `Responsive`, the root MUST use `width="100%"`, `height="100%"` and `preserveAspectRatio="xMidYMid meet"`. | P1 | M3 | U |
| FR-SVG-013 | All definitions MUST be in one `<defs>` element placed after `<title>` and `<desc>` and before the content, in first-use order; the writer MUST buffer one page (bounded by the page) to place definitions first. | P1 | M3 | U |
| FR-SVG-014 | Generated IDs MUST be `{prefix}{kind}{n}` with kinds `lg` (linear gradient), `rg` (radial gradient), `pt` (pattern), `cp` (clip path), `mk` (mask), `fl` (filter), `im` (image), `sy` (shared sub-list), `gl` (glyph), numbered from 1 per kind in first-use order. | P1 | M3 | U |
| FR-SVG-015 | Each shape's element marker MUST produce a `<g>` with `id="{prefix}s{slideId}-{shapeId}"` and, as an Enhancement, `data-ref` holding the shape's `ElementRef`, so agents and scripts can map SVG elements back to the deck. | P1 | M3 | U |
| FR-SVG-016 | IDs set by callbacks MUST be valid XML names (an invalid value throws `ArgumentException` at the setter); a callback ID that collides with an existing ID MUST get a `-2`, `-3`, … suffix with `PS2902` (warning). | P1 | M3 | U |
| FR-SVG-017 | The page background MUST be a `<rect>` covering the `viewBox`; artifact content (backgrounds, master decoration, slide numbers, frames) MUST be wrapped in groups with `aria-hidden="true"` when `Accessibility` is on. | P1 | M3 | U |
| FR-SVG-018 | Coordinates MUST be written with `CoordinateDecimals` fractional digits and matrices with 6, culture-invariant, without exponents or trailing zeros. | P1 | M3 | U |
| FR-SVG-019 | Text and attribute values MUST be XML-escaped, and characters not allowed in XML 1.0 MUST be removed with `PS2903` (info). | P1 | M3 | U |

### 4.3 Geometry, paints and strokes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SVG-020 | Paths MUST be `<path d="…">` with absolute `M`, `L`, `Q`, `C` and `Z` commands; closed axis-aligned rectangles SHOULD be `<rect>`. | P1 | M3 | U |
| FR-SVG-021 | EvenOdd fills MUST set `fill-rule="evenodd"`; NonZero is the default and MUST be omitted. | P1 | M3 | U |
| FR-SVG-022 | `PushTransform` MUST open `<g transform="matrix(a b c d e f)">`, folding consecutive transforms without other state. | P1 | M3 | U |
| FR-SVG-023 | `PushClip` MUST reference a `<clipPath clipPathUnits="userSpaceOnUse">` holding the path with `clip-rule`; `PushClipGlyphs` MUST use the glyph outlines as clip paths. | P1 | M3 | U, V |
| FR-SVG-024 | Solid paints MUST be written as `fill`/`stroke` `#rrggbb` with `fill-opacity`/`stroke-opacity` when alpha is below 1. | P1 | M3 | U |
| FR-SVG-025 | Strokes MUST write `stroke-width`, `stroke-linecap` (`butt`, `round`, `square`), `stroke-linejoin` (`miter`, `round`, `bevel`), `stroke-miterlimit` (always, because the SVG default is 4 and the display-list default is 10), `stroke-dasharray` and `stroke-dashoffset`; a dashed stroke with `CapsOnDashes = false` MUST be converted to an outline fill. Of a dashed stroke that is written as an outline, only the dashes near the page are kept, and a stroke with more than 50,000 dashes there is a raster island (FR-SVG-047), because a tiny dash on a long line would otherwise need gigabytes. The EMF export does the same. | P1 | M3 | U, V |
| FR-SVG-026 | Hairlines MUST be written as `stroke-width="1"` with `vector-effect="non-scaling-stroke"`. | P1 | M3 | V |
| FR-SVG-027 | `LinearGradientPaint` MUST be a `<linearGradient gradientUnits="userSpaceOnUse">` with `x1`, `y1`, `x2`, `y2`, `gradientTransform`, `spreadMethod` (`pad`, `repeat`, `reflect`) and `<stop>` elements with `offset`, `stop-color` and `stop-opacity`; `LinearSrgb` interpolation MUST be approximated with inserted stops as in [27](27-pdf-export.md) FR-PDF-116. | P1 | M3 | U, V |
| FR-SVG-028 | `RadialGradientPaint` MUST be a `<radialGradient gradientUnits="userSpaceOnUse">` with `cx`, `cy`, `r`, `fx`, `fy` and, under Svg2, `fr`; a non-zero focal radius under Svg11 or a focal point outside the end circle MUST make the fill a raster island. | P1 | M3 | V |
| FR-SVG-029 | `RectGradientPaint` MUST be written with `RectGradientDecomposition` ([27](27-pdf-export.md) §6.6) as clipped linear gradients plus a focus fill when `SplitRectGradients` is true, and as a fill-only raster island otherwise. | P1 | M3 | V |
| FR-SVG-030 | `ShapeGradientPaint` MUST be a fill-only raster island clipped to the path. | P1 | M3 | V |
| FR-SVG-031 | `PatternPaint` and tiled `ImagePaint` MUST be `<pattern patternUnits="userSpaceOnUse">` with `x`, `y`, `width`, `height` and `patternTransform`; flip modes MUST use tiles of two or four mirrored copies; `ImagePaint` mode None MUST be a clipped image. A tile whose width or height is written as 0 at the coordinate precision is a raster island. | P1 | M3 | V |
| FR-SVG-032 | Structurally equal gradients, patterns, clip paths, masks and filters MUST be defined once per document. | P1 | M3 | U |
| FR-SVG-033 | A sub-list drawn more than once in a document MUST be defined once in `<defs>` and drawn with `<use>`; a sub-list drawn once MUST be inlined. | P1 | M3 | U |

### 4.4 Layers, masks and effects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SVG-040 | Layer opacity MUST be written as `opacity` on the layer's `<g>`. | P1 | M3 | V |
| FR-SVG-041 | Under Svg2, blend modes MUST be written as `mix-blend-mode` with `isolation: isolate` on isolated layers; under Svg11, layers with a non-Normal blend MUST be raster islands that include their backdrop. | P1 | M3 | V |
| FR-SVG-042 | Alpha masks MUST be written as `<mask maskUnits="userSpaceOnUse">` with `mask-type="alpha"` (Svg2) or, under Svg11, with the mask content filtered to white carrying the source alpha (section 6.3). | P1 | M3 | V |
| FR-SVG-043 | Luminosity masks MUST be written as masks with `color-interpolation="sRGB"` whose content is filtered to gray with the coefficients 0.30, 0.59 and 0.11 (section 6.3), so mask values match the display list in every browser. | P1 | M3 | V |
| FR-SVG-044 | With `Effects = Filters`, each effect stack MUST become one `<filter filterUnits="userSpaceOnUse" color-interpolation-filters="sRGB">` built from the primitives of section 6.5 for outer shadows without scale or skew, inner shadows, glow, soft edges, blur and fill overlays with blend modes the profile's `feBlend` supports; reflections, scaled or skewed shadows and other fill-overlay blends MUST be raster islands. | P1 | M3 | V |
| FR-SVG-045 | With `Effects = RasterIslands` every effect stack MUST be a raster island; with `Effects = Drop` effects MUST be omitted with `PS2904` (info) once per effect kind. | P1 | M3 | U |
| FR-SVG-046 | Filter regions MUST be the layer bounds grown by the effect extents (three standard deviations of blur, shadow offsets, glow radius) in user space. | P1 | M3 | U |
| FR-SVG-047 | Raster islands MUST be PNG images with alpha drawn with `<image>`, rendered at `RasterIslandDpi` within the pixel limit of [05](05-diagnostics-limits-resources.md) (`PS2905` when reduced) and deduplicated by pixel hash. An island holds one layer with its content, or one fill, stroke or image; a sub-list with a layer that needs an island is one island as a whole. A picture in a stretched or skewed space is made along the axes of the page when that takes less than half of the pixels. | P1 | M3 | U |
| FR-SVG-048 | Glyph runs inside raster islands MUST be repeated as invisible text (`fill-opacity="0"`) over the island so they stay selectable and searchable. | P2 | M3 | U |
| FR-SVG-049 | The SVG backend MUST declare `RectGradients`, `PatternPaint`, `ImageTiling`, `Links`, `Isolation` and `SoftMasks`, plus `TextAsGlyphs` in Text mode, `Effects` in Filters mode and `BlendModes` under Svg2; it MUST never declare `ShapeGradients`. | P1 | M3 | U |

### 4.5 Images

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SVG-050 | `DrawImage` MUST become `<image x="0" y="0" width="1" height="1" preserveAspectRatio="none" transform="matrix(…)">` with `xlink:href` (Svg11) or `href` (Svg2), `opacity` when below 1, and `image-rendering="optimizeSpeed"` (Svg11) or `pixelated` (Svg2) for nearest-neighbour interpolation. | P1 | M3 | U, V |
| FR-SVG-051 | Data-URI images MUST be `data:image/png;base64,…` or `data:image/jpeg;base64,…` with RFC 4648 base64 and no line breaks. | P1 | M3 | U |
| FR-SVG-052 | External images MUST be written through `Resources` as `images/<sha256-12>.png` or `.jpg` and referenced by the `ResourceUrl` result (default: the percent-encoded relative path); deck exports with `SharedResources` MUST write each image once for all pages, and once more only for a page that needs more pixels than the file has (`SufficientResolution`). | P1 | M3 | U |
| FR-SVG-053 | JPEG pass-through MUST follow the eligibility of [27](27-pdf-export.md) FR-PDF-142; other images MUST be PNG, or JPEG at `JpegQuality` for JPEG sources that need processing; `SufficientResolution` MUST apply as in FR-PDF-149, keeping the ratio of the sides. A JPEG that an EXIF orientation turns, and a PNG with chunks other than IHDR, PLTE, tRNS, IDAT, IEND, pHYs and sRGB, MUST be decoded instead of copied, because browsers show them differently. | P1 | M3 | U |
| FR-SVG-054 | Enhancement: `DeleteCroppedAreas` MUST default to true so cropped-away picture areas are never present in the output; for a vector picture whose crop hides content this means a raster picture of the visible part, without invisible text; when false, the full image is written with a clip and the API documentation warns that hidden areas remain recoverable. | P1 | M3 | U |
| FR-SVG-055 | An image drawn more than once in a document MUST be defined once in `<defs>` and drawn with `<use>`. | P2 | M3 | U |
| FR-SVG-056 | Vector images MUST be inlined as groups of their sub-list (never by copying source SVG markup, so scripts in source SVG cannot reach the output); with `MetafilesAsImages`, EMF and WMF sources MUST be PNG at `MetafileRasterDpi`. | P1 | M3 | U, V |
| FR-SVG-057 | Images with ICC profiles or CMYK data MUST be converted to sRGB before encoding. | P1 | M3 | V |

### 4.6 Text and fonts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SVG-060 | In Text mode, each glyph run MUST become a `<text>` element containing one `<tspan>` per run (the target of `OnTextSpan`), with positions per section 6.4, `font-family`, `font-size` in user units, paint attributes and `xml:space="preserve"` (Svg11) or `white-space: pre` (Svg2). | P1 | M3 | U |
| FR-SVG-061 | Positions MUST be absolute per cluster: consecutive single-character clusters share one `<tspan>` with an `x` list, and each multi-character cluster gets its own `<tspan>` with one `x` value, so ligatures and combining marks shape within their cluster (section 6.4). | P1 | M3 | U, V |
| FR-SVG-062 | Embedded fonts MUST use unique family names `{prefix}ft{n}` declared with `font-weight: normal` and `font-style: normal`; text MUST set `font-synthesis: none`; synthetic bold MUST be a stroke of the run's width in the fill color with round joins, and synthetic oblique a skew transform about the baseline. | P1 | M3 | V |
| FR-SVG-063 | `SystemOnly` MUST write the face's family name followed by the layout fallback families and a generic family, with `font-weight` and `font-style` from the face, and no font data. | P2 | M3 | U |
| FR-SVG-064 | `EmbedWoff2` and `EmbedWoff` MUST embed per-document subsets encoded by [12](12-fonts-text-layout.md) in an `@font-face` rule inside a `<style>` element in `<defs>` (CDATA), with `src: url(data:font/woff2;base64,…) format("woff2")` or `font/woff`; `Link` MUST write font files through `Resources` as `fonts/<family>.woff2` (one per face for the whole deck when `SharedResources`) and reference them by URL. | P1 | M3 | U |
| FR-SVG-065 | Text-mode subsets MUST contain a `cmap` entry for every character used and the glyph substitution lookups needed for the multi-character clusters written as text, so browsers reproduce the layout's glyphs. | P1 | M3 | U |
| FR-SVG-066 | Fonts that may not be embedded (restricted license only or bitmap-only `fsType`) MUST NOT be embedded or linked; their runs MUST be written as outlines with accessible text; the no-subsetting bit MUST embed the full font. | P1 | M3 | U |
| FR-SVG-067 | In Outlines mode, each glyph MUST be defined once per document as an em-normalized path (`{prefix}gl{n}`, y down) and drawn with `<use>` and a transform for em size, position and skew, with the run's paints on the enclosing group. | P1 | M3 | U, V |
| FR-SVG-068 | Enhancement: with `Accessibility`, every outlined run MUST get an invisible `<text>` overlay (`fill-opacity="0"`, `textLength` equal to the run's advance width, `lengthAdjust="spacingAndGlyphs"`) holding its source text, so outlined text stays selectable, searchable and readable by assistive technology. | P1 | M3 | U |
| FR-SVG-069 | In Text mode, runs containing complex-script characters (Arabic, Syriac, Thaana, N'Ko, Hebrew with marks, Indic, Sinhala, Thai, Lao, Khmer, Myanmar, Tibetan, Mongolian), vertical runs and runs whose cluster map shows contextual glyph substitution other than standard Latin ligatures MUST be written as outlines with the accessible overlay, with `PS2906` (info) once per export. | P1 | M3 | V |
| FR-SVG-070 | Color glyphs MUST be written as layered outline paths or images with the accessible overlay. | P2 | M3 | V |
| FR-SVG-071 | Glyph 0 MUST be written as an outline path. | P2 | M3 | U |
| FR-SVG-072 | Text elements MUST carry `xml:lang` (Svg11) or `lang` (Svg2) when the run language differs from the document language. | P1 | M3 | U |

### 4.7 Links, accessibility, callbacks and event attributes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SVG-080 | A `Link` command MUST become an `<a>` element (`xlink:href` or `href`) wrapping a copy of the region path with `fill="#000"`, `fill-opacity="0"` and `pointer-events="all"`. The SVG export writes the links of a page above its drawing, in the order of the display list; a page inside another export's document has none. With `Accessibility` the element MUST have an `aria-label`, the screen tip of the link or else its target, and in SVG 1.1 also `role="link"`, because checkers do not take `xlink:href` alone for a link (found by axe-core, T29.16.03). | P1 | M3 | U |
| FR-SVG-081 | `javascript:`, `vbscript:` and `data:` targets MUST be dropped with `PS2907` (warning) in every configuration; e-mail targets MUST become `mailto:` URIs; other URIs MUST be written percent-encoded. | P1 | M3 | U |
| FR-SVG-082 | In deck exports, slide targets and the named actions NextPage, PreviousPage, FirstPage and LastPage MUST resolve statically to the target page's file name (relative, or through `ResourceUrl`); in single-slide exports, slide targets, those actions and EndShow MUST be dropped with `PS2908` (info). | P1 | M3 | U |
| FR-SVG-083 | Enhancement: with `Accessibility`, the root MUST carry `role="graphics-document"`, `aria-roledescription="slide"` and `aria-labelledby` pointing at a `<title>` holding the slide title (or the fallback title of [27](27-pdf-export.md) FR-PDF-250). | P1 | M3 | U |
| FR-SVG-084 | With `Accessibility`, groups for pictures, charts, SmartArt and other graphics with alternate text MUST carry `role="img"` and `aria-label`; decorative elements MUST carry `aria-hidden="true"`. | P1 | M3 | U |
| FR-SVG-085 | Document order MUST follow display-list order, which is the reading order scene construction emits, so assistive technology reads elements in slide order. | P1 | M3 | U |
| FR-SVG-086 | `OnShape` MUST be called once per shape group and `OnTextSpan` once per run `<tspan>`, in document order, before the element is written; an exception from a callback MUST abort the export as `SvgExportException` with `PS2909` and the element ref. | P1 | M3 | U |
| FR-SVG-087 | Callback values MUST be validated: class tokens `^[A-Za-z_][A-Za-z0-9_-]*$`, data names `^[a-z][a-z0-9-]*$` (written as `data-<name>`), ARIA labels any text (escaped); invalid values MUST throw `ArgumentException` at the call. | P1 | M3 | U |
| FR-SVG-088 | With `AllowEventAttributes`, handlers set through `SetEventHandler` MUST be written on the shape group as `onfocusin`, `onfocusout`, `onactivate`, `onclick`, `onmousedown`, `onmouseup`, `onmouseover`, `onmousemove`, `onmouseout`, `onload`, `onunload`, `onabort`, `onerror`, `onresize`, `onscroll`, `onzoom`, `onbegin`, `onend` or `onrepeat` with XML-escaped values; without it every handler MUST be dropped, with one `PS2910` (warning) per export and the count in the statistics. | P1 | M3 | U |
| FR-SVG-089 | The writer MUST NOT write `<script>`, `<foreignObject>`, `javascript:` URLs, external entity references or event attributes from any source other than `SetEventHandler`; handlers longer than 16 KiB MUST be rejected with `ArgumentException`. | P1 | M3 | U |

### 4.8 Shape export

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SVG-100 | `Shape.SaveAsSvg` and `Shape.SaveAsEmf` MUST render the shape alone (children, text, effects) through scene construction's shape page ([24](24-scene-construction.md)), with the `viewBox` (or EMF frame) equal to the shape's visual bounds including effects, or to its frame rectangle when `UseFrameSize` is true (content outside the frame clipped). | P1 | M3 | U, V |
| FR-SVG-101 | With `UseFrameRotation = false`, the shape MUST be rendered without its rotation (flips kept); with true it MUST be rendered rotated as on the slide. | P1 | M3 | V |
| FR-SVG-102 | Shape export MUST work for every shape kind (auto shapes, groups, pictures, tables, charts, SmartArt, OLE previews, media posters), resolving inheritance as on the slide. | P1 | M3 | V |
| FR-SVG-103 | The root group of a shape export MUST carry the shape's ID and `data-ref`, and its callbacks MUST run as in a slide export. | P2 | M3 | U |

### 4.9 EMF and EMF+

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SVG-110 | EMF files MUST start with `EMR_HEADER` (including the extension fields through `szlMicrometers`) and end with `EMR_EOF`, with exact `nBytes`, `nRecords` and `nHandles`. | P1 | M3 | U |
| FR-SVG-111 | `rclFrame` MUST be the page or shape bounds in 0.01 mm (inclusive-inclusive), `rclBounds` the bounds in reference-device pixels at `ReferenceDpi`, and `szlDevice`, `szlMillimeters` and `szlMicrometers` MUST describe a reference device at `ReferenceDpi` that holds the page and whose sides are multiples of 5 inches (127 mm), so that pixels and millimetres are both whole numbers and readers that take the size from them lose nothing. | P1 | M3 | U |
| FR-SVG-112 | The description MUST be `PowerSharp`, NUL, the `Description` option or slide title, NUL, NUL, in UTF-16LE. | P2 | M3 | U |
| FR-SVG-113 | In Dual mode, the first record after the header MUST be an `EMR_COMMENT` holding the EMF+ header (version 0xDBC01002, dual flag set, video-display reference, logical DPI equal to `ReferenceDpi`); each drawing operation MUST be written as EMF+ records in `EMR_COMMENT` records (identifier `EMF+`) followed by its GDI records; `EmfPlusEndOfFile` MUST precede `EMR_EOF`. | P1 | M3 | U |
| FR-SVG-114 | EmfPlusOnly mode MUST write the EMF+ header with the dual flag clear and no GDI drawing records; GdiOnly mode MUST write no EMF+ records. | P1 | M3 | U |
| FR-SVG-115 | EMF+ coordinates MUST be display-list points through `EmfPlusSetPageTransform` with unit Point and scale 1; GDI coordinates MUST be integers in 1/20 pt under `MM_ANISOTROPIC` with window extent = 1,440 units and viewport extent = `ReferenceDpi` pixels for each of the whole inches that hold the page. Inside a transform the unit is 1/20 pt divided by a power of two, so that enlarged content keeps RR-SVG-011 and shrunk content the 27-bit range of GDI. | P1 | M3 | U |
| FR-SVG-116 | `PushTransform` MUST map to `EmfPlusSave` + `EmfPlusMultiplyWorldTransform` (prepend) and to `EMR_SAVEDC` + `EMR_MODIFYWORLDTRANSFORM` (`MWT_LEFTMULTIPLY`); pops to `EmfPlusRestore` and `EMR_RESTOREDC` (−1). | P1 | M3 | U |
| FR-SVG-117 | Paths MUST become EMF+ path objects (float points, start, line and Bézier point types, close flags; quads as exact cubics) used by `EmfPlusFillPath` and `EmfPlusDrawPath`, and GDI path brackets (`EMR_BEGINPATH`, `EMR_MOVETOEX`, `EMR_POLYLINETO`, `EMR_POLYBEZIERTO`, `EMR_CLOSEFIGURE`, `EMR_ENDPATH`) with `EMR_FILLPATH` or `EMR_STROKEPATH`. | P1 | M3 | U |
| FR-SVG-118 | EvenOdd and NonZero MUST map to `EMR_SETPOLYFILLMODE` ALTERNATE (1) and WINDING (2). EMF+ path objects have no fill mode and players fill them by the even-odd rule ([MS-EMFPLUS] section 2.2.1.6 has no such field), so a NonZero path whose figures overlap MUST be written as its outline, which both rules fill alike. | P1 | M3 | U |
| FR-SVG-119 | Solid paints MUST be EMF+ solid brushes with ARGB color and GDI `EMR_CREATEBRUSHINDIRECT` (`BS_SOLID`); in Dual and GdiOnly modes, a fill or stroke of one color with alpha below 1 MUST be a picture of one pixel in that color, drawn with `EMR_ALPHABLEND` over the bounds and clipped to the path; it is exact and has no resolution, so it does not count as an island. | P1 | M3 | V |
| FR-SVG-120 | Strokes MUST be EMF+ pens (width in points, start and end caps Flat, Square, Round, joins Miter, Bevel, Round, miter limit, custom dash pattern and offset in multiples of the width, dash cap per `CapsOnDashes`) and GDI `EMR_EXTCREATEPEN` (`PS_GEOMETRIC`, end-cap and join flags, `PS_USERSTYLE` entries) with `EMR_SETMITERLIMIT`; round and square caps on dashes, dashes around closed figures (PowerPoint 16.0 build 20625 was seen to run them in the other direction) and figures without a length under round or square caps MUST use outline conversion in both record sets, dash offsets and patterns of more than 16 entries in the GDI records; hairlines MUST be width-0 EMF+ pens and `PS_COSMETIC` GDI pens. | P1 | M3 | V |
| FR-SVG-121 | Linear gradients MUST be EMF+ linear-gradient brushes whose rectangle and transform map the gradient line from start to end, with preset colors for more than two stops, `WrapModeTile` or `WrapModeTileFlipX` for repeat and reflect, and pad emulated by widening the rectangle to the fill's projected range with remapped stops (section 6.8). | P1 | M3 | V |
| FR-SVG-122 | Radial gradients with focal radius 0 and pad MUST be EMF+ path-gradient brushes with the center point at the focal point and preset colors in boundary-to-center order, whose boundary is the end circle enlarged from the focal point until it holds the painted area, with remapped stops, so that the area outside has the last color without a second fill and its seam; other radial cases MUST be raster islands. | P1 | M3 | V |
| FR-SVG-123 | Rectangle gradients MUST be EMF+ path-gradient brushes on the bounds, enlarged like the circle of FR-SVG-122, with focus scales for the focus rectangle: one brush without the seams of four clipped ones; shape gradients MUST be raster islands. | P1 | M3 | V |
| FR-SVG-124 | Pattern and tiled image paints MUST be EMF+ texture brushes with wrap modes Tile, TileFlipX, TileFlipY or TileFlipXY and a transform. | P1 | M3 | V |
| FR-SVG-125 | In Dual and GdiOnly modes, every non-solid paint MUST be a raster island of the fill clipped to the path in the GDI records. The island of a pattern MUST have a resolution at which the tile is a whole number of pixels, so that the distance of the tiles stays that of the page. | P1 | M3 | V |
| FR-SVG-126 | Images MUST be EMF+ bitmap image objects with PNG or JPEG data (JPEG passed through when eligible) drawn with `EmfPlusDrawImagePoints` for the destination parallelogram and source rectangle in pixels, with image opacity pre-multiplied into the pixels; GDI records MUST draw them with `EMR_STRETCHDIBITS` (opaque, 24-bit) or `EMR_ALPHABLEND` (32-bit premultiplied) under the image's world transform. | P1 | M3 | V |
| FR-SVG-127 | Text in Outlines mode MUST be glyph outline paths in both record sets; in Glyphs mode, runs in fonts from the system font provider MUST be `EmfPlusDrawDriverString` with an EMF+ font object, glyph indices and explicit positions, and GDI `EMR_EXTCREATEFONTINDIRECTW` with `EMR_EXTTEXTOUTW` (`ETO_GLYPH_INDEX`, dx array in logical units); runs in other fonts MUST fall back to outlines with `PS2912` (info). | P1 | M3 | V |
| FR-SVG-128 | Layers with opacity over more than one painting command, soft masks, blend modes and effects MUST be raster islands drawn with `EmfPlusDrawImagePoints` and `EMR_ALPHABLEND`; single-command layers MUST fold their opacity into the brush or pen alpha. | P1 | M3 | V |
| FR-SVG-129 | Clips MUST be `EmfPlusSetClipPath` (intersect) and GDI `EMR_SELECTCLIPPATH` (`RGN_AND`) inside save and restore records; glyph clips MUST use outline paths. | P1 | M3 | U |
| FR-SVG-130 | EMF+ object IDs MUST be allocated from the 64-entry object table by least-recently-used slot (ties to the lowest ID); GDI objects MUST be deleted with `EMR_DELETEOBJECT` when no longer selected; allocation MUST be deterministic. | P1 | M3 | U |
| FR-SVG-131 | EMF+ objects larger than 65,520 bytes MUST be split into continued object records that all have the continuation flag, the last one too, and start with the total size, as GDI+ writes them (FR-IMG-450). | P1 | M3 | U |
| FR-SVG-132 | EMF+ rendering hints MUST be set once: anti-aliasing on, text rendering anti-aliased, compositing quality default (high quality blends in linear light, [MS-EMFPLUS] section 2.1.1.6, which no slide does), pixel offset none, and, when they change, pixel offset half for images and texture brushes and none for all else, and the interpolation mode per image (Nearest → NearestNeighbor, Bilinear → Bilinear, Bicubic and HighQuality → HighQualityBicubic). Measured in PowerPoint 16.0 build 20625: with the offset half everything lies half a reference pixel too far to the upper left; without it images are sampled half a source pixel off. At the default 600 DPI the first error is 0.06 pt. | P2 | M3 | U |
| FR-SVG-133 | Links, structure tags and artifacts MUST be ignored in EMF output. | P1 | M3 | U |
| FR-SVG-134 | Every exported EMF MUST be re-read and rendered by the EMF/EMF+ interpreter of [14](14-pictures-imaging.md) in tests, through both the EMF+ and the GDI record paths, within RR-SVG-010. | P1 | M3 | V |

### 4.10 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SVG-150 | The `exportPresentation` envelope ([27](27-pdf-export.md) §12.2) with `format: "svg"` MUST accept the `svg` object of section 12.1, covering every `SvgExportOptions` and `SvgDeckOptions` capability except callbacks and event handlers. | P1 | M3 | U |
| FR-SVG-151 | `svg.shapes` MUST export each listed shape ref as its own file `shape-<slideId>-<shapeId>.svg`; refs that are not shapes of exported slides MUST fail with `PSA2901`. | P1 | M3 | U |
| FR-SVG-152 | `svg.shapeAttributes` MUST set IDs, classes, data attributes and ARIA labels per shape ref with the validation of FR-SVG-087; violations MUST fail with `PSA2902`. | P2 | M3 | U |
| FR-SVG-153 | Requests MUST NOT be able to set event attributes or scripts; a request containing event-handler fields MUST fail with `PSA2904`. This is a deliberate, documented exception to AI1, because handlers are code. | P1 | M3 | U |
| FR-SVG-154 | With `format: "emf"`, the envelope MUST accept the `emf` object of section 12.1 covering every `EmfExportOptions` capability; multi-page SVG or EMF exports to a single-file target MUST fail with `PSA2903`. | P1 | M3 | U |
| FR-SVG-155 | Preflight under `export:svg` and `export:emf` MUST run PSL2701, PSL2703, PSL2704 and PSL2709 of [27](27-pdf-export.md) and PSL2901–PSL2903 (section 12.3). | P2 | M3 | U |
| FR-SVG-156 | `describeExportFormats` MUST list `svg` (`image/svg+xml`) and `emf` (`image/emf`) with the schema IDs of their objects. | P1 | M3 | U |

## 5. Serialization mapping

### 5.1 Display list to SVG

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SVG-001 | `PushTransform`/`PopTransform` MUST map to `<g transform="matrix(m11 m12 m21 m22 m31 m32)">` … `</g>`. | P1 | M3 | U |
| SR-SVG-002 | `PushClip`/`PopClip` MUST map to `<g clip-path="url(#cpN)">` … `</g>` with `<clipPath id="cpN" clipPathUnits="userSpaceOnUse"><path d="…" clip-rule="evenodd or nonzero"/></clipPath>`. | P1 | M3 | U |
| SR-SVG-003 | `PushLayer`/`PopLayer` MUST map to `<g opacity="…" [style="mix-blend-mode:…; isolation:isolate"] [mask="url(#mkN)"] [filter="url(#flN)"]>` … `</g>`, or to a raster-island `<image>`. | P1 | M3 | U |
| SR-SVG-004 | `FillPath` MUST map to `<path d="…" fill="…" [fill-opacity] [fill-rule]/>`; `StrokePath` to `<path d="…" fill="none" stroke="…" stroke-width="…" …/>`. | P1 | M3 | U |
| SR-SVG-005 | `DrawImage` MUST map to the `<image>` of FR-SVG-050; `DrawGlyphRun` to `<text>`/`<tspan>` (Text mode) or `<use>` glyphs (Outlines); `DrawList` to an inline `<g>` or `<use href="#syN">`; `Link` to `<a>`. | P1 | M3 | U |
| SR-SVG-006 | `BeginTag`/`EndTag` and artifacts MUST map to accessibility attributes only (FR-SVG-083, FR-SVG-084, FR-SVG-017); element markers MUST map to shape groups and run spans. | P1 | M3 | U |
| SR-SVG-010 | `StrokeStyle` MUST map width → `stroke-width` (hairline: 1 with `vector-effect`); cap Flat, Round, Square → `stroke-linecap` `butt`, `round`, `square`; join Miter, Round, Bevel → `stroke-linejoin` `miter`, `round`, `bevel`; miter limit → `stroke-miterlimit`; dashes → `stroke-dasharray` and `stroke-dashoffset` (absolute). | P1 | M3 | U |
| SR-SVG-011 | Gradient extend Pad, Repeat, Reflect MUST map to `spreadMethod` `pad`, `repeat`, `reflect`; stops to `<stop offset stop-color stop-opacity>`; the paint transform to `gradientTransform`. | P1 | M3 | U |
| SR-SVG-012 | `ImagePaint` tile modes MUST map None → clipped image, Tile → pattern of one image, FlipX, FlipY, FlipXY → patterns of two or four mirrored images. | P1 | M3 | U |
| SR-SVG-013 | Blend modes MUST map to the CSS `mix-blend-mode` keywords `normal`, `multiply`, `screen`, `overlay`, `darken`, `lighten`, `color-dodge`, `color-burn`, `hard-light`, `soft-light`, `difference`, `exclusion`, `hue`, `saturation`, `color` and `luminosity` (Svg2). | P1 | M3 | U |

### 5.2 Display list to EMF+ and GDI records

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SVG-040 | Transforms MUST map to `EmfPlusSave`/`EmfPlusMultiplyWorldTransform`/`EmfPlusRestore` and `EMR_SAVEDC`/`EMR_MODIFYWORLDTRANSFORM`/`EMR_RESTOREDC`. | P1 | M3 | U |
| SR-SVG-041 | Fills MUST map to `EmfPlusFillPath` with a brush object and to a GDI path bracket with `EMR_SELECTOBJECT` of a brush and `EMR_FILLPATH`. | P1 | M3 | U |
| SR-SVG-042 | Strokes MUST map to `EmfPlusDrawPath` with a pen object and to a GDI path bracket with `EMR_SELECTOBJECT` of a pen and `EMR_STROKEPATH`. | P1 | M3 | U |
| SR-SVG-043 | Images MUST map to `EmfPlusObject` (image) with `EmfPlusDrawImagePoints`, and to `EMR_STRETCHDIBITS` or `EMR_ALPHABLEND`. | P1 | M3 | U |
| SR-SVG-044 | Glyph runs MUST map to paths (Outlines) or to `EmfPlusDrawDriverString` and `EMR_EXTTEXTOUTW` (Glyphs). | P1 | M3 | U |
| SR-SVG-045 | Clips MUST map to `EmfPlusSetClipPath` and `EMR_SELECTCLIPPATH`. | P1 | M3 | U |
| SR-SVG-046 | `StrokeStyle` caps Flat, Square, Round MUST map to EMF+ line caps Flat, Square, Round and GDI `PS_ENDCAP_FLAT`, `PS_ENDCAP_SQUARE`, `PS_ENDCAP_ROUND`; joins Miter, Bevel, Round to EMF+ joins Miter, Bevel, Round and GDI `PS_JOIN_MITER`, `PS_JOIN_BEVEL`, `PS_JOIN_ROUND`. | P1 | M3 | U |

## 6. Behaviour and algorithms

### 6.1 Presets

| Setting | `Default` | `Simple` | `Wysiwyg` |
|---|---|---|---|
| Profile | Svg11 | Svg11 | Svg11 |
| Text | Text (hybrid rule applies) | Text (hybrid rule applies) | Outlines |
| Fonts | EmbedWoff2 | SystemOnly | EmbedWoff2 (only for overlay text, which needs no font data) |
| Effects | Filters | RasterIslands | RasterIslands |
| Masks | vector masks | raster islands | vector masks |
| Hairlines | `vector-effect` | fixed 0.75 pt | `vector-effect` |
| Images | DataUri | DataUri | DataUri |
| Accessibility | on | on | on |

The SVG default profile is Svg11 because SVG 1.1 consumers (design tools, older renderers, print workflows) far outnumber full SVG 2 implementations; `Svg2` uses the newer features browsers support (open question 2).

### 6.2 Export pipeline

1. Validate options; build the page's display list (slide, layout page or shape page).
2. Walk the display list once, collecting definitions (gradients, patterns, clips, masks, filters, glyphs, shared sub-lists, images) and writing body markup into a buffer; call callbacks at shape groups and run spans.
3. Write the root element, `<title>`/`<desc>`, `<defs>` in first-use order (including the font `<style>`), then the buffered body.
4. Deck export: pages are processed in order (scene construction may run ahead in parallel); shared resources are written once through the output; font files in `Link` mode are written after the last page, because subsets grow across pages.

### 6.3 Mask filters

- Alpha mask under Svg11: the mask content is drawn through `<feColorMatrix type="matrix" values="0 0 0 0 1 0 0 0 0 1 0 0 0 0 1 0 0 0 1 0"/>` (white with the source alpha), so the luminance mask equals the alpha.
- Luminosity mask (both profiles): the content is drawn through `<feColorMatrix type="matrix" values="0.30 0.59 0.11 0 0 0.30 0.59 0.11 0 0 0.30 0.59 0.11 0 0 0 0 0 1 0"/>` inside a mask with `color-interpolation="sRGB"`. Gray values have the same luminance under any luminance coefficients that sum to 1, so every browser computes 0.30 R + 0.59 G + 0.11 B times alpha, matching PDF and the raster backend.
- Filters on masks use `color-interpolation-filters="sRGB"`.

### 6.4 Text positioning and the hybrid rule

1. Decide the run's form: outlines when the text mode is Outlines, the font may not be embedded, or the hybrid rule of FR-SVG-069 applies (script detection through the Unicode data of [12](12-fonts-text-layout.md)); otherwise text.
2. Split the run into segments: consecutive clusters of one BMP character each form one segment with an `x` list (one value per character); every multi-character cluster and every supplementary-plane character forms its own segment with one `x` value.
3. Write `<text>` with the font and paint attributes, the run `<tspan>` (ID, classes and data from `OnTextSpan`), and one inner `<tspan x="…">` per segment; per-glyph vertical offsets become `y` lists in the same segments.
4. Absolute `x` values start new text chunks, so shaping happens only within a segment: Latin ligatures and combining marks are shaped by the browser inside their cluster, and no positioning drifts across clusters.
5. Outlines: each glyph is drawn with `<use href="#glN" transform="matrix(s 0 k·s s x y)">`, where s is the em size divided by the normalization of 1,000 units per em and k the oblique skew; the accessible overlay of FR-SVG-068 follows.

### 6.5 Effect filters

Each graph uses `filterUnits` and `primitiveUnits` `userSpaceOnUse` and `color-interpolation-filters="sRGB"`. Composition follows [03](03-display-list.md) §4.5: soft edge, blur, inner shadow and fill overlay modify the content; the final `feMerge` stacks outer shadow, glow and the modified content (reflections are raster islands).

| Effect | Filter primitives |
|---|---|
| Blur (radius ρ) | `feGaussianBlur in="SourceGraphic" stdDeviation="ρ/2"` (exact: σ = ρ/2) |
| Outer shadow (color c, blur ρ, distance d, direction θ) | `feGaussianBlur in="SourceAlpha" stdDeviation="ρ/2"` → `feOffset dx="d·cosθ" dy="d·sinθ"` → `feFlood flood-color flood-opacity` → `feComposite operator="in"` |
| Inner shadow | `feComponentTransfer` inverting `SourceAlpha` → offset → blur → flood → `feComposite operator="in"` with the blur, then `operator="atop"` over the content |
| Glow (color, radius r) | `feComponentTransfer` making every drawn pixel opaque → `feMorphology operator="dilate"` with r/2 → `feGaussianBlur stdDeviation="r/4"` → flood → `feComposite operator="in"` |
| Soft edge (radius r) | the same opaque alpha → `feMorphology operator="erode"` with 0.885·r → `feGaussianBlur stdDeviation="r/3"` → `feComposite in="SourceGraphic" operator="in"` |
| Fill overlay (solid paint of alpha a, blend) | opaque `feFlood` → `feBlend mode` with the content → `feComposite operator="in"` with the content → for a below 1 `feComposite operator="arithmetic" k2="a" k3="1-a"` with the content |

The factors are those of the raster backend ([25](25-raster-rendering.md) §6.7). `feMorphology` works with a rectangle where the raster backend works with a disc, so four rectangles inscribed in the disc are used, merged for a dilation and intersected for an erosion. Every primitive names its inputs and its result. Lengths are measured on the page and converted to the space of the layer; a layer in a skewed or unevenly scaled space, a blur with `growBounds` off and an overlay whose paint is not solid are raster islands.

### 6.6 Resources and naming

- Images: `images/<first 12 hex digits of SHA-256>.png` or `.jpg`.
- Fonts (`Link`): `fonts/<family>.woff2` (or `.woff`), family `{prefix}ft<first 8 hex digits of the face identity hash>` in deck exports so names are stable across pages.
- `ResourceUrl` receives the resource with its suggested path and returns the `href`; the default is the path, percent-encoded per segment.
- Deck file names come from `FileNamePattern` with the slide number; collisions (two layouts producing the same number) get `-2`, `-3` suffixes.

### 6.7 Accessibility markup

- Root: `role="graphics-document"`, `aria-roledescription="slide"`, `<title id="{prefix}title">` with the slide title, `aria-labelledby` pointing at it, and `lang`.
- Shapes: text shapes need no role (their text is read in order); pictures, charts, SmartArt and graphic frames with alternate text get `role="img"` and `aria-label`; decorative content and artifacts get `aria-hidden="true"`; group shapes get `role="group"` with `aria-label` when they have alternate text.
- Outlined text keeps an invisible overlay text so screen readers, search and selection work.

### 6.8 EMF+ gradient emulation

- Linear: with axis P0 → P1 of length L and angle θ, project the fill bounds onto the axis to get [t_min, t_max] (at least [0, 1]); the brush rectangle is (t_min·L, 0, (t_max − t_min)·L, 1) in an axis frame placed by a transform (rotate θ, translate P0, then the paint transform); stops are remapped with offset' = (offset − t_min) / (t_max − t_min) and padded with the end colors at 0 and 1 as preset colors. Repeat uses a one-period rectangle with `WrapModeTile`, reflect `WrapModeTileFlipX`.
- Radial: the boundary is the end circle under the paint transform, enlarged by the factor k ≥ 1 from the focal point so that it holds the fill bounds; the center point is the focal point; stops are remapped with offset' = offset / k and padded with the last color, and preset colors use position = 1 − offset' (path gradients run from the boundary to the center). A rectangle gradient does the same with its bounds, enlarged from the focus rectangle, and focus scales.

### 6.9 EMF record order

`EMR_HEADER`; the EMF+ header comment; the initial GDI state (`EMR_SETMAPMODE`, `EMR_SETWINDOWEXTEX`, `EMR_SETVIEWPORTEXTEX`, `EMR_SETBKMODE` transparent, `EMR_SETPOLYFILLMODE`, `EMR_SETMITERLIMIT`, `EMR_SETSTRETCHBLTMODE` HALFTONE with `EMR_SETBRUSHORGEX`) and EMF+ state (page transform and rendering hints); the background; then each display-list command as its EMF+ records followed by its GDI records; `EmfPlusEndOfFile`; `EMR_EOF`.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-SVG-001 | SVG pages of the visual corpus rendered at 150 DPI in Chromium, Firefox and WebKit MUST reach SSIM ≥ 0.97 (median) and ≥ 0.93 (p05) in Text mode and ≥ 0.98 (median) in Outlines mode against the managed rasterizer. | P1 | M3 | V |
| RR-SVG-002 | Gradients MUST match display-list colors within 2/255 per channel, and inserted-stop approximations within 1/255 of linear-light interpolation. | P1 | M3 | V |
| RR-SVG-003 | Each filter-based effect kind MUST reach SSIM ≥ 0.97 over the effect region against the raster backend in every browser of the set; an effect kind that does not MUST be routed to raster islands. A glow with a radius below 9 pt MUST be a raster island: browsers round the radius of `feMorphology` to pixels (measured at two pixels and at 4/3 pixels per point, Chrome, Edge and Firefox). | P1 | M3 | V |
| RR-SVG-004 | Alpha and luminosity masks MUST match the display-list mask values within 2/255. | P1 | M3 | V |
| RR-SVG-005 | In Text mode, glyph origins MUST lie within 0.5 px at 96 DPI of the display-list positions in every browser of the set. | P1 | M3 | V |
| RR-SVG-006 | Hairlines MUST render one CSS pixel wide at any zoom (except in the `Simple` preset). | P1 | M3 | V |
| RR-SVG-007 | Raster islands MUST reach SSIM ≥ 0.99 against the vector rendering over the island region. | P1 | M3 | V |
| RR-SVG-010 | EMF output rendered through the EMF+ records by the interpreter of [14](14-pictures-imaging.md) MUST reach SSIM ≥ 0.98 against the managed rasterizer, and through the GDI records alone SSIM ≥ 0.95. | P1 | M3 | V |
| RR-SVG-011 | GDI coordinates MUST round to 1/20 pt, keeping position error at or below 0.025 pt. | P1 | M3 | U |

## 8. Errors, limits and security

| Code | Severity | Meaning |
|---|---|---|
| PS2901 | error | The presentation changed during export |
| PS2902 | warning | Callback ID collided and was suffixed |
| PS2903 | info | Characters not allowed in XML removed |
| PS2904 | info | Effects dropped (`Effects = Drop`) |
| PS2905 | info | Raster-island resolution reduced to the pixel limit |
| PS2906 | info | Text written as outlines by the hybrid rule |
| PS2907 | warning | Link with a forbidden scheme dropped |
| PS2908 | info | Slide link or navigation action dropped in a single-slide export |
| PS2909 | error | A formatting callback threw |
| PS2910 | warning | Event handlers dropped because `AllowEventAttributes` is off |
| PS2911 | info | Font may not be embedded; its text written as outlines |
| PS2912 | info | EMF glyph mode fell back to outlines |
| PS2913 | error | The selection produces no pages |
| PS2914 | info | Media not embedded; poster frames drawn |
| PS2915 | error | Output exceeded `ResourceLimits.MaxExportBytes` (default 256 MiB per file) |

Security:

- No `<script>`, `<foreignObject>`, external entities, `javascript:` URLs or event attributes by default; event attributes only from typed-API callbacks with explicit opt-in (FR-SVG-088, FR-SVG-089); agents cannot set them (FR-SVG-153).
- Source SVG pictures are re-serialized from their interpreted display list, never copied, so active content in source SVG cannot reach the output.
- All text and attribute values are escaped; callback inputs are validated.
- Cropped-away picture areas are removed by default (FR-SVG-054).
- Font embedding respects `fsType` (FR-SVG-066).
- Resource paths go through `IExportOutput` validation ([27](27-pdf-export.md) FR-PDF-008).

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-SVG-001 | Exporting a typical slide (40 shapes, 2 images, 500 glyphs) to SVG with default options MUST take under 30 ms after warm-up, with font subsets cached per deck export. | P1 | M3 | B |
| NFR-SVG-002 | Exporting the 50-slide reference deck to SVG files MUST take under 1.5 s single-threaded. | P1 | M3 | B |
| NFR-SVG-003 | Typical slide SVG size with data URIs MUST be at most 150% of the same page in default PDF export. | P2 | M3 | B |
| NFR-SVG-004 | Exporting a typical slide to dual EMF MUST take under 40 ms after warm-up. | P2 | M3 | B |
| NFR-SVG-005 | Memory for one page export MUST be bounded by four times the output size plus decoded images. | P2 | M3 | B |
| NFR-SVG-006 | `PowerSharp.Export.Svg` MUST be NativeAOT and trimming compatible with zero warnings. | P1 | M3 | C |
| NFR-SVG-007 | Concurrent exports of one unmodified presentation MUST be safe and give the same bytes as sequential exports. | P1 | M3 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-SVG-001 | Unit tests MUST cover IDs, number formatting, escaping, unit conversion, resource naming, mask filter matrices and the text segmenting algorithm. | P1 | M3 | U |
| TR-SVG-002 | Snapshot tests MUST export each display-list conformance scene (S03.12) per profile and text mode and compare the markup with golden files. | P1 | M3 | U |
| TR-SVG-003 | Every corpus export MUST be well-formed XML and validate against the SVG 1.1 DTD (Svg11) in an offline, test-only validator. `data-*`, `role`, `aria-*` and `vector-effect`, which FR-SVG-015, FR-SVG-026 and the accessibility section ask for, are not in that DTD and are taken away before the validation. | P1 | M3 | C |
| TR-SVG-004 | Browser rendering in the Chromium, Firefox and WebKit builds that Playwright installs (CI tooling), driven over their own protocols without the package `Microsoft.Playwright`, MUST measure RR-SVG-001 to RR-SVG-007 on the visual corpus. | P1 | M3 | V |
| TR-SVG-005 | Security tests MUST verify across the corpus and fuzzed inputs that no forbidden construct appears, that event handlers appear only when opted in, and that hostile alternate text, handler text and file names are escaped. | P1 | M3 | U, F |
| TR-SVG-006 | Accessibility tests MUST check roles, labels, titles and `aria-hidden` per fixture and run an automated accessibility checker (axe-core in the browser harness) on SVG embedded in a test page with zero violations. | P1 | M3 | U |
| TR-SVG-007 | Determinism tests MUST compare SVG and EMF bytes across runs, Tier 1 legs and parallelism. | P1 | M3 | U |
| TR-SVG-008 | EMF tests MUST check record-level goldens and render every export through both record paths of the [14](14-pictures-imaging.md) interpreter for RR-SVG-010; PowerPoint import of the EMF corpus MUST be checked manually per release. | P1 | M3 | U, V, M |
| TR-SVG-009 | Fuzz tests MUST export random display lists and require well-formed SVG and structurally valid EMF or a documented error. | P2 | M3 | F |
| TR-SVG-010 | Text tests MUST verify that browser text extraction (`textContent` of the SVG) of the multilingual corpus equals the source text after normalization, including overlay text of outlined runs. The runs of a line are written in reading order (the inverse of rule L2 of UAX 9). Where that would change the picture, the ink is written as outlines in drawing order and the text lies transparent over it. | P1 | M3 | U |
| TR-SVG-011 | AI-surface tests MUST cover the `svg` and `emf` objects, `PSA2901`–`PSA2904` and positive and negative fixtures for PSL2901–PSL2903. | P1 | M3 | U |
| TR-SVG-012 | Epic E29 MUST NOT close until TR-SVG-001 to TR-SVG-008, TR-SVG-010 and TR-SVG-011 pass and NFR-SVG-001, NFR-SVG-002 and NFR-SVG-006 are met. | P1 | M3 | C |
| TR-SVG-013 | Benchmarks MUST measure the times, output sizes and allocated bytes of the SVG and EMF export nightly. The nightly run MUST fail when a size or an allocation grows by more than 10% from the previous night, and MUST report a time that grows by more than 10% as a warning only, because the runners of the nights differ in speed. | P1 | M3 | B |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| Export.ISVGOptions | `SvgExportOptions` (sealed record; no interface) | IR-SVG-001, IR-SVG-002 | P1 | Members map as for `Export.SVGOptions` |
| Export.SVGOptions | `SvgExportOptions` with presets `Default`, `Simple`, `Wysiwyg` | IR-SVG-002, IR-SVG-003, FR-SVG-001..089 | P1 | InkOptions → `Rendering`; UseFrameSize and UseFrameRotation → `ShapeExport`; VectorizeText → `Text = Outlines`; MetafileRasterizationDpi → `MetafileRasterDpi` with `MetafilesAsImages`; Disable3DText, DisableLineEndCropping and DisableFontLigatures → scene options in `Rendering` ([24](24-scene-construction.md)); DisableGradientSplit → `SplitRectGradients = false`; JpegQuality → `JpegQuality`; ShapeFormattingController → `Callbacks.OnShape`; PicturesCompression → `SufficientResolution` (DPI value of the [14](14-pictures-imaging.md) enum); DeletePicturesCroppedAreas → `DeleteCroppedAreas`; ExternalFontsHandling → `Fonts` and `Text`; Default, Simple, WYSIWYG → presets |
| Export.ISlideImageFormat, Export.SlideImageFormat | `SlideImageFormat.Svg(options)`, `SlideImageFormat.Bitmap(scale, format)` | IR-SVG-005 | P1 | Used by HTML export ([30](30-web-exports.md)) |
| Export.ISvgShape, Export.SvgShape | `SvgShapeContext` (Id, classes, data, ARIA label, `SetEventHandler`) | FR-SVG-015, FR-SVG-016, FR-SVG-086..089 | P1 | Event handlers written only with `AllowEventAttributes` |
| Export.ISvgTSpan, Export.SvgTSpan | `SvgTextSpanContext` (Id, classes, data, run, paragraph, text body) | FR-SVG-060, FR-SVG-086, FR-SVG-087 | P1 | One context per run `<tspan>` |
| Export.ISvgShapeFormattingController | `SvgCallbacks.OnShape` | FR-SVG-086 | P1 | Callback record instead of a controller interface |
| Export.ISvgShapeAndTextFormattingController | `SvgCallbacks` with `OnShape` and `OnTextSpan` | FR-SVG-086 | P1 | |
| Export.SvgCoordinateUnit | `SvgUnit` | FR-SVG-011 | P1 | Same nine units |
| Export.SvgEvent | `SvgEvent` | FR-SVG-088 | P2 | Same 19 events; opt-in only |
| Export.SvgExternalFontsHandling | `SvgFontMode` and `SvgTextMode` | FR-SVG-062..068 | P1 | AddLinksToFontFiles → `Fonts = Link`; Embed → `EmbedWoff2` (or `EmbedWoff`); Vectorize → `Text = Outlines` |

## 12. AI surface

SVG and EMF add no `DeckView` fields and no `ElementRef` steps; exported shape groups carry `data-ref` so agents can map output back to refs. Both formats plug into the `exportPresentation` request of [27](27-pdf-export.md) §12.2.

### 12.1 Parameters

`svg` object:

| Field | Type | Values and range | Default |
|---|---|---|---|
| `preset` | string | `default`, `simple`, `wysiwyg` (applied first; other fields override) | `default` |
| `profile` | string | `svg1.1`, `svg2` | `svg1.1` |
| `text` | string | `text`, `outlines` | `text` |
| `fonts` | string | `embedWoff2`, `embedWoff`, `link`, `system` | `embedWoff2` |
| `effects` | string | `filters`, `raster`, `drop` | `filters` |
| `images` | string | `dataUri`, `external` | `dataUri` |
| `size` | object | `{ unit: "in", "cm", "mm", "pt", "pc", "em", "ex", "px" or "%", emSizePoints: 1–144, pixelsPerInch: 24–1200 }` | `{ unit: "px", emSizePoints: 12, pixelsPerInch: 96 }` |
| `responsive`, `accessibility`, `deleteCroppedAreas`, `splitRectGradients`, `metafilesAsImages` | boolean | | false, true, true, true, false |
| `jpegQuality` | integer | 1–100 | 95 |
| `sufficientResolution` | number or null | 36–2400 | 220 |
| `metafileRasterDpi`, `rasterIslandDpi` | number | 72–1200 | 220, 220 |
| `idPrefix` | string | `^[A-Za-z][A-Za-z0-9_-]{0,31}$` or empty | empty |
| `coordinateDecimals` | integer | 0–6 | 3 |
| `fileNamePattern` | string | contains `{0}` once, ends in `.svg`, at most 64 characters | `slide-{0}.svg` |
| `sharedResources` | boolean | | true |
| `shapeExport` | object | `{ useFrameSize, useFrameRotation }` | `{ false, true }` |
| `shapes` | array of shape refs | at most 1,000 | none (slides are exported) |
| `shapeAttributes` | array | `{ ref, id?, classes?: string[], data?: object of strings, ariaLabel? }`, at most 1,000 entries | `[]` |

`emf` object:

| Field | Type | Values and range | Default |
|---|---|---|---|
| `mode` | string | `dual`, `emfPlusOnly`, `gdiOnly` | `dual` |
| `text` | string | `outlines`, `glyphs` | `outlines` |
| `referenceDpi` | number | 72–600 | 600 |
| `rasterIslandDpi` | number | 72–1200 | 220 |
| `images` | string | `png`, `jpeg` | `png` |
| `jpegQuality`, `sufficientResolution` | integer 1–100, number 36–2400 or null | | 95, 220 |
| `description` | string | at most 256 characters | slide title |
| `fileNamePattern`, `shapeExport`, `shapes` | as for `svg` (pattern ends in `.emf`) | | `slide-{0}.emf` |

### 12.2 Operation errors

| Code | When | Hint |
|---|---|---|
| PSA2901 | A `shapes` entry is not a shape on an exported slide | Lists the nearest valid refs |
| PSA2902 | A `shapeAttributes` entry is invalid (ID not an XML name or duplicate, bad class token or data name) | Names the field and the rule |
| PSA2903 | A multi-file export (several pages, shapes or external resources) targets a single file | Suggests a directory or ZIP target |
| PSA2904 | The request tries to set event handlers or scripts | States that handlers are only available through the typed API with opt-in |

### 12.3 Preflight lint

| Rule | Severity | Package | Checks | Threshold | Suggested fix |
|---|---|---|---|---|---|
| PSL2901 | info | rendering | Effects SVG filters cannot reproduce in the chosen profile will be rasterized, or dropped with `effects: "drop"` | at least one; count per effect kind | none; hint suggests `effects: "raster"` or `preset: "wysiwyg"` |
| PSL2902 | info | rendering | Text that the hybrid rule writes as outlines (complex scripts, vertical text, contextual substitutions) | at least one run; count and languages | none; hint explains that overlay text keeps it searchable |
| PSL2903 | info | rendering | EMF GDI fallback will rasterize transparent, blended or gradient content (one transparent color is not reported: GDI draws it without loss) | at least one; count | none; hint suggests `mode: "emfPlusOnly"` for EMF+ consumers |

## 13. Open questions

1. Element markers (`ElementRef` of the shape, paragraph and run behind a command range) are needed for shape groups, callbacks, `data-ref` and accessibility; they must be added to [03](03-display-list.md) and emitted by [24](24-scene-construction.md). Lead decides. Tracked as D-122.
2. Default SVG profile: Svg11 (compatibility) or Svg2 (newest standard). Proposed: Svg11 now, revisit at M6 with browser and tool support data. Owner decides. Tracked as D-072.
3. Playwright (`Microsoft.Playwright`, Microsoft-published) with Chromium, Firefox and WebKit as test-only tooling for browser rendering and accessibility checks. Owner decides. Tracked as D-073.
4. Glow and soft-edge filter parameters must be tuned against the raster backend's algorithms ([25](25-raster-backend.md)); E29 and E25 decide together.
5. Text mode for Latin ligature clusters needs layout-closed font subsets (GSUB closure) from [12](12-fonts-text-layout.md) S12.06. E12 decides.
6. WMF export (P3): not planned unless users ask. Owner decides. Tracked as D-074.
7. The legacy SVG 1.1 event attribute names are kept for the `Svg2` profile, although HTML-style names (`onfocus`) are the modern equivalent. API review decides.
8. Shape group ids for scopes other than slides, found by T29.01.04. FR-SVG-015 fixes only `s{slideId}-{shapeId}`; the default uses `l{id}-`, `m{id}-`, `n{id}-`, `nm-` and `hm-` for layouts, masters, notes slides, the notes master and the handout master. The -2, -3 suffix rule is applied to generated ids as well as callback ids, silently and without PS2902, so ids stay unique when a shape is drawn in pieces. The page background gets its own aria-hidden group under FR-SVG-017.
9. Callbacks, found by T29.11.01. FR-SVG-086 makes any callback exception abort as PS2909; an OperationCanceledException passes through unwrapped, because a canceled export is not a failed one. The spec does not say what happens when a callback's ref does not resolve or names the wrong node kind; the invoker reports PS2901 without calling the callback. The context sketch types `Run` as `TextRun`, but the model's run is `Run : InlineItem`, so the context exposes `InlineItem` to cover text fields too.
10. Accessibility markup, found by T29.10.03. FR-SVG-084 gives graphic frames `role="img"`, which would hide a table's cell text; tables get `group` with the label. Spec 29 does not say whether a callback's aria-label replaces the alternate-text label (the callback wins) or whether `<title>` is written when `Accessibility` is off (it is not, since a root title shows as a tooltip). FR-DLS-104 reading order of structure tags is not applied because FR-SVG-085 fixes display-list order and reordering SVG elements changes z-order.
11. Groups, clips and strokes, found by T29.03.02 and T29.03.03. A transform product that formats as identity writes no group, although SR-SVG-001 maps every transform to `<g transform>`. FR-SVG-025 converts every dashed stroke without caps on dashes to an outline; only round and square caps are converted, as in PDF, since flat caps render the same. `clip-rule` is always written while FR-SVG-021 omits the default `fill-rule`, and rectangular clips use `<rect>` per FR-SVG-020 where SR-SVG-002 shows a path. Non-antialiased clips get `shape-rendering="crispEdges"`, which the spec does not mention, and FR-SVG-026 does not say how hairline dashes scale under `non-scaling-stroke`. The visual scenes of both tasks wait for the browser corpus (TR-SVG-004).
12. Links and event attributes, found by T29.10.01 and T29.11.02. Spec 03 §4.8 makes the Link command's resource a LinkTarget, but the display list stores links as object and PSDL rejects them, so the emitter's Link case is not wired. FR-SVG-081 names only three blocked schemes while the web exporter's UrlPolicy (internal to Export.Web) is a stricter allow-list; a shared policy in a lower layer would remove the duplication. FR-SVG-089's "16 KiB" is read as 16,384 UTF-8 bytes. SvgExportStatistics and SvgExportOptions do not exist yet; the exporter must share one SvgEventAttributes per export so PS2910 appears once.
13. Gradients, shared content and accessibility, found by T29.04.01, T29.04.04 and T29.10.04. FR-SVG-027 does not say whether defaults such as spreadMethod="pad", full stop-opacity and an identity gradientTransform may be omitted (they are). SVG interpolates stops without premultiplying, so premultiplied display-list gradients differ slightly where colour and alpha both change. A focal circle partly outside the end circle is written under SVG 2 as a cone, which browsers draw inconsistently. FR-SVG-033 does not say that sub-lists with identity content are never shared. The use counter duplicates Export.Pdf's internal SubListUseCounter. TR-SVG-006: axe-core runs over the exports in Chromium, Firefox and WebKit (SvgAccessibilityTests, job svg-browsers); the structural test of the accessible names stays.
14. Export security, found by T29.11.03. §8 says no javascript: URLs, while FR-SVG-081 and SvgLinkWriter drop only javascript, vbscript and data, so other schemes pass. There is no SVG corpus and no SVG fuzz target yet, and images throw until T29.07.01, so scanning whole exports and scripted SVG pictures moves to T29.11.04.
15. Rectangle gradients and patterns, found by T29.04.02 and T29.04.03. FR-SVG-031 does not say whether pattern content starts at the pattern origin or the tile corner; the origin goes into patternTransform. A shape reaching past a bounds side the focus touches has no wedge there, so the cover is painted in the last stop colour and translucent stops throw. The 0.05 pt diagonal overlap of RR-PDF-003 can shift colour beyond 2/255 inside the strip. FR-SVG-029 and FR-SVG-030 are silent on strokes, which are clipped to the stroke outline, with hairlines sent to islands. There is no pattern tile-size limit as PDF has (T27.07.04), SvgExportOptions.SplitRectGradients does not exist yet, and the natural image size rule is duplicated from Graphics.
16. Layers, found by T29.05.01. CSS isolates any group with opacity below 1 or a blend mode, so a non-isolated layer that holds a blend sees an empty backdrop in a browser while PDF and raster show the page; SR-SVG-003 and FR-SVG-041 are silent on this. FR-SVG-040 does not say whether opacity 0 skips the content, including element markers and callbacks inside it (it does, like PDF). Layer bounds are unused until islands and filter regions settle page versus local space (spec 25). The 16-mode browser grid waits for Playwright (D-073).
17. Masks, found by T29.05.02. Spec 29 §6.3 and FR-SVG-043 give 0.30/0.59/0.11 luminosity and claim it matches the raster backend, but FR-RAS-205 and spec 25 §6.4 use BT.709, the same conflict as spec 27's; up to about 32/255 apart for pure green, which breaks RR-SVG-004 until one is chosen. FR-SVG-042 does not say how a transfer table is written; a table feComponentTransfer is used. Sub-lists holding masked layers are not shared through use, since the mask region depends on placement, and a singular layer transform hides the layer. The browser scenes wait for Playwright (D-073).
18. Backdrop islands, found by T29.05.03. A blend mode under Svg11 that no isolated layer encloses is an island with its backdrop (FR-SVG-041, T25.06.03); a composite operator there is still refused, as are blends inside tiles and masks. Over a page without an opaque background, a translucent backdrop is painted twice. The islands are chosen by the SVG emitter and not by the planner of [03](03-display-list.md) §5.2, whose plan has no notion of a sub-list rendered as a whole; `SvgBackendCapabilities` states FR-SVG-049 for it.
19. Cropped vector images, found by T29.07.03. `DeleteCroppedAreas` removes the hidden pixels of raster images only; the shapes of a cropped EMF, WMF or SVG picture outside the crop stay in the file behind a clip. Removing them needs clipping of the sub-list.
20. Runs and fallback families, found by T29.08.01 and T29.08.02. The scene records no element markers for runs, so `OnTextSpan` is never called for a slide although the emitter supports it. A glyph run does not name the fallback families of the layout, so `SystemOnly` writes the family of the face and a generic family (FR-SVG-063).
