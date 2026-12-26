# 34. Convenience APIs and utilities

Status: Draft 0.1 · Area code: LOW · Epic: [E34](../backlog/E34-convenience-apis.md) · Depends on: [01](01-architecture.md), [07](07-document-model.md), [09](09-shapes-geometry.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [14](14-pictures-imaging.md), [21](21-pptx-io.md), [24](24-scene-construction.md), [25](25-raster-backend.md), [27](27-pdf-export.md), [38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md)

## 1. Scope

In scope:

- `ExportFormat` and format-enum dispatch over every reader, writer and exporter, extension mapping, and the source-format to save-format mapping.
- One-call conversion (`Converter`) for files, streams and loaded presentations, with slide selection, per-slide output naming and batch conversion.
- `PresentationMerger` (concatenating decks with a formatting policy), `PresentationCompressor` (unused masters and layouts, image downsampling and cropping, font subsetting, unused media).
- Iteration helpers equivalent to "for each" and "collect" utilities, and query helpers equivalent to slide and shape utilities (find by alternative text, placeholders by type, text bodies, presentation-wide replace, path conversions).
- Text extraction (`PresentationText`, per-slide text with master, layout, notes and comment text) in document order or reading order, with a model-free fast path and prefix-stable output for prompts.
- The `powersharp` command-line tool: `convert`, `inspect`, `render`, `validate`, `describe`, `apply`, `lint`, plus entry points to chapter 40 features (`diff`, `inspect --hidden-data`, `lint --sarif`).
- The AI surface for compression operations and size lint rules.

Out of scope:

- The exporters and their options ([25](25-raster-backend.md), [27](27-pdf-export.md), [28](28-xps-export.md), [29](29-svg-emf-export.md), [30](30-web-exports.md)) and importers ([31](31-import.md)); readers and writers ([21](21-pptx-io.md), [22](22-ppt-binary-io.md), [23](23-odp-io.md)).
- Slide import and master deduplication ([07](07-document-model.md) importer), text replacement semantics ([11](11-text-model.md)), shape alignment ([09](09-shapes-geometry.md)), font subsetting ([12](12-fonts-text-layout.md)), image codecs ([14](14-pictures-imaging.md)).
- The operations engine, DeckView and lint engine ([38](38-ai-agent-interface.md)), AI tools and the MCP server ([39](39-ai-services-mcp.md)).
- Deck diff and merge, document inspection and sanitization, SARIF reports: chapter 40 (the CLI only exposes them).

## 2. Normative references

- IEEE Std 1003.1-2017 (POSIX) §12.2 Utility Syntax Guidelines, for option syntax of the CLI.
- RFC 8259 (JSON) and JSON Schema 2020-12 for machine-readable CLI and text-extraction output.
- Unicode Standard Annex #15 (normalization) for optional NFC normalization of extracted text; Unicode `White_Space` property for whitespace handling.
- SARIF 2.1.0 (OASIS) through chapter 40, for `lint --sarif` and `validate --sarif`.
- ISO 15924 and BCP 47 for language-aware reading order (right-to-left decks).

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Document format | A format that holds the whole presentation (PPTX family, PPT family, ODP family, flat XML). |
| Fixed-layout format | A paged export in one file (PDF, XPS, multi-page TIFF, HTML, HTML5, Markdown, XAML, animated GIF). |
| Per-slide format | An export producing one file per slide (PNG, JPEG, BMP, single-page TIFF, SVG, EMF, GIF frames). |
| Output namer | The rule naming per-slide outputs: a pattern or a callback. |
| Document order | Text in shape-tree (z) order, groups depth-first. |
| Reading order | Text sorted by position on the page (section 6.6). |
| Prefix-stable output | Output in which an edit to slide k changes nothing before slide k's block. |

### 3.2 API sketch (C#)

```csharp
namespace PowerSharp.Conversion;

public enum ExportFormat
{
    Pptx, Pptm, Ppsx, Ppsm, Potx, Potm, PptxFlatXml, Ppt, Pps, Pot, Odp, Otp, Fodp,     // document formats
    Pdf, Xps, Tiff, Gif, Html, Html5, Markdown, Xaml,                                    // fixed-layout formats
    Png, Jpeg, Bmp, Svg, Emf, TiffPerSlide, GifPerSlide, Text,                           // per-slide formats and text
}
public enum ExportFormatKind { Document, FixedLayout, PerSlide, Text }

public static class ExportFormats
{
    public static ExportFormat FromExtension(string extension);           // ".pdf" → Pdf; throws UnsupportedFormatException
    public static bool TryFromExtension(string extension, out ExportFormat format);
    public static string GetDefaultExtension(ExportFormat format);
    public static ExportFormatKind GetKind(ExportFormat format);
    public static ExportFormat ToExportFormat(this DocumentFormat format); // source format → same-family save format
    public static string GetPackageName(ExportFormat format);              // "PowerSharp.Export.Pdf", …
}

public static class Converter
{
    public static ConversionResult Convert(string inputPath, string outputPath, ConvertOptions? options = null, CancellationToken ct = default);
    public static ConversionResult Convert(Stream input, Stream output, ExportFormat format, ConvertOptions? options = null, CancellationToken ct = default);
    public static ConversionResult Convert(Presentation presentation, string outputPath, ConvertOptions? options = null, CancellationToken ct = default);
    public static ConversionResult Convert(Presentation presentation, Stream output, ExportFormat format, ConvertOptions? options = null, CancellationToken ct = default);
    public static ConversionResult ConvertPerSlide(Presentation presentation, ExportFormat format, string outputDirectory, OutputNamer namer, ConvertOptions? options = null, CancellationToken ct = default);
    public static BatchConversionResult ConvertBatch(IReadOnlyList<string> inputPaths, string outputDirectory, ConvertOptions options, CancellationToken ct = default);
    public static ValueTask<ConversionResult> ConvertAsync(Stream input, Stream output, ExportFormat format, ConvertOptions? options = null, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default);   // and an overload for paths
}
public delegate string OutputNamer(SlideOutputContext context);
public readonly record struct SlideOutputContext(Slide Slide, int Index, int Number, ExportFormat Format, string BaseName, string Extension);

public sealed record ConvertOptions
{
    public ExportFormat? Format { get; init; }                 // null = from the output extension
    public SlideSelection Slides { get; init; } = SlideSelection.All;
    public bool IncludeHidden { get; init; }
    public LoadOptions? Load { get; init; }
    public SaveOptions? Save { get; init; }                    // document formats (chapter 01, 21–23)
    public PdfExportOptions? Pdf { get; init; }                // chapter 27; likewise Xps, Svg, Html, Html5, Markdown, Xaml, Gif, Tiff, Emf, Text, and Rendering and Diagnostics. The slides come from Slides only
    public RasterOptions? Raster { get; init; }
    public string NamePattern { get; init; } = "{name}_{number:000}.{ext}";
    public bool Overwrite { get; init; }
    public int MaxDegreeOfParallelism { get; init; } = 1;
    public void Validate();
}
public readonly record struct SlideSelection
{
    public static SlideSelection All { get; }
    public static SlideSelection Numbers(params int[] numbers);
    public static SlideSelection Range(int first, int? last);
    public static SlideSelection Parse(string text);           // "1-3,5,8-"
}
public sealed record ConversionResult(IReadOnlyList<string> Outputs, int PageCount, TimeSpan Elapsed, DiagnosticSummary Diagnostics);
public sealed record BatchConversionResult(IReadOnlyList<BatchItemResult> Items);
public sealed record BatchItemResult(string InputPath, ConversionResult? Result, string? ErrorCode, string? ErrorMessage);   // PS3405 when the error has no code of its own; of two inputs with the same name the second fails

public static class PresentationMerger
{
    public static MergeResult Merge(IReadOnlyList<MergeSource> sources, Stream output, MergeOptions? options = null, CancellationToken ct = default);
    public static MergeResult Merge(IReadOnlyList<MergeSource> sources, string outputPath, MergeOptions? options = null, CancellationToken ct = default);
    public static MergeResult Merge(IReadOnlyList<string> inputPaths, string outputPath, MergeOptions? options = null, CancellationToken ct = default);
    public static Presentation MergeToPresentation(IReadOnlyList<MergeSource> sources, MergeOptions? options = null, CancellationToken ct = default);
}
public sealed record MergeSource(string? Path = null, Stream? Stream = null, Presentation? Presentation = null,
                                 SecretValue? Password = null, SlideSelection? Slides = null, string? SectionName = null);
public sealed record MergeResult(IReadOnlyList<MergeSourceResult> Sources, ConversionResult Output, IReadOnlyList<Diagnostic> Warnings);
public sealed record MergeSourceResult(string Name, int SlideCount, int ReusedMasters, int CopiedMasters, int ReusedLayouts, int CopiedLayouts, bool IsScaled);
public sealed record MergeOptions
{
    public MergeFormatting Formatting { get; init; } = MergeFormatting.KeepSourceFormatting; // or UseFirstDesign, UseTemplate
    public string? TemplatePath { get; init; }
    public bool SectionPerSource { get; init; }
    public bool IncludeNotes { get; init; } = true;
    public bool IncludeComments { get; init; } = true;
    public SlideSizeScaling Scaling { get; init; } = SlideSizeScaling.EnsureFit;
    public ExportFormat? OutputFormat { get; init; }            // null: the format of the extension of the output, PPTX for a stream
    public LoadOptions? Load { get; init; }
    public ConvertOptions? Output { get; init; }
}

public static class PresentationCompressor
{
    public static CompressionReport Compress(Presentation presentation, CompressionOptions? options = null, CancellationToken ct = default);
    public static int RemoveUnusedMasters(Presentation presentation, bool ignorePreserve = false);
    public static int RemoveUnusedLayouts(Presentation presentation);
    public static FontCompressionReport SubsetEmbeddedFonts(Presentation presentation);
    public static ImageCompressionReport CompressImages(Presentation presentation, ImageCompressionOptions? options = null, CancellationToken ct = default);
    public static int RemoveUnusedMedia(Presentation presentation);
}
public sealed record CompressionOptions
{
    // RemoveUnusedMasters, RemoveUnusedLayouts, RemoveUnusedMedia, CompressImages and SubsetFonts switch the steps
    public bool IgnorePreserve { get; init; }
    public ImageCompressionOptions? Images { get; init; }
    public IDiagnosticsSink? Diagnostics { get; init; }
}
public sealed record CompressionReport(int RemovedMasters, int RemovedLayouts, int RemovedMedia, long MediaBytesBefore, long MediaBytesAfter,
                                       ImageCompressionReport Images, FontCompressionReport Fonts);
public sealed record ImageCompressionReport(IReadOnlyList<ImageCompressionItem> Images, long BytesBefore, long BytesAfter);
public sealed record FontCompressionReport(int SubsetFonts, int KeptFonts, long BytesBefore, long BytesAfter);
public sealed record ImageCompressionOptions(int TargetDpi = 220, int JpegQuality = 85, bool DeleteCroppedAreas = true,
                                             bool ConvertOpaquePngToJpeg = false, long MinBytes = 32_768,
                                             IReadOnlyList<Slide>? Scope = null);

public static class PresentationTraversal
{
    public static IEnumerable<SlideItem> Slides(Presentation presentation);
    public static IEnumerable<PageItem<SlideMaster>> Masters(Presentation presentation);
    public static IEnumerable<PageItem<SlideLayout>> Layouts(Presentation presentation);
    public static IEnumerable<ShapeItem> Shapes(Presentation presentation, TraversalOptions? options = null);
    public static IEnumerable<ShapeItem> Shapes(SlideBase page, TraversalOptions? options = null);
    public static IEnumerable<ParagraphItem> Paragraphs(Presentation presentation, TraversalOptions? options = null);
    public static IEnumerable<RunItem> Runs(Presentation presentation, TraversalOptions? options = null);
    public static void ForEachSlide(Presentation presentation, Action<Slide, int> action);   // and ForEachMaster, ForEachLayout,
                                                                                             // ForEachShape, ForEachParagraph, ForEachRun
}
public sealed record TraversalOptions(bool IncludeNotes = false, bool IncludeLayouts = false, bool IncludeMasters = false,
                                      bool RecurseGroups = true, bool IncludeHiddenSlides = true);
public readonly record struct ShapeItem(Shape Shape, SlideBase Page, int Index);
public readonly record struct ParagraphItem(Paragraph Paragraph, Shape Shape, SlideBase Page, int Index);
public readonly record struct RunItem(TextRun Run, Paragraph Paragraph, Shape Shape, SlideBase Page, int Index);

public static class PresentationQueries
{
    public static Shape? FindShapeByAltText(this Presentation presentation, string altText);
    public static Shape? FindShapeByAltText(this SlideBase page, string altText);
    public static IReadOnlyList<Shape> FindPlaceholders(this SlideBase page, PlaceholderType type);
    public static IReadOnlyList<TextBody> GetTextBodies(this SlideBase page, TextBodyQuery? query = null);
    public static IReadOnlyList<TextBody> GetTextBodies(this Presentation presentation, bool includeMasters, TextBodyQuery? query = null);
    public static IReadOnlyList<TextBody> FindTextBodies(this SlideBase page, string text, bool includePlaceholderPrompts);
    public static ReplaceResult ReplaceTextEverywhere(this Presentation presentation, string find, string replace, ReplaceEverywhereOptions? options = null);
}
public static class ShapePathConversions                      // chapter 03 PathGeometry ↔ chapter 09 custom geometry paths
{
    public static PathGeometry ToPathGeometry(CustomGeometryPath path, Rect frame);
    public static CustomGeometryPath FromPathGeometry(PathGeometry geometry, Rect frame);
}

public sealed class PresentationText
{
    public IReadOnlyList<SlideText> Slides { get; }
    public static PresentationText Extract(Presentation presentation, TextExtractionOptions? options = null);
    public static PresentationText Extract(Stream stream, TextExtractionOptions? options = null, LoadOptions? load = null);
    public static PresentationText Extract(string path, TextExtractionOptions? options = null, LoadOptions? load = null);
    public string ToPlainText();
    public string ToMarkdown();
    public string ToJson();
    public string ToPromptText(PromptTextOptions? options = null);   // prefix-stable (section 6.8)
}
public sealed record SlideText(int Index, int Number, uint SlideId, bool Hidden, string Text, string MasterText,
                               string LayoutText, string NotesText, string CommentsText, string ContentHash);
public enum TextArrangement { DocumentOrder, ReadingOrder }
public sealed record TextExtractionOptions(TextArrangement Arrangement = TextArrangement.DocumentOrder,
    bool IncludeNotes = true, bool IncludeComments = true, bool IncludeMasterText = true, bool IncludeLayoutText = true,
    bool IncludeHidden = true, bool IncludeTables = true, bool IncludeSmartArt = true, bool IncludeChartText = false,
    bool IncludeAltText = false, bool NormalizeToNfc = false, bool AllowFastPath = true);
```

## 4. Functional requirements

### 4.1 Formats and dispatch

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LOW-001 | `ExportFormat` MUST name every format PowerSharp can write: the document formats of chapters 21–23, PDF, XPS, TIFF (multi-page and per slide), GIF (animated and per slide), HTML, HTML5, Markdown, XAML, PNG, JPEG, BMP, SVG, EMF and plain text. | P0 | M6 | U |
| FR-LOW-002 | `ExportFormats.FromExtension` MUST map the extensions of section 6.1 case-insensitively and throw `UnsupportedFormatException` listing the supported extensions otherwise. | P0 | M6 | U |
| FR-LOW-003 | `GetKind` MUST classify each format as document, fixed-layout, per-slide or text. | P0 | M6 | U |
| FR-LOW-004 | `ToExportFormat(DocumentFormat)` MUST map each source format to the save format of the same family (PPTX to PPTX, PPTM to PPTM, PPT to PPT, ODP to ODP, flat XML to flat XML), and PowerPoint 95 input to PPT. | P0 | M6 | U |
| FR-LOW-005 | Dispatch from `ExportFormat` to readers, writers and exporters MUST be one static switch inside `PowerSharp.Conversion` (01 §3.1); no other assembly may switch over all exporters. | P0 | M6 | A |
| FR-LOW-006 | Requesting SWF output MUST throw `FeatureNotSupportedException` that points to chapter 37. | P1 | M6 | U |
| FR-LOW-007 | `GetPackageName` MUST name the package that implements each format, for error messages and docs. | P2 | M6 | U |

### 4.2 Conversion

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LOW-020 | `Convert(inputPath, outputPath)` MUST detect the input format (chapter 06) and take the output format from `ConvertOptions.Format` or the output extension. | P0 | M6 | U |
| FR-LOW-021 | Stream and loaded-presentation overloads MUST produce the same bytes as the path overload for the same options. | P0 | M6 | U |
| FR-LOW-022 | `SlideSelection` MUST accept slide numbers and ranges (`1-3,5,8-`, open-ended ranges allowed), reject numbers outside the deck with `ArgumentOutOfRangeException`, and keep the deck's slide order regardless of the order given. A slide number is the position of the slide from 1, not `Presentation.FirstSlideNumber` plus the index. | P0 | M6 | U |
| FR-LOW-023 | Fixed-layout and per-slide outputs MUST skip hidden slides unless `IncludeHidden` is true; document outputs MUST keep hidden slides unless the selection excludes them. `Text` leaves them out like the fixed-layout formats. | P0 | M6 | U |
| FR-LOW-024 | Per-slide outputs MUST be named by `NamePattern` with tokens `{name}` (input file name without extension), `{index}`, `{number}`, `{id}` (slide ID) and `{ext}`, each with optional .NET numeric format (`{number:000}`), or by an `OutputNamer`; `{number}` is the position from 1; for an open presentation `{name}` is the name of the output path, and the outputs go into its folder; names MUST NOT contain directory separators or `..` segments (section 8.3). | P0 | M6 | U |
| FR-LOW-025 | Existing output files MUST cause `IOException` before any output is written, unless `Overwrite` is true. | P0 | M6 | U |
| FR-LOW-026 | Format-specific options MUST be taken from the member matching the target format; options for other formats MUST be ignored with `PS3401` (info). | P1 | M6 | U |
| FR-LOW-027 | Password-protected inputs MUST use `LoadOptions.Password`; encrypted outputs MUST use the target writer's options. | P0 | M6 | U |
| FR-LOW-028 | Per-slide raster outputs MAY render slides in parallel up to `MaxDegreeOfParallelism`; outputs MUST be byte-identical to sequential conversion. | P1 | M6 | U |
| FR-LOW-029 | Async overloads MUST honour cancellation and report progress per page through `IProgress<ProgressInfo>`. | P0 | M6 | U |
| FR-LOW-030 | `ConversionResult` MUST list output paths (or one entry for streams), the page count, elapsed time and a diagnostic summary. | P0 | M6 | U |
| FR-LOW-031 | Converting to the input's own document format MUST load and save through the format's writer, keeping verbatim copy (FR-ARC-050). | P1 | M6 | R |
| FR-LOW-032 | Enhancement: `ConvertBatch` MUST convert many inputs with bounded parallelism, continue after a failing input, and return one result per input with its error code. | P1 | M6 | U |
| FR-LOW-033 | A failed conversion MUST NOT leave partial output files; outputs MUST be written to temporary names and moved into place on success. | P0 | M6 | U |

### 4.3 Merging

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LOW-040 | `PresentationMerger` MUST accept sources as paths, streams or loaded presentations, each with an optional password, slide selection and section name, and MUST NOT modify loaded presentations passed in. | P0 | M6 | U |
| FR-LOW-041 | `KeepSourceFormatting` MUST use the first source as the base and import the others through the chapter 07 importer with `KeepSourceFormatting`; `UseFirstDesign` MUST import with `MatchDestination`; `UseTemplate` MUST start from `TemplatePath` and import every source with `MatchDestination`. The result is encrypted as the first source is, when that is the base. | P0 | M6 | U |
| FR-LOW-042 | When a source's slide size differs from the result's, the imported slides (and masters and layouts copied with them) MUST be scaled with chapter 07 §6.4 using the source and result sizes and `Scaling`. | P1 | M6 | U, V |
| FR-LOW-043 | With `SectionPerSource`, each source MUST become a section named `SectionName` or the source file name without extension; otherwise source sections MUST be recreated by name. Slides of sources without sections get a section named `Default Section` when another source has sections; neighbours share one. | P1 | M6 | U |
| FR-LOW-044 | `IncludeNotes` and `IncludeComments` MUST control whether notes slides and comments are imported. They apply to the first source too. | P0 | M6 | U |
| FR-LOW-045 | The merged result MUST be written in `OutputFormat` through `Converter`, so a merge can produce PDF or images directly. | P1 | M6 | U |
| FR-LOW-046 | Merging the same sources with the same options MUST produce byte-identical output. | P0 | M6 | R |
| FR-LOW-047 | `MergeResult` MUST report slides per source, masters and layouts reused or copied, and warnings. | P1 | M6 | U |

### 4.4 Compression

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LOW-060 | `Compress` MUST run, in order, unused-master removal, unused-layout removal, unused-media removal, image compression and font subsetting, each switchable in `CompressionOptions`. | P0 | M6 | U |
| FR-LOW-061 | `RemoveUnusedMasters` and `RemoveUnusedLayouts` MUST delegate to chapter 07 (FR-DOM-045, FR-DOM-046). | P0 | M6 | U |
| FR-LOW-062 | `CompressImages` MUST downsample a raster image when its pixel size exceeds 1.1 times the size needed for its largest displayed use at `TargetDpi` and its blob has at least `MinBytes`, using chapter 14's resampler and re-encoding in the source codec (JPEG at `JpegQuality`). | P0 | M6 | U, V |
| FR-LOW-063 | With `DeleteCroppedAreas`, images whose every use crops them MUST be cropped to the union of the visible regions and the crop rectangles adjusted so that rendering is unchanged. | P1 | M6 | U, V |
| FR-LOW-064 | With `ConvertOpaquePngToJpeg`, PNG images without transparency MUST be re-encoded as JPEG when that is smaller. | P2 | M6 | U |
| FR-LOW-065 | Vector images (EMF, WMF, SVG), animated GIFs, images used as SVG fallbacks and any image whose re-encoding is not smaller MUST be left unchanged. | P0 | M6 | U |
| FR-LOW-066 | `SubsetEmbeddedFonts` MUST subset embedded fonts to the characters used in the deck through chapter 12, keeping fonts whose embedding permissions forbid subsetting. | P1 | M6 | U |
| FR-LOW-067 | `RemoveUnusedMedia` MUST remove media, OLE and image blobs no longer referenced by any element. | P1 | M6 | U |
| FR-LOW-068 | `CompressionReport` MUST give bytes before and after per category and the counts of removed masters, layouts, media, downsampled images and subset fonts. | P1 | M6 | U |
| FR-LOW-069 | Compression MUST be deterministic for the same input and options. | P0 | M6 | R |

### 4.5 Iteration helpers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LOW-080 | `PresentationTraversal` MUST enumerate slides, masters, layouts, shapes, paragraphs and runs with `TraversalOptions` controlling notes, layouts, masters, group recursion and hidden slides. | P0 | M6 | U |
| FR-LOW-081 | Enumeration order MUST be: each slide in order with its shapes (and then its notes slide's shapes when included), then layouts in master order, then masters; shapes in z-order, groups depth-first. | P0 | M6 | U |
| FR-LOW-082 | Enumerations MUST snapshot each collection when they reach it, skip elements removed before they are reached, and never throw because of mutations made by the caller during enumeration. | P0 | M6 | U |
| FR-LOW-083 | `ForEach…` methods MUST call the action with the element and its zero-based index within its container. | P0 | M6 | U |
| FR-LOW-084 | Item records MUST carry the owning page and shape so callers need not walk parents. | P1 | M6 | U |

### 4.6 Query helpers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LOW-100 | `FindShapeByAltText` MUST return the first shape in traversal order (groups included) whose alternative text equals the argument ordinally, on a page or in all slides. | P0 | M6 | U |
| FR-LOW-101 | `FindPlaceholders(type)` MUST return the page's placeholders of that type in z-order. | P0 | M6 | U |
| FR-LOW-102 | `GetTextBodies` MUST return the text bodies of shapes that have one (groups recursed), with `TextBodyQuery` options to include table cells, SmartArt nodes and empty placeholders. | P0 | M6 | U |
| FR-LOW-103 | `GetTextBodies(presentation, includeMasters)` MUST cover slides and, when requested, layouts and masters. | P0 | M6 | U |
| FR-LOW-104 | `FindTextBodies(page, text, includePlaceholderPrompts)` MUST return bodies whose plain text contains the text ordinally, optionally searching layout and master prompt text. | P1 | M6 | U |
| FR-LOW-105 | `ReplaceTextEverywhere` MUST call chapter 11's replace on slides and, with `IncludeMasters`, layouts and masters, applying an optional run format to replaced text and returning the replacement count. | P0 | M6 | U |
| FR-LOW-106 | Shape alignment helpers MUST delegate to chapter 09's alignment API; this chapter adds no alignment logic. | P1 | M6 | A |
| FR-LOW-107 | `ShapePathConversions` MUST convert chapter 09 custom geometry paths to and from chapter 03 `PathGeometry` within a frame, preserving segment types and closing. | P2 | M6 | U |

### 4.7 Text extraction

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LOW-120 | `PresentationText.Extract` MUST accept a presentation, a stream or a path and return one `SlideText` per slide in slide order. | P0 | M6 | U |
| FR-LOW-121 | `SlideText` MUST hold the slide's index, number, ID, hidden flag, slide text, master text, layout text, notes text, comments text and a content hash. | P0 | M6 | U |
| FR-LOW-122 | `DocumentOrder` MUST emit text per section 6.5. | P0 | M6 | U |
| FR-LOW-123 | `ReadingOrder` MUST emit text per section 6.6, mirroring for right-to-left presentations. | P1 | M6 | U |
| FR-LOW-124 | Master and layout text MUST be the text of the master's and layout's non-placeholder shapes that are drawn on the slide (chapter 07 RR-DOM-001), never placeholder prompts. | P0 | M6 | U |
| FR-LOW-125 | Notes text MUST be the notes body text; comments text MUST be one line per comment as `Author: text` with replies indented by two spaces. | P0 | M6 | U |
| FR-LOW-126 | Options MUST control tables (cells separated by tab, rows by line feed), SmartArt node text in node order, chart titles and labels, and alternative text. | P1 | M6 | U |
| FR-LOW-127 | Extraction from a PPTX stream or path MUST use chapter 21's text scanner without building the model when `AllowFastPath` is true and no option needs the model (reading order, chart text, master and layout drawing checks). | P1 | M6 | B |
| FR-LOW-128 | `ToPlainText`, `ToMarkdown` and `ToJson` MUST be deterministic; `ToJson` MUST follow the published schema. | P0 | M6 | U |
| FR-LOW-129 | Line breaks MUST be LF; vertical-tab line breaks inside paragraphs MUST become LF; trailing white space on lines MUST be removed; `NormalizeToNfc` MUST apply UAX #15 NFC. | P0 | M6 | U |
| FR-LOW-130 | Enhancement: `ToPromptText` MUST produce prefix-stable output (section 6.8) so that prompt caches stay valid when only later slides change. | P1 | M6 | U |
| FR-LOW-131 | Enhancement: each `SlideText.ContentHash` MUST be SHA-256 over the slide block of `ToPromptText`, so callers can detect changed slides and reuse cached results per slide. | P1 | M6 | U |

### 4.8 Command-line tool

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LOW-140 | `PowerSharp.Cli` MUST ship as the `powersharp` .NET tool using only `PowerSharp.Conversion` and the libraries it references. | P0 | M6 | C |
| FR-LOW-141 | Every command MUST accept the global options `--json`, `--quiet`, `--verbose`, `--font-dir <dir>` (repeatable), `--no-system-fonts`, `--password-env <VAR>`, `--password-stdin`, `--max-memory <MiB>`, `--timeout <s>`, `--diagnostics <file>`, `--renderer managed or native`, `--help` and `--version`. Every command that writes files MUST also accept `--overwrite`. `-q`, `-v` and `-h` are short forms of `--quiet`, `--verbose` and `--help`. | P0 | M6 | U |
| FR-LOW-142 | Exit codes MUST be those of section 6.10. | P0 | M6 | U |
| FR-LOW-143 | With `--json`, results MUST go to standard output as JSON following published schemas and diagnostics to standard error; without it, output MUST be human-readable text. | P0 | M6 | U |
| FR-LOW-144 | Passwords MUST be accepted only from an environment variable or standard input, never as option values. | P0 | M6 | U |
| FR-LOW-145 | `convert <inputs> [-o path] [--to format] [--slides list] [--include-hidden] [--options file] [--name-pattern pattern] [--overwrite] [--parallel n] [--recursive]` MUST convert files or directories with `Converter`. Exports go through `ExportOperations` (FR-PDF-491); presentations, text, BMP, and TIFF or GIF with one file for each slide go through `Converter`. `--options` takes a file of the schema schemas/cli/convert-options. Without `--output` the output is next to the input; several inputs need a folder. | P0 | M6 | U |
| FR-LOW-146 | `inspect <input> [--parts] [--properties] [--text] [--hidden-data]` MUST print `PresentationInfo` (format, conformance, encryption, protection, macros, signatures, slide count and size); `--parts` lists parts, `--text` prints extracted text and `--hidden-data` runs the chapter 40 document inspector. | P0 | M6 | U |
| FR-LOW-147 | `render <input> [--slides] [--format] [--width or --height or --dpi or --scale] [--out-dir] [--vision] [--marks] [--contact-sheet]` MUST render slides with chapter 25, or vision renders and contact sheets with chapter 38. It also accepts `--include-hidden` and `--name-pattern`. `--marks` includes `--vision`. The map of the marks is `<image>.marks.json`; the contact sheet is `<name>_contact-sheet.png` with `<name>_contact-sheet.json`. For SVG the size options set the pixels for each inch. | P0 | M6 | U |
| FR-LOW-148 | `validate <inputs> [--schema] [--strict] [--sarif]` MUST load with repairs reported, optionally validate parts against schemas (chapter 36 validators shipped with the tool, subject to open question 3), fail on findings at or above the threshold, and write SARIF through chapter 40 with `--sarif`. The threshold is error; `--strict` makes it warning. `--recursive` reads folders in folders. | P0 | M6 | U |
| FR-LOW-149 | `describe <input> [--detail level] [--max-tokens n] [--scope ref]… [--format json or prompt] [--template]` MUST print `DeckView` or `TemplateView` (chapter 38). The default of `--format` is `prompt`, and `--json` gives JSON. `--max-tokens` counts the estimated tokens of the JSON. `--template` excludes `--detail`, `--scope` and `--max-tokens`. | P0 | M6 | U |
| FR-LOW-150 | `apply <input> --ops file-or-dash [-o output] [--dry-run] [--if-match-version n] [--non-atomic] [--no-lint]` MUST apply an operations batch and print `ApplyResult`; rejected batches MUST exit with code 1. Without `--output` the input is replaced, which needs `--overwrite`. | P0 | M6 | U |
| FR-LOW-151 | `lint <input> [--rules list] [--min-severity level] [--config file] [--fix -o output] [--sarif]` MUST run `DeckLinter`, optionally apply suggested fixes, and write SARIF through chapter 40 with `--sarif`. Without `--output`, `--fix` replaces the input, which needs `--overwrite`. `--min-severity` is what is reported and what gives exit code 1, info by default. `--config` takes a file of the schema schemas/cli/lint-config. `--sarif` takes a path (FR-ENH-182). | P0 | M6 | U |
| FR-LOW-152 | `diff <before> <after> [--patch] [--visual dir]` MUST print the chapter 40 deck diff as text, JSON or JSON Patch, and visual diffs with `--visual`. | P1 | M6 | U |
| FR-LOW-153 | Enhancement: `merge <inputs> -o output [--section-per-source] [--formatting mode]` and `compress <input> -o output [--dpi n] [--quality n]` MUST expose `PresentationMerger` and `PresentationCompressor`. `merge` also has `--template`, `--scaling`, `--no-notes` and `--no-comments`; `compress` also has `--delete-cropped`, `--png-to-jpeg`, `--no-images`, `--no-fonts` and `--keep-masters`. | P2 | M6 | U |
| FR-LOW-154 | Output paths MUST stay inside the requested output directory, existing files MUST NOT be overwritten without `--overwrite`, and per-slide names MUST follow FR-LOW-024. | P0 | M6 | U |
| FR-LOW-155 | The same inputs and options MUST produce the same output files and standard output on every platform. | P0 | M6 | U |
| FR-LOW-156 | Ctrl+C MUST cancel through the `CancellationToken`, remove partial outputs and exit with code 130. | P0 | M6 | U |
| FR-LOW-157 | Every command MUST call the same library APIs and operations engine as `PowerSharp.Ai` tools and the MCP server, so results match (FR-ARC-090). | P0 | M6 | U |
| FR-LOW-158 | `--options` files MUST be JSON documents validated against the published schemas of the options records they configure. | P1 | M6 | U |
| FR-LOW-159 | Enhancement: the CLI SHOULD also publish NativeAOT single-file binaries for Tier 1 and Tier 2 RIDs. | P2 | M7 | C |

### 4.9 API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-LOW-001 | Convenience entry points MUST be static classes and extension methods in `PowerSharp.Conversion`; model types MUST NOT gain dependencies on it. | P0 | M6 | A |
| IR-LOW-002 | Options and results MUST be sealed records; `SlideSelection`, `SlideOutputContext` and item types MUST be readonly record structs. | P0 | M6 | A |
| IR-LOW-003 | The only public delegate type MUST be `OutputNamer`; other callbacks MUST be `Action<…>` or `Func<…>`. | P1 | M6 | A |
| IR-LOW-004 | Exporter options MUST be the records of their exporter chapters; this chapter MUST NOT define parallel option types. | P0 | M6 | A |

## 5. Serialization mapping

Not applicable: this chapter defines no file-format mapping. Files are written by the readers, writers and exporters of chapters 21–23 and 25–30; JSON outputs of the CLI and of `PresentationText.ToJson` follow the schemas published under chapter 38 §11.

## 6. Behaviour and algorithms

### 6.1 Extensions

| Extensions | `ExportFormat` |
|---|---|
| `.pptx`, `.pptm`, `.ppsx`, `.ppsm`, `.potx`, `.potm` | `Pptx`, `Pptm`, `Ppsx`, `Ppsm`, `Potx`, `Potm` |
| `.xml` | `PptxFlatXml` |
| `.ppt`, `.pps`, `.pot` | `Ppt`, `Pps`, `Pot` |
| `.odp`, `.otp`, `.fodp` | `Odp`, `Otp`, `Fodp` |
| `.pdf` | `Pdf` |
| `.xps`, `.oxps` | `Xps` |
| `.tif`, `.tiff` | `Tiff` (multi-page); `TiffPerSlide` only when requested explicitly |
| `.gif` | `Gif` (animated); `GifPerSlide` only when requested explicitly |
| `.html`, `.htm` | `Html` (`Html5` only when requested explicitly) |
| `.md`, `.markdown` | `Markdown` |
| `.xaml` | `Xaml` (one file for each slide, `{stem}-{n}.xaml`) |
| `.png`, `.jpg`, `.jpeg`, `.bmp`, `.svg`, `.emf` | `Png`, `Jpeg`, `Jpeg`, `Bmp`, `Svg`, `Emf` |
| `.txt` | `Text` |

### 6.2 Conversion pipeline

1. Validate options; resolve the output format; fail early on existing outputs without `Overwrite`.
2. Load the input with `ConvertOptions.Load` (or use the given presentation without modifying it).
3. Apply the slide selection and hidden-slide rule (FR-LOW-023).
4. Document formats: save with `SaveOptions.Slides` set to the selection. Fixed-layout formats: call the exporter with the selection. Per-slide formats: render each selected slide in deck order, name it with the namer, write it to a temporary file next to the target, and move it into place when all slides succeed. Text: `PresentationText` with the selection.
5. Return the result; on any failure delete temporary files and leave existing outputs untouched.

### 6.3 Merging

1. Load sources in order; the base is the first source (`KeepSourceFormatting`, `UseFirstDesign`) or the template (`UseTemplate`), cloned so inputs are not modified.
2. For each further source (and for every source with `UseTemplate`), import the selected slides at the end with the chapter 07 importer and the layout policy of FR-LOW-041; notes and comments follow `IncludeNotes` and `IncludeComments`.
3. When the source slide size differs from the base's, scale the imported slides and any masters and layouts copied with them: s = min (`EnsureFit`) or max (`Maximize`) of the width and height ratios, with chapter 07 §6.4 step 3 and 4 formulas per page.
4. Create sections per FR-LOW-043.
5. Write the result through `Converter` in `OutputFormat`.

### 6.4 Image compression

1. For each raster image blob, collect its uses (picture frames, picture fills, bullets, backgrounds). For a use with effective extent w × h EMU and visible source fraction fx × fy (after cropping), the needed pixels are ceil(w / 914400 × TargetDpi / fx) by ceil(h / 914400 × TargetDpi / fy).
2. The image's target size is the component-wise maximum over its uses, never larger than the source and keeping the source aspect ratio.
3. Skip the image when either source dimension is at most 1.1 times its target, when the blob is smaller than `MinBytes`, or when FR-LOW-065 applies.
4. With `DeleteCroppedAreas` and only cropped uses, crop the source to the union of the visible regions first and rewrite each use's crop rectangle relative to the new source.
5. Resample with chapter 14's high-quality resampler in the source color space, re-encode (PNG as PNG, JPEG at `JpegQuality`, optionally opaque PNG as JPEG), and keep the result only if it is smaller.
6. Replace the blob everywhere it is used; the old blob is released.

### 6.5 Document-order text

1. Shapes are visited in z-order, groups depth-first; shapes without text are skipped; empty placeholders are skipped.
2. A shape's text is its paragraphs joined by LF, each paragraph's runs, fields (by their current text) and breaks concatenated.
3. Tables are row-major: cells separated by TAB, rows by LF; merged-away cells are skipped.
4. SmartArt text follows the node order of chapter 18; chart text (when enabled) is the title, axis titles, series names and category labels in that order; alternative text (when enabled) follows the shape's text as `[alt: …]`.
5. Shapes are separated by LF; the slide text has no trailing LF.

### 6.6 Reading-order text

1. Take each top-level text item (shapes and group children with their effective page bounds, chapter 09).
2. Title and centered-title placeholders come first.
3. Sort the rest by (row band, horizontal position, top, z-order), where row band = floor(top / (0.02 × slide height)) and horizontal position is the left edge, or the negated right edge when the presentation's `rtl` setting is on.
4. Emit each item with section 6.5 rules 2–4.

### 6.7 Output forms

- Plain text: slides separated by a form feed (U+000C); notes, comments, master and layout text follow the slide text under the headings `--- notes ---`, `--- comments ---`, `--- master ---`, `--- layout ---` when not empty.
- Markdown: `## Slide {number}` per slide, then the text as paragraphs, notes as a blockquote, comments as a bullet list.
- JSON: the `SlideText` records in slide order with the schema of chapter 38 §11.

### 6.8 Prefix-stable prompt text

1. The output is a sequence of slide blocks in slide order, each starting with `[slide {number} {ref}]` (ref per chapter 38) and containing only that slide's text, notes and comments; there is no deck-level header that depends on later slides, and deck-level facts (title, slide count) appear only in a trailing block.
2. Blocks contain no timestamps, versions, counts of later items or random values; whitespace and line endings follow FR-LOW-129.
3. Hence editing slide k changes the output from block k onwards only, and appending slides changes only the suffix.
4. Document text is wrapped in the chapter 38 untrusted-content delimiters and escaped as chapter 38 §5.4 requires.

### 6.9 Command-line parsing

- Options follow POSIX guidelines: long options `--name value` or `--name=value`, short aliases (`-o`), and `--` ending option parsing. Unknown options and missing values exit with code 2 and a usage message.
- Precedence: command-line options, then `--options` file values, then defaults.
- Each command maps its options to the library records and prints results with the formatters of the library; no command contains format logic of its own.
- Commands and finding output formats are static tables (AP6); chapter 40 adds the `diff` command and the SARIF output format of `validate` and `lint` as table entries.

### 6.10 Exit codes

| Code | Meaning |
|---|---|
| 0 | Success, no findings at or above the threshold |
| 1 | Completed with findings (validate, lint), or an operations batch was rejected (apply) |
| 2 | Usage error |
| 3 | Input not found, unreadable or corrupt |
| 4 | Password required or wrong |
| 5 | Unsupported format or feature |
| 6 | A resource limit or timeout was exceeded |
| 7 | Output error (target exists without `--overwrite`, write failure) |
| 130 | Cancelled |

An option of a library that is refused is a usage error (2); a name of an output that cannot be used is an output error (7). With several inputs the exit code is the one of the first error, and an error comes before findings.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-LOW-001 | Conversions to visual formats MUST render through the exporters and the shared display-list pipeline (AP4); this chapter MUST NOT draw. | P0 | M6 | A |
| RR-LOW-002 | Per-slide raster outputs MUST be identical to `RenderToImage` with the same `RasterOptions`. | P0 | M6 | V |
| RR-LOW-003 | Compressed images MUST render within SSIM 0.98 of the uncompressed deck at 150 DPI. | P1 | M6 | V |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Name | Severity | When |
|---|---|---|---|
| PS3401 | OptionsIgnored | info | Options for a format other than the target were supplied |
| PS3402 | ImageNotCompressed | info | An image was skipped by the compressor (reason in the message) |
| PS3403 | FontNotSubset | info | An embedded font could not be subset (permissions or format) |
| PS3404 | MergeScaled | info | Imported slides were scaled because slide sizes differ |
| PS3405 | BatchItemFailed | warning | One input of a batch failed; the batch continued |
| PS3406 | TextFastPathUnavailable | info | Options required the model; the fast path was not used |

### 8.2 Limits

| Limit | Default |
|---|---|
| `MaxMergeSources` | 1000 |
| `MaxBatchInputs` | 100000 |
| `MaxPerSlideOutputs` | `MaxSlides` (chapter 05) |

### 8.3 Security

- Output names are sanitized: tokens are expanded and the result is rejected (`ArgumentException`, CLI exit code 7) if it contains a directory separator, `..`, a drive or root, characters invalid on any supported OS, or a reserved device name.
- The CLI never accepts passwords on the command line (FR-LOW-144) and never echoes them; diagnostics redact them.
- Inputs are untrusted: the CLI applies chapter 05 limits (`ResourceLimits.Untrusted`: 512 MiB and 60 seconds for one file), `--max-memory` and `--timeout`, which is the time of the whole command and replaces the 60 seconds, and runs no macros, programs or external links.
- Temporary files are created in the output directory or the configured temporary directory and deleted on failure and cancellation.
- No command performs network access.

## 9. Non-functional requirements

Times are after warm-up on the chapter 35 reference machine.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-LOW-001 | `Converter` overhead over calling the exporter directly MUST be under 5% of total time for a 50-slide PDF conversion. | P1 | M6 | B |
| NFR-LOW-002 | `ConvertBatch` throughput MUST scale to at least 0.8 × the core count for up to 8 cores on a corpus of 200 decks. | P2 | M7 | B |
| NFR-LOW-003 | Fast-path text extraction of a 500-slide PPTX MUST take under 200 ms. | P1 | M6 | B |
| NFR-LOW-004 | Merging 10 decks of 50 slides sharing one design MUST take under 1.5 s excluding file I/O. | P1 | M6 | B |
| NFR-LOW-005 | CLI startup to first output for `inspect` MUST be under 400 ms with JIT and under 100 ms for NativeAOT binaries. | P2 | M7 | B |
| NFR-LOW-006 | Image compression MUST process at least 50 megapixels per second per core. | P2 | M7 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-LOW-001 | Every requirement in sections 4, 7 and 12 MUST be cited by at least one test. | P0 | M6 | U |
| TR-LOW-002 | A conversion matrix test MUST convert a small corpus from every input format to every output format and check each output with its validator (schemas, veraPDF, image decoders). | P0 | M6 | C |
| TR-LOW-003 | Merge tests MUST cover the three formatting modes, slide-size mismatches and sections, and the outputs MUST open in PowerPoint without repair. | P0 | M6 | R, M |
| TR-LOW-004 | Compression tests MUST show size reductions on the image corpus and meet RR-LOW-003. | P1 | M6 | V |
| TR-LOW-005 | Golden tests MUST cover document-order and reading-order extraction, including right-to-left decks, tables, groups, SmartArt and comments, and the fast path MUST match the model path. | P0 | M6 | U |
| TR-LOW-006 | A property-based test MUST check prefix stability: editing slide k of random decks changes `ToPromptText` only from block k. | P1 | M6 | U |
| TR-LOW-007 | CLI integration tests MUST run every command in process, assert exit codes, standard output against golden files and JSON against the schemas. | P0 | M6 | U |
| TR-LOW-008 | CLI security tests MUST cover path traversal in name patterns, overwrite protection, password redaction and cancellation cleanup. | P0 | M6 | U |
| TR-LOW-009 | Benchmarks MUST cover NFR-LOW-001..006 in the nightly suite. | P1 | M6 | B |

Epic exit: TR-LOW-001..009 pass and every type of section 11 is mapped.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Export.SaveFormat` | `ExportFormat` and `ExportFormats` | FR-LOW-001..007 | P0 | SWF is out of scope (chapter 37) |
| `LowCode.Convert` | `Converter` | FR-LOW-020..033 | P0 | Format-specific shortcuts become `Convert` with an output extension or `ExportFormat` |
| `LowCode.Convert+GetOutPathCallback` | `OutputNamer` and `NamePattern` | FR-LOW-024 | P0 | |
| `LowCode.Merger` | `PresentationMerger` | FR-LOW-040..047 | P0 | |
| `LowCode.Compress` | `PresentationCompressor` | FR-LOW-060..069 | P1 | |
| `LowCode.ForEach` | `PresentationTraversal.ForEach…` | FR-LOW-080..083 | P1 | |
| `LowCode.ForEach+ForEachSlideCallback`, `LowCode.ForEach+ForEachMasterSlideCallback`, `LowCode.ForEach+ForEachLayoutSlideCallback` | `Action<Slide, int>`, `Action<SlideMaster, int>`, `Action<SlideLayout, int>` | FR-LOW-083, IR-LOW-003 | P1 | |
| `LowCode.ForEach+ForEachShapeCallback`, `LowCode.ForEach+ForEachParagraphCallback`, `LowCode.ForEach+ForEachPortionCallback` | `Action<ShapeItem>`, `Action<ParagraphItem>`, `Action<RunItem>` | FR-LOW-083, FR-LOW-084 | P1 | |
| `LowCode.Collect` | `PresentationTraversal.Shapes` | FR-LOW-080..082 | P1 | |
| `Util.SlideUtil` | `PresentationQueries`, chapter 09 alignment, `ExportFormats.ToExportFormat` | FR-LOW-100..106, FR-LOW-004 | P1 | |
| `Util.ShapeUtil` | `ShapePathConversions` | FR-LOW-107 | P2 | No `System.Drawing` paths (API12) |
| `PresentationText`, `IPresentationText` | `PresentationText` | FR-LOW-120..131 | P0 | |
| `ISlideText` | `SlideText` | FR-LOW-121 | P0 | |
| `TextExtractionArrangingMode` | `TextArrangement` (`DocumentOrder`, `ReadingOrder`) | FR-LOW-122, FR-LOW-123 | P0 | |

## 12. AI surface

### 12.1 CLI, tools and DeckView

The CLI is the human counterpart of the chapter 39 tools and uses the same engine (FR-LOW-157): `describe` ↔ `describe_presentation`, `describe --template` ↔ `describe_template`, `apply` ↔ `apply_operations`, `lint` ↔ `lint_presentation`, `render --vision` ↔ `render_slide`, `render --contact-sheet` ↔ `render_contact_sheet`, `convert` ↔ `export_presentation`. This chapter adds no DeckView fields; `PresentationText.ToJson` and `ToPromptText` are available to tools that need plain text.

### 12.2 Operations

| Operation | Parameters | Validation and errors |
|---|---|---|
| `compressImages` | The operation of chapter 14 section 12.3 | As there |
| `compressEmbeddedFonts` | The operation of chapter 12 | As there |
| `removeUnusedMedia` | none | Schema only |
| `compressPresentation` | `compressImages?`, which leaves the pictures alone when it is false, `images?` (as `compressImages`), `subsetFonts?`, `removeUnusedMasters?`, `removeUnusedLayouts?`, `removeUnusedMedia?` | As above |

The operations are in the core package and use the appliers of the single operations, because PowerSharp.Conversion refers to PowerSharp.Ai and its operations would not be in `OperationRegistry.Core`. PSA3401 is no longer raised; the code stays reserved.

### 12.3 Lint rules

| Rule | Severity | Checks | Suggested fix |
|---|---|---|---|
| PSL3401 | info | Raster images whose pixel size exceeds twice what their largest use needs at the configured DPI (default 220) and that are at least 256 KB | `compressImages` |
| PSL3402 | info | Embedded fonts not subset while the deck uses fewer than half of their characters | `compressEmbeddedFonts` |
| PSL3403 | info | Estimated deck size above the threshold (default 100 MB) | `compressPresentation` |

### 12.4 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LOW-200 | The operations of section 12.2 MUST have schemas, validators and appliers on the shared engine and report what they changed. | P1 | M6 | U |
| FR-LOW-201 | Lint rules PSL3401 and PSL3403 MUST run in the core package and PSL3402 in PowerSharp.Rendering, because the core package reads no fonts, with configurable thresholds, and their fixes MUST clear or reduce the findings. | P1 | M6 | U |
| FR-LOW-202 | The CLI commands MUST use the chapter 38 and 39 schemas for their JSON inputs and outputs. | P0 | M6 | U |

## 13. Open questions

1. CLI argument parsing: in-house parser (proposed, no new dependency) or `System.CommandLine` (Microsoft) through an ADR. Decides: owner. Tracked as D-086.
2. Default image target resolution and quality (proposed 220 DPI and quality 85). Decides: E34.
3. Whether the CLI may ship ECMA-376 schema files for `validate --schema` (license review of the schema files). Decides: owner. Tracked as D-087.
4. Whether `merge` and `compress` CLI commands ship in 1.0 (proposed: yes, as P2). Decides: owner. Tracked as D-088.
5. Default text arrangement for `inspect --text` and tools: `DocumentOrder` (proposed, matches the file) or `ReadingOrder`. Decides: API review.
6. Links and junctions in directory batch conversion (threat model gap G-19). `convert` with `--recursive` and the batch API do not say how symbolic links, junctions and other reparse points inside the input directory are handled, so a link can lead a batch outside the input root or into a cycle. Proposed: do not follow links that resolve outside the input root, detect cycles, report each skipped link as a diagnostic, and offer an explicit option that follows links inside the root only. Implemented for the CLI: links to folders and links out of the folder are not followed, and a note names them; there is no option that follows them. Decides: E34.
7. Text output forms, found by T34.07.05. FR-LOW-129 removes all trailing whitespace including TAB, so a table row whose last cells are empty loses its trailing tabs once T34.07.04 joins cells with TAB; the default follows FR-LOW-129 literally. The JSON form is a top-level array of SlideText records with no version envelope, and its schema is hand-written at `schemas/agent/presentation-text.schema.json` with a provisional `$id` until the generator of T38.10 replaces it.
8. Fast path and prompt text, found by T34.07.06 and T34.07.07. FR-LOW-127 names reading order, chart text and the master and layout checks as needing the model, but the scanner also cannot produce alt text, SmartArt, table cells or hidden flags, so those options need the model too; with the default options (master, layout, SmartArt and tables on) the fast path never runs. §6.8 fixes only the header, the delimiters and the trailing title and count; the `[notes]`, `[comments]` and `[deck]` tags, the `slides: N` line, the `slide:{id}` ref and the escaping scheme are defaults until UntrustedText of T38.02.08 is shared. PromptTextOptions is not in the spec. The bidi escapes follow §5.4 exactly and leave U+061C, U+200E and U+200F unescaped, unlike DeckViewValue.
9. Fast text path, found by T34.07.06. §8 note 8 says the scanner cannot report hidden flags; it now does, so hidden slides are filtered on the fast path, but it cannot give comment author names, so comments need the model. FR-LOW-127 lists only reading order, chart text and master and layout checks as needing the model; alt text, SmartArt, tables and comments also do. Spec 21 §6.12 should document the scanner's shape ordinal, table flag and paragraph count. With default options the fast path never runs.
10. Queries, found by T34.06.01 to T34.07.02. Section 3.2 names PathGeometry and CustomGeometryPath; the code uses Path and GeometryPath, with an overload for CustomGeometry, and arcs become cubic curves. The chapter does not define TextBodyQuery: table cells and SmartArt are on and empty placeholders off by default. FindTextBodies gives the matching bodies of the layout and master after those of the page.

