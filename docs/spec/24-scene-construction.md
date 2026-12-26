# 24. Scene construction and page layouts

Status: Draft 0.1 · Area code: SCN · Epic: [E24](../backlog/E24-scene-construction.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [07](07-document-model.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [13](13-tables.md), [14](14-pictures-imaging.md), [15](15-media-ole-ink-zoom.md), [20](20-animation-transitions.md), [38](38-ai-agent-interface.md)

## 1. Scope

Scene construction turns the document model into one display list ([03](03-display-list.md)) per page. It is the only producer of display lists for presentation content (AP4) and lives in `PowerSharp.Rendering`.

In scope:

- `RenderSession`: snapshot semantics, page enumeration, page kinds (slide, notes page, handout page, layout, master, notes master, handout master, shape thumbnail), page geometry.
- Slide composition: background inheritance, master and layout shape visibility (`showMasterSp`), placeholder visibility, z-order, groups, hidden slides and shapes.
- Emission of shapes (geometry, transforms, fills, lines, arrowheads, compound lines, sketch styles), text (glyph runs from the chapter 12 layout, decorations, highlight, bullets, fields, text effects, vertical text, WordArt warps), effects (effect stacks, effect DAG approximation, 3D approximations) and pictures (crop, fill rectangle, tiling, image effects, vector sub-lists for SVG and metafiles).
- Hooks for content owned elsewhere: tables (E13), charts (E17), SmartArt (E18), math (E19), media posters, OLE previews, ink, zoom frames and 3D models (E15), `mc:AlternateContent` fallbacks.
- Master and layout content as shared sub-lists, scene caches with content-hash keys.
- Notes pages, handout pages (all nine handout kinds), comment areas, black-and-white and grayscale output modes (`bwMode`), rendering options (ligatures, default fonts, ink), thumbnails and shape images (`ShapeImageBounds`).
- Links, structure tags and reading order for tagged outputs (PDF/UA-2, HTML), and element markers at shape, paragraph, run, word and letter granularity for exporters and vision marks.
- The overlay hook used by vision renders ([38](38-ai-agent-interface.md) §8), scene overrides used by animation frames ([20](20-animation-transitions.md)), and the scene metrics used by layout lint.
- Parallel page building and the public rendering entry points.

Out of scope: display-list types and backend contract ([03](03-display-list.md)); rasterization and raster files ([25](25-raster-backend.md)); text layout and font resolution ([12](12-fonts-text-layout.md)); geometry evaluation of presets and custom paths ([09](09-shapes-geometry.md)); the meaning of fill, line, effect and 3D properties ([10](10-fill-line-effects-3d.md)); table, chart, SmartArt and math layout ([13](13-tables.md), [17](17-charts-rendering.md), [18](18-smartart.md), [19](19-math.md)); exporters ([27](27-pdf-export.md)–[30](30-web-exports.md)); slide-size reflow, RTL mirroring and other deck-wide transformations (chapter 40), which consume the scene metrics defined here.

## 2. Normative references

| Reference | Clauses used |
|---|---|
| ECMA-376-1:2016 (PresentationML) | elements `p:sld`, `p:sldLayout`, `p:sldMaster`, `p:notes`, `p:notesMaster`, `p:handoutMaster`, `p:cSld`, `p:bg`, `p:bgPr`, `p:bgRef`, `p:spTree`, `p:clrMapOvr`, `p:hf`, `p:sldSz`, `p:notesSz`, `p:ph`; attributes `showMasterSp`, `p:presentation@firstSlideNum` |
| ECMA-376-1:2016 (DrawingML) | `a:xfrm`, `a:grpSpPr` (`a:chOff`, `a:chExt`), `a:bodyPr` (`rot`, `upright`, `vert`, `anchor`, `anchorCtr`, insets, `numCol`, `spcCol`, `rtlCol`, `vertOverflow`, `horzOverflow`), `a:prstTxWarp`, `a:effectLst`, `a:effectDag`, `a:scene3d`, `a:sp3d`, `a:ln` (`a:prstDash`, `a:custDash`, `a:headEnd`, `a:tailEnd`), simple types `ST_BlackWhiteMode`, `ST_PresetLineDashVal`, `ST_TextShapeType`, `ST_TextVerticalType`, `ST_PathFillMode` |
| ECMA-376-1:2016 supplementary files | `presetShapeDefinitions.xml`, `presetTextWarpDefinitions.xml` |
| [MS-OI29500] | PowerPoint rendering deviations for the elements above |
| [MS-PPTX], [MS-ODRAWXML] | decorative flag (`adec:decorative`), ink content parts, zoom objects, 3D model objects, modern comments |
| ISO 32000-2:2020 §14.7–14.9; ISO 14289-2:2024 (PDF/UA-2); Well-Tagged PDF (WTPDF) 1.0 | logical structure, structure roles, artifacts, alternate and actual text, language |
| WCAG 2.2 §1.1.1, §1.3.1, §1.3.2, §1.4.1 | text alternatives, structure, meaningful sequence, use of colour |
| W3C InkML | ink traces and brushes (rendered through the chapter 15 hook) |
| glTF 2.0 (ISO/IEC 12113:2022) | 3D model objects (poster rendering; chapter 15 owns the model) |
| Machado, Oliveira and Fernandes (2009) | colour-vision-deficiency simulation used by vision renders |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Page | One output surface: a slide, a notes page, a handout page, a layout or master shown on its own, or a shape image |
| Page source | The model objects that feed a page (for a slide: the slide, its layout and master) |
| Scene | The display list of a page plus its metrics |
| Render session | An immutable snapshot of a presentation version, options and font provider; all pages of one export come from one session |
| Shared sub-list | A display list for master or layout content reused by several pages through `DrawList` |
| Scene metrics | Per-element measured geometry and text results, in page coordinates |
| Overlay | Content appended after the page content by a hook (vision marks) |
| Element marker | A `BeginElement`/`EndElement` annotation (03) naming the model element (shape, paragraph, run, word or letter) behind a range of commands by its `ElementRef` |
| Scene overrides | Per-element state changes applied while building (animation frames) |

### 3.2 Pipeline

For each page, the scene builder runs these stages in order: (1) resolve the page source, page size and effective colour map; (2) emit the background; (3) emit master content when shown; (4) emit layout content when shown; (5) emit page content in z-order, element by element (geometry → fill → line → text → effects wrap → links → structure); (6) apply the overlay; (7) finish metrics. Stages 3–5 recurse into groups and graphic frames. Effective values always come from the resolver of 01 §6.3.

### 3.3 API sketch (`PowerSharp.Rendering`)

```csharp
namespace PowerSharp.Rendering;

public sealed class RenderSession : IDisposable
{
    public static RenderSession Create(Presentation presentation, RenderOptions? options = null);
    public long PresentationVersion { get; }                 // version captured at creation
    public RenderOptions Options { get; }
    public IReadOnlyList<PageRef> GetPages(PageSelection selection);
    public ScenePage BuildPage(PageRef page, CancellationToken ct = default);
    public IEnumerable<ScenePage> BuildPages(PageSelection selection, CancellationToken ct = default); // ordered, parallel inside
    public ScenePage BuildShapePage(ElementRef shape, ShapePageOptions? options = null, CancellationToken ct = default); // vector page of one shape
}

public readonly record struct PageRef(ScenePageKind Kind, int Index, ElementRef Source, int SubPage = 0);
public enum ScenePageKind { Slide, NotesPage, HandoutPage, Layout, Master, NotesMaster, HandoutMaster, ShapeImage }
// Maps onto the chapter 03 PageInfo kind: Slide, Layout, Master → Slide; NotesPage, NotesMaster → NotesPage;
// HandoutPage, HandoutMaster → HandoutPage; ShapeImage → ShapeThumbnail.

public sealed class ScenePage
{
    public PageRef Page { get; }
    public DisplayList DisplayList { get; }
    public SceneMetrics Metrics { get; }
}

public sealed record PageSelection
{
    public static PageSelection AllSlides { get; }
    public static PageSelection Slides(params int[] indices);           // zero-based positions
    public static PageSelection SlideRange(int first, int lastInclusive);
    public bool IncludeHidden { get; init; }
}

public sealed record RenderOptions
{
    public FontOptions Fonts { get; init; } = FontOptions.Default;       // chapter 12: provider, default regular and East Asian fonts, substitution table
    public bool DisableLigatures { get; init; }
    public bool DisableText3D { get; init; }                             // 3D text drawn flat (FR-SCN-366)
    public bool DisableLineEndCropping { get; init; }                    // lines keep full length under arrowheads (FR-SCN-367)
    public PageLayoutOptions PageLayout { get; init; } = SlidePageLayout.Default;
    public InkRenderOptions Ink { get; init; } = InkRenderOptions.Default;
    public ChartRenderOptions Charts { get; init; } = ChartRenderOptions.Default; // chapter 17 (IR-CHR-006): colour-vision-safe, label collisions, accessibility
    public OutputColorMode ColorMode { get; init; } = OutputColorMode.Color;
    public ColorGlyphMode ColorGlyphs { get; init; } = ColorGlyphMode.PowerPoint; // emoji and other colour glyphs, 12 section 6.17
    public bool IncludeHiddenSlides { get; init; }
    public bool RenderHiddenShapes { get; init; }
    public bool RenderEmptyPlaceholders { get; init; }                  // edit-view look: fills, outlines and prompt text
    public bool PreferSvg { get; init; } = true;
    public bool ApplyImageOrientation { get; init; }
    public bool RenderZoomTargetsLive { get; init; }                    // Enhancement: draw target slides instead of stored zoom images
    public bool SlideShowSemantics { get; init; }                       // media hidden while not playing are omitted (15 RR-MED-003)
    public IResourceResolver? Resources { get; init; }                  // linked images and media posters
    public TimeProvider Time { get; init; } = TimeProvider.System;      // date-time fields
    public SceneOverrides? Overrides { get; init; }
    public ISceneOverlay? Overlay { get; init; }
    public StructureMode Structure { get; init; } = StructureMode.None; // None, Tagged
    public ReadingOrderMode ReadingOrder { get; init; } = ReadingOrderMode.Document; // Document, TitleFirst, Visual
    public int TitleHeadingLevel { get; init; } = 1;                    // 1–6
    public bool EmitLinks { get; init; } = true;
    public bool AllowScriptLinks { get; init; }                         // javascript: URIs, default dropped
    public ElementMarkerLevel ElementMarkers { get; init; } = ElementMarkerLevel.Shape; // section 4.22
    public SceneContributors Contributors { get; init; } = SceneContributors.Default;
    public IRenderCacheStore? Cache { get; init; }                      // Enhancement: content-addressed cache of rendered pictures (spec 40 EN-18)
    public int? MaxDegreeOfParallelism { get; init; }
    public SceneLimits Limits { get; init; } = SceneLimits.Default;
    public IDiagnosticsSink? Diagnostics { get; init; }
    public IProgress<ProgressInfo>? Progress { get; init; }
}

public abstract record PageLayoutOptions;                               // replaces ISlidesLayoutOptions
public sealed record SlidePageLayout : PageLayoutOptions
{
    public static SlidePageLayout Default { get; } = new();
    public CommentsPlacement Comments { get; init; } = CommentsPlacement.None;
    public CommentsAreaOptions CommentsArea { get; init; } = new();
}
public sealed record NotesPageLayout : PageLayoutOptions
{
    public NotesPageSource Source { get; init; } = NotesPageSource.NotesMaster; // NotesMaster, SlideWithNotes
    public NotesPlacement Notes { get; init; } = NotesPlacement.BelowFull;      // used by SlideWithNotes
    public bool ContinueLongNotes { get; init; } = true;                        // used by NotesMaster: false cuts long notes off (FR-SCN-283)
    public CommentsPlacement Comments { get; init; } = CommentsPlacement.None;
    public CommentsAreaOptions CommentsArea { get; init; } = new();
}
public sealed record HandoutPageLayout : PageLayoutOptions
{
    public HandoutKind Kind { get; init; } = HandoutKind.SixHorizontal;
    public bool FrameSlides { get; init; } = true;
    public bool PrintSlideNumbers { get; init; }
    public bool IncludeCommentPages { get; init; }
    public Size? PageSize { get; init; }                                  // default p:notesSz
}
public sealed record CommentsAreaOptions(
    Length? Width = null,                                                 // default 2.5 in (right) or 30% of slide height (bottom)
    ColorSpec? Background = null,                                         // default #F2F2F2
    bool ShowCommentsWithoutAuthor = true,
    bool IncludeReplies = true,
    bool MarkersOnSlide = true);

public enum NotesPlacement { None, BelowFull, BelowTruncated }
public enum CommentsPlacement { None, Bottom, Right }
public enum HandoutKind { One, Two, Three, FourHorizontal, FourVertical, SixHorizontal, SixVertical, NineHorizontal, NineVertical }
public enum OutputColorMode { Color, Grayscale, BlackAndWhite }
public enum ColorGlyphMode { PowerPoint, Always, Never }
public enum BlackWhiteConversion { Auto, Threshold25, Threshold50, Threshold75, Otsu, OrderedDither, FloydSteinberg } // 1-bit outputs, chapter 25
public enum ShapeImageBounds { Slide, Shape, Appearance, Frame }       // Frame: a:xfrm rectangle, content clipped (FR-SCN-388)
public enum ElementMarkerLevel { Shape, Paragraph, Run, Word, Letter } // each level includes the coarser ones (FR-SCN-501)
public sealed record InkRenderOptions(bool HideInk = false, bool InterpretMaskAsOpacity = false)
{ public static InkRenderOptions Default { get; } = new(); }

public sealed record SceneLimits(int MaxGroupDepth = 64, int MaxShapesPerPage = 100_000,   // views of MaxGroupDepth, MaxShapesPerSlide
    long MaxCommandsPerPage = 1_000_000, int MaxZoomDepth = 1)                              // MaxSceneCommandsPerPage, MaxZoomDepth
{ public static SceneLimits Default { get; } = new(); }

public sealed record TextReveal(TextRevealUnit Unit, int VisibleCount, float? InProgressOpacity = null);  // first VisibleCount units drawn; the next at InProgressOpacity; empty paragraphs count
public enum TextRevealUnit { Paragraph, Word, Letter }

public sealed record SceneContributors(                                   // explicit composition, no discovery (AP6)
    IGraphicFrameRenderer? Tables, IGraphicFrameRenderer? Charts, IGraphicFrameRenderer? SmartArt,
    IInlineMathRenderer? Math, IInkRenderer? Ink, IModel3DRenderer? Models3D)
{ public static SceneContributors Default { get; } }                      // the renderers referenced by PowerSharp.Rendering

public interface IGraphicFrameRenderer
{
    bool CanRender(GraphicFrame frame);
    void Render(GraphicFrame frame, SceneContext context, DisplayListBuilder builder);
}

public interface ISceneOverlay
{
    void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page);
}

public sealed record SceneOverrides(IReadOnlyDictionary<ElementRef, ElementOverride> Elements, TimeSpan? MediaTime = null)
{
    public static SceneOverrides Empty { get; }
    public static SceneOverrides FromAnimationState(Slide slide, SlideAnimationState state);   // the adapter of FR-SCN-430
}
public sealed record ElementOverride(bool? Visible = null, Matrix3x2? Transform = null, float? Opacity = null,
    ColorF? FillColor = null, ColorF? LineColor = null, TextReveal? Reveal = null)
{ public TargetAnimationState? Animation { get; init; } }                // what the chapter 20 engine computed; the other members apply on top of it

public interface IVideoFrameSource                                       // SceneContributors.VideoFrames; null = posters (FR-SCN-431)
{
    ReadOnlyMemory<byte>? GetFrame(VideoFrame video, TimeSpan time, CancellationToken cancellationToken);   // an encoded image, or null = the poster
}

public sealed class SceneMetrics
{
    public IReadOnlyList<ElementMetrics> Elements { get; }               // z-order
    public ElementMetrics? Find(ElementRef element);
}
public sealed record ElementMetrics(ElementRef Ref, ElementKind Kind, int ZIndex,
    RectangleF GeometryBounds, RectangleF VisualBounds,                  // page points
    Path? Outline,                                                       // transformed geometry for hit tests; null for groups, tables and parts
    bool IsOpaque, float OffPageFraction, TextMetrics? Text);
public sealed record TextMetrics(RectangleF ContentBounds, RectangleF AvailableBounds,
    float OverflowPoints, int OverflowLines, int LineCount, float MinFontSize, float FontScaleApplied);

public sealed record ShapeImageOptions(ShapeImageBounds Bounds = ShapeImageBounds.Shape,
    bool IncludeBackground = false, RasterOptions? Raster = null);       // RasterOptions: chapter 25
public sealed record ShapePageOptions(ShapeImageBounds Bounds = ShapeImageBounds.Appearance,
    bool IncludeBackground = false, bool ApplyRotation = true);          // vector shape pages (FR-SCN-387, FR-SCN-388)

public static class RenderingExtensions                                  // entry points
{
    public static DisplayList BuildDisplayList(this Slide slide, RenderOptions? options = null);
    public static ScenePage BuildScene(this Slide slide, RenderOptions? options = null);
    public static DisplayList BuildDisplayList(this Shape shape, ShapePageOptions? options = null, RenderOptions? render = null);
    public static ScenePage BuildScene(this Shape shape, ShapePageOptions? options = null, RenderOptions? render = null);
    public static RenderedImage RenderToImage(this Slide slide, RasterOptions? options = null, RenderOptions? render = null);
    public static RenderedImage RenderToImage(this Shape shape, ShapeImageOptions? options = null, RenderOptions? render = null);
    public static RenderedImage RenderToImage(this Paragraph paragraph, RasterOptions? options = null, RenderOptions? render = null);
    public static RenderedImage RenderThumbnail(this Slide slide, int maxLongEdge = 256);
    public static IEnumerable<RenderedImage> RenderPages(this Presentation presentation, PageSelection selection,
        RasterOptions? options = null, RenderOptions? render = null);
}
```

The black-and-white mode of a shape is part of the model (`Shape.BlackWhiteMode`, declared on `spPr`/`grpSpPr`):

```csharp
namespace PowerSharp.Shapes;
public enum BlackWhiteMode { Color, Automatic, Gray, LightGray, InverseGray, GrayWhite, BlackGray, BlackWhite, Black, White, Hidden, Unknown }
// Shape.BlackWhiteMode: BlackWhiteMode? (null = not declared, effective Automatic)
```

## 4. Functional requirements

### 4.1 Render session

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-001 | `RenderSession.Create` MUST capture the presentation version, options and font provider; building a page after the presentation changed MUST throw `InvalidOperationException` naming both versions. | P0 | M2 | U |
| FR-SCN-002 | A session MUST be safe for concurrent `BuildPage` calls on different pages (FR-ARC-070). | P0 | M2 | U |
| FR-SCN-003 | `GetPages` MUST enumerate pages for the selection and page layout: one page per selected slide for `SlidePageLayout`, one or more per slide for `NotesPageLayout`, and ⌈n ÷ slots⌉ pages for `HandoutPageLayout`, plus comment pages when requested. | P0 | M2 | U |
| FR-SCN-004 | Hidden slides (`p:sld@show="0"`) MUST be excluded unless `IncludeHiddenSlides` or `PageSelection.IncludeHidden` is true. | P0 | M2 | U |
| FR-SCN-005 | Disposing a session MUST release its caches; display lists already returned MUST stay valid. | P0 | M2 | U |
| FR-SCN-006 | Pages of layouts, masters, the notes master and the handout master MUST be buildable on their own (`PageKind.Layout` and so on). | P1 | M2 | U |
| FR-SCN-007 | Scene construction MUST read effective values only through the 01 §6.3 resolver and never mutate the model. | P0 | M2 | A |

### 4.2 Page geometry

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-020 | Slide, layout and master pages MUST use `p:sldSz` converted to points (03 §3); notes and handout pages MUST use `p:notesSz` unless the page layout overrides it. | P0 | M2 | U |
| FR-SCN-021 | Each display list MUST carry `PageInfo` with kind, zero-based index, label (slide number text) and the presentation's default language. | P0 | M2 | U |
| FR-SCN-022 | A zero or negative page size MUST be replaced by 720 × 540 pt, and a side outside the ECMA-376 `ST_SlideSizeCoordinate` range (914,400 to 51,206,400 EMU) MUST be clamped into it, both with `PS2410`. | P0 | M2 | U |
| FR-SCN-023 | Slide numbers in labels and fields MUST start at `p:presentation@firstSlideNum` (default 1) and count hidden slides. | P0 | M2 | U |

### 4.3 Slide composition

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-040 | A slide page MUST be composed from bottom to top: background, master content (when shown), layout content (when shown), slide content, overlay. | P0 | M2 | U, V |
| FR-SCN-041 | Master content MUST be shown on a slide only when neither the slide nor its layout has `showMasterSp="0"`; layout content MUST be shown only when the slide does not have `showMasterSp="0"`; absent attributes mean true. | P0 | M2 | U |
| FR-SCN-042 | Master and layout content MUST consist of their non-placeholder shapes in `p:spTree` order; placeholders of masters and layouts MUST NOT be drawn on slide pages. | P0 | M2 | U, V |
| FR-SCN-043 | Slide content MUST include every slide shape in `p:spTree` order, placeholders included; header, footer, date and slide-number content MUST appear only where the slide itself has those placeholder shapes. | P0 | M2 | U |
| FR-SCN-044 | Placeholders without content (no text, no picture, no graphic) MUST NOT be drawn at all unless `RenderEmptyPlaceholders` is true, in which case their fill, outline and prompt text (custom prompt, else the layout placeholder's text) MUST be drawn. | P0 | M2 | U, V |
| FR-SCN-045 | Layout and master pages MUST draw their own placeholders, with their prompt text only when `ShowPlaceholderPrompts` is set (RR-DOM-010; dates, footers, headers and slide numbers always show their text), and a layout page MUST draw the master content when the layout does not hide it. | P1 | M2 | V |
| FR-SCN-046 | Shapes with `cNvPr@hidden="1"` MUST NOT be drawn unless `RenderHiddenShapes` is true; hidden groups MUST hide their children. | P0 | M2 | U |
| FR-SCN-047 | Groups MUST be emitted as their children in order inside the marker of the group, each child placed directly on the page (section 6.2); a group MUST become a layer only when it has effects, opacity overrides or a `bwMode` that changes its children. | P0 | M2 | U |
| FR-SCN-048 | Group nesting deeper than `MaxGroupDepth` MUST be cut off with `PS2409`; content beyond `MaxShapesPerPage` or `MaxCommandsPerPage` MUST be dropped with `PS2409`. | P0 | M2 | U, F |
| FR-SCN-049 | A slide whose layout or master is missing MUST render with the parts that exist and report `PS2401`. | P0 | M2 | U |
| FR-SCN-050 | The effective colour map (master `p:clrMap` with layout and slide `p:clrMapOvr`) MUST be applied to every colour of master, layout and slide content as chapter 08 defines, per page. | P0 | M2 | U, V |
| FR-SCN-051 | Shape order on the page MUST follow `p:spTree` document order including `mc:AlternateContent` choices selected by chapter 06 processing. | P0 | M2 | U |

### 4.4 Background

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-070 | The background MUST be the first `p:bg` found on the slide, then the layout, then the master; without any, the page MUST be white. | P0 | M2 | U, V |
| FR-SCN-071 | `p:bgPr` MUST be emitted as its fill (chapter 10) over the whole page, with `shadeToTitle` ignored and `p:bgPr` effects applied as a layer. | P0 | M2 | V |
| FR-SCN-072 | `p:bgRef@idx` from 1 to 999 MUST use the theme fill style list entry idx and from 1001 upward the background fill style list entry idx − 1000, with the `p:bgRef` colour as the style colour; idx 0 and 1000 MUST mean no background. | P0 | M2 | U |
| FR-SCN-073 | An opaque solid background MUST be stored as `DisplayList.Background`; other backgrounds MUST be emitted as a page-sized fill inside an artifact of kind background. | P1 | M2 | U |
| FR-SCN-074 | Picture backgrounds MUST honour stretch, tile and image effects as for shape picture fills (section 6.9). | P0 | M2 | V |
| FR-SCN-075 | Notes and handout pages MUST take their background from the notes slide or notes master, and the handout master, by the same rules. | P0 | M3 | V |

### 4.5 Shapes: geometry, fill and line

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-090 | Each shape's transform MUST be built from `a:xfrm` (offset, extents, rotation, flips) and the placement and scale of its ancestor groups per section 6.2, in points; group scale MUST NOT change line widths or text. | P0 | M2 | U |
| FR-SCN-091 | Shape geometry MUST be the chapter 09 path list (preset or custom) evaluated for the shape's extents and adjust values; each path MUST keep its own fill mode, stroke flag and fill rule. | P0 | M2 | U |
| FR-SCN-092 | Path fill modes `lighten`, `lightenLess`, `darken` and `darkenLess` MUST modify the resolved fill colours as section 6.4 defines; `none` MUST suppress the fill of that path; `stroke="0"` MUST suppress its outline. | P0 | M2 | U, V |
| FR-SCN-093 | Solid fills MUST become `SolidPaint` with the resolved colour and alpha. | P0 | M2 | U |
| FR-SCN-094 | Linear gradients MUST become `LinearGradientPaint` with the angle and `scaled` semantics of section 6.4; path gradients `circle`, `rect` and `shape` MUST become `RadialGradientPaint`, `RectGradientPaint` and `ShapeGradientPaint` using `a:fillToRect` as the focus and `a:tileRect` as the bounds. Measured on PowerPoint: opaque lists of two stops (0, A), (1, B) or three stops (0, A), (p, B), (1, A) blend per segment in gamma 2.2 light with the share h(t) = (Φ(4t − 2) − Φ(−2)) ÷ (1 − 2Φ(−2)), Φ being the normal distribution, and MUST get extra stops that follow this curve; all other lists blend in sRGB. | P0 | M2 | U, V |
| FR-SCN-095 | Gradient fills with `rotWithShape="0"` MUST keep the gradient unrotated while the shape rotates. | P0 | M2 | V |
| FR-SCN-096 | Pattern fills MUST become `PatternPaint` using the chapter 10 definition of the 54 `ST_PresetPatternVal` presets with foreground and background colours. | P0 | M2 | V |
| FR-SCN-097 | Picture fills of shapes MUST become clipped image draws (stretch) or `ImagePaint` (tile) per section 6.9. | P0 | M2 | V |
| FR-SCN-098 | `a:grpFill` MUST use the nearest ancestor group's effective fill, evaluated in the group's coordinate space. | P0 | M2 | V |
| FR-SCN-099 | Outline width MUST be converted to points; width 0 MUST render as a hairline; `a:noFill` lines MUST not be drawn. | P0 | M2 | U |
| FR-SCN-100 | Preset dashes MUST use the patterns of section 6.5 relative to the line width, and `a:custDash` its `d`/`sp` pairs in 1/1000 percent of the width; dash caps MUST follow the line cap with `CapsOnDashes` true, except square caps, which lie only at the ends of the line. | P0 | M2 | U, V |
| FR-SCN-101 | Line joins (`round`, `bevel`, `miter` with `lim` in 1/1000 percent) and caps (`rnd`, `sq`, `flat`) MUST map to the stroke style. | P0 | M2 | U |
| FR-SCN-102 | Compound lines `dbl`, `thickThin`, `thinThick` and `tri` MUST be expanded into fills between offset outlines with the ratios of section 6.5. | P0 | M2 | V |
| FR-SCN-103 | Inset alignment (`algn="in"`) MUST stroke closed paths at double width clipped to the path interior; an open path MUST move by half of the width to the right of its direction, as in PowerPoint. | P0 | M2 | V |
| FR-SCN-104 | Arrowheads (`a:headEnd`, `a:tailEnd`: `triangle`, `stealth`, `diamond`, `oval`, `arrow`, sizes `sm`, `med`, `lg`) MUST be emitted as separate paths with the geometry and line shortening of section 6.5.3, on open paths only. | P0 | M2 | V |
| FR-SCN-105 | Gradient and pattern line fills MUST become the stroke paint of the line. | P1 | M2 | V |
| FR-SCN-106 | Connectors MUST be emitted from the chapter 09 connector geometry like any other shape. | P0 | M2 | V |
| FR-SCN-107 | Sketched lines (Office line-sketch styles curved, freehand and scribble) MUST be rendered by perturbing the outline with a deterministic pseudo-random sequence seeded by the shape ID (section 6.5.6). | P2 | M4 | V |
| FR-SCN-108 | A shape MUST be emitted fill first, then outline, then text, as PowerPoint draws them (measured in PowerPoint 16.0 build 20625). | P0 | M2 | V |

### 4.6 Text

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-130 | Text bodies MUST be laid out by chapter 12 in the text box given by the shape's text rectangle and `a:bodyPr` insets, and every laid-out run MUST become a `DrawGlyphRun` with its font face, positions, cluster map and language. | P0 | M2 | U, V |
| FR-SCN-131 | The text box transform MUST combine the shape transform with `bodyPr@rot` and `upright` per section 6.6: horizontal flips MUST NOT mirror text, vertical flips MUST rotate the text by 180°. | P0 | M2 | V |
| FR-SCN-132 | `bodyPr@vert` values `vert` and `vert270` MUST rotate the text box by 90° and 270°; `eaVert`, `mongolianVert`, `wordArtVert` and `wordArtVertRtl` MUST pass the vertical mode to chapter 12 and emit its vertically oriented glyphs. | P0 | M2 | V |
| FR-SCN-133 | Multi-column text (`numCol`, `spcCol`, `rtlCol`) MUST be emitted from the chapter 12 column layout. | P1 | M2 | V |
| FR-SCN-134 | `vertOverflow="clip"` and `horzOverflow="clip"` MUST clip text to the text rectangle before the insets, each on the sides that it names; `ellipsis` MUST use the chapter 12 truncated layout and clip like `clip`; `overflow` MUST not clip. | P0 | M2 | V |
| FR-SCN-135 | Run solid fills MUST be the glyph-run fill paint; gradient run fills MUST be paints mapped to the box of the line (section 6.6.2) and pattern run fills paints aligned on the page; picture run fills MUST use `PushClipGlyphs` with the image drawn over the box of the line; `a:noFill` runs MUST draw no fill. | P0 | M2 | V |
| FR-SCN-136 | Run outlines (`a:ln` in run properties) MUST become the glyph-run stroke with the line's width, dash, join and paint; a gradient spans the box of the line (section 6.6.2). | P0 | M2 | V |
| FR-SCN-137 | Highlight (`a:highlight`) MUST be a rectangle behind the run from its ascent to its descent across its advance, drawn before all glyphs of the line. | P0 | M2 | V |
| FR-SCN-138 | Underlines MUST be emitted as paths for every `u` value (`sng`, `dbl`, `heavy`, `dotted`, `dottedHeavy`, `dash`, `dashHeavy`, `dashLong`, `dashLongHeavy`, `dotDash`, `dotDashHeavy`, `dotDotDash`, `dotDotDashHeavy`, `wavy`, `wavyHeavy`, `wavyDbl`, `words`) with position and thickness from the font and the patterns of section 6.6.3. | P0 | M2 | V |
| FR-SCN-139 | Underline colour MUST follow `a:uLnTx`/`a:uFillTx` (text colour) or the explicit `a:uLn`/`a:uFill`. | P0 | M2 | V |
| FR-SCN-140 | Strikethrough (`sngStrike`, `dblStrike`) MUST use the font's strikeout position and size. | P0 | M2 | V |
| FR-SCN-141 | Character bullets MUST be glyph runs in the bullet font, size and colour; picture bullets MUST be image draws sized as chapter 12 lays them out; auto-numbers MUST be glyph runs of the number text. | P0 | M2 | V |
| FR-SCN-142 | Fields MUST render their computed value: slide number from FR-SCN-023, date-time formats in the run's language using `RenderOptions.Time`, and other fields from their cached text. | P0 | M2 | U |
| FR-SCN-143 | Run and paragraph effects (`a:effectLst` in run properties) MUST wrap the affected glyph runs in a layer with the effect stack; adjacent runs with equal effects MUST share one layer. | P1 | M2 | V |
| FR-SCN-144 | WordArt warps (`a:prstTxWarp`, all `ST_TextShapeType` values) MUST be rendered by the warp algorithm of section 6.6.5 from `presetTextWarpDefinitions.xml` with the adjust values. | P1 | M2 | V |
| FR-SCN-145 | Warped or outlined text MUST also emit invisible glyph runs (no fill, no stroke) with the original text so exports stay searchable. | P1 | M2 | U |
| FR-SCN-146 | 3D text (`a:sp3d` and `a:scene3d` on `a:bodyPr`) MUST be approximated as section 6.8 defines for shapes. | P2 | M4 | V |
| FR-SCN-147 | Text hyperlinks MUST emit `Link` commands over the run's line-box rectangles (section 6.16). | P0 | M3 | U |
| FR-SCN-148 | Inline math (`a14:m` content) MUST be rendered through `SceneContributors.Math`, else through the `mc:Fallback` picture, else skipped with `PS2405`. | P1 | M4 | V |
| FR-SCN-149 | `DisableLigatures` MUST turn off the `liga`, `clig` and `dlig` features in chapter 12 shaping for the whole session. The PowerPoint layout profile draws no optional ligature in scripts without a shaper of their own (FR-LYT-148), so there the option changes only layouts of the typographic profile. | P1 | M2 | U |

### 4.7 Effects and 3D

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-180 | A shape with effects MUST be emitted as one or more nested layers around its fill, outline and text, divided as [10 §6.12](10-fill-line-effects-3d.md) defines, with the effect stacks of section 6.7 and the bounds of the content without its effects, which the backend extends (section 6.7.3). | P0 | M2 | U, V |
| FR-SCN-181 | `outerShdw`, `innerShdw`, `glow`, `softEdge`, `reflection`, `blur` and `fillOverlay` MUST map to the display-list effects with lengths converted to points and angles to radians. | P0 | M2 | U |
| FR-SCN-182 | `prstShdw` presets `shdw1`–`shdw20` MUST map to one or two outer shadows with the table of chapter 10 section 6.13. | P1 | M2 | V |
| FR-SCN-183 | `a:effectDag` MUST be linearized into an effect stack when its graph is a chain or a supported tree, and otherwise approximated by its first supported effects with `PS2404`. | P2 | M4 | V |
| FR-SCN-184 | Group effects MUST apply to the composited group, except `innerShdw`, `fillOverlay` and `prstShdw`, which a group ignores as in PowerPoint; picture effects to image plus outline; table effects to the cell fills and borders as one layer, without the text of the cells. | P0 | M2 | V |
| FR-SCN-185 | `a:scene3d` cameras MUST be applied as the 2D projection of section 6.8.1: affine for orthographic, isometric and oblique presets, and perspective presets approximated by the best affine fit (P1) or a projective raster warp (P2). | P1 | M4 | V |
| FR-SCN-186 | `a:sp3d` extrusion, contour and bevels MUST be approximated as section 6.8.2 defines, shaded from the light rig and material tables, reporting `PS2403` once per page. | P1 | M4 | V |
| FR-SCN-187 | Shapes with `a:scene3d` but no depth, bevel or contour MUST be drawn flat with only the camera projection. | P1 | M4 | V |

### 4.8 Pictures

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-210 | Picture frames MUST be clipped to their geometry and draw the image placed by the crop and fill rectangle per section 6.9, then the outline. | P0 | M2 | V |
| FR-SCN-211 | Image resources MUST carry the crop and the chapter 10 image-effect chain so the materializer (chapter 14) applies them. | P0 | M2 | U |
| FR-SCN-212 | SVG references MUST be drawn from the chapter 14 SVG sub-list when `PreferSvg` and the SVG interprets, else from the raster fallback; EMF and WMF images MUST be drawn from their sub-lists. A picture with image effects or a shaded path MUST be drawn from its raster fallback when it has one, because these work on pixels. | P0 | M2 | V |
| FR-SCN-213 | Negative crops MUST leave transparent padding inside the frame; crops covering no part of the image MUST draw nothing. | P0 | M2 | V |
| FR-SCN-214 | Tiled picture fills MUST use `ImagePaint` with the offsets, scales, alignment and flips of `a:tile` and the image DPI. | P0 | M2 | V |
| FR-SCN-215 | Missing or undecodable images MUST draw the chapter 14 placeholder inside the clip. | P0 | M2 | V |
| FR-SCN-216 | Picture flips MUST mirror the image content; rotation MUST rotate image and frame together. | P0 | M2 | V |
| FR-SCN-217 | Linked images MUST be resolved through `RenderOptions.Resources` as chapter 14 FR-IMG-073 requires. | P0 | M2 | U |

### 4.9 Graphic frames and other objects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-230 | Graphic frames MUST dispatch on `a:graphicData@uri` to the registered contributor: tables to `Tables`, or to the built-in drawing when it is null, charts and chartex to `Charts`, diagrams to `SmartArt`. | P0 | M2 | U |
| FR-SCN-231 | When no contributor renders a frame, scene construction MUST use, in order, the SmartArt cached drawing part (`dsp:drawing`) shapes (RR-SMA-001 to RR-SMA-003), the frame's `mc:Fallback` picture, or nothing, reporting `PS2405`. The text box of a drawing shape (`dsp:txXfrm`) MUST keep its place when the shape is rotated, and its rotation MUST be added to that of the shape; flips do not change it (measured in PowerPoint 16.0 build 20625). | P0 | M2 | U |
| FR-SCN-232 | OLE objects MUST draw their preview picture (`p:oleObj/p:pic` or the fallback image), scaled to the frame. | P0 | M2 | V |
| FR-SCN-233 | Audio and video frames MUST draw their poster picture; audio frames without one MUST draw the team-authored audio icon. | P0 | M2 | V |
| FR-SCN-234 | Ink content parts MUST be drawn through `SceneContributors.Ink` unless `Ink.HideInk` is true; highlighter (mask) strokes MUST use a Multiply layer, or plain source-over with the stroke's transparency when `InterpretMaskAsOpacity` is true. | P1 | M4 | V |
| FR-SCN-235 | Slide, section and summary zoom objects MUST draw their stored image; with `RenderZoomTargetsLive` (Enhancement) they MUST draw the target slide's scene as a sub-list, nested at most `MaxZoomDepth` levels with cycles cut by `PS2408`. | P1 | M4 | V |
| FR-SCN-236 | 3D model objects MUST draw their fallback poster picture; with `SceneContributors.Models3D` (Enhancement) they MAY draw a rasterized glTF 2.0 view from the stored camera. | P1 | M4 | V |
| FR-SCN-237 | Unknown graphic data without a fallback MUST draw nothing and report `PS2402` once per URI. | P0 | M2 | U |
| FR-SCN-238 | Contributors MUST receive a `SceneContext` with the frame transform, effective colour map, theme, fonts, colour mode, overrides and cancellation, and MUST emit only balanced commands. | P0 | M2 | U |

### 4.10 Shared sub-lists and caching

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-260 | Master and layout content MUST be emitted as shared `DrawList` sub-lists when it contains no per-page dependency (slide-number or date fields, overrides, page-specific colour maps); every page MUST reference the same immutable sub-list, added to its resources by the chapter 03 builder (`ImportSubList`). | P1 | M2 | U |
| FR-SCN-261 | Sub-list cache keys MUST combine the source element identity, a content hash of its effective model subtree, the effective colour map, the page size, the colour mode and the options that change output. | P1 | M2 | U |
| FR-SCN-262 | Text layouts, geometry paths and image resources MUST be cached per session by content-derived keys and reused across pages. | P1 | M2 | B |
| FR-SCN-263 | Enhancement: an `IRenderCacheStore` (`RenderOptions.Cache`), which holds pictures, pages and shared lists, MUST be able to persist display lists across sessions and presentations keyed by content hashes, so batch servers skip unchanged pages and masters. | P2 | M7 | B |
| FR-SCN-264 | Cached and uncached builds MUST produce identical display lists (debug serialization). | P0 | M2 | U |

### 4.11 Notes pages

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-280 | `NotesPageLayout` with `Source = NotesMaster` MUST render the notes page as PowerPoint prints it: notes-master background and non-placeholder shapes, then the notes slide's shapes, with the slide-image placeholder showing the slide scene fitted inside its bounds (aspect preserved, centred) and outlined by the placeholder's line. | P0 | M3 | V |
| FR-SCN-281 | A slide without a notes slide MUST render a notes page generated from the notes master's placeholders with an empty body. | P0 | M3 | U |
| FR-SCN-282 | Header, footer, date and page-number placeholders of the notes master MUST be drawn on the notes page of a slide without a notes slide when the notes master `p:hf` enables them (an attribute that is absent enables its item; without a `p:hf` only the page number is drawn). The notes page of a slide with a notes slide MUST draw the items that the notes slide itself has, whatever the `p:hf` says. The page number MUST be equal to the slide number. Measured in the notes pages that PowerPoint 16.0 build 20625 exports to PDF (T24.09.03). | P0 | M3 | V |
| FR-SCN-283 | The notes body MUST be laid out with the notes master body style. On `NotesMaster` pages, notes that overflow the body placeholder MUST continue on further pages (`PageRef.SubPage`, section 6.12), as PowerPoint 16.0 build 20625 prints them; with `ContinueLongNotes = false` they MUST be clipped and reported with `PS2411`. | P0 | M3 | V |
| FR-SCN-284 | `Source = SlideWithNotes` MUST place the slide at the top of the page and the notes text below in an area of the slide width laid out with the notes master body style (section 6.12). | P1 | M3 | V |
| FR-SCN-285 | `NotesPlacement.BelowFull` MUST grow the page height to fit all notes (continuing on further pages beyond 3× the slide height); `BelowTruncated` MUST use an area half the slide height and truncate with an ellipsis; `None` MUST show the slide only. | P1 | M3 | V |

### 4.12 Comments

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-300 | `CommentsPlacement.Right` MUST widen the page by the comments area width and `Bottom` MUST extend it by the area height, drawing the area background (default #F2F2F2) and the comments of the slide (section 6.13). | P1 | M3 | V |
| FR-SCN-301 | Legacy comments and modern threaded comments (with replies when `IncludeReplies`) MUST both be listed, ordered by anchor position (top to bottom, then left to right) then creation time. | P1 | M3 | U |
| FR-SCN-302 | Comments without an author MUST be listed only when `ShowCommentsWithoutAuthor` is true. | P1 | M3 | U |
| FR-SCN-303 | Each entry MUST show its marker number, author name, date (in the deck language, time zone from `RenderOptions.Time`) and text, with replies indented. | P1 | M3 | V |
| FR-SCN-304 | With `MarkersOnSlide`, numbered markers MUST be drawn at the comment anchors on the slide in the team-authored marker style. | P2 | M3 | V |
| FR-SCN-305 | Comments areas MUST be tagged as artifacts in tagged output; exporters that write comments as annotations (chapter 27) MUST request `CommentsPlacement.None` and read the comments from the model instead. | P1 | M3 | U |

### 4.13 Handout pages

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-320 | Handout pages MUST draw the handout master background, non-placeholder shapes and, when the handout master `p:hf` enables them, its header, footer, date and page-number placeholders, the page number being the handout page number. | P0 | M3 | V |
| FR-SCN-321 | Each `HandoutKind` MUST place slide scenes in the grid of section 6.14: one, two (stacked), three (with note lines), four, six and nine per page, horizontal (row-major) or vertical (column-major) order. | P0 | M3 | V |
| FR-SCN-322 | Each slot MUST fit the slide scene with its aspect ratio preserved and centred; `FrameSlides` MUST outline each slot's slide with a thin line (section 6.14). | P0 | M3 | V |
| FR-SCN-323 | `HandoutKind.Three` MUST draw ruled note lines to the right of each slide, and below it on a landscape page (section 6.14). | P0 | M3 | V |
| FR-SCN-324 | `PrintSlideNumbers` MUST print the slide number under each slot. | P1 | M3 | V |
| FR-SCN-325 | `IncludeCommentPages` MUST append, after the handout pages, pages listing each slide's comments in the comments-area style. | P2 | M3 | V |
| FR-SCN-326 | Slide scenes on handout and notes pages MUST be the same sub-lists as the slides' own pages so exporters can share them. | P1 | M3 | U |

### 4.14 Black-and-white, grayscale and vision previews

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-340 | `OutputColorMode.Grayscale` and `BlackAndWhite` MUST map every colour of each element by its effective `BlackWhiteMode` with the table of section 6.15. | P1 | M3 | V |
| FR-SCN-341 | The effective `BlackWhiteMode` of an element MUST be its declared mode, else `Automatic`. A group's mode is not inherited by its children, also not `Hidden` (measured in PowerPoint 16.0 build 20625). | P1 | M3 | U |
| FR-SCN-342 | `Hidden` MUST suppress the element in both modes; `Color` MUST keep its colours in both modes, except text on a filled shape in `Grayscale` (section 6.15). | P1 | M3 | U |
| FR-SCN-343 | Gradient stops, pattern colours, effect colours and text colours MUST be mapped individually; pictures MUST receive a grayscale effect (and the light, inverse or black-and-white variants per the table). | P1 | M3 | V |
| FR-SCN-344 | Backgrounds MUST be mapped by the `bwMode` of their `p:bg` like fills, and MUST be white in both modes without one (section 6.15). | P1 | M3 | V |
| FR-SCN-345 | `Color` output mode MUST ignore `bwMode` entirely. | P0 | M2 | U |
| FR-SCN-346 | `BlackWhiteConversion` MUST be passed to raster outputs that produce 1-bit images (chapter 25) and MUST NOT affect display lists. | P1 | M2 | U |
| FR-SCN-347 | Enhancement: vision and accessibility renders MUST be able to request colour-vision-deficiency simulation (protanopia, deuteranopia, tritanopia, achromatopsia) and PowerPoint grayscale through chapter 25 raster options, so agents can check meaning that relies on colour (WCAG 1.4.1). | P1 | M2 | V |

### 4.15 Rendering options

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-360 | `RenderOptions` MUST be an immutable record validated on construction (title heading level 1–6, limits positive, parallelism ≥ 1 when set). | P0 | M2 | U |
| FR-SCN-361 | `Fonts` MUST supply the chapter 12 font provider, the default regular font used when a run's font and its fallbacks are unavailable, the default East Asian font and the substitution table. | P0 | M2 | U |
| FR-SCN-362 | `Ink.HideInk` MUST suppress ink content parts and ink annotations on every page. | P1 | M4 | U |
| FR-SCN-363 | Every option MUST have the same effect for every backend; backend-specific settings belong to backend options (chapters 25–30). | P0 | M2 | A |
| FR-SCN-364 | `PreferSvg` and `ApplyImageOrientation` MUST be passed to the image materializer and SVG selection (chapter 14). | P0 | M2 | U |
| FR-SCN-365 | `Resources` MUST be the only path for linked images and media posters; without it they MUST render as placeholders with `PS1405`. | P0 | M2 | U |
| FR-SCN-366 | `DisableText3D` MUST draw text bodies that carry `a:sp3d` or `a:scene3d` as flat text: no camera projection, extrusion, contour or bevel, with their fills, outlines and two-dimensional effects kept and the text kept as glyph runs; the 3D formatting of the shape itself MUST be unaffected. | P1 | M4 | U, V |
| FR-SCN-367 | `DisableLineEndCropping` MUST keep lines at full length under arrowheads by skipping the line shortening of section 6.5.3, while the arrowheads themselves MUST be drawn unchanged. | P1 | M2 | U |

### 4.16 Thumbnails and shape images

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-380 | `ShapeImageBounds.Slide` MUST produce a page of the slide size with only the shape (and its descendants) drawn at its position. | P0 | M2 | V |
| FR-SCN-381 | `ShapeImageBounds.Shape` MUST produce a page of the shape's transformed geometry bounds; `Appearance` MUST produce a page of its visual bounds including outline width, arrowheads and effects. | P0 | M2 | U, V |
| FR-SCN-382 | Shape images MUST have a transparent background unless `IncludeBackground` is true, in which case the slide background clipped to the bounds MUST be drawn first. | P0 | M2 | V |
| FR-SCN-383 | Placeholder shapes MUST render with their inherited formatting and text as on the slide. | P0 | M2 | V |
| FR-SCN-384 | `RenderThumbnail` MUST render the slide with its long edge equal to `maxLongEdge` pixels; the other edge is rounded half to even and is at least 1 pixel. A picture with a long edge of at most 512 pixels is drawn at the largest whole multiple of its size whose long edge is at most 1,024 pixels, and each pixel is the mean of those that it covers, because lines are at least one device pixel wide. | P0 | M2 | U |
| FR-SCN-385 | `RenderingLayoutServices.Default` MUST implement the save-time thumbnail service so PPTX saves can refresh `docProps/thumbnail.jpeg` from the first slide (256-pixel long edge, JPEG quality 85). | P1 | M2 | U |
| FR-SCN-386 | `Paragraph.RenderToImage` MUST lay out the whole text body and emit only that paragraph's lines on a page sized to their bounds. | P2 | M3 | V |
| FR-SCN-387 | `RenderSession.BuildShapePage` and the `Shape` entry points of FR-SCN-495 MUST build a vector display list of one shape and its descendants as a `PageKind.ShapeImage` page (chapter 03 page kind `ShapeThumbnail`), with the bounds and background rules of FR-SCN-380..382, inherited formatting per FR-SCN-383 and the same element markers, links and structure tags as on the slide, for exporters of single shapes (chapters 29 and 30). | P1 | M3 | U |
| FR-SCN-388 | `ShapePageOptions.Bounds = Frame` MUST give a page of the axis-aligned bounds of the shape's frame rectangle (`a:xfrm` offset and extents) after the applied transform, with content outside the frame clipped; `ApplyRotation = false` MUST draw the shape without its own rotation while keeping its flips and the rotations of its descendants. | P1 | M3 | U, V |

### 4.17 Links, structure and reading order

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-400 | With `EmitLinks`, shape click hyperlinks MUST emit `Link` commands over the shape outline and text hyperlinks over their run boxes, with targets mapped by the table of section 6.16. | P0 | M3 | U |
| FR-SCN-401 | Links to slides MUST map to `Page(index)` of the target's page in the current output; links to excluded slides MUST be dropped with `PS2406`. | P0 | M3 | U |
| FR-SCN-402 | `javascript:` links MUST be dropped unless `AllowScriptLinks`; program, macro, OLE-verb, media and custom-show actions MUST never become links (`PS2407`). | P0 | M3 | U |
| FR-SCN-403 | With `Structure = Tagged`, every page MUST be wrapped in a `Sect` structure element titled with the slide title, and content MUST be tagged by the rules of section 6.17. | P0 | M3 | U, C |
| FR-SCN-404 | Title placeholders MUST be tagged as headings at `TitleHeadingLevel`, body paragraphs as `P`, bulleted and numbered paragraphs as `L`/`LI`/`Lbl`/`LBody` nested by level, tables as `Table`/`TR`/`TH`/`TD`, pictures, charts, SmartArt, media and OLE objects as `Figure` with their alt text, math as `Formula`. | P0 | M3 | U, C |
| FR-SCN-405 | Decorative elements, backgrounds, master and layout content MUST be artifacts (background or layout); header, footer, date and slide-number content MUST be pagination artifacts. | P0 | M3 | U, C |
| FR-SCN-406 | Structure elements MUST carry the language of their text (run or paragraph language, else the presentation default) and actual text for warped or outlined text. | P0 | M3 | U |
| FR-SCN-407 | A group with alt text MUST be tagged as one `Figure` with its children as artifacts; a group without alt text MUST tag its children individually. | P1 | M3 | U |
| FR-SCN-408 | `ReadingOrder = Document` MUST follow `p:spTree` order; `TitleFirst` MUST move the title placeholder first; Enhancement: `Visual` MUST order elements by rows (top to bottom) and columns (left to right, right to left for RTL decks) of their geometry bounds. | P0 | M3 | U |
| FR-SCN-409 | Notes pages MUST tag the slide image as a `Figure` with alt text "Slide N: title" and the notes as paragraphs; handout pages MUST tag each slot as a `Figure` with the same alt text. | P1 | M3 | U |
| FR-SCN-410 | Tags MUST be balanced with the content they enclose and MUST NOT split a glyph run. | P0 | M3 | U |
| FR-SCN-411 | `Formula` structure elements MUST carry, besides their alternate text, the equation's MathML from chapter 19 (`ToMathML`, MathML Core profile) as associated content with media type `application/mathml+xml`, so that tagged PDF can attach it as an associated file and HTML can embed it; math drawn only from a fallback picture, without a math model, MUST carry alternate text only. | P1 | M4 | U, C |

### 4.18 Overrides and overlay

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-430 | `SceneOverrides` MUST change visibility, add a transform, set opacity, replace fill or line colours and reveal text progressively (`TextReveal`), for the elements they name; the chapter 20 timeline evaluator's `SlideAnimationState` MUST be converted to `SceneOverrides` by an adapter in `PowerSharp.Rendering` (`SceneOverrides.FromAnimationState`), so that one applier draws both. The transform is applied around the element centre in the axes of the page, outside the element's own and its animation transform. Opacity follows RR-SCN-014; a group always gets a layer. `FillColor` replaces any fill, also no fill; `LineColor` replaces the paint of a visible line only. `Visible = true` shows a shape that is hidden in the file. A reveal keeps the layout of the whole text, replaces the text ranges of an animation state, does not affect table cells, and shows warped text (WordArt) only when all of it is revealed. A named layout or master shape is changed on the page that is drawn and is not shared with other pages. References that do not resolve are ignored. Pages with overrides are not memoized. | P1 | M4 | U |
| FR-SCN-431 | `MediaTime` MUST select the video frame for media posters when `SceneContributors.VideoFrames` has an `IVideoFrameSource`, else the poster. The library decodes no video (chapter 15), so the source is supplied by the caller; a source that returns null, or bytes that are not an image, leaves the poster. | P3 | M7 | U |
| FR-SCN-432 | The overlay MUST be invoked once per page after all content, inside a layout artifact, with the page's final metrics. | P0 | M2 | U |
| FR-SCN-433 | Overlay content MUST NOT change the metrics or the structure tree. | P0 | M2 | U |

### 4.19 Scene metrics

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-450 | `SceneMetrics` MUST list every drawn element with its ref, kind, z-index, geometry bounds, visual bounds (outline, arrowheads, effects), transformed outline and opacity flag, in page points. | P0 | M2 | U |
| FR-SCN-451 | Text metrics MUST report content and available bounds, overflow in points and lines, line count, the smallest effective font size and the autofit scale applied, from the chapter 12 layout used for drawing. | P0 | M2 | U |
| FR-SCN-452 | `OffPageFraction` MUST be the fraction of the visual-bounds area outside the page. | P0 | M2 | U |
| FR-SCN-453 | `IsOpaque` MUST be true only for elements with an opaque solid or picture fill without alpha, effects or soft edges, so occlusion lint is conservative. | P1 | M2 | U |
| FR-SCN-454 | Metrics MUST be identical whether or not an overlay or cache is used. | P0 | M2 | U |

### 4.20 Parallelism and determinism

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-470 | `BuildPages` MUST build pages in parallel up to `MaxDegreeOfParallelism` (default `Environment.ProcessorCount`) and yield them in page order. | P0 | M2 | U, B |
| FR-SCN-471 | On browser-wasm, or with `MaxDegreeOfParallelism = 1`, pages MUST be built sequentially on the calling thread. | P0 | M2 | U |
| FR-SCN-472 | Display lists MUST be identical regardless of parallelism, cache state and build order. | P0 | M2 | U |
| FR-SCN-473 | Cancellation MUST be checked before each element and each page and MUST stop within 50 ms on typical pages. | P0 | M2 | U |
| FR-SCN-474 | Progress MUST be reported per completed page with the page index and total: in page order, on the thread that enumerates the pages, without throttling and without a first report of 0 (a page is a natural step, and the caller sees each one anyway); nothing MUST be reported after a cancellation. | P1 | M2 | U |

### 4.21 Entry points

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-490 | `Slide.BuildDisplayList` and `BuildScene` MUST create a single-page session internally and return its result. | P0 | M2 | U |
| FR-SCN-491 | `Slide.RenderToImage`, `Shape.RenderToImage`, `RenderThumbnail` and `Presentation.RenderPages` MUST build scenes and rasterize them with the chapter 25 backend selected by `RasterOptions` (managed by default, native when enabled). | P0 | M2 | U |
| FR-SCN-492 | `RenderPages` MUST honour the page layout in `RenderOptions.PageLayout`, producing slides, notes pages or handout pages. | P0 | M3 | U |
| FR-SCN-493 | Exporters (PDF, XPS, SVG, HTML) MUST obtain pages only through `RenderSession` (AP4). | P0 | M3 | A |
| FR-SCN-494 | Entry points MUST be extension methods in `PowerSharp.Rendering`, so the core assembly has no rendering dependency (01 §3.1). | P0 | M2 | A |
| FR-SCN-495 | `Shape.BuildDisplayList` and `Shape.BuildScene` MUST create a single-page session and return the shape page of FR-SCN-387 for the given `ShapePageOptions`. | P1 | M3 | U |

### 4.22 Element markers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-500 | Every drawn element (auto shape, connector, group, picture, graphic frame, content part, unknown shape) MUST be enclosed in `BeginElement`/`EndElement` element annotations (chapter 03 FR-DLS-019) carrying its canonical `ElementRef` (chapter 38 §4.1); group markers MUST enclose the markers of their children, and master and layout content MUST carry the refs of the master or layout shapes. | P0 | M2 | U |
| FR-SCN-501 | `RenderOptions.ElementMarkers` MUST add nested markers inside every text body the scene emits, including table cells drawn through `SceneContext`: `Paragraph` one per paragraph (`…/text/para:n`), `Run` additionally one per run (`…/text/para:n/run:m`), `Word` additionally one per word and `Letter` additionally one per extended grapheme cluster, words and clusters being addressed by the paragraph ref with the UTF-16 range of the unit (`…/text/para:n@a..b`); word and cluster boundaries MUST come from the chapter 12 UAX #29 segmentation. | P1 | M2 | U |
| FR-SCN-502 | At `Word` and `Letter` levels, glyph runs MUST be split at the marked boundaries so that each marker encloses only its own glyphs, without changing any glyph position, cluster map or paint; a cluster that spans a boundary (for example a ligature) MUST stay whole in the unit where it starts; the highlight, decorations, outline and links of a unit MUST lie inside its marker, and warped or 3D text MUST place the unit's outlines and invisible glyph runs inside its marker. | P1 | M2 | U |
| FR-SCN-503 | An element's marker MUST enclose every command emitted for it, including its structure tag, effects layer, link commands and the markers of its sub-elements; markers MUST NOT change metrics or the structure tree; at `Shape` and `Paragraph` levels the command sequence MUST be unchanged apart from the markers, and at `Run`, `Word` and `Letter` levels each line's commands MUST be grouped per unit in visual order (section 6.20), which may change stacking only where neighbouring units overlap. | P0 | M2 | U |

## 5. Serialization mapping

Scene construction reads the model, not XML. The rows below fix how the markup that chapters 07–11 map is interpreted for rendering, and define the one model member this chapter owns (`Shape.BlackWhiteMode`).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SCN-001 | `p:spPr@bwMode`, `a:spPr@bwMode` and `p:grpSpPr@bwMode` (ST_BlackWhiteMode: `clr`, `auto`, `gray`, `ltGray`, `invGray`, `grayWhite`, `blackGray`, `blackWhite`, `black`, `white`, `hidden`) MUST map to `Shape.BlackWhiteMode` (`Color`, `Automatic`, `Gray`, `LightGray`, `InverseGray`, `GrayWhite`, `BlackGray`, `BlackWhite`, `Black`, `White`, `Hidden`); absence MUST map to null and unknown tokens to `Unknown` with the token preserved. | P1 | M1 | R |
| SR-SCN-002 | The writer MUST emit `bwMode` only when declared. | P1 | M1 | R |
| SR-SCN-003 | `p:sld@showMasterSp` and `p:sldLayout@showMasterSp` (xsd:boolean, default true) MUST be interpreted per FR-SCN-041. | P0 | M2 | U |
| SR-SCN-004 | `p:sld@show` (xsd:boolean, default true) MUST mark hidden slides for FR-SCN-004. | P0 | M2 | U |
| SR-SCN-005 | `p:hf@hdr`, `@ftr`, `@dt` and `@sldNum` (xsd:boolean, default true) on the notes master and handout master MUST control the header, footer, date and page-number placeholders of handout pages and of the notes pages of slides without a notes slide. An absent `p:hf` MUST mean all enabled on handouts and only the page number on notes pages (FR-SCN-282). | P0 | M3 | U |
| SR-SCN-006 | `p:sldSz@cx/cy` and `p:notesSz@cx/cy` (EMU) MUST give the page sizes of FR-SCN-020. | P0 | M2 | U |
| SR-SCN-007 | `p:bg` with `p:bgPr` (fill, `shadeToTitle`, effects) or `p:bgRef` (`idx`, colour) MUST be interpreted per FR-SCN-070..075; `p:bg@bwMode` MUST apply in black-and-white modes. | P0 | M2 | U |
| SR-SCN-008 | Placeholder types `sldImg` and `body` on notes slides and the notes master, and `hdr`, `dt`, `ftr`, `sldNum` on notes and handout masters, MUST drive notes and handout page composition (FR-SCN-280..283, FR-SCN-320). | P0 | M3 | U |
| SR-SCN-009 | `p:cNvPr@hidden`, `@descr`, `@title` and the `adec:decorative` extension MUST drive hidden-shape handling and structure tagging (FR-SCN-046, FR-SCN-404, FR-SCN-405). | P0 | M3 | U |
| SR-SCN-010 | `a:hlinkClick@r:id`, `@action`, `@tooltip` and `@endSnd` on `p:cNvPr` and run properties MUST be interpreted per section 6.16; `a:hlinkHover` MUST be ignored. | P0 | M3 | U |
| SR-SCN-011 | `a:bodyPr` attributes `rot`, `upright`, `vert`, `anchor`, `anchorCtr`, `lIns`, `tIns`, `rIns`, `bIns` (defaults 91,440, 45,720, 91,440, 45,720 EMU), `numCol`, `spcCol`, `rtlCol`, `vertOverflow`, `horzOverflow` and `wrap` MUST be interpreted per section 6.6 with the chapter 11 effective values. | P0 | M2 | U |
| SR-SCN-012 | `a:gradFill@rotWithShape`, `a:blipFill@rotWithShape` and `a:pattFill` attributes MUST be interpreted per section 6.4; an absent `rotWithShape` MUST mean true. | P0 | M2 | U |
| SR-SCN-013 | `ST_PathFillMode` values on `a:path@fill` and `a:path@stroke` MUST be interpreted per FR-SCN-092. | P0 | M2 | U |
| SR-SCN-014 | `ST_PresetLineDashVal` values MUST use the patterns ECMA-376 gives for each value (section 6.5.1). | P0 | M2 | U |
| SR-SCN-015 | `a:prstTxWarp@prst` with its `a:avLst` MUST select the warp definition of the same name in `presetTextWarpDefinitions.xml`; `textNoShape` MUST render unwarped; `textPlain` stretches the text to the box, as in PowerPoint (section 6.6.5). | P1 | M2 | U |
| SR-SCN-016 | `mc:AlternateContent` choices already resolved by chapter 06 MUST be rendered as selected; fallback content kept for rendering MUST be used only by FR-SCN-231. | P0 | M2 | U |
| SR-SCN-017 | The thumbnail service of FR-SCN-385 MUST produce bytes for the `docProps/thumbnail.jpeg` part that chapter 21 writes. | P1 | M2 | U |

## 6. Behaviour and algorithms

### 6.1 Composition

1. Resolve the page source (slide, layout, master; or notes slide and notes master; or handout master), the page size and the effective colour map.
2. Background (section 6.3), as an artifact.
3. If shown (FR-SCN-041): master non-placeholder shapes, as a shared sub-list when possible (section 6.11), as a layout artifact.
4. If shown: layout non-placeholder shapes, likewise.
5. Page shapes in `p:spTree` order, each element emitted by its kind (sections 6.4–6.10), skipping hidden and empty-placeholder elements.
6. Comments area and markers when requested (section 6.13).
7. Overlay (FR-SCN-432).
8. Metrics finalized (section 6.18).

### 6.2 Transforms

With row vectors (03 §3) and lengths in points, a shape with offset o, extents e, rotation θ (clockwise, from 60,000ths of a degree) and flips f = (f_x, f_y) ∈ {1, −1}² maps its local geometry coordinates [0, e_x] × [0, e_y] to its parent with

M = T(−e ÷ 2) × S(f_x, f_y) × R(θ) × T(o + e ÷ 2)

A group is not a matrix around its children. Shapes are placed directly on the page, so the scale of a group changes the boxes of its children and never their line widths, text sizes or arrowheads, and a rotated child is never sheared (spec 09 §6.2, FR-SHP-053 to FR-SHP-055, `Shape.GetLocalToSlideTransform`). For a group whose local box is [0, W] × [0, H], with child offset c_o and child extents c_e, the scale is s = (W ÷ c_e,x, H ÷ c_e,y), using scale 1 on an axis whose child extent is 0. A child with offset o, extents e, rotation θ and flips f gets the offset (o − c_o) × s and the extents e × s in the local box of the group, its local box is [0, e_x s_x] × [0, e_y s_y], and its page transform is

M(child) = T(−e s ÷ 2) × S(f) × R(θ) × T((o − c_o) s + e s ÷ 2) × M(group)

where M(group) is the page transform of the group, which is found in the same way for a nested group. A page transform therefore only rotates, mirrors and translates. Geometry is evaluated for the scaled local box. All values are computed in EMU in double precision and converted to points at the end (03 §3).

Text: the text rectangle (geometry `a:rect`, minus insets) is placed by M, but glyphs are not mirrored. The text frame is rotated by θ + `bodyPr@rot`, plus 180° when f_y = −1, about the placed rectangle's centre. For a shape in groups, θ and f are those of its page transform: the down direction of the text frame is the image of the local y axis, which gives the rule above for every combination of flips. With `upright="1"` the shape rotation and flips are not applied to the text, which is laid out in the unrotated text rectangle centred on the placed rectangle's centre; when the shape is turned by 45° up to 135°, or 225° up to 315°, the width and height of that rectangle are exchanged (measured). `vert` and `vert270` rotate the frame by a further 90° and 270° and swap its width and height for layout.

### 6.3 Background

The effective background is found by FR-SCN-070. A `p:bgRef` style colour replaces the `phClr` placeholder colour of the referenced fill style. The background covers the page rectangle; picture backgrounds use the page as the shape box. Opaque solid backgrounds set `DisplayList.Background`.

### 6.4 Fills

**Linear gradients.** For angle θ (from `a:lin@ang`) and the gradient box B (shape box adjusted by `a:tileRect` insets): with `scaled="1"`, the gradient is defined in the unit square with d = (cos θ, sin θ), L = |cos θ| + |sin θ|, start = (0.5, 0.5) − d L ÷ 2, end = (0.5, 0.5) + d L ÷ 2, and the paint transform S(B.w, B.h) × T(B.origin). With `scaled="0"`, L = |B.w cos θ| + |B.h sin θ| and start and end are placed around B's centre in page orientation. Stops come from `a:gs@pos` (1/100,000 → [0, 1]) in order, with resolved colours. Without `a:lin` or `a:path`, the gradient is linear at 0° (FR-FMT-027, measured). A tile rectangle that does not cover the shape box repeats as its mirror image whatever `flip` says (measured), so the paint uses reflect extension.

**Path gradients.** `a:fillToRect` insets give the focus region inside B. `circle`: `RadialGradientPaint` with focal radius 0 at the focus point and, as the end circle, the circle around B (centre of B, half its diagonal); the focus point divides each axis of B as l : r and t : b, so a focus rectangle with an area counts as a point (measured). `rect`: `RectGradientPaint` with the focus rectangle and B. `shape`: `ShapeGradientPaint` with the geometry outline and the focus rectangle, which is taken in the fill box; `a:tileRect` has no effect on it (measured). An upright rectangle becomes a `RectGradientPaint` and an ellipse a `RadialGradientPaint`; the presets that PowerPoint draws as `circle` or `rect` are listed in chapter 10 §6.5. The focus of all three kinds counts from the fill box, not from B, and the fill box is the bounds of the filled paths. Stop 0 is at the focus; stop 1 at the boundary.

**Rotation.** With `rotWithShape` true the paint transform includes the shape rotation and flips; with false the paint is upright on the page, is not mirrored, and its box is the upright rectangle around the rotated box (measured).

**Path fill modes.** Each colour of the resolved fill is changed before emission: `darken` and `darkenLess` blend the encoded sRGB values with black by 102/255 and 50/255, `lighten` and `lightenLess` blend them with white by the same amounts; alpha is kept. These are not the linear-light shade and tint transforms of chapter 08. The amounts were measured on PowerPoint exports of five colours and reproduce every byte (closes open question 2).

### 6.5 Lines

**6.5.1 Preset dashes** (on, off lengths in multiples of the line width, from the ECMA-376 `ST_PresetLineDashVal` patterns):

| Value | Pattern | Value | Pattern |
|---|---|---|---|
| `dot` | 1, 3 | `sysDot` | 1, 1 |
| `dash` | 4, 3 | `sysDash` | 3, 1 |
| `lgDash` | 8, 3 | `sysDashDot` | 3, 1, 1, 1 |
| `dashDot` | 4, 3, 1, 3 | `sysDashDotDot` | 3, 1, 1, 1, 1, 1 |
| `lgDashDot` | 8, 3, 1, 3 | `solid` | none |
| `lgDashDotDot` | 8, 3, 1, 3, 1, 3 | | |

Dashes of closed figures start at the last corner (chapter 10 §6.10). With round caps the dash lengths are the caps' footprints minus the cap extension, so a `sysDot` round-cap line shows round dots.

**6.5.2 Compound lines.** The line width W is split across the normal into bands (line, gap, line…): `dbl` 1 : 1 : 1; `thickThin` 3 : 1 : 1; `thinThick` 1 : 1 : 3; `tri` 1 : 1 : 2 : 1 : 1. Each line band is the region between the outlines offset by its inner and outer distances, filled with the line paint. Ratios are measured on PowerPoint exports.

**6.5.3 Arrowheads.** Measured in PowerPoint 16.0 build 20625 (T24.02.08). Base b = max(W, 2 pt), also for hairlines. Factors `sm` 2, `med` 3, `lg` 5, independently for `w` and `len`; L and H are the length and width.

| Type | Shape | Shortening | Reach |
|---|---|---|---|
| `triangle` | Filled triangle, tip at the path end, base at L | L − b ÷ 2 | L |
| `stealth` | As `triangle` with a back notch at 1b, 2b or 3b (`sm`, `med`, `lg`) from the tip | the notch | the notch |
| `diamond`, `oval` | Filled, L × H, centred on the path end | 0 | L ÷ 2 |
| `arrow` | Open V with pen width W, round caps and a miter join; its arms run 2b, 3b or 4.5b back (`len`) and 1.25b, 1.75b or 2.5b to each side (`w`). The point of the miter is at the path end, so the centre lines start a = (W ÷ 2) ÷ sin α behind it, with tan α = side ÷ back | a | a |

The axis runs from the path end to the first point of the path that is the reach away from it; the end tangent is its limit for a reach of 0. The path up to that point is dropped. The line starts on the axis, the shortening away from the path end, and goes straight to the end of the segment that holds the point, or, when that is a curve, to the point and on along the curve. Square caps are cut off by half the width more at `stealth` and `arrow`. When the path ends within the reach, the axis points to its other end and the line is what is left between the shortened ends, or nothing; heads never shrink. Dashes start at the shortened start.

A path with a closed subpath has no heads. `headEnd` goes on every subpath of the first other stroked path and `tailEnd` on every subpath of the last one. Heads have the paint of the line, undivided for compound lines. With a translucent solid paint the line and its heads are one layer with that opacity, so they do not darken where they overlap.

**6.5.4 Inset alignment.** The stroke is drawn at 2W, clipped to the path's interior by its fill rule. On an open path the line lies on the right side of the path direction: its centre moves by W ÷ 2.

**6.5.5 Hairlines.** Width 0 emits a stroke with width 0 (03 §6.3).

**6.5.6 Sketch styles.** The outline is flattened at 0.25 pt, resampled every 4 pt and each point displaced along the normal by a smooth noise of amplitude 0.5 W + 0.5 pt (`curved`), 1.5 W + 1 pt (`freehand`) or, for `scribble`, drawn twice with independent noise; noise comes from a xorshift32 generator seeded with the shape ID. The seed is `sd` of the file, otherwise the ID of the shape. The ends of open lines stay where they are, and an inset line is drawn centred.

**6.5.7 Outlines of pictures.** Measured in PowerPoint 16.0 build 20625: the outline of a picture lies fully outside of its frame, so its centre is W ÷ 2 outside of the geometry; `algn` is ignored and dashes begin at the last vertex. A shape with a picture fill keeps the centred line.

### 6.6 Text emission

**6.6.1 Order per text body.** Highlights of a line, then glyph runs with their fills (and clip-based fills), then underlines and strikethroughs, then links. A run is drawn with its outline. Each line keeps bidi visual order from chapter 12.

Runs whose glyphs stand upright in vertical text are vertical glyph runs, drawn in a space that is turned back by 90°. Fills run along the column with the text, but those of `wordArtVert` and `wordArtVertRtl` lie upright in the box of the line (measured, T24.03.06).

**6.6.2 Clip-based fills.** Picture fills, which cannot be a glyph-run paint, use `PushClipGlyphs` with the glyph run, the picture over the box of the line, and `PopClip`; the run is then drawn invisibly, so the text stays searchable. As measured in PowerPoint 16.0 (build 20625), fills and outlines are laid out per line and not in the text box. The box of a line is shared by all its runs, by its bullet and by its underlines and strikethroughs. It reaches from the bullet or the first character, white space included, to the last character that is not white space, and from the ascent to the descent, whatever the line spacing is. It turns with the text, also when `rotWithShape` is false.

**6.6.3 Decorations.** Thickness t and offset come from the face's `post` underline metrics (strikeout from `OS/2`) at the run size. The patterns are those of [12 §6.15.1](12-fonts-text-layout.md), measured in PowerPoint; `wavy` and `wavyDbl` are stroked with width 0 (one device pixel). PowerPoint draws these without antialiasing and rounds half of their period down to an odd number of device pixels, which is not reproduced (open question 4).

An underline is filled with `uFill`, else the fill of the run, and outlined with `uLn`, else the outline of the run. A strikethrough has the fill and the outline of the run; a highlight has no outline.

**6.6.4 Fields.** `slidenum` gives FR-SCN-023; `datetime` and `datetime1`–`datetime13` format the session time in the run's language with the chapter 11 format table; other field types use their cached run text.

**6.6.5 Warps.** Text is laid out unwarped and its outlines are mapped by the algorithm of [12 §6.14](12-fonts-text-layout.md), which is measured in PowerPoint 16.0 build 20625. The warped outlines are emitted as fills and strokes with the run paints, plus invisible glyph runs (FR-SCN-145). Lengths of effects are not scaled with the size of the text, unlike in section 6.6.6, but the σ of a blur is a third of its radius there too. Gradients, pictures and reflections refer to the bounds of the whole warped text, and runs with equal effects share one layer across lines. Not reproduced: `textCircle`, `textRing*` and `textCan*` text uses 1.5% to 3% less of its path in PowerPoint; the text of `textArchUp` stands 1% to 3% further along in a box that is not square; the second line of `textDoubleWave1` and `textWave4` drifts; spaces at the ends of lines count for the width; vertical text on arches; picture bullets and equations are left out.

**6.6.6 Effects of text.** Measured in PowerPoint 16.0 build 20625. Neighbouring runs of a line with equal effects are one layer; bullets have the effects of the text; underlines and strikethroughs have layers of their own above the glyphs. Effects refer to the box of the line, and a reflection mirrors at the baseline. Lengths scale with the ascent A and the descent D of that box in points (Arial and Verdana, 8 pt to 220 pt): distance and blur of an outer shadow and the radius of a glow by 0.05 × A^0.7, distance and blur of an inner shadow by A ÷ 108, the distance of a reflection by D ÷ 4 and its blur by A ÷ 72 (an estimate from three sizes of one font). The σ of the blur of text is a third of the radius, not half of it. Preset shadows, soft edges and blurs are assumed to scale like the outer shadow (not measured).

### 6.7 Effects

**6.7.1 Mapping.** `outerShdw`: blur radius `blurRad`, distance `dist`, direction `dir`, scale `sx`/`sy`, skew `kx`/`ky`, alignment `algn` (default `b`), `rotWithShape` (default true), colour. A skew moves a point by tan(`kx`) or tan(`ky`) times its distance in the unscaled content, so the display list, which skews the scaled content, gets atan(tan(`kx`) ÷ `sy`) and atan(tan(`ky`) ÷ `sx`). `innerShdw`: `blurRad`, `dist`, `dir`, colour; the shade lies on the side that `dir` points to, so the display list gets `dir` + 180°, and it always turns with the shape. `glow`: `rad`, colour. `softEdge`: `rad`. `reflection`: `blurRad`, `stA`, `stPos`, `endA`, `endPos`, `dist`, `dir`, `fadeDir`, `sx`, `sy`, `kx`, `ky`, `algn`, `rotWithShape`. `blur`: `rad`, `grow`. `fillOverlay`: fill paint and `blend`. EMU become points, 60,000ths of a degree become radians, 1/100,000 become fractions; the radii of blurs are multiplied by 2/3 ([10 §6.12](10-fill-line-effects-3d.md)). Effects with `rotWithShape` false are computed in page orientation.

`fillOverlay` changes only the fill of a shape or the image of a picture, not its outline or text (measured in PowerPoint 16.0 build 20625). It is laid out like a fill and covers the whole geometry, transparent parts included; without a fill it draws nothing, and neither does an overlay with `grpFill`. The scene therefore draws it with the fill, and not in the effect stack of the layer. `mult`, `screen`, `darken` and `lighten` are the W3C blend modes; `over` is the W3C mode Overlay for opaque overlays, and its result for translucent ones is open.

**6.7.2 Preset shadows.** The 20 `prstShdw` presets map to one or two outer shadows (some skewed or mirrored) by the measured table of [chapter 10](10-fill-line-effects-3d.md) section 6.13, which `PresetShadowTable` in the core library holds; the method and the values are recorded in `docs/rendering/preset-shadows.md` (ADR-0006 §4).

**6.7.3 Effect bounds.** The layer bounds hint is the bounds of the content (fill and outline), because scale, skew and alignment of shadows and reflections refer to it; the backend adds the extent of each effect. A layer around another one has the bounds of that one with its effects, and its shadow or reflection is placed so that it stays anchored to the box. Text or outlines that can leave the box omit the hint, unless a scaled shadow or a reflection needs it; then it is measured from the outline, the line and the laid-out text.

### 6.8 3D approximation

**6.8.1 Camera.** A camera preset gives a rotation (latitude, longitude, revolution) and a projection; `a:rot` overrides the rotation. Orthographic, oblique and isometric presets project the shape plane affinely: the 2×2 part of the rotation matrix becomes a linear transform about the shape centre. Perspective presets with field of view φ place the camera at distance 16 cm ÷ tan(φ ÷ 2), whatever the size of the shape or slide (measured by T10.04.04 as 453.9 ± 1.7 pt), and are approximated by the least-squares affine fit of the projected box corners (P1) or by rendering the shape in a raster island warped projectively (P2). The preset table (62 cameras), light rigs and materials are measured from PowerPoint and held by `CameraPresets`, `LightRigPresets` and `MaterialPresets` of the core library (T10.04.04, T10.04.05); `docs/rendering/3d-presets.md` records the method and the values.

**6.8.2 Depth.** Extrusion of depth D offsets a back copy of the outline by the projection of (0, 0, −D); side faces are the quads between corresponding front and back edges of the flattened outline, drawn back to front when they face the camera, filled with the extrusion colour (default: the fill colour) shaded by k = ambient + diffuse × max(0, n · l). A side is lit by its normal in the space of the shape. Without an extrusion colour, a gradient gives the mean of its stops, a pattern its foreground and a picture a mid gray. An extrusion that the camera sees from behind or along the front is not drawn, which `PS1005` reports. Contour draws a stroke of width `contourW` in the contour colour under the front face. The top bevel (`bevelT`), the light on the front face and the contour are drawn as level A of [10 §6.15](10-fill-line-effects-3d.md) defines; the bottom bevel (`bevelB`) is not visible from the front.

### 6.9 Pictures and picture fills

For the shape box B (w × h) and fill-rectangle insets (f_l, f_t, f_r, f_b): the destination rectangle D = (B.x + f_l w, B.y + f_t h, w (1 − f_l − f_r), h (1 − f_t − f_b)). For crop (l, t, r, b), the full image occupies I with I.w = D.w ÷ (1 − l − r), I.x = D.x − l I.w, I.h = D.h ÷ (1 − t − b), I.y = D.y − t I.h. The visible source rectangle in normalized image coordinates is [max(0, l), min(1, 1 − r)] × [max(0, t), min(1, 1 − b)]; when empty nothing is drawn. `DrawImage` maps the unit square to the part of I that this source rectangle covers, inside `PushClip` of the geometry; the clip is omitted when the geometry is an upright rectangle around that part. The source rectangle travels as the crop of the image resource (RR-SCN-012). With `rotWithShape` false, B is the upright rectangle around the turned shape. Path fill modes tint the picture through a fill overlay in its effect chain. Tile mode fills the geometry with `ImagePaint`: tile size = natural size at the image DPI (96 when the file has none; `blipFill@dpi` is ignored, as in PowerPoint) times `sx`, `sy`; origin at the `algn` corner of B offset by `tx`, `ty`, which are not scaled; flips per `flip`. A fill with neither `a:stretch` nor `a:tile` is tiled with the default values, for pictures as well. A cropped tile keeps the size of the whole picture and the crop is stretched over it; a negative crop leaves no gaps: the tiles repeat at the size of the picture in the tile and the first one is moved by the padding. The first tile of an `ImagePaint` lies against the bounds of the filled area in the current space, so the filled area is a rectangle that starts at the corner of a tile, clipped to the geometry, in a space in which B is upright. These rules were measured in PowerPoint 16.0 (build 20625).

### 6.10 Graphic frames and hooks

Contributors receive the frame, a `SceneContext` and a builder scoped to the frame transform. They emit commands in frame coordinates and report element metrics for their sub-elements (table cells, chart series, SmartArt nodes) through the context. A contributor that throws is isolated: the frame falls back per FR-SCN-231 and `PS2405` reports the exception type.

### 6.11 Shared sub-lists

A master or layout sub-list is built once per (source identity, content hash, colour map hash, page size, colour mode, structure mode) and drawn with `DrawList` and the identity transform. Content hashes cover the effective properties of every shape in the content and its referenced images and fonts. A dependency on per-page data (fields, overrides) and a frame drawn by a contributor exclude the shape from the shared list; it is emitted per page instead, in its z-position, so that the content of a master can be several lists. Comment markers are drawn after all content and are never in a list. Diagnostics of a shared list are reported for every page that draws it. When a list does not fit in the limits of a page, its shapes are drawn one by one until the limit.

A session keeps shared lists, shape outlines (by geometry, size and adjustments) and text layouts (by layout input). Image resources are small records and are not kept; their pixels are, in the materialization cache. With caches switched off lists are still made, so that both ways give the same commands (FR-SCN-264).

### 6.12 Slide with notes

Page width = slide width W. The slide scene draws at the top at full size. The notes area starts 0.03 H below the slide, inset 0.05 W on both sides, and lays out the notes body text with the notes master body styles. `BelowFull`: the page height is the slide height plus the notes height plus 0.05 H, at least 1.5 H; a page shows at most 3 H of notes, divided between lines, and the others continue on further pages (`PageRef.SubPage`). `BelowTruncated`: the notes area is 0.5 H high and the last visible line ends with an ellipsis.

`NotesMaster` pages (FR-SCN-283, measured in PowerPoint 16.0 build 20625): the first page shows the lines that fit into the body placeholder. Each further page has the shapes of the notes master and the same page number, but no slide image; the notes continue in an area 54 pt inside the page on all sides, with insets of 7.2 pt left and right and 3.6 pt above and below. Only whole lines move to the next page.

### 6.13 Comments area

Right placement: area width A (default 180 pt), page width W + A. Bottom placement: area height 0.3 H, page height H + 0.3 H. Content: 8 pt padding; for each comment a 12 pt circular badge (#404040, white number), author in bold 9 pt, date in 8 pt #595959, text in 9 pt, replies indented 12 pt, 6 pt between entries, in the theme minor Latin font. Text that does not fit ends with a line "+ N more". The layout is team-authored.

Author and date stand on one line, and the text starts on the next one. The date is written in the format of the field type `datetime8` ("1/15/2024 10:30 AM"). Every slide page has the area, also when the slide has no comments, so that all pages have one size. N counts the comments and replies that are not shown completely; only the first comment is shown in part when it is higher than the area. The area and the markers are layout artifacts; a marker is the badge, centred on the anchor of the comment.

### 6.14 Handout grid

Page P (default `p:notesSz`) of width W and height H. The cells divide an area of 0.9 W × 0.87 H in the middle of the page without gaps, also when the handout master has a header or a footer. Grids (columns × rows) on a portrait page: One 1 × 1, Two 1 × 2, Three 2 × 3, Four 2 × 2, Six 2 × 3, Nine 3 × 3; on a landscape page: One 1 × 1, Two 2 × 1, Three 3 × 2, Four 2 × 2, Six 3 × 2, Nine 3 × 3. Horizontal order fills rows first; vertical order fills columns first. A slide is centred in its cell and fits into the cell less 0.04 W and 0.07 H; a scale that rounds to 94% to 120% becomes 100%, and one that rounds to 47% to 60% becomes 50%. For Three, the slides take the left column (the upper row on a landscape page) and ruled lines the cell to the right (below): 7 black lines of 0.96 pt, as wide as the slide, at k ÷ 7 of its height for k = 1 to 7. The frame of a slide is a black line of 0.96 pt. All of this is measured in PowerPoint 16.0 build 20625.

With `PrintSlideNumbers`, which PowerPoint does not have, 12 pt below each slide stay free for an 8 pt centred number.

### 6.15 Black-and-white mapping

L = 0.2126 R + 0.7152 G + 0.0722 B on the encoded values; "gray" means (L, L, L); "light" means 0.5 + L ÷ 2; "inverse" means 1 − L; "middle gray" is 160 ÷ 255. Alpha is kept. "Fill" includes gradients, patterns and picture fills. Measured in the pages that PowerPoint 16.0 build 20625 prints.

| Mode | Grayscale: fill / line / text / picture | Black and white: fill / line / text / picture |
|---|---|---|
| `Color` | unchanged | unchanged |
| `Automatic` | gray / black / black / grayscale | white / black / black / grayscale |
| `Gray` | gray / gray / gray / grayscale | same |
| `LightGray` | light / light / light / light grayscale | same |
| `InverseGray` | inverse / inverse / inverse / inverted grayscale | same |
| `GrayWhite` | white / middle gray / middle gray / white | same |
| `BlackGray` | gray / black / black / grayscale | same |
| `BlackWhite` | white / black / black / white | same |
| `Black` | black / black / black / black silhouette | same |
| `White` | white / white / white / white silhouette | same |
| `Hidden` | not drawn | not drawn |

- In `Grayscale`, text on a filled shape is gray in every mode, also in `Color`.
- A fill that becomes white draws no effects. A solid one without a line gets a thin black outline in the modes `Automatic`, `GrayWhite`, `BlackGray` and `BlackWhite`.
- Tables ignore the mode of their frame: in `BlackAndWhite` their cells are white and their borders and text black.
- A background without `bwMode` is white in both output modes; with one it is mapped like a fill.
- Pictures become gray with the weights of the grayscale effect of chapter 10. Known differences: PowerPoint still prints the text of a hidden filled shape in grayscale, and a white glow in black and white.

### 6.16 Link targets

| Model hyperlink | `LinkTarget` |
|---|---|
| External relationship target `http`, `https`, `ftp`, `file` | `Uri` |
| `mailto:` target | `Email(address, subject)` parsed from the URI |
| `ppaction://hlinksldjump` with a slide relationship | `Page(index)` in the current output, or dropped (`PS2406`) |
| `ppaction://hlinkshowjump?jump=nextslide`, `previousslide`, `firstslide`, `lastslide`, `endshow` | `NamedAction` NextPage, PreviousPage, FirstPage, LastPage, EndShow |
| `ppaction://hlinkshowjump?jump=lastslideviewed` | `NamedAction.PreviousPage` |
| `ppaction://hlinkfile` | `Uri` of the file target |
| `javascript:` URI | dropped unless `AllowScriptLinks` (`PS2407`) |
| `ppaction://program`, `macro`, `ole`, `media`, `customshow`, `noaction` | no link (`PS2407` for the first three) |

Link regions: shapes use their transformed outline; runs use the union of their line-box rectangles per line, one `Link` per line. The regions of one hyperlink share one `LinkTarget` object. The region of a group comes before its children, so that their own links lie above it, and that of a shape after those of its text. Notes pages, handouts, table cells, WordArt and shared master and layout content have their links where they are drawn.

### 6.17 Structure tagging

Per page: `Sect` (title attribute = slide title, or "Slide N"). Elements in reading order (FR-SCN-408): title placeholders (`title`, `ctrTitle`) → heading `H{TitleHeadingLevel}`; `subTitle` → `P`; other text → `P` per paragraph, bulleted or numbered paragraphs → `L` containing `LI` (`Lbl` for the bullet, `LBody` for the text), nested `L` per level; tables → `Table` with `TR`, header-row and first-column cells → `TH`, others `TD` (owner E13 emits through the context); pictures, charts, SmartArt, media, OLE, ink, zoom and 3D objects → `Figure` with alternate text from `descr` (and `title` as title attribute); math → `Formula` with alternate text from chapter 19. Decorative elements, backgrounds, master and layout content → artifacts (background or layout); header, footer, date and slide-number placeholders → pagination artifacts.

Titles, warped text and text of one paragraph without a bullet are one element around everything that the shape draws. In other texts every paragraph is an element, and the fill and the line of the shape are layout artifacts. The fills and borders of a table are layout artifacts; every row has a `TR` and every cell that starts in it a `TH` or `TD`, also without text. A `TH` has the scope Column in the header row, Row in the first column and Both in the corner; merged cells carry their spans. An `L` carries the numbering that its items share (a disc, circle, square, or the kind of number), else None, and a `Formula` its bounding box.

Reading order: the tags carry the reading-order index of 03 §4.8 and the content keeps its z-order. `TitleFirst` gives only the title an index. `Visual` arranges the shapes in the rows of lint rule PSL3811, by geometry alone (FR-SCN-408; the rule puts the title placeholder first): sorted by their top edges, a shape belongs to the row of the first shape of the row when it overlaps it by at least half of the lower height; rows go from top to bottom, and in a row the shapes go from left to right, or from right to left when the presentation is right to left. Shapes in groups without alternate text take part one by one, and the paragraphs of a shape stay together.

The picture of the slide on a notes page and every slide of a handout are a `Figure` with the alternate text "Slide N: title" ("Slide N" without a title) and no structure inside; frames, note lines and printed numbers of handouts are layout artifacts. The `Sect` of a handout page is titled "Handout N". Empty paragraphs have no element, and those of white space are layout artifacts. The body of a list item stays open for the lists of deeper levels; a paragraph without a bullet ends all lists, and a change between bullets and numbers at one level begins a new `L`. An element has the language of its first text; a run in another language carries it on its glyph run, from which each export marks it (FR-PDF-347). Alternate text of white space counts as none; a figure without alternate text stays a `Figure`, so that checkers report it. `Figure` and `Table` carry the visual bounds of section 6.18 as bounding box. `SceneContext.Structure` is `None` for content inside an artifact, where no tag may begin. Hyperlinks need a link structure role; the display list's role set (03 §4.8) does not yet have one (open question 7).

### 6.18 Metrics

The elements are listed in drawing order, a group before its children and a table before its cells; cells and other parts that a contributor reports have the kind `Part`. The geometry bounds of a group are its box, and its visual bounds reach as far as those of its children. A table has the size of its rows and columns, not that of its frame.

Geometry bounds: bounds of the transformed geometry outline. Visual bounds: geometry bounds expanded by half the line width (times the miter limit for miter joins, capped at 10), united with arrowhead bounds, then with effect extents: outer shadow (content bounds scaled by sx, sy about the alignment point, skewed, offset by dist along dir, expanded by 1.5 × blur radius, the 3σ extent of σ = radius ÷ 2), glow (+ 1 × radius, as `EffectBounds` of the display list), reflection (mirrored about the alignment edge, scaled, offset by dist, expanded by 1.5 × blur radius), blur with grow (+ 1.5 × radius); soft edges add nothing. Text content bounds are the union of line boxes; overflow points = max(0, content height − available height); overflow lines = lines that reach out of the available area at its top or its bottom, because centred and bottom-anchored text overflows upwards, plus the lines that vertical overflow hides; the line count includes the hidden lines. The smallest font size is that of the runs after autofit; superscript, subscript and small capitals count with the size of their run. Bent text has its content bounds as its available bounds and does not overflow. The off-page fraction of a line without a width or height counts the length outside. An element is opaque when it is a shape, text box or picture whose outline is filled everywhere, without effects on it or a group around it, with a solid fill without transparency or a stretched picture that covers the box and whose file has no alpha channel; a picture over an opaque solid fill is opaque too, and in doubt an element is not.

### 6.19 Determinism

Pages are built independently from immutable inputs. Shared caches return identical objects for identical keys. Iteration orders are document orders, never hash orders. Floating-point work uses `float` and `double` operations without platform-dependent intrinsics in result-defining paths.

### 6.20 Element markers

Per element, outermost first: element marker, structure tag, effects layer, content; the element's link commands follow the content inside its marker. At `Paragraph` level each paragraph's lines are emitted inside the paragraph marker in the order of section 6.6.1. At `Run`, `Word` and `Letter` levels each line is emitted unit by unit in visual order, each unit inside its marker with its highlight, glyph runs, decorations, outline and links; white space has no word marker but has letter markers, and an underline, strikethrough or highlight over several units is cut where they meet, so that its dashes and waves go on; finer units nest inside coarser ones, so a word that crosses a run boundary becomes two word markers, one inside each run's marker, each with its own range. Markers draw nothing; raster backends ignore them, and vector backends use them for groups, IDs, callbacks, tagging and animation targets.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-SCN-001 | Every scoped command (transform, clip, layer, tag, artifact) emitted for an element MUST be closed before the next sibling element starts. | P0 | M2 | U |
| RR-SCN-002 | Elements MUST be emitted in z-order with nothing reordered for batching. | P0 | M2 | U |
| RR-SCN-003 | Clip paths for picture geometry, text clipping and inset strokes MUST use antialiased clipping. | P0 | M2 | V |
| RR-SCN-004 | Layers MUST carry bounds hints computed by section 6.18 and MUST be isolated when they carry effects or soft masks. | P0 | M2 | U |
| RR-SCN-005 | Glyph runs MUST carry their source text and cluster map (03 §4.7) for every visible run, and invisible runs for warped text. | P0 | M2 | U |
| RR-SCN-006 | Decorations, highlights and bullets MUST be separate commands, never implicit in glyph runs (03 §4.7). | P0 | M2 | U |
| RR-SCN-007 | Backgrounds and master/layout content MUST be enclosed in artifacts (background, layout) in every display list, tagged or not. | P0 | M2 | U |
| RR-SCN-008 | Shared sub-lists MUST be drawn with `DrawList` so backends can reuse them (PDF form XObjects, SVG `use`). | P1 | M2 | U |
| RR-SCN-009 | Slide images on notes and handout pages MUST be the slide's sub-list scaled by `DrawList`, not a raster. | P0 | M3 | U |
| RR-SCN-010 | Colour mapping for black-and-white modes MUST happen during emission, so every backend shows the same result. | P1 | M3 | U |
| RR-SCN-011 | Hairline strokes MUST be emitted with width 0 and never widened by scene construction. | P0 | M2 | U |
| RR-SCN-012 | Image draws MUST pass the source rectangle of section 6.9 so materializers decode only visible parts when they can. | P1 | M2 | U |
| RR-SCN-013 | A shape with fill, text and outline and no effects MUST NOT be wrapped in a layer. | P1 | M2 | U |
| RR-SCN-014 | Opacity overrides on a single-paint element MUST fold into the paint alpha instead of a layer. | P2 | M4 | U |
| RR-SCN-015 | Link commands MUST follow the content they cover and precede the next element. | P0 | M3 | U |
| RR-SCN-016 | Structure tags MUST enclose exactly the commands of their element, including its effects layer. | P0 | M3 | U |
| RR-SCN-017 | Overlay content MUST be in a final isolated layer inside a layout artifact. | P0 | M2 | U |
| RR-SCN-018 | Text with `vertOverflow="clip"` or `"ellipsis"` MUST clip to the text rectangle before the insets (measured in PowerPoint 16.0 build 20625, T24.03.06). | P0 | M2 | V |
| RR-SCN-019 | Picture outlines MUST be drawn after the image and inside the same effects layer. | P0 | M2 | V |
| RR-SCN-020 | Element paints that reference images MUST reuse one image resource per (BlobId, crop, effect chain) within a page. | P1 | M2 | U |

## 8. Errors, limits and security

| Code | Name | Severity | Meaning |
|---|---|---|---|
| PS2401 | SceneSourceMissing | warning | Layout or master missing; slide rendered without inherited content |
| PS2402 | GraphicDataUnknown | info | Graphic data with an unknown URI and no fallback; nothing drawn |
| PS2403 | ThreeDApproximated | info | 3D effects approximated (once per page) |
| PS2404 | EffectDagApproximated | info | Effect DAG approximated by an effect stack |
| PS2405 | ContributorFallback | warning | Contributor (table, chart, SmartArt, math, ink, 3D model) unavailable or failed; fallback used |
| PS2406 | LinkTargetExcluded | info | Link to an excluded or missing slide dropped |
| PS2407 | UnsafeLinkDropped | info | Unsafe or unsupported link action dropped (script, program, macro, OLE verb) |
| PS2408 | ZoomDepthCut | warning | Zoom nesting cycle or depth limit cut |
| PS2409 | SceneLimitReached | warning | Scene limit reached (group depth, shapes or commands per page); remaining content dropped |
| PS2410 | PageSizeInvalid | warning | Invalid page size replaced or clamped |
| PS2411 | NotesTextClipped | info | Notes text clipped on a notes page |
| PS2412 | WarpPresetUnknown | info | Unknown warp preset; text drawn unwarped |
| PS2413 | InkNotRendered | info | Ink content not drawn (no ink renderer) |
| PS2414 | ElementEmissionFailed | warning | An element could not be emitted because of an internal error; the element was skipped |

This chapter enforces the chapter 05 catalog limits `MaxGroupDepth` and `MaxShapesPerSlide` (applied per page) and registers the limits below in the chapter 05 limit registry.

| Limit | Default |
|---|---|
| `MaxSceneCommandsPerPage` | 1000000 |
| `MaxZoomDepth` | 1 |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-510 | Scene construction MUST enforce `MaxGroupDepth`, `MaxShapesPerSlide`, `MaxSceneCommandsPerPage` (default 1,000,000, the chapter 03 builder limit, checked before the builder would throw) and `MaxZoomDepth`, reporting `PS2409` or `PS2408`. | P0 | M2 | U |
| FR-SCN-511 | Scene construction MUST NOT throw for any model content a reader accepted; problems MUST become diagnostics and fallbacks. | P0 | M2 | U, F |
| FR-SCN-512 | Exceptions from contributors and overlays MUST be caught per frame or page, reported with `PS2405`, and MUST NOT corrupt the builder state; any other exception while emitting one element MUST skip that element with `PS2414`. | P0 | M2 | U |
| FR-SCN-513 | Scene construction MUST NOT perform I/O except through `RenderOptions.Resources` and the font provider. | P0 | M2 | A |
| FR-SCN-514 | Work per page MUST be linear in the number of elements and glyphs (no quadratic passes over shapes). | P1 | M2 | B |

## 9. Non-functional requirements

Times are on the reference Tier 1 x64 CI runner after warm-up with warm font caches.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-SCN-001 | Building the scene of a typical slide (40 shapes, 2 images, 500 glyphs) MUST take under 3 ms including text layout and allocate under 512 KB (consistent with NFR-DLS-001). | P1 | M2 | B |
| NFR-SCN-002 | Building all pages of the 100-slide benchmark deck MUST take under 300 ms with 4 threads, at least 3× faster than with 1 thread. | P1 | M2 | B |
| NFR-SCN-003 | A notes page MUST build in under 4 ms; a six-slot handout page with cached slide sub-lists in under 2 ms. | P1 | M3 | B |
| NFR-SCN-004 | A 50-slide deck with one master and layout MUST build the shared master and layout content once (cache counters). | P1 | M2 | B |
| NFR-SCN-005 | Display lists for the 100-slide benchmark deck MUST use under 64 MB in total. | P1 | M2 | B |
| NFR-SCN-006 | `RenderThumbnail(256)` MUST take under 15 ms per typical slide on the managed backend. | P1 | M2 | B |
| NFR-SCN-007 | Warping 100 glyphs MUST take under 5 ms. | P2 | M4 | B |
| NFR-SCN-008 | All scene code MUST be NativeAOT and trimming compatible with zero warnings. | P0 | M2 | C |
| NFR-SCN-009 | Scene construction MUST be deterministic as section 6.19 states. | P0 | M2 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-SCN-001 | Every functional group of section 4 MUST have display-list snapshot tests (03 §9 text form) on small synthetic decks. | P0 | M2 | U |
| TR-SCN-002 | The visual corpus (S36.04) MUST reach median SSIM ≥ 0.95 and p05 ≥ 0.90 against PowerPoint references at M2, and ≥ 0.97 and ≥ 0.92 at M7 (G3). | P0 | M2 | V |
| TR-SCN-003 | Composition tests MUST cover every `showMasterSp` combination, empty placeholders with and without `RenderEmptyPlaceholders`, hidden shapes and missing layouts or masters. | P0 | M2 | U |
| TR-SCN-004 | Transform tests MUST cover rotation, both flips and nested groups with child extents against analytic expectations, and text under flips against PowerPoint renders. | P0 | M2 | U, V |
| TR-SCN-005 | Fill tests MUST cover gradient angles with and without `scaled`, `rotWithShape`, all path gradients, patterns, picture fills and group fills. | P0 | M2 | V |
| TR-SCN-006 | Line tests MUST cover every preset dash, custom dashes, compound lines, inset alignment and every arrowhead type and size. | P0 | M2 | V |
| TR-SCN-007 | Text tests MUST cover decorations, highlight, bullets, vertical modes, columns, overflow clipping and fields with a fixed `TimeProvider`. | P0 | M2 | U, V |
| TR-SCN-008 | A fixture deck with every warp preset MUST reach SSIM ≥ 0.90 per warped shape against PowerPoint. | P1 | M2 | V |
| TR-SCN-009 | Effect fixtures MUST cover each effect and preset shadow (SSIM ≥ 0.95 per shape), and the 3D corpus MUST reach SSIM ≥ 0.85. | P1 | M4 | V |
| TR-SCN-010 | Picture fixtures MUST cover crops, negative crops, fill rectangles, tiling, flips, SVG preference and missing images. | P0 | M2 | V |
| TR-SCN-011 | Hook tests MUST use fake contributors for each frame kind, the fallback chain and contributor exceptions. | P0 | M2 | U |
| TR-SCN-012 | Golden images MUST cover notes pages from the notes master, slide-with-notes in both placements, every handout kind in both orders, and comments areas in both placements. | P0 | M3 | V |
| TR-SCN-013 | A fixture with every `bwMode` value MUST match PowerPoint's grayscale and black-and-white print previews with SSIM ≥ 0.95. | P1 | M3 | V |
| TR-SCN-014 | Structure-tree dumps of tagged display lists MUST match golden files, and the E27 tagged PDF tests MUST pass PDF/UA-2 validation for the same decks. | P0 | M3 | U, C |
| TR-SCN-015 | Link tests MUST cover every row of section 6.16, including excluded targets. | P0 | M3 | U |
| TR-SCN-016 | Metrics tests MUST check bounds, visual bounds and overflow values used by the lint fixtures. | P0 | M2 | U |
| TR-SCN-017 | Determinism tests MUST compare serialized display lists built sequentially, in parallel, cached and uncached. | P0 | M2 | U |
| TR-SCN-018 | Fuzzing MUST build scenes for every deck produced by the PPTX fuzzer with no exception and within the scene limits. | P0 | M2 | F |
| TR-SCN-019 | Benchmarks MUST cover NFR-SCN-001..007 in the nightly performance suite. | P1 | M2 | B |
| TR-SCN-020 | Operations and lint rules of section 12 MUST have the tests chapter 38 requires. | P0 | M2 | U |

Exit criteria for E24: TR-SCN-001..007, TR-SCN-010..012, TR-SCN-014..018 and TR-SCN-020 pass; TR-SCN-002 meets the M2 target; all P0 requirements are done.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `BlackWhiteMode` | `PowerSharp.Shapes.BlackWhiteMode`, `Shape.BlackWhiteMode` | SR-SCN-001..002, FR-SCN-340..345 | P1 | Effective value per FR-SCN-341 |
| `Export.BlackWhiteConversionMode` | `BlackWhiteConversion` (used by chapter 25 1-bit outputs) | FR-SCN-346 | P1 | Default, Dithering and Auto map to `Auto`, `OrderedDither` and `Auto`; `DitheringFloydSteinberg`, `AutoOtsu` and the three thresholds map one to one |
| `Export.CommentsPositions` | `CommentsPlacement` | FR-SCN-300..305 | P1 | |
| `Export.HandoutLayoutingOptions` | `HandoutPageLayout` | FR-SCN-320..326 | P0 | `PrintComments` is `IncludeCommentPages`; `PrintFrameSlide` is `FrameSlides` |
| `Export.HandoutType` | `HandoutKind` | FR-SCN-321 | P0 | All nine kinds |
| `Export.IInkOptions`, `Export.InkOptions` | `InkRenderOptions` | FR-SCN-234, FR-SCN-362 | P1 | |
| `Export.IRenderingOptions`, `Export.RenderingOptions` | `RenderOptions` | FR-SCN-360..365 | P0 | `DisableFontLigatures` is `DisableLigatures`; default fonts are in `Fonts` |
| `Export.ISlidesLayoutOptions` | `PageLayoutOptions` (`SlidePageLayout`, `NotesPageLayout`, `HandoutPageLayout`) | FR-SCN-003, FR-SCN-280..326 | P0 | |
| `Export.NotesCommentsLayoutingOptions` | `NotesPageLayout` and `SlidePageLayout.Comments` | FR-SCN-280..305 | P0 | `CommentsAreaColor`, `CommentsAreaWidth`, `ShowCommentsByNoAuthor` are in `CommentsAreaOptions` |
| `Export.NotesPositions` | `NotesPlacement` | FR-SCN-284..285 | P1 | `BottomFull` and `BottomTruncated` are `BelowFull` and `BelowTruncated` |
| `ShapeThumbnailBounds` | `ShapeImageBounds` | FR-SCN-380..383, FR-SCN-387..388 | P0 | `Frame` is a PowerSharp addition for vector shape export (chapter 29 `UseFrameSize`) |

## 12. AI surface

### 12.1 DeckView fields

`PowerSharp.Rendering` provides `presentation.Describe(options, measure: true)`, which adds measured fields from scene metrics to the chapter 38 view.

| Detail level | Fields contributed |
|---|---|
| `Outline` | per slide: `backgroundGraphicsHidden` when `showMasterSp="0"` |
| `Content` | none |
| `Layout` | measured: `visualBounds` (points and percent of slide), `offSlideFraction`, `occludedBy` (refs of opaque elements above covering more than 50%), `textOverflow` (points, lines), `minFontSize` |
| `Style` | `bwMode` when declared |
| `Full` | `renderComplexity` per slide: `{ commands, rasterIslands, rasterIslandShare }`, with the capabilities of the PDF backend |

### 12.2 Operations

| Operation | Parameters | Validation and errors |
|---|---|---|
| `setBlackWhiteMode` | `targets` (shape refs); `mode` (`color`, `automatic`, `gray`, `lightGray`, `inverseGray`, `grayWhite`, `blackGray`, `blackWhite`, `black`, `white`, `hidden`, or null to clear) | unknown mode (PSA3805); target not a shape (PSA3804) |
| `setBackgroundGraphicsVisible` | `target` (slide or layout ref); `visible` (bool) | target kind (PSA3804) |

Area-specific error codes: PSA2401 measurement unavailable (a measuring request without `PowerSharp.Rendering`); the core raises it when no contributor measures. The shapes of the measured values are in `docs/agents/operations/rendering.md`. The tools `describe_presentation` and `describe_slide` do not ask for measured fields, because every call would cost more tokens.

### 12.3 Lint rules

| Rule | Severity | Package | Checks | Suggested fix |
|---|---|---|---|---|
| PSL2401 | warning | rendering | Element at least 90% covered by opaque elements above it | `setZOrder` to bring it to front |
| PSL2402 | info | rendering | Visible slide that draws nothing but its background and master graphics | none |
| PSL2403 | warning | rendering | Hyperlink to a missing or hidden slide | `setSlideHidden` false on the target, or `setHyperlink` null |
| PSL2404 | info | rendering | Notes text overflows the notes page body placeholder | `setAutofit` normal on the notes body |
| PSL2405 | info | rendering | Shapes that differ only in hue: overlapping or adjacent fills with grayscale difference below 3% and hue difference above 30° (meaning lost in grayscale print, WCAG 1.4.1) | none |
| PSL2406 | info | rendering | Element invisible in black-and-white output (`bwMode` hidden or white on white) while visible in colour | `setBlackWhiteMode` `automatic`, or `gray` where automatic leaves the element white (a gradient, pattern or picture fill without a line) |
| PSL2407 | info | rendering | Slide with more than 50,000 display-list commands or raster islands over 25% of its area (slow fixed-layout export) | none |

- PSL2401: the opaque elements above count together (`minCoveredPercent`, 90). Shapes that an animation of the slide acts on neither hide others nor are reported. A hidden group is one finding. No operation is suggested when bringing the element to the front would hide another one by as much. A shape in a group moves in its group, and its group moves when something beside the group hides it.
- PSL2404: the overflow is the one that is drawn (`tolerance`, 1 pt): text with normal autofit that changed since it was fitted is shrunk as it is on the page. `setAutofit` normal is suggested only when it makes the overflow smaller.
- PSL2405: adjacent means at most 10 pt apart (`maxGap`). Only opaque solid fills of auto shapes count whose largest and smallest channel differ by at least 0.1, because grays have no hue. The other thresholds are `maxGrayDifferencePercent` (3) and `minHueDifference` (30).
- PSL2407: the thresholds are `maxCommands` (50000) and `maxPicturePercent` (25).

### 12.4 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SCN-520 | The measuring `Describe` MUST add the fields of section 12.1 computed from the same scenes rendering uses (FR-AIX-051). | P0 | M2 | U |
| FR-SCN-521 | Measured fields MUST be deterministic and MUST be omitted, not guessed, when measurement fails for an element. | P0 | M2 | U |
| FR-SCN-522 | `setBlackWhiteMode` and `setBackgroundGraphicsVisible` MUST implement section 12.2 through the shared operations engine. | P1 | M2 | U |
| FR-SCN-526 | PSL2406 MUST implement section 12.3 once the black-and-white output modes exist (FR-SCN-340). | P1 | M3 | U |
| FR-SCN-523 | Lint rules PSL2401..PSL2405 and PSL2407 MUST implement section 12.3 with thresholds configurable through `LintOptions`, and their suggested operations MUST clear or reduce the finding. | P1 | M2 | U |
| FR-SCN-524 | Layout lint rules owned by chapter 38 (PSL3820..PSL3827) MUST take their measurements from `SceneMetrics`. | P0 | M2 | U |
| FR-SCN-525 | Vision renders (chapter 38) MUST use the overlay hook for marks and MUST report mark bounds from `SceneMetrics` visual bounds. | P0 | M2 | V |

## 13. Open questions

1. Does PowerPoint hide the fill and outline of empty placeholders in slide show and export? Proposed: yes (FR-SCN-044). E24 verifies by observation.
2. Shade and tint amounts for `darken`, `darkenLess`, `lighten`, `lightenLess` path fills. Proposed values in section 6.4; E24 calibrates.
3. Compound-line ratios. Proposed in section 6.5; E24 calibrates. The arrowhead sizes are measured (T24.02.08).
4. Should thin waves follow the pixel rounding of PowerPoint, which makes their period depend on the resolution? Proposed: no (T24.02.08).
5. The black-and-white mapping table (section 6.15) was team-defined. Resolved (T24.13.03): it is measured in PowerPoint 16.0 build 20625. Charts in the mode `Automatic` stay gray, which is an estimate.
6. Default of an absent `rotWithShape` on gradient and picture fills. Proposed: true. E10 and E24 decide together.
7. The display list (03 §4.8) has no `Link` structure role, which PDF/UA-2 needs for links. Resolved: both roles exist. The scene emits `Link` commands and no `Link` elements; the PDF export adds these for its annotations.
8. Heading level for slide titles in tagged output. Proposed: `H1` by default, configurable. Accessibility review decides.
9. Comments-area default width and style. Proposed in section 6.13. Owner decides. Tracked as D-058.
10. Default handout page size: `p:notesSz` or the printer paper size (Letter or A4). Proposed: `p:notesSz`. Owner decides. Tracked as D-059.
11. Camera, light-rig and material tables for 3D approximation are team-authored. E24 estimates the observation effort before M4.
12. Visual reading order for multi-column and right-to-left layouts (FR-SCN-408). Resolved (T24.15.06): the rows of section 6.17, as in PSL3811. Columns of text that are read one after the other need `Document`.
13. The display list's `StructureTag` (03 §4.8) has no attribute for associated content, which FR-SCN-411 needs to carry MathML on `Formula` elements. Resolved: `StructureTag.AssociatedContent` exists.
14. Run-, word- and letter-level markers group each line's commands per unit (FR-SCN-503), which can change stacking where neighbouring units overlap (overhanging italic glyphs, negative kerning). Proposed: accept the difference; E24 measures it on the text fixtures and reports it.
15. 01 §3.2 lists no thumbnail service, while FR-SCN-385 needs one on `SaveOptions.Layout` (`IThumbnailService`). Resolved (T24.14.04): `LayoutServices.Thumbnail` exists and `RenderingLayoutServices` sets it. Tracked as D-117.
16. A reading order that differs from content order (FR-SCN-408 `TitleFirst` and `Visual`) needs a structure-order index on `BeginTag` (03 §4.8), because tags otherwise follow drawing order. Resolved: `StructureTag.ReadingOrder` exists, and `TitleFirst` and `Visual` set it (T24.15.06).
17. Sharing one immutable sub-list across pages (FR-SCN-260) needs the chapter 03 builder to accept an existing display list as a sub-list resource. Resolved (T24.08.02): `DisplayListBuilder.ImportSubList`.
18. The content hash of masters and layouts covers declared values, but not chart and SmartArt parts, table style definitions and bullet pictures. Section 6.16 reports no PS2407 for media and custom-show links, while FR-SCN-402 can be read as if it did; section 6.16 is followed. The camera scales about the centre of the shape and clamps points at or behind the eye.
19. PowerPoint 16.0 build 20625 does not cut off notes that are longer than their placeholder: it continues them on further pages with the same page number and without the slide. Resolved (T24.09.05): FR-SCN-283 follows PowerPoint, and `ContinueLongNotes = false` keeps the clipping.
20. An exporter that writes comments as annotations must ask for `CommentsPlacement.None` (FR-SCN-305), but nothing stops a caller who asks for both. Proposed: the exporter overrides the placement and reports it. E27 decides.
21. How large is the page of a shape without a width or height, such as a level line, with `ShapeImageBounds.Shape` or `Frame`? Proposed: 1 point on that side (T24.14.01).
