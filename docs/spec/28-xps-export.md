# 28. XPS export

Status: Draft 0.1 · Area code: XPS · Epic: [E28](../backlog/E28-xps-export.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [06](06-packaging.md), [12](12-fonts-text-layout.md), [14](14-pictures-imaging.md), [24](24-scene-construction.md), [25](25-raster-backend.md), [27](27-pdf-export.md)

## 1. Scope

In scope:

- The `PowerSharp.Export.Xps` package: an XPS writer that consumes display lists ([03](03-display-list.md)) and writes either OpenXPS (ECMA-388, `.oxps`) or Microsoft XPS 1.0 (`.xps`) packages.
- Package structure: FixedDocumentSequence, FixedDocument and FixedPage parts, relationships, content types, core properties, a package thumbnail and the document structure (outline) part.
- FixedPage markup: `Canvas`, `Path` and `Glyphs` elements with transforms, clips, opacity and opacity masks; abbreviated path geometry; solid, linear-gradient, radial-gradient, image and visual brushes; resource dictionaries.
- Fonts: OpenType embedding with subsetting, ODTTF obfuscation and the restricted-font relationship; `fsType` handling with outline fallback; synthetic bold and oblique.
- Images: JPEG pass-through and PNG encoding with resolution reduction; metafiles as vectors or PNG.
- Links: external URIs and slide jumps through named link targets.
- Raster islands for display-list capabilities XPS lacks (blend modes, effects, luminosity masks that are not gradients, shape gradients).
- `XpsExportOptions` and the `xps` parameters of the shared `exportPresentation` request ([27](27-pdf-export.md) §12).

Out of scope:

- Reading or importing XPS.
- Print tickets, digital signatures, discard control and story fragments in XPS packages: P3 (open question 4).
- Page layouts, page selection, slide frames and the shared export types: [24](24-scene-construction.md) and [27](27-pdf-export.md) §3.3.
- XAML export, which reuses this chapter's markup writer: [30](30-web-exports.md).

## 2. Normative references

Latest-standards policy (ADR-0008): ECMA-388 is normative; Microsoft XPS 1.0 is supported for compatibility.

- ECMA-388, Open XML Paper Specification, 1st edition (June 2009), the current edition: package model and parts (FixedDocumentSequence, FixedDocument, FixedPage), document markup (`Canvas`, `Path`, `Glyphs`), geometries and the abbreviated syntax, brushes, opacity masks, resource dictionaries, fonts and font obfuscation, hyperlinks and link targets, document structure, thumbnails, and the conformance requirements for producers.
- Microsoft XML Paper Specification (XPS) 1.0 (October 2006): the same model in the `http://schemas.microsoft.com/xps/2005/06` namespaces.
- ECMA-376-2:2021 (Open Packaging Conventions): parts, relationships, content types, core properties, thumbnails ([06](06-packaging.md)).
- ISO/IEC 14496-22 / OpenType 1.9.1: `OS/2.fsType`, `glyf`, `CFF `, `cmap`, `hmtx`.
- ISO/IEC 15948 (PNG) including `pHYs`; ITU-T T.81 (JPEG) with JFIF density.
- IEC 61966-2-1 (sRGB); W3C Compositing and Blending Level 1 (for the raster-island fallback).

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Variant | `OpenXps` (ECMA-388 namespaces and relationship types) or `MsXps` (XPS 1.0 namespaces). Part names, content types and markup are otherwise the same. |
| Page markup | The FixedPage XML of one display list. |
| Natural size | An image's size in XPS units (1/96 inch): pixel size × 96 / image DPI. `ImageBrush` viewboxes are expressed in it. |
| Root canvas | The first child of every FixedPage: a `Canvas` with `RenderTransform="1.33333,0,0,1.33333,0,0"`, so all page markup is written in points. |
| Link target | A named element (`Name` attribute) listed in the FixedDocument's `PageContent.LinkTargets`, used by internal hyperlinks and the outline. |

### 3.2 Invariants

1. All output comes from display lists, document properties and options (AP4).
2. Output is deterministic: part names, font GUIDs, element names, attribute order, number formatting and ZIP entry order and timestamps derive from content and options only.
3. All markup inside the root canvas uses display-list points; only `FixedPage@Width`, `FixedPage@Height` and `PageContent@Width`/`@Height` use XPS units (points × 4/3).
4. XPS has no blend modes, luminosity masks, effects or shape gradients; every such construct becomes a raster island (section 6.6) and the rest of the page stays vector.

### 3.3 API sketch

```csharp
namespace PowerSharp.Export.Xps;

public static class XpsExport
{
    public static XpsExportResult SaveAsXps(this Presentation presentation, Stream output, XpsExportOptions? options = null, CancellationToken ct = default);
    public static XpsExportResult SaveAsXps(this Presentation presentation, string path, XpsExportOptions? options = null, CancellationToken ct = default);
    public static ValueTask<XpsExportResult> SaveAsXpsAsync(this Presentation presentation, Stream output, XpsExportOptions? options = null, CancellationToken ct = default);
}

public sealed record XpsExportOptions
{
    public XpsVariant Variant { get; init; } = XpsVariant.MsXps;                 // section 6.1; path overload: ".oxps" selects OpenXps
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;   // chapter 27 §3.3
    public PageLayoutOptions Layout { get; init; } = PageLayoutOptions.Slides;   // chapter 24
    public RenderOptions Rendering { get; init; } = RenderOptions.Default;      // chapter 24
    public SlideFrameStyle? SlideFrame { get; init; }
    public XpsFontOptions Fonts { get; init; } = new();
    public XpsImageOptions Images { get; init; } = new();
    public bool DocumentOutline { get; init; } = true;                           // DocumentStructure part
    public XpsThumbnailOptions? Thumbnail { get; init; } = new();                // null = no thumbnail
    public bool CoreProperties { get; init; } = true;
    public bool ReuseSharedContent { get; init; }                                // P2: shared sub-lists as VisualBrush resources
    public CompressionLevel ZipCompression { get; init; } = CompressionLevel.Optimal;
    public ExportRuntimeOptions Runtime { get; init; } = new();
    public void Validate();
}
public enum XpsVariant { MsXps, OpenXps }

public sealed record XpsFontOptions
{
    public XpsFontEmbedding Embedding { get; init; } = XpsFontEmbedding.Subset;  // Subset, Full
    public bool Obfuscate { get; init; } = true;                                 // forced for restricted fonts
    public RestrictedFontHandling Restricted { get; init; } = RestrictedFontHandling.Outline; // shared enum from chapter 27
    public XpsSyntheticBold SyntheticBold { get; init; } = XpsSyntheticBold.GlyphsWithOutlineStroke; // or StyleSimulation
}
public enum XpsFontEmbedding { Subset, Full }
public enum XpsSyntheticBold { GlyphsWithOutlineStroke, StyleSimulation }

public sealed record XpsImageOptions
{
    public int JpegQuality { get; init; } = 95;                                  // 1..100
    public bool PassThroughJpeg { get; init; } = true;
    public float? SufficientResolution { get; init; } = 300f;                    // 36..2400 DPI; null = keep
    public bool MetafilesAsPng { get; init; }
    public float MetafileRasterDpi { get; init; } = 300f;                        // 72..1200
    public float RasterIslandDpi { get; init; } = 300f;                          // 72..1200
}

public sealed record XpsThumbnailOptions(int MaxLongEdge = 256, ThumbnailFormat Format = ThumbnailFormat.Png); // 32..1024; Png or Jpeg
public enum ThumbnailFormat { Png, Jpeg }

public sealed record XpsExportResult(ExportSummary Summary, XpsVariant Variant, XpsExportStatistics Statistics);
public sealed record XpsExportStatistics(int FontsEmbedded, int FontsOutlined, int Images, int ImagesPassedThrough,
    int RasterIslands, long RasterIslandPixels, int LinkElements, int OutlineEntries, int ResourceDictionaries);
```

Internal types (`src/PowerSharp.Export.Xps/Writer/`): `XpsPackageWriter` (parts, relationships, content types over the ZIP writer of [06](06-packaging.md)), `FixedPageWriter` (markup with an `XmlWriter` configured for deterministic output), `XpsGeometryWriter` (abbreviated syntax), `XpsBrushWriter`, `XpsFontRegistry`, `XpsImageRegistry`, `XpsLinkTargets`.

## 4. Functional requirements

### 4.1 Entry points and options

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-XPS-001 | `PowerSharp.Export.Xps` MUST provide the `SaveAsXps` extension methods of section 3.3 (stream, path, async stream), each with at most one options parameter and a `CancellationToken`. | P1 | M3 | A |
| IR-XPS-002 | `XpsExportOptions.Validate()` MUST reject `JpegQuality` outside 1–100, `SufficientResolution` outside 36–2400, `MetafileRasterDpi` and `RasterIslandDpi` outside 72–1200 and `MaxLongEdge` outside 32–1024 with an `ArgumentException` naming the property. | P1 | M3 | U |
| IR-XPS-003 | `XpsExportResult` MUST report the export summary, the variant and the statistics of section 3.3. | P1 | M3 | U |
| IR-XPS-004 | The XPS exporter MUST implement `IPageExporter` and be reachable from `PowerSharp.Conversion` without reflection; writer types MUST be internal. | P1 | M3 | U |
| FR-XPS-001 | Default options MUST produce an MS XPS 1.0 package that opens without error in the conformance consumer set (TR-XPS-010) and validates against the XPS schemas. | P1 | M3 | C, V |
| FR-XPS-002 | The path overload MUST select `OpenXps` when the file extension is `.oxps` and the caller left `Variant` at its default, write to a temporary file and move it into place only on success. | P1 | M3 | U |
| FR-XPS-003 | Exporting MUST NOT mutate the presentation or change `Presentation.Version`. | P1 | M3 | U |
| FR-XPS-004 | Pages MUST come from scene construction with the page selection and `PageLayoutOptions` ([24](24-scene-construction.md)); hidden slides MUST be excluded unless included; an empty selection MUST fail with `PS2801`. | P1 | M3 | U |
| FR-XPS-005 | `SlideFrame` MUST be applied with the shared `SlideFrameDecorator` ([27](27-pdf-export.md) §3.3). | P1 | M3 | V |
| FR-XPS-006 | Identical display lists, options and fonts MUST produce byte-identical packages, for any `MaxDegreeOfParallelism`. | P1 | M3 | U |
| FR-XPS-007 | Pages MUST be streamed: each FixedPage part is written as soon as its display list is complete and the display list is then released; fonts and images MUST be deferred and written after the last page. | P1 | M3 | B |
| FR-XPS-008 | Cancellation MUST take effect within one page, throw `OperationCanceledException` and leave no partial file at a target path. | P1 | M3 | U |

### 4.2 Package and parts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-XPS-010 | The package MUST contain `/[Content_Types].xml`, `/_rels/.rels`, `/FixedDocumentSequence.fdseq`, `/Documents/1/FixedDocument.fdoc`, one `/Documents/1/Pages/<n>.fpage` per page (n from 1) and, when used, `/Documents/1/Resources/Fonts/<GUID>.odttf` (or `.ttf`), `/Documents/1/Resources/Images/<hash>.png` or `.jpg`, `/Documents/1/Resources/Dictionaries/<name>.dict`, `/Documents/1/Structure/DocStructure.struct`, `/Metadata/thumbnail.png` (or `.jpeg`) and `/docProps/core.xml`. | P1 | M3 | U |
| FR-XPS-011 | The package root MUST have a fixed-representation relationship to the FixedDocumentSequence and, when present, core-properties and thumbnail relationships; relationship IDs MUST be `R1`, `R2`, … in a fixed order. | P1 | M3 | U |
| FR-XPS-012 | Namespaces and relationship types MUST follow the variant (section 6.1): `http://schemas.openxps.org/oxps/v1.0` and `http://schemas.openxps.org/oxps/v1.0/<type>` for OpenXPS, `http://schemas.microsoft.com/xps/2005/06` and `http://schemas.microsoft.com/xps/2005/06/<type>` for MS XPS. | P1 | M3 | C |
| FR-XPS-013 | Content types MUST be declared with `Default` entries for `rels`, `png`, `jpg`, `odttf`, `ttf`, `dict` and `struct` extensions and `Override` entries for the sequence, document, page and core-properties parts, using the media types of section 5.1. | P1 | M3 | C |
| FR-XPS-014 | The FixedDocumentSequence MUST contain one `DocumentReference` with `Source="/Documents/1/FixedDocument.fdoc"`. | P1 | M3 | C |
| FR-XPS-015 | The FixedDocument MUST contain one `PageContent` per page with `Source` (relative), `Width` and `Height` in XPS units, and `PageContent.LinkTargets` listing the page's link-target names. | P1 | M3 | C |
| FR-XPS-016 | Each FixedPage part MUST have required-resource relationships to every font, image and remote resource dictionary it references, and no others. | P1 | M3 | C |
| FR-XPS-017 | Core properties MUST map title, creator, subject, keywords, description, category, language, created and modified from the document properties ([07](07-document-model.md)); missing values MUST be omitted, and the clock MUST NOT be read. | P1 | M3 | U |
| FR-XPS-018 | ZIP entries MUST be written forward in a fixed order (each page with its relationships in page order; then images, fonts and the shared dictionary; then the FixedDocument with its relationships, the FixedDocumentSequence, the structure part, the thumbnail, core properties, package relationships and `[Content_Types].xml`), with Deflate at `ZipCompression`, ZIP64 when needed, and a fixed timestamp (the document's modification time, else 1980-01-01T00:00:00) through the ZIP writer of [06](06-packaging.md). | P1 | M3 | U |
| FR-XPS-019 | The writer MUST work on non-seekable output streams. | P1 | M3 | U |

### 4.3 Page markup and geometry

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-XPS-020 | Each FixedPage MUST carry `Width` and `Height` (points × 4/3), `xml:lang` (the deck language, else `und`), and one root canvas with `RenderTransform="1.33333,0,0,1.33333,0,0"` holding all content. | P1 | M3 | C |
| FR-XPS-021 | `PushTransform` MUST open a `Canvas` with `RenderTransform="m11,m12,m21,m22,m31,m32"`; nested transforms with no other state SHOULD be folded into one canvas. | P1 | M3 | U |
| FR-XPS-022 | `PushClip` MUST open a `Canvas` with a `Clip` geometry in abbreviated syntax prefixed `F0` (EvenOdd) or `F1` (NonZero). | P1 | M3 | U |
| FR-XPS-023 | Path geometry MUST be written in abbreviated syntax: `M` for MoveTo, `L` for LineTo, `Q` for QuadTo, `C` for CubicTo and `Z` for Close, with absolute coordinates rounded to 1/10,000 and no exponents. | P1 | M3 | U |
| FR-XPS-024 | `FillPath` MUST become a `Path` with `Data` and `Fill`; `StrokePath` MUST become a `Path` with `Data`, `Stroke`, `StrokeThickness`, `StrokeLineJoin`, `StrokeMiterLimit`, `StrokeStartLineCap`, `StrokeEndLineCap` and, when dashed, `StrokeDashArray`, `StrokeDashOffset` and `StrokeDashCap`. | P1 | M3 | U |
| FR-XPS-025 | Dash arrays and offsets MUST be divided by the stroke width, because XPS measures them in multiples of `StrokeThickness`. | P1 | M3 | U, V |
| FR-XPS-026 | `StrokeDashCap` MUST equal the line cap when `CapsOnDashes` is true and `Flat` when false; caps map Flat → `Flat`, Square → `Square`, Round → `Round`. | P1 | M3 | V |
| FR-XPS-027 | A hairline stroke (width 0) MUST be written with `StrokeThickness` of 0.75 pt (one pixel at 96 DPI) and a dashed hairline MUST use that width as the dash unit. | P2 | M3 | V |
| FR-XPS-028 | `StrokeMiterLimit` MUST equal the display-list miter limit, clamped to at least 1. | P1 | M3 | U |
| FR-XPS-029 | `DrawList` MUST be written as an inline `Canvas` with the sub-list transform, unless `ReuseSharedContent` is set and the sub-list is used more than once, in which case it MUST be painted as a rectangle filled with a `VisualBrush` from the shared remote resource dictionary. | P1 | M3 | U |
| FR-XPS-030 | `Name` attributes MUST be valid XML names, unique within the FixedDocument, and derived deterministically (`Slide<sldId>` for slide targets, `E<n>` otherwise). | P1 | M3 | C |
| FR-XPS-031 | Elements MUST omit attributes that equal their defaults (for example `Opacity="1"`), and attributes MUST be written in schema order. | P2 | M3 | U |
| FR-XPS-032 | Structure tags and artifacts MUST be ignored; text and alternate-text extraction relies on `UnicodeString` and the document structure part. | P1 | M3 | U |

### 4.4 Brushes and paints

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-XPS-040 | `SolidPaint` MUST be written as an attribute color `#AARRGGBB` (alpha omitted as `#RRGGBB` when 255), with components rounded to 8 bits. | P1 | M3 | U |
| FR-XPS-041 | `LinearGradientPaint` MUST become a `LinearGradientBrush` with `MappingMode="Absolute"`, `StartPoint`, `EndPoint`, `SpreadMethod` (`Pad`, `Repeat`, `Reflect`), `ColorInterpolationMode` (`SRgbLinearInterpolation` for Srgb, `ScRgbLinearInterpolation` for LinearSrgb), `Transform` and `GradientStop` children with `#AARRGGBB` colors, so stop alpha needs no mask. | P1 | M3 | U, V |
| FR-XPS-042 | `RadialGradientPaint` with focal radius 0 MUST become a `RadialGradientBrush` (`Center`, `GradientOrigin`, `RadiusX`, `RadiusY`, `MappingMode="Absolute"`, `SpreadMethod`, `Transform`); a non-zero focal radius or a focal point outside the end circle MUST make the fill a raster island. | P1 | M3 | V |
| FR-XPS-043 | `RectGradientPaint` MUST be written as up to four clipped canvases with `LinearGradientBrush` fills from `RectGradientDecomposition` ([27](27-pdf-export.md) §6.6) plus a solid focus rectangle. A stop that is not opaque past the bounds, a hairline and a stroke with more than 50,000 dashes are raster islands. | P1 | M3 | V |
| FR-XPS-044 | `ShapeGradientPaint` MUST be drawn as a raster island of the fill only, clipped to the path. | P1 | M3 | V |
| FR-XPS-045 | `PatternPaint` MUST become a `VisualBrush` (tile sub-list) or `ImageBrush` (tile image) with `TileMode="Tile"`, `Viewbox` and `Viewport` equal to the tile rectangle (`ViewboxUnits` and `ViewportUnits` `Absolute`) and the paint transform as `Transform`. | P1 | M3 | V |
| FR-XPS-046 | `ImagePaint` MUST become an `ImageBrush` with `TileMode` `None`, `Tile`, `FlipX`, `FlipY` or `FlipXY`, a `Viewbox` in the image's natural size and a `Viewport` from alignment and scale. | P1 | M3 | V |
| FR-XPS-047 | Brushes used more than once on a page SHOULD be written once in `FixedPage.Resources` and referenced with `{StaticResource key}`, keys being `B<n>` in first-use order. | P2 | M3 | U |
| FR-XPS-048 | Gradient stops MUST be sorted, padded to offsets 0 and 1 and kept at equal offsets for hard edges. | P1 | M3 | U |

### 4.5 Opacity, masks and raster islands

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-XPS-050 | Constant opacity on a fill, stroke, glyph run or image MUST be written as the brush color alpha when the element has one brush, and as the element `Opacity` otherwise. | P1 | M3 | U |
| FR-XPS-051 | `PushLayer` with Normal blend, no effects and either no mask or an alpha mask MUST become a `Canvas` with `Opacity` (group opacity) and, for alpha masks, `OpacityMask` set to a `VisualBrush` of the mask sub-list. | P1 | M3 | V |
| FR-XPS-052 | A luminosity mask whose sub-list is a single gradient fill MUST be converted to an alpha `OpacityMask` gradient with stop alpha = luminosity (0.30 R + 0.59 G + 0.11 B) × stop alpha; any other luminosity mask MUST make the layer a raster island. | P2 | M3 | V |
| FR-XPS-053 | Layers with a blend mode other than Normal MUST be raster islands that include the backdrop region under the layer, drawn opaque over the backdrop (03 §5.2). | P1 | M3 | V |
| FR-XPS-054 | Layers with an `EffectStack` MUST be raster islands confined to the layer bounds, written as PNG images with alpha and drawn with an `ImageBrush`. | P1 | M3 | V |
| FR-XPS-055 | The XPS backend MUST declare `RectGradients`, `PatternPaint`, `ImageTiling`, `TextAsGlyphs`, `Links` and `Isolation`, and not `BlendModes`, `SoftMasks`, `Effects`, `ShapeGradients` or `StructureTags`; the alpha-mask and gradient-luminosity paths of FR-XPS-051 and FR-XPS-052 are handled before the capability fallback. | P1 | M3 | U |
| FR-XPS-056 | Raster-island resolution MUST be `RasterIslandDpi`, reduced to the raster-island pixel limit of [05](05-diagnostics-limits-resources.md) with `PS2802` (info) when needed; identical islands MUST share one image part. | P1 | M3 | U |
| FR-XPS-057 | Glyph runs inside raster islands MUST also be written over the island as `Glyphs` with a fully transparent fill, so their text stays extractable. | P2 | M3 | U |

### 4.6 Text and fonts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-XPS-060 | Each glyph run MUST become one `Glyphs` element with `FontUri` (relative to the page part), `FontRenderingEmSize` (points), `OriginX`, `OriginY`, `Indices`, `UnicodeString`, `Fill`, `BidiLevel` when odd and `xml:lang` when it differs from the page. | P1 | M3 | C |
| FR-XPS-061 | `Indices` MUST list each glyph as `glyphId,advance,uOffset,vOffset` with advance and offsets in hundredths of the em size, computed from rounded absolute positions so error never accumulates (section 6.3); fields equal to the font defaults MAY be omitted. | P1 | M3 | U |
| FR-XPS-062 | Clusters MUST be written with the `(n:m)` cluster prefix whenever n UTF-16 code units map to m glyphs with n or m above 1. | P1 | M3 | U |
| FR-XPS-063 | `UnicodeString` MUST hold the run's source text, prefixed with `{}` when it starts with `{`. | P1 | M3 | U |
| FR-XPS-064 | Vertical runs MUST be written as one `Glyphs` element per glyph with a `RenderTransform` carrying the glyph position and, for vertical-rotated orientation, a 90° rotation. | P2 | M3 | V |
| FR-XPS-065 | Synthetic oblique MUST be written as a skew `RenderTransform` on the `Glyphs` element; `ItalicSimulation` MUST NOT be used. | P1 | M3 | V |
| FR-XPS-066 | With `SyntheticBold = GlyphsWithOutlineStroke` (default), a synthetic-bold run MUST be written as the `Glyphs` element plus a `Path` of the glyph outlines stroked with the run's stroke width (round joins) in the fill color; `StyleSimulation` MUST use `StyleSimulations="BoldSimulation"`. | P1 | M3 | V |
| FR-XPS-067 | A run with a stroke paint MUST be written as glyph outline paths (XPS `Glyphs` cannot be stroked), followed by a transparent `Glyphs` element carrying the text. | P1 | M3 | V |
| FR-XPS-068 | Fonts MUST be embedded once per (face, embedding mode) for the document, subset with glyph IDs kept (or full when `Embedding = Full` or `fsType` 0x0100), from the subsetter of [12](12-fonts-text-layout.md). | P1 | M3 | U |
| FR-XPS-069 | Embedded fonts MUST be obfuscated when `Obfuscate` is true or the font is preview-and-print restricted (`fsType` 0x0004): the part is named `<GUID>.odttf`, uses the obfuscated-font media type, and its first 32 bytes are XORed as section 6.4 specifies. | P1 | M3 | U, C |
| FR-XPS-070 | Preview-and-print fonts MUST also be referenced with a restricted-font relationship from the FixedDocument part. | P1 | M3 | C |
| FR-XPS-071 | Fonts that may not be embedded (restricted license only, or bitmap-only) MUST follow `Restricted`: outline paths plus a transparent `Glyphs` element in an embeddable fallback font for the text, a raster island with the same transparent text, or failure with `PS2803`. | P1 | M3 | U |
| FR-XPS-072 | Font GUIDs MUST be name-based UUIDs (RFC 9562 version 5) of the font identity and glyph set, so names are deterministic. | P1 | M3 | U |
| FR-XPS-073 | CFF-outline fonts MUST be embedded as OpenType CFF; collections and variable fonts MUST be embedded as the single face or static instance used. | P1 | M3 | U |
| FR-XPS-074 | Color glyphs (COLR/CPAL, CBDT, sbix) MUST be drawn as layered paths or images followed by a transparent `Glyphs` element with the text. | P2 | M3 | V |
| FR-XPS-075 | Glyph 0 MUST NOT be referenced in `Indices`; such glyphs MUST be drawn as outline paths. Their text is kept in a transparent `Glyphs` element over the outlines (FR-XPS-063), which uses another glyph of the font. | P2 | M3 | U |
| FR-XPS-076 | `PushClipGlyphs` MUST become a `Canvas` whose `Clip` is the union of the run's glyph outlines as a path geometry. | P1 | M3 | V |
| FR-XPS-077 | A subsetting failure MUST fall back to full embedding with `PS2810` (warning), and a font program that cannot be read MUST fall back to outline paths with transparent fallback-font glyphs. | P1 | M3 | U |

### 4.7 Images

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-XPS-080 | `DrawImage` MUST become a `Path` with `Data="M0,0 L1,0 1,1 0,1 Z"`, a `RenderTransform` equal to the image matrix, and an `ImageBrush` fill with `Viewport="0,0,1,1"` (`Absolute`) and a `Viewbox` that selects the source rectangle in natural size units. | P1 | M3 | V |
| FR-XPS-081 | Images MUST be written once per distinct rendition (blob ID, crop, effects, target size) as image parts deferred until after the last page. | P1 | M3 | U |
| FR-XPS-082 | Eligible JPEG sources MUST pass through unchanged (same eligibility as [27](27-pdf-export.md) FR-PDF-142); other images MUST be PNG with alpha when needed, or JPEG at `JpegQuality` when the source is JPEG and needs processing. | P1 | M3 | U |
| FR-XPS-083 | Natural size MUST be computed from the image's DPI metadata (PNG `pHYs`, JFIF or EXIF density; 96 DPI when absent or aspect-only); PNG images written by the exporter MUST carry `pHYs` of 96 DPI so their natural size equals their pixel size. | P1 | M3 | U |
| FR-XPS-084 | Resolution reduction MUST follow `SufficientResolution` with the same rule and resampler as [27](27-pdf-export.md) FR-PDF-149. | P1 | M3 | U |
| FR-XPS-085 | Vector images MUST be written as inline canvases of their sub-list; with `MetafilesAsPng`, EMF and WMF sources MUST be rasterized at `MetafileRasterDpi` and embedded as PNG. | P1 | M3 | V |
| FR-XPS-086 | Image opacity MUST be written as `ImageBrush@Opacity`; interpolation hints MUST be ignored, because XPS markup has no interpolation control. | P2 | M3 | U |
| FR-XPS-087 | CMYK JPEG sources MUST be converted to sRGB, because XPS consumers handle CMYK JPEG inconsistently. | P2 | M3 | V |

### 4.8 Links, structure, thumbnail

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-XPS-090 | A `Link` command MUST become a `Path` of the region with a fully transparent fill (`#00FFFFFF`) and `FixedPage.NavigateUri`. | P1 | M3 | U |
| FR-XPS-091 | URI targets MUST be written as absolute URIs; `javascript:`, `vbscript:` and `data:` targets MUST be dropped with `PS2804` (warning); e-mail targets MUST become `mailto:` URIs. | P1 | M3 | U |
| FR-XPS-092 | Slide targets and the named actions NextPage, PreviousPage, FirstPage and LastPage MUST resolve statically to the target page and be written as `../FixedDocument.fdoc#Slide<sldId>`, whose name is a link target on that page's root canvas; EndShow and unexported targets MUST be dropped with `PS2805` (info). | P1 | M3 | U |
| FR-XPS-093 | With `DocumentOutline`, the DocumentStructure part MUST contain a `DocumentOutline` with one `OutlineEntry` per section (level 1) and slide (level 2, or level 1 without sections), with `Description` from the slide title (the fallback title rules of [27](27-pdf-export.md) FR-PDF-250) and `OutlineTarget` the slide's link target; it MUST be related from the FixedDocument with the document-structure relationship. | P1 | M3 | C |
| FR-XPS-094 | With `Thumbnail` set, the package MUST contain a thumbnail of the first page rendered by the raster backend at `MaxLongEdge` pixels on the long side in the chosen format, related from the package root. | P2 | M3 | U |
| FR-XPS-095 | Every OutlineEntry and link target name MUST exist exactly once in `PageContent.LinkTargets`. | P1 | M3 | C |

### 4.9 Variants

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-XPS-100 | The default variant MUST be MS XPS 1.0 (section 6.1); `OpenXps` MUST produce the ECMA-388 namespaces and relationship types with otherwise identical markup. | P1 | M3 | C |
| FR-XPS-101 | Markup elements and attributes not defined in the selected variant MUST NOT be written; both variants MUST validate against their schemas. | P1 | M3 | C |
| FR-XPS-102 | The default file extension MUST be `.xps` for MS XPS and `.oxps` for OpenXPS; a mismatch between path extension and an explicit variant MUST emit `PS2806` (warning). | P2 | M3 | U |

### 4.10 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-XPS-110 | The `exportPresentation` envelope ([27](27-pdf-export.md) §12.2) with `format: "xps"` MUST accept the `xps` parameter object of section 12.1, covering every `XpsExportOptions` capability, and MUST map it to `XpsExportOptions`. | P1 | M3 | U |
| FR-XPS-111 | XPS-specific validation errors MUST use `PSA2801` (variant or extension conflict) and `PSA2802` (font cannot be embedded with `restricted: "error"`), with JSON Pointers, expected and found values and hints. | P1 | M3 | U |
| FR-XPS-112 | Export preflight under profile `export:xps` MUST run PSL2701, PSL2703, PSL2704 and PSL2709 from [27](27-pdf-export.md) and the XPS rule PSL2801 (section 12.3). | P2 | M3 | U |
| FR-XPS-113 | `describeExportFormats` MUST list `xps` with media types `application/vnd.ms-xpsdocument` (MS XPS) and `application/oxps` (OpenXPS) and the schema ID of the `xps` object. | P1 | M3 | U |

## 5. Serialization mapping

### 5.1 Parts, media types and relationships

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-XPS-001 | Part media types MUST be: FixedDocumentSequence `application/vnd.ms-package.xps-fixeddocumentsequence+xml`; FixedDocument `application/vnd.ms-package.xps-fixeddocument+xml`; FixedPage `application/vnd.ms-package.xps-fixedpage+xml`; resource dictionary `application/vnd.ms-package.xps-resourcedictionary+xml`; document structure `application/vnd.ms-package.xps-documentstructure+xml`; font `application/vnd.ms-opentype`; obfuscated font `application/vnd.ms-package.obfuscated-opentype`; PNG `image/png`; JPEG `image/jpeg`; core properties `application/vnd.openxmlformats-package.core-properties+xml`; relationships `application/vnd.openxmlformats-package.relationships+xml`. | P1 | M3 | C |
| SR-XPS-002 | Relationship types MUST be `<base>/fixedrepresentation` (package → sequence), `<base>/required-resource` (page → font, image, dictionary), `<base>/restricted-font` (document → restricted font) and `<base>/documentstructure` (document → structure part), with `<base>` from FR-XPS-012, plus the OPC core-properties and thumbnail relationship types. | P1 | M3 | C |
| SR-XPS-003 | Document properties MUST map to core properties: title → `dc:title`, author → `dc:creator`, subject → `dc:subject`, keywords → `cp:keywords`, comments → `dc:description`, category → `cp:category`, language → `dc:language`, created → `dcterms:created`, modified → `dcterms:modified` (W3CDTF). | P1 | M3 | U |

### 5.2 Display-list commands to markup

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-XPS-010 | `PushTransform`/`PopTransform` MUST map to `<Canvas RenderTransform="…">` … `</Canvas>`. | P1 | M3 | U |
| SR-XPS-011 | `PushClip`/`PopClip` MUST map to `<Canvas Clip="F1 …">` (or `F0`) … `</Canvas>`; `PushClipGlyphs` to a canvas whose clip is the glyph outlines. | P1 | M3 | U |
| SR-XPS-012 | `PushLayer`/`PopLayer` MUST map to `<Canvas Opacity="…">` with `<Canvas.OpacityMask>` when masked, or to a raster island per FR-XPS-053 and FR-XPS-054. | P1 | M3 | U |
| SR-XPS-013 | `FillPath` MUST map to `<Path Data="F1 …" Fill="…"/>` (brush element form `<Path.Fill>` for non-solid paints); `StrokePath` to `<Path Data="…" Stroke="…" StrokeThickness="…" …/>`. | P1 | M3 | U |
| SR-XPS-014 | `DrawImage` MUST map to the image path of FR-XPS-080; `DrawGlyphRun` to `<Glyphs …/>` per FR-XPS-060; `DrawList` to an inline `Canvas` or a `VisualBrush` rectangle; `Link` to the transparent navigation path. | P1 | M3 | U |

### 5.3 Paint and stroke attributes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-XPS-020 | `StrokeStyle` MUST map width → `StrokeThickness`; caps → `StrokeStartLineCap` and `StrokeEndLineCap`; joins Miter, Round, Bevel → `StrokeLineJoin` `Miter`, `Round`, `Bevel`; miter limit → `StrokeMiterLimit`; dash array and offset ÷ width → `StrokeDashArray` and `StrokeDashOffset`; `CapsOnDashes` → `StrokeDashCap` (FR-XPS-026). | P1 | M3 | U |
| SR-XPS-021 | Gradient extend Pad, Repeat, Reflect MUST map to `SpreadMethod` `Pad`, `Repeat`, `Reflect`; interpolation Srgb and LinearSrgb to `SRgbLinearInterpolation` and `ScRgbLinearInterpolation`. | P1 | M3 | U |
| SR-XPS-022 | `ImagePaint` tile modes None, Tile, FlipX, FlipY, FlipXY MUST map to `TileMode` values of the same names. | P1 | M3 | U |
| SR-XPS-023 | Matrices MUST be written as `m11,m12,m21,m22,offsetX,offsetY` with the same row-vector convention as the display list. | P1 | M3 | U |

## 6. Behaviour and algorithms

### 6.1 Variants and default

The default is MS XPS 1.0 because the .NET WPF `XpsDocument` API, the Windows XPS print path and most printer drivers and archive viewers read `.xps`, while OpenXPS (`.oxps`) is read by the Windows XPS Viewer since Windows 8 and by MuPDF but not by WPF. ECMA-388 is the normative text; both variants are produced from the same markup, and the path overload selects OpenXPS for `.oxps` targets. The default is revisited with the owner (open question 1).

| Item | MS XPS 1.0 | OpenXPS (ECMA-388) |
|---|---|---|
| Markup namespace | `http://schemas.microsoft.com/xps/2005/06` | `http://schemas.openxps.org/oxps/v1.0` |
| Relationship type base | `http://schemas.microsoft.com/xps/2005/06` | `http://schemas.openxps.org/oxps/v1.0` |
| Document structure namespace | `http://schemas.microsoft.com/xps/2005/06/documentstructure` | `http://schemas.openxps.org/oxps/v1.0/documentstructure` |
| Package media type | `application/vnd.ms-xpsdocument` | `application/oxps` |
| File extension | `.xps` | `.oxps` |

### 6.2 Export pipeline

1. Validate options; resolve pages and layouts; fail with `PS2801` when there are none.
2. Start the ZIP package through the ZIP writer of [06](06-packaging.md); entries are written strictly forward, so parts whose content depends on later pages are written at the end.
3. For each page in order: build its display list (scene construction may run ahead in parallel), apply the slide frame, write the FixedPage part and its relationships, record link targets, outline entries, fonts and images, and release the display list.
4. After the last page: write images, fonts (subset, obfuscated), the shared resource dictionary, the FixedDocument (with all `PageContent` entries and link targets), the FixedDocumentSequence, the document structure part, the thumbnail and core properties; then the package relationships and content types.

### 6.3 Glyph indices

For a run with em size s, glyph targets Tᵢ (absolute advance-direction positions from the display list, Tₙ = run end) and offsets (oxᵢ, oyᵢ):

1. `OriginX`, `OriginY` = the baseline origin of the first glyph in `Indices` order.
2. Keep a pen P₀ = T₀. For each glyph i: advance Aᵢ = round2(100 · (Tᵢ₊₁ − Pᵢ) / s); then Pᵢ₊₁ = Pᵢ + Aᵢ · s / 100. Error stays below 0.00005 em per glyph and never accumulates.
3. uOffset = round2(100 · oxᵢ / s); vOffset = round2(−100 · oyᵢ / s) (positive vOffset moves the glyph against the y axis).
4. Odd `BidiLevel` runs are written in logical order with advances measured right to left as ECMA-388 defines for bidirectional `Glyphs`, computed from the same absolute positions; TR-XPS-005 verifies placement for Arabic and Hebrew.
5. The advance field is omitted when it equals the font's advance at the em size, and offsets are omitted when zero.

### 6.4 Font obfuscation

1. Choose the font GUID: a name-based UUID (RFC 9562 version 5) of the font identity and glyph set, formatted with dashes in uppercase; the part is `/Documents/1/Resources/Fonts/<GUID>.odttf`.
2. Let s[0..15] be the 16 bytes of the GUID's 32 hex digits in string order. The key is k[i] = s[15 − i], the string-order bytes reversed. (Corrected by T28.07.02: the permutation m = (15, 14, 13, 12, 11, 10, 9, 8, 6, 7, 4, 5, 0, 1, 2, 3) given here before does not decode the fonts of packages written by the Windows XPS writer, while the plain reversal yields valid sfnt tables for them.)
3. For j = 0 … 31: font[j] = font[j] XOR k[j mod 16]. All other bytes are unchanged.
4. Obfuscation is not encryption or rights management; the API documentation says so.

### 6.5 Image placement

Natural size (Wn, Hn) = (pixel width × 96 / DPIx, pixel height × 96 / DPIy). For a normalized source rectangle (sx, sy, sw, sh) the `ImageBrush` has `Viewbox = sx·Wn, sy·Hn, sw·Wn, sh·Hn` (`ViewboxUnits="Absolute"`) and `Viewport = 0,0,1,1` (`ViewportUnits="Absolute"`); the path's `RenderTransform` maps the unit square to the destination, so no image-space flip is needed (XPS images are top-down like the display list).

### 6.6 Raster islands

- Effects and non-gradient luminosity masks: the layer alone is rendered with alpha at the island resolution and drawn as a PNG image path in place of the layer.
- Blend modes: the island covers the layer bounds and contains the backdrop (all content painted before the layer within those bounds) composited with the layer; it is opaque and drawn where the layer was. Earlier content stays in the markup underneath; later content stays vector on top.
- Shape gradients and focal-radius radial gradients: a fill-only island clipped to the path.
- Islands are deduplicated by pixel hash and deferred like other images.
- Content that needs an island inside an inlined sub-list makes the whole `DrawList` command of the page one island; a blend layer that is nested in another scope takes its backdrop up to the end of the outermost scope. With `ReuseSharedContent`, only sub-lists of paths (no glyph runs, images or layers) are shared.
- A pattern whose tile is a vector image or an image with effects, and an image paint of a vector image, have no brush and are drawn as islands.

### 6.7 Link targets and outline

- The root canvas of each slide page is named `Slide<sldId>`; on notes and handout pages, the root canvas carries the name of the first slide it shows, and further slides on a handout page get named inner canvases.
- Every name is added to the page's `PageContent.LinkTargets` in document order.
- Outline entries: sections at level 1 and their slides at level 2; decks without sections have slides at level 1; `Description` is the slide title or fallback title; `OutlineTarget` is `../FixedDocument.fdoc#Slide<sldId>` relative to the structure part.

### 6.8 Deterministic markup

`XmlWriter` with UTF-8 without BOM, no indentation, LF newlines, attributes in schema order, coordinates rounded to 1/10,000 and matrices to 1/1,000,000 with invariant formatting, and no comments or processing instructions other than the XML declaration.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-XPS-001 | Pages of the visual corpus rendered by each consumer of the conformance set at 150 DPI MUST reach SSIM ≥ 0.98 (median) and ≥ 0.95 (p05) against the managed rasterizer's rendering of the same display lists. The conformance scenes MUST reach the same limits as a set of their own. A scene that consists mainly of edges, hairlines, tiles or enlarged pictures is compared at 600 or 1200 DPI, with 8 or 16 times the pixels in enlarged pictures, on both sides; the test lists each with its reason. No scene is left out. The standard leaves edge coverage, thin strokes and the resampling of pictures to the viewer: such a difference has a width in pixels, a fault has one in points, so more pixels per point shrink the first and keep the second (D-176). | P1 | M3 | V |
| RR-XPS-002 | Gradients MUST match the display-list colors within 2/255 per channel for opaque stops and within 4/255 where stop alpha varies (consumer interpolation of alpha differs slightly). | P1 | M3 | V |
| RR-XPS-003 | Dashed strokes MUST reproduce the display-list dash geometry after the division by stroke width (FR-XPS-025). | P1 | M3 | V |
| RR-XPS-004 | Glyph origins MUST lie within 0.001 em of the display-list positions. | P1 | M3 | U |
| RR-XPS-005 | Synthetic bold written as glyphs plus outline stroke MUST match the raster backend's synthetic bold (SSIM ≥ 0.99 over the text bounds). | P1 | M3 | V |
| RR-XPS-006 | Raster islands at 300 DPI MUST be indistinguishable from the vector rendering at 150 DPI (SSIM ≥ 0.99 over the island). | P1 | M3 | V |
| RR-XPS-007 | Radial gradients with focal radius 0 and the focal point inside the end circle MUST match the display-list focal semantics exactly. | P1 | M3 | V |
| RR-XPS-008 | Group opacity on canvases MUST composite children as a group, matching 03 §6.2 layer opacity. | P1 | M3 | V |

## 8. Errors, limits and security

| Code | Severity | Meaning |
|---|---|---|
| PS2801 | error | The selection produces no pages |
| PS2802 | info | Raster-island resolution reduced to the pixel limit |
| PS2803 | error | Font may not be embedded and `Restricted = Error` |
| PS2804 | warning | Link with a forbidden scheme dropped |
| PS2805 | info | Link to an end-show action or an unexported slide dropped |
| PS2806 | warning | Path extension does not match the explicit variant |
| PS2807 | info | Radial gradient with focal radius or outside focal point rasterized |
| PS2808 | info | Luminosity mask rasterized |
| PS2809 | info | Media not embedded; poster frames drawn |
| PS2810 | warning | Subsetting failed; font embedded in full |
| PS2811 | info | An option of the XPS export is not written by this version (`DocumentOutline`, `Thumbnail`) |

Limits: pages per export and raster-island pixels follow [05](05-diagnostics-limits-resources.md) (defaults 100,000 pages, 64 megapixels per island); packages above 4 GiB use ZIP64.

Security: no network access; forbidden link schemes are dropped; no script or event attributes exist in XPS markup and none are written; all text is XML-escaped by the writer; font obfuscation is only the format's packaging rule, not protection.

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-XPS-001 | Exporting the 50-slide reference deck with default options MUST take under 1.5 s single-threaded on the reference CI machine after warm-up. | P1 | M3 | B |
| NFR-XPS-002 | Peak managed memory for a 500-slide export MUST stay under 64 MB plus the largest decoded image, independent of slide count beyond under 2 KB of bookkeeping per page. | P1 | M3 | B |
| NFR-XPS-003 | Default XPS output of the benchmark corpus MUST be at most 150% of the default PDF export size (median). | P2 | M3 | B |
| NFR-XPS-004 | `PowerSharp.Export.Xps` MUST be NativeAOT and trimming compatible with zero warnings. | P1 | M3 | C |
| NFR-XPS-005 | Concurrent exports of one unmodified presentation MUST be safe and byte-identical to sequential exports. | P1 | M3 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-XPS-001 | Unit tests MUST cover part naming, relationships, content types, deterministic ZIP output, abbreviated geometry, brush markup, `Indices` generation and font obfuscation against a reference test vector. | P1 | M3 | U |
| TR-XPS-002 | Every corpus export MUST validate against the ECMA-388 schemas (OpenXPS) and the XPS 1.0 schemas (MS XPS). | P1 | M3 | C |
| TR-XPS-003 | Markup snapshot tests MUST export each display-list conformance scene (S03.12) and compare FixedPage markup with golden files. | P1 | M3 | U |
| TR-XPS-004 | Determinism tests MUST compare package bytes across two runs, the Tier 1 legs and parallelism settings. | P1 | M3 | U |
| TR-XPS-005 | Text tests MUST verify glyph placement (including Arabic and Hebrew bidi runs and vertical text) and text extraction of the multilingual corpus through MuPDF with at least 99.5% character accuracy. | P1 | M3 | U |
| TR-XPS-010 | The conformance consumer set (MuPDF `mutool draw` for both variants; WPF `XpsDocument` load and render on the Windows runner for MS XPS, pending owner approval; Windows XPS Viewer manually per release) MUST render the visual corpus for RR-XPS-001. | P1 | M3 | V, M |
| TR-XPS-011 | Fuzz tests MUST export random display lists and require schema-valid packages or a documented error. | P2 | M3 | F |
| TR-XPS-012 | AI-surface tests MUST cover the `xps` object mapping, `PSA2801` and `PSA2802`, and PSL2801 fixtures. | P1 | M3 | U |
| TR-XPS-013 | Epic E28 MUST NOT close until TR-XPS-001 to TR-XPS-005, TR-XPS-010 and TR-XPS-012 pass on Tier 1 RIDs and NFR-XPS-001, NFR-XPS-002 and NFR-XPS-004 are met. | P1 | M3 | C |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| Export.IXpsOptions | `XpsExportOptions` (sealed record; no interface) | IR-XPS-001, IR-XPS-002 | P1 | Interface-per-class is not reproduced; members map as for `Export.XpsOptions` |
| Export.XpsOptions | `XpsExportOptions` | IR-XPS-002, FR-XPS-001..113 | P1 | SaveMetafilesAsPng → `Images.MetafilesAsPng`; DrawSlidesFrame → `SlideFrame`; ShowHiddenSlides → `Pages.IncludeHidden`; base `SaveOptions` members are mapped in [21](21-pptx-io.md). Beyond parity: OpenXPS variant, subsetting and obfuscation control, outline, thumbnail, resolution reduction, JPEG pass-through |

## 12. AI surface

XPS adds no `DeckView` fields and no `ElementRef` steps. It plugs into the `exportPresentation` request of [27](27-pdf-export.md) §12.2 with `format: "xps"`.

### 12.1 `xps` parameters

| Field | Type | Values and range | Default |
|---|---|---|---|
| `variant` | string | `xps` (MS XPS 1.0), `oxps` (OpenXPS) | `xps` |
| `fonts.embedding` | string | `subset`, `full` | `subset` |
| `fonts.obfuscate` | boolean | | true |
| `fonts.restricted` | string | `outline`, `raster`, `error` | `outline` |
| `fonts.syntheticBold` | string | `glyphsWithOutlineStroke`, `styleSimulation` | `glyphsWithOutlineStroke` |
| `images.jpegQuality` | integer | 1–100 | 95 |
| `images.passThroughJpeg` | boolean | | true |
| `images.sufficientResolution` | number or null | 36–2400 | 300 |
| `images.metafilesAsPng`, `images.metafileRasterDpi`, `images.rasterIslandDpi` | boolean, number 72–1200, number 72–1200 | | false, 300, 300 |
| `documentOutline` | boolean | | true |
| `thumbnail` | object or null | `{ maxLongEdge: 32–1024, format: "png" or "jpeg" }` | `{ maxLongEdge: 256, format: "png" }` |
| `coreProperties` | boolean | | true |
| `reuseSharedContent` | boolean | | false |
| `zipCompression` | string | `fastest`, `optimal`, `smallest` | `optimal` |

### 12.2 Operation errors

| Code | When | Hint |
|---|---|---|
| PSA2801 | `variant` conflicts with the output target's extension, or a field is not valid for the variant | States the variant implied by the extension |
| PSA2802 | A font cannot be embedded and `fonts.restricted` is `error` | Lists fonts and run refs; suggests `outline` or `formatText` with an embeddable font |

### 12.3 Preflight lint

| Rule | Severity | Package | Checks | Threshold | Suggested fix |
|---|---|---|---|---|---|
| PSL2801 | info | rendering | Content XPS cannot express as vectors (blend modes, non-gradient luminosity masks, shape gradients, focal-radius radial gradients) will be rasterized | at least one; reports count and page-area percentage | none; hint suggests PDF for full vector fidelity |

The `export:xps` profile also runs PSL2701, PSL2703, PSL2704 and PSL2709 of [27](27-pdf-export.md) §12.5.

## 13. Open questions

1. Default variant: MS XPS 1.0 (compatibility, section 6.1) or OpenXPS (newest standard). Proposed: MS XPS. Owner decides. Tracked as D-069.
2. Part media types are taken to be identical in both variants (SR-XPS-001); confirm against the ECMA-388 content-type table. E28 decides.
3. The restricted-font relationship is written from the FixedDocument part (FR-XPS-070); confirm the source part required by ECMA-388 and XPS 1.0. E28 decides.
4. Print tickets, XPS digital signatures, discard control and story fragments: P3 unless users ask. Owner decides. Tracked as D-070.
5. Hairline width (FR-XPS-027): 0.75 pt approximates a 96-DPI device pixel; confirm the XPS semantics of `StrokeThickness="0"` with the consumer set. E28 decides.
6. WPF `XpsDocument` on the Windows runner as a test-only conformance consumer (not a package dependency). Owner decides. Tracked as D-071.
7. Page markup details, found by T28.03.01. §6.8 asks for LF newlines while SafeXml ends the XML declaration with CRLF (FR-PKG-446); FixedPage follows §6.8 and the document, sequence and core-properties parts still use CRLF, so either §6.8 or SafeXml should change for consistency. §6.7 names the root canvas of notes and handout pages after the first slide they show, which repeats the slide page's `Slide<sldId>` against FR-XPS-030; the default gives later requests `Slide<id>_2`, `_3`. FR-XPS-020 gives the root transform as `1.33333` while §6.8's six matrix decimals would give `1.333333`; FR-XPS-020 is followed. Opacity uses the four-decimal coordinate rule, which the spec does not state.
8. Font part names and page writing, found by T28.07.01. FR-XPS-072 names a font part by its glyph set, which is final only after the last page, while §6.2 step 3 writes pages one at a time and needs each `FontUri` then; the registry names fonts when sealed, so either the page writer defers font names or the exporter pre-scans glyph sets before writing pages. Spec 28 has no code for an unreadable font program (PDF reports PS2719); XPS draws outlines without a diagnostic.
9. Page emitter limits, found by T28.03.03. Inlining expands a sub-list once per use, so the emitter caps sub-list depth at 64 and expanded commands at 16,777,216 per page; §8 names no such limits. The chapter does not say whether a Clip on a canvas that also has a RenderTransform is in pre- or post-transform space; the emitter never puts both on one canvas. FR-XPS-029's VisualBrush reuse waits for T28.04.05, and T28.06.04 also claims glyph clips. XPS has no clip antialiasing switch, so PushClip's flag is ignored.
10. Fills and strokes, found by T28.03.04. FR-XPS-024 lists every stroke attribute while FR-XPS-031 says to omit defaults; all are written. The chapter does not say whether StrokeMiterLimit's ratio is to the thickness or half of it, or whether StrokeDashOffset may be negative (written as is). The ECMA-388 attribute order is not checked against the schema. Solid color formatting sits in XpsPathWriter until T28.04.01's XpsBrushWriter takes it over, and visual conformance scenes for strokes are not added yet.
11. Brushes, found by T28.04.01. A focal point on the end circle is routed to an island, since RR-XPS-007 promises exact results only for a focal point inside, while FR-XPS-042 says outside. Gradient strokes the XPS brushes cannot draw are treated like fills, though FR-XPS-042 speaks only of fills and T28.05.03 does not mention gradient islands. Sweep gradients have no XPS brush and the chapter is silent on them. SpreadMethod and ColorInterpolationMode are always written. Premultiplied alpha interpolation cannot be expressed, which RR-XPS-002's 4/255 tolerance allows. The gradient visual scenes of the task's Tests line wait for a conformance consumer.
12. Rectangle gradients, patterns and resources, found by T28.04.02, T28.04.03 and T28.04.05. Each wedge is a clipped canvas holding a path that fills the polygon's bounds, as the text reads. There is no sub-list identity across pages while §6.2 releases each display list after its page, so the caller must count uses on every page before emitting the first, with per-display-list identity by default. The resource key namespace is assumed the same for both variants, and a ResourceDictionary with both Source and local entries is assumed legal. Hairline strokes, huge wedge coordinates and translucent stops needing a background go to islands, and there is no pattern tile-size limit. Open question 9's note that these writers are pending is now outdated.
13. Lines from right to left, found by T28.12.03. The chapter does not say in which order the runs of a line stand in the markup. They are written in visual order, from left to right, and each run holds its own text in logical order; the picture is right, but a reader that takes the text in the order of the markup gets the words of an Arabic or Hebrew line backwards. Default: as it is, until a reader was tested (MuPDF, the XPS viewer of Windows). Tracked as D-169.
