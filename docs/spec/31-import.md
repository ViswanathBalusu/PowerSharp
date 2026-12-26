# 31. Import: PDF, HTML, Excel

Status: Draft 0.1 · Area code: IMP · Epic: [E31](../backlog/E31-import.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [05](05-diagnostics-limits-resources.md), [07](07-document-model.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [13](13-tables.md), [14](14-pictures-imaging.md), [16](16-charts-model-data.md), [25](25-raster-backend.md), [32](32-security.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- **PDF import** (`PowerSharp.Import.Pdf`): a read-only PDF parser for PDF 1.0–2.0 files (lexer, objects, cross-reference tables and streams, incremental updates, object streams, repair of damaged files), all common stream filters (including CCITT fax through the TIFF codec of [14](14-pictures-imaging.md), JPEG 2000 and JBIG2 decoders), standard security handler decryption, document structure (page tree, boxes, rotation, destinations, outlines, optional content, metadata, logical structure), content-stream interpretation (graphics state, paths, clipping, color spaces, functions, images, shadings, patterns, form XObjects, transparency), fonts (Type 1, CFF, TrueType, OpenType, Type 3, CID-keyed fonts with encodings, CMaps and ToUnicode), annotations (links to hyperlinks, appearance flattening), and the conversion of pages to slides in three modes: editable shapes and text boxes (with line, paragraph, block, column and reading-order reconstruction and optional table detection), page as picture, and page picture with a text layer.
- **HTML import** (`PowerSharp.Import.Html`): a tolerant tokenizer for a subset of the WHATWG HTML Living Standard, the supported elements and CSS properties, character references, encoding detection, and conversion into paragraphs of an existing text body or into new slides.
- **Excel import** (in the `PowerSharp` core assembly, next to the chart workbook reader of [16](16-charts-model-data.md)): a read-only workbook view over XLSX/XLSM/XLTX/XLTM files (worksheets, cells, values, number formats, styles, merged cells, defined names), import of cell ranges as tables with their formatting, import of charts as PowerSharp charts with an embedded workbook, and CSV/TSV import as tables.
- **External resource resolution** for importers through the caller-supplied `IResourceResolver` of [05](05-diagnostics-limits-resources.md) (base URIs, data URIs, scheme allow-lists, limits).
- **Import reports, provenance tags and the AI surface**: import operations for agents, read-only source views, the `mergeTextBoxes` clean-up operation, import lint rules and the `DeckView` fields import adds.

Out of scope here:

- PDF export: [27](27-pdf-export.md). Rendering of the slides that import creates: [24](24-scene-construction.md), [25](25-raster-backend.md).
- The image codecs reused here (PNG, JPEG, TIFF with CCITT, ICC handling): [14](14-pictures-imaging.md). Font parsing of TrueType, CFF and OpenType programs, font sources and substitution: [12](12-fonts-text-layout.md). The chart model and ChartML reader: [16](16-charts-model-data.md). OOXML decryption of encrypted workbooks: [32](32-security.md).
- PDF features without a presentation equivalent: interactive form behaviour (fields are flattened), JavaScript, multimedia, 3D, rich media, digital signature validation, embedded files, XFA forms, and the public-key security handler (reported, not decrypted).
- Writing or editing PDF, HTML or workbook files. Excel import never modifies its source.
- Markdown-to-deck import, deck-as-code text formats and template data binding: chapter 40.
- Legacy XLS (BIFF8) workbooks: P3, see open question 9.

## 2. Normative references

The newest published edition of each standard is normative (ADR-0008, latest-standards policy). Older PDF versions are read as ISO 32000-2 describes for backward compatibility.

- ISO 32000-2:2020 (PDF 2.0): §7.2 lexical conventions; §7.3 objects; §7.4 filters (§7.4.2 ASCIIHexDecode, §7.4.3 ASCII85Decode, §7.4.4 LZWDecode and FlateDecode with §7.4.4.4 predictors, §7.4.5 RunLengthDecode, §7.4.6 CCITTFaxDecode, §7.4.7 JBIG2Decode, §7.4.8 DCTDecode, §7.4.9 JPXDecode, §7.4.10 Crypt); §7.5 file structure (§7.5.2 header, §7.5.4 cross-reference table, §7.5.5 trailer, §7.5.6 incremental updates, §7.5.7 object streams, §7.5.8 cross-reference streams and hybrid-reference files); §7.6 encryption (§7.6.4 standard security handler, §7.6.5 public-key handlers, §7.6.6 crypt filters); §7.7 document structure (catalog, page tree, inheritance of page attributes); §7.8 content streams and resources; §7.9 common data structures (text strings, dates, rectangles, name and number trees); §7.10 functions (types 0, 2, 3, 4); §8 graphics (§8.4 graphics state, §8.5 path construction, painting and clipping, §8.6 colour spaces, §8.7 patterns and shadings, §8.8 external objects, §8.9 images including §8.9.6 masked images and §8.9.7 inline images, §8.10 form XObjects, §8.11 optional content); §9 text (§9.3 text state, §9.4 text objects and operators, §9.6 simple fonts, §9.7 composite fonts and CMaps, §9.8 font descriptors, §9.9 embedded font programs, §9.10 extraction of text content); §11 transparency; §12.3 document-level navigation (destinations, outlines); §12.5 annotations; §12.6 actions; §14.3 metadata; §14.6 marked content; §14.7 logical structure; §14.8 tagged PDF; §14.9 accessibility support (alternate descriptions, replacement text, language).
- Adobe Type 1 Font Format (Adobe, 1990); Adobe Technical Note #5014 (CMap and CIDFont files), #5015 (Type 1 Font Format Supplement), #5176 (Compact Font Format), #5177 (Type 2 charstrings); Adobe Glyph List Specification (AGL and AGLFN).
- ITU-T T.4 and T.6 (Group 3 and Group 4 fax coding); ITU-T T.81 (JPEG); ISO/IEC 15444-1 / ITU-T T.800 (JPEG 2000 core coding system and JP2 file format); ISO/IEC 14492 / ITU-T T.88 (JBIG2).
- ICC.1:2022 (colour profiles) as used by [14](14-pictures-imaging.md).
- WHATWG HTML Living Standard: §13.2.3 input byte stream and encoding sniffing, §13.2.5 tokenization, §13.2.6 tree construction (subset, section 6.12), §13.5 named character references; WHATWG Encoding Standard; WHATWG URL Standard (preprocessing of URL strings).
- CSS: CSS Style Attributes; CSS Syntax Module Level 3 (declaration parsing and error recovery); CSS Values and Units Level 4; CSS Color Module Level 4; CSS Fonts Module Level 4; CSS Text Module Level 3 (white-space processing, `text-transform`); CSS Text Decoration Module Level 3; CSS Lists and Counters Module Level 3; CSS Writing Modes Level 4 (`direction`).
- RFC 3986 (URI syntax, §5.2 reference resolution); RFC 2397 and the WHATWG Fetch Standard `data:` URL processor; RFC 4180 (CSV).
- ECMA-376-1:2016 Part 1 §18 SpreadsheetML: §18.2 workbook (`sheet`, `definedName`, `workbookPr@date1904`), §18.3 worksheets (`sheetData`, `row`, `c`, `v`, `f`, `is`, `mergeCell`, `col` with the column-width formula in §18.3.1.13, `sheetFormatPr`), §18.4 shared strings (`si`, `r`, `rPr`, `t`), §18.8 styles (`numFmt` and the built-in format table in §18.8.30, `font`, `fill`, `patternFill`, `gradientFill`, `border`, `alignment`, `xf`, `cellXfs`, `color` with `tint`), §18.17.4 dates and the 1900/1904 date systems; §20.5 SpreadsheetML drawing (`xdr:twoCellAnchor`, `xdr:oneCellAnchor`, `xdr:absoluteAnchor`, `xdr:graphicFrame`); §21.2 DrawingML charts as read by [16](16-charts-model-data.md). [MS-XLSX] for Excel extensions (chartex parts, extension lists); [MS-OI29500] for Excel deviations from ECMA-376.
- ECMA-376-1:2016 Part 1 PresentationML and DrawingML elements written by import: §19.3.1.43 `sp`, §19.3.1.37 `pic`, §19.3.1.21 `graphicFrame`, §20.1.9.8 `custGeom`, §20.1.2.2.35 `xfrm`, §21.1.2.1.1 `bodyPr`, §21.1.2.3.7 `pPr`, §21.1.2.3.9 `rPr`, §21.1.3.13 `tbl`, `a:hlinkClick` (§21.1.2.3.5).

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Source | The bytes being imported: a PDF file, an HTML document or fragment, a workbook, a CSV file. Always untrusted. |
| Page content | The importer's internal, backend-neutral record of everything one PDF page paints, in painting order: path marks, image marks, shading marks, text marks, group marks and link marks, each with its clip, opacity, blend mode and optional-content state. Both conversion strategies consume it. |
| Text mark | One text-showing operation after decoding: Unicode text, per-glyph positions and advances in page space, font, size, fill and stroke paints, render mode, rise, and marked-content context (ActualText, language, structure element). |
| Strategy | How a page becomes a slide: `Editable` (shapes and text boxes), `Picture` (one picture of the rendered page), `PictureWithText` (page picture under a transparent, searchable and editable text layer), `Auto` (chosen per page, section 6.8). |
| Text block | A group of lines that become one text box (section 6.5). |
| Provenance tags | Optional slide and shape tags (`p:custDataLst` tags, [07](07-document-model.md)) that record where imported content came from, used by refresh, lint and agents. |
| Import report | Machine-readable summary of an import: per page or per range, the strategy used, counts, substitutions, fallbacks and diagnostic counts. |

### 3.2 Pipelines

```
PDF:   bytes ─► lexer ─► xref/trailer (repair) ─► security handler ─► object store (lazy, cached)
              ─► document (catalog, page tree, structure tree) ─► per page: content interpreter ─► page content
              page content ─┬─► Picture: display list (03) ─► IRasterIslandRenderer ─► PNG/JPEG ─► picture shape
                            └─► Editable: graphics mapper + text reconstruction (+ table detection) ─► shapes
HTML:  bytes/text ─► encoding sniffing ─► tokenizer ─► tree builder (subset) ─► style resolution (UA defaults,
              <style>, style attribute) ─► paragraph builder ─► text body, or slide flow (split, layouts)
Excel: bytes ─► OPC package (06) ─► workbook reader (16) ─► Workbook view (cells, styles, number formats, drawings)
              ─► table mapper ─► table shape;  chart part ─► ChartML reader (16) ─► chart shape + embedded workbook
```

Invariants:

- Import is additive: it creates slides, shapes, paragraphs, tables or charts in the target and never changes existing content except the explicit replace modes (`HtmlInsertMode.Replace`, `RefreshFromWorkbook`).
- Every model mutation goes through the typed model API, so it increments `Presentation.Version`, is recorded by `History` when enabled, and is equivalent to what the import operations do (FR-ARC-090).
- Coordinates: PDF user space (points, origin bottom-left, y up) is mapped to slide EMU space (origin top-left, y down) by one page-to-slide transform per page (section 6.1). All geometry is computed in `double` and rounded to EMU once.
- Output is deterministic (C8): the same source, options and fonts produce the same model and the same saved bytes. Shape IDs, names, relationship order and z-order follow painting order.

### 3.3 Assemblies and layering

| Component | Assembly | References used |
|---|---|---|
| PDF parser, interpreter, fonts, conversion | `PowerSharp.Import.Pdf` | `PowerSharp` (model), `PowerSharp.Graphics` (display list, path geometry, `IRasterIslandRenderer` contract), `PowerSharp.Text` (TrueType/CFF/OpenType parsing, font provider, Unicode), `PowerSharp.Imaging` (JPEG, PNG, TIFF/CCITT codecs, ICC) |
| HTML tokenizer, CSS subset, conversion | `PowerSharp.Import.Html` | `PowerSharp` only; text measurement for slide splitting comes from an optional `ITextFitService` ([01](01-architecture.md) §3.2) |
| Workbook view, number formats, table/chart/CSV import | `PowerSharp` | Chart workbook reader and ChartML reader of [16](16-charts-model-data.md), OPC of [06](06-packaging.md), decryption of [32](32-security.md) |
| Import operations | Each importer assembly exposes an `IOperationModule` ([38](38-ai-agent-interface.md)) registered explicitly by the host | — |

The PDF importer does not reference `PowerSharp.Rendering`. Picture strategies and raster fallbacks use the `IRasterIslandRenderer` passed in options; `PowerSharp.Conversion` supplies the managed renderer from [25](25-raster-backend.md) by default.

### 3.3.1 Import reports (`PowerSharp.Formats`)

`ImportReport` and `ImportedUnitReport` are returned by PDF import, HTML import and the workbook importer. The workbook importer is in the core, which cannot reference `PowerSharp.Import.Pdf`, so both records are declared in the core assembly, namespace `PowerSharp.Formats` (docs/api/namespaces.md C14, S13), and the importer assemblies reference them:

```csharp
namespace PowerSharp.Formats;                 // core assembly

public sealed record ImportReport(
    ImportSourceKind Source, IReadOnlyList<ImportedUnitReport> Units,     // one unit per page, range or chart
    IReadOnlyList<FontSubstitution> FontSubstitutions,
    IReadOnlyDictionary<string, int> DiagnosticCounts)                      // code -> count
{
    public IReadOnlyList<string> OverriddenPermissions { get; init; } = []; // "copy", "print": denied by the source, overridden by the caller (FR-IMP-088)
}

public sealed record ImportedUnitReport(
    string Unit, ElementRef? Created, string? ModeUsed, string? FallbackReason,   // ModeUsed: the lower-case PdfImportMode token ("editable", "picture", "pictureWithText"); a core type cannot name PdfImportMode
    int Shapes, int TextBoxes, int Pictures, int Tables, int UnmappedGlyphs, double? FidelityScore);
```

### 3.4 PDF import API

```csharp
namespace PowerSharp.Import.Pdf;

public static class PdfImporter
{
    public static PdfImportResult ImportPages(Presentation target, Stream pdf, PdfImportOptions? options = null, CancellationToken ct = default);
    public static PdfImportResult ImportPages(Presentation target, string path, PdfImportOptions? options = null, CancellationToken ct = default);
    public static PdfImportResult ImportPages(Presentation target, ReadOnlyMemory<byte> pdf, PdfImportOptions? options = null, CancellationToken ct = default);
    public static ValueTask<PdfImportResult> ImportPagesAsync(Presentation target, Stream pdf, PdfImportOptions? options = null, CancellationToken ct = default);
    public static Presentation CreatePresentation(Stream pdf, PdfImportOptions? options = null, CancellationToken ct = default); // new deck sized to page 1
    public static PdfSourceInfo Inspect(Stream pdf, PdfInspectOptions? options = null, CancellationToken ct = default);
}

public sealed record PdfImportOptions
{
    public PdfImportMode Mode { get; init; } = PdfImportMode.Editable;     // Editable, Picture, PictureWithText, Auto
    public PageSelection Pages { get; init; } = PageSelection.All;           // PageSelection.Parse("1-3,5,9-")
    public int? InsertAt { get; init; }                                      // slide index; null appends
    public SlideLayout? Layout { get; init; }                               // null: the master's blank layout (created if missing)
    public PageFit Fit { get; init; } = PageFit.Contain;                     // Contain, Cover, Stretch, None
    public bool? ResizeSlides { get; init; }                                 // null: true when the target has no slides
    public PdfPageBox PageBox { get; init; } = PdfPageBox.CropBox;           // MediaBox, CropBox, BleedBox, TrimBox, ArtBox
    public PdfTextMode TextMode { get; init; } = PdfTextMode.Editable;       // Editable, Outlines, Hybrid
    public TextGrouping TextGrouping { get; init; } = TextGrouping.Blocks;   // Lines, Paragraphs, Blocks
    public InvisibleTextPolicy InvisibleText { get; init; } = InvisibleTextPolicy.KeepTransparent; // Drop, KeepTransparent, MakeVisible
    public bool UseStructureTree { get; init; } = true;                      // tagged PDF drives grouping and order
    public bool SemanticPlaceholders { get; init; }                          // detected title and body go into placeholders
    public bool DetectTables { get; init; }
    public bool DetectUnruledTables { get; init; }
    public bool DetectBullets { get; init; } = true;
    public bool DetectBackground { get; init; } = true;
    public bool MergePaths { get; init; } = true;
    public bool GroupFormXObjects { get; init; }
    public PdfTextLayer TextLayer { get; init; } = PdfTextLayer.Transparent;    // PictureWithText: Transparent or Visible
    public PdfAnnotationPolicy Annotations { get; init; } = PdfAnnotationPolicy.LinksAndPrintableAppearances;
    public bool NotesToComments { get; init; }
    public bool OutlinesToSections { get; init; }
    public bool ImportDocumentInfo { get; init; } = true;                    // only when the target has no slides
    public bool RecordProvenance { get; init; }
    public PagePictureOptions Picture { get; init; } = new();                // resolution, format, quality, pixel cap
    public int MaxShapesPerSlide { get; init; } = 5_000;                     // above: the page falls back to PictureWithText
    public SecretValue? Password { get; init; }                              // the caller disposes it; its characters are read by the security handler only
    public PdfPermissionPolicy Permissions { get; init; } = PdfPermissionPolicy.Honor;
    public Func<BlobStore, IRasterIslandRenderer>? Rasterizer { get; init; } // called once with the blob store of the target, which holds the images of the pages
    public ITextRecognizer? TextRecognizer { get; init; }                    // optional OCR for image-only pages
    public IImportFidelityProbe? FidelityProbe { get; init; }                // optional per-page SSIM (PowerSharp.Conversion)
    public FontOptions Fonts { get; init; } = FontOptions.Default;           // font provider and substitution ([12])
    public PdfImportLimits Limits { get; init; } = PdfImportLimits.Default;  // section 8
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;
    public IProgress<ProgressInfo>? Progress { get; init; }
}

public sealed record PagePictureOptions(
    int Dpi = 150, PagePictureFormat Format = PagePictureFormat.Png, int JpegQuality = 85,
    long MaxPixels = 16_000_000);

public sealed record PdfImportResult(IReadOnlyList<Slide> Slides, ImportReport Report);   // ImportReport: PowerSharp.Formats, section 3.3.1

// Options whose behavior a later story brings (structure tree, placeholders, unruled tables, form groups, text layer, notes, outlines, recognizer, probe) are added with that story:
// no option is public without effect. `Auto` without a rasterizer is `Editable`.

public interface ITextRecognizer   // implemented by callers or by PowerSharp.Ai ([39])
{
    ValueTask<IReadOnlyList<RecognizedLine>> RecognizeAsync(ReadOnlyMemory<byte> pagePng, SizeF pageSizePoints,
        string? languageHint, CancellationToken ct);
}

public sealed record RecognizedLine(string Text, RectangleF Bounds);   // points from the top left corner of the page

public interface IImportFidelityProbe
{
    double? Measure(Slide slide, ReadOnlyMemory<byte> pagePng, RectangleF area, CancellationToken ct);
}
```

### 3.5 PDF source view

```csharp
public sealed record PdfSourceInfo(
    string PdfVersion, int PageCount, bool Encrypted, PdfEncryptionInfo? Encryption, PdfPermissions Permissions,
    bool Tagged, string? Language, PdfDocumentInfo Info, IReadOnlyList<PdfPageInfo> Pages, IReadOnlyList<PdfFontInfo> Fonts,
    bool Repaired);

public sealed record PdfPageInfo(
    int Number, SizeF SizePoints, int Rotation, bool HasText, bool ImageOnly, int ImageCount,
    int AnnotationCount, int ApproximateOperatorCount);

public sealed record PdfFontInfo(string Name, string Subtype, bool Embedded, bool HasToUnicode, IReadOnlyList<int> Pages);
```

`Inspect` reads the trailer, catalog, page tree and resource dictionaries, and scans content streams only to count operators and detect text; it never decodes images. It is the basis of the `describe_import_source` agent tool ([39](39-ai-services-mcp.md)).

### 3.6 HTML import API

```csharp
namespace PowerSharp.Import.Html;

public static class HtmlImporter
{
    public static HtmlImportResult ImportParagraphs(TextBody target, string html, HtmlImportOptions? options = null);
    public static HtmlImportResult ImportParagraphs(TextBody target, TextReader html, HtmlImportOptions? options = null);
    public static HtmlImportResult ImportParagraphs(TextBody target, Stream html, HtmlImportOptions? options = null); // sniffs encoding
    public static HtmlSlidesImportResult ImportSlides(Presentation target, string html, HtmlSlideImportOptions? options = null);
    public static HtmlSlidesImportResult ImportSlides(Presentation target, TextReader html, HtmlSlideImportOptions? options = null);
    public static HtmlSlidesImportResult ImportSlides(Presentation target, Stream html, HtmlSlideImportOptions? options = null);
}

public sealed record HtmlImportOptions
{
    public HtmlInsertMode Insert { get; init; } = HtmlInsertMode.Append;   // Append, Replace, InsertAt
    public int InsertAtParagraph { get; init; }
    public Uri? BaseUri { get; init; }                                      // overridden by <base href> only when null
    public IResourceResolver? Resources { get; init; }                      // [05]; null: data: URIs only
    public HtmlImagePolicy Images { get; init; } = HtmlImagePolicy.Ignore;  // Ignore, AltText, Pictures (slide import)
    public bool InheritTargetFormatting { get; init; } = true;
    public Length? BaseFontSize { get; init; }                              // null: effective size at the insertion point
    public bool ApplyStyleElements { get; init; } = true;                   // <style> blocks with simple selectors
    public Func<IReadOnlyList<string>, string?>? ChooseFontFamily { get; init; } // host picks an available family
    public IReadOnlyList<string> AllowedUrlSchemes { get; init; } = ["http", "https", "mailto"];
    public string? FallbackEncoding { get; init; }                          // WHATWG label; null: "utf-8"
    public HtmlImportLimits Limits { get; init; } = HtmlImportLimits.Default;
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;
}

public sealed record HtmlSlideImportOptions
{
    public HtmlImportOptions Content { get; init; } = new();
    public int? InsertAt { get; init; }
    public Slide? StartSlide { get; init; }                 // fill this slide's body first, then continue on new slides
    public SlideLayout? Layout { get; init; }               // null: first layout with a title and a body placeholder
    public int SplitAtHeadingLevel { get; init; } = 1;      // h1 starts a slide; 0 = never split on headings
    public HtmlOverflow Overflow { get; init; } = HtmlOverflow.Split; // Split, Shrink, None
    public bool TablesAsShapes { get; init; } = true;
    public ITextFitService? TextFit { get; init; }          // from PowerSharp.Rendering; null: capacity estimate
}

public sealed record HtmlImportResult(IReadOnlyList<Paragraph> Paragraphs, ImportReport Report);
public sealed record HtmlSlidesImportResult(IReadOnlyList<Slide> Slides, ImportReport Report);
```

### 3.7 Workbook view and Excel import API

```csharp
namespace PowerSharp.Spreadsheet.Import;   // core assembly; the namespace is fixed by docs/api/namespaces.md (C6): PowerSharp.Spreadsheets is dropped, the chart workbook of chapter 16 is PowerSharp.Spreadsheet

public sealed class Workbook : IDisposable
{
    // The token counts for the life of the workbook.
    public static Workbook Open(Stream stream, WorkbookOpenOptions? options = null, CancellationToken cancellationToken = default);
    public static Workbook Open(string path, WorkbookOpenOptions? options = null, CancellationToken cancellationToken = default);
    public static Workbook FromCsv(TextReader csv, CsvOptions? options = null, CancellationToken cancellationToken = default);       // one worksheet; also from a Stream
    public IReadOnlyList<WorkbookSheet> Worksheets { get; }
    public IReadOnlyList<DefinedName> DefinedNames { get; }
    public DateSystem DateSystem { get; }                                          // Date1900, Date1904
    public WorkbookSheet? FindWorksheet(string name);                                  // case-insensitive, as Excel
    public WorkbookCell GetCell(string reference);                                 // "B3" (first sheet), "'Q1 Data'!B3"
    public WorkbookRange GetRange(string reference, RangeReadOptions? options = null); // "Sheet1!A1:C5", a defined name
    public WorkbookView Describe();                                                // JSON-friendly summary for agents
}

public sealed class WorkbookSheet
{
    public string Name { get; }
    public int Index { get; }
    public SheetVisibility Visibility { get; }                    // Visible, Hidden, VeryHidden
    public WorksheetKind Kind { get; }                            // Worksheet, ChartSheet
    public CellAddress? UsedRangeStart { get; }
    public CellAddress? UsedRangeEnd { get; }
    public IReadOnlyList<WorkbookChartInfo> Charts { get; }       // in drawing order
    public WorkbookCell GetCell(int row, int column);             // zero-based
    public WorkbookCell GetCell(string a1);
    public Length GetColumnWidth(int column);
    public Length GetRowHeight(int row);
    public bool IsRowHidden(int row);
    public bool IsColumnHidden(int column);
}

public readonly record struct CellAddress(int Row, int Column);    // zero-based; ToString() gives "B3"

public readonly record struct WorkbookCell(
    string Sheet, CellAddress Address, CellValue Value, string? Formula, string FormattedText, int StyleIndex)
{
    public string Name => Address.ToString();
}

public readonly record struct CellValue(CellValueKind Kind, double Number, string? Text, bool Boolean, CellError Error)
{
    public DateTime? AsDateTime(DateSystem system);            // null unless Kind == Number
}

public sealed record WorkbookChartInfo(int Index, string Name, string ChartKind, Rect2D AnchorBounds);

public static class WorkbookImporter
{
    public static WorkbookTableImportResult ImportTable(ShapeCollection shapes, Workbook workbook, string range, WorkbookTableImportOptions? options = null);
    public static WorkbookChartImportResult ImportChart(ShapeCollection shapes, Workbook workbook, WorkbookChartSelector chart, WorkbookChartImportOptions? options = null);
    public static ImportReport Refresh(Shape importedTableOrChart, Workbook workbook, WorkbookRefreshOptions? options = null);
}

public sealed record WorkbookTableImportOptions
{
    public Rect2D? Bounds { get; init; }                     // null: Excel sizes at the slide's top-left content area
    public bool ApplyCellStyles { get; init; } = true;
    public TableStyleReference? TableStyle { get; init; }        // used when ApplyCellStyles is false
    public bool? FirstRowIsHeader { get; init; }           // null: detect (bold or bordered first row)
    public bool IncludeHidden { get; init; }
    public bool ScaleToFitBounds { get; init; } = true;
    public CultureInfo? Culture { get; init; }             // number formatting; null: invariant with en-US names
    public int MaxCells { get; init; } = 10_000;
    public bool RecordProvenance { get; init; }
}

public sealed record WorkbookChartImportOptions
{
    public Rect2D? Bounds { get; init; }                     // null: the chart's anchor size, placed at the top-left
    public EmbeddedWorkbookPolicy? EmbedWorkbook { get; init; } // Full, ReferencedRangesOnly, None; null: see FR-IMP-454
    public ThemeColorPolicy ThemeColors { get; init; } = ThemeColorPolicy.UseDestinationTheme; // or KeepSourceColors
    public bool RefreshCaches { get; init; } = true;
    public bool RecordProvenance { get; init; }
}

public readonly record struct WorkbookChartSelector(string Sheet, string? Name, int? Index);

public sealed record WorkbookOpenOptions
{
    public SecretValue? Password { get; init; }               // encrypted workbooks ([32])
    public bool RecalculateMissing { get; init; } = true;  // formula engine of [16] for cells without cached values
    public WorkbookLimits Limits { get; init; } = WorkbookLimits.Default;
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;
}

public sealed record WorkbookRefreshOptions
{
    public bool ReapplyStyles { get; init; }
    public bool RefreshCaches { get; init; } = true;
    public bool IncludeHidden { get; init; }
    public CultureInfo? Culture { get; init; }
    public int MaxCells { get; init; } = 10_000;           // the same rule as for the import (FR-IMP-448)
    public EmbeddedWorkbookPolicy? EmbedWorkbook { get; init; } // null: see FR-IMP-461
}
```

`Workbook` is read-only and thread-safe for concurrent reads. Its parts are parsed lazily per worksheet; shared strings and styles are parsed once on first use.

## 4. Functional requirements

### 4.1 General

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-001 | The PDF importer MUST live in `PowerSharp.Import.Pdf` and the HTML importer in `PowerSharp.Import.Html` with only the references in section 3.3; the workbook view and Excel import MUST live in the `PowerSharp` core assembly. | P1 | M6 | A |
| FR-IMP-002 | Importers MUST create content only through the typed model API, so that every change increments `Presentation.Version`, is recorded by `History` when enabled, and equals what the matching import operation produces. | P1 | M6 | U |
| FR-IMP-003 | Importers MUST treat every source as untrusted, enforce the limits of section 8, honour the `CancellationToken` between objects, pages, rows and HTML nodes, and report progress per page or per 1,000 rows through `IProgress<ProgressInfo>`. The six methods of `HtmlImporter` have a last parameter `CancellationToken cancellationToken = default`; `HtmlImportOptions.Progress` reports one step per block, and an import of paragraphs reports nothing. | P1 | M6 | U |
| FR-IMP-004 | Recoverable problems MUST be reported as `PS31xx` diagnostics to the sink in options and counted in the import report; only the failures listed in section 8.1 MAY throw. | P1 | M6 | U |
| FR-IMP-005 | Import MUST be deterministic: the same source bytes, options and font set MUST produce the same model, the same import report and byte-identical saved output (C8). | P1 | M6 | R |
| FR-IMP-006 | Every import entry point MUST return an `ImportReport` whose units, counts, substitutions and diagnostic counts match what was created, and the report MUST serialize to JSON with a source-generated contract and a published schema. | P1 | M6 | U |
| FR-IMP-007 | Enhancement: with `RecordProvenance`, created slides and shapes MUST carry provenance tags (`PowerSharp.Import.Kind`, `.Source` as the SHA-256 of the source bytes, `.Page`, `.Range`, `.Chart`, `.ImporterVersion`); without it no provenance tag MAY be written. Charts carry one more tag, `PowerSharp.Import.EmbeddedWorkbook` (`full`, `referencedRanges` or `none`), which tells a refresh what the chart was given; a chart without it is refreshed with `ReferencedRangesOnly`. | P2 | M6 | U |
| FR-IMP-008 | Importers MUST NOT access the network or the file system except through the `IResourceResolver` in options, and MUST NOT execute scripts, actions or macros found in sources. | P1 | M6 | U |
| FR-IMP-009 | Import entry points MUST accept `Stream`, `ReadOnlyMemory<byte>` and path inputs (API7); a stream MUST be read to its end before parsing, checking the file-size limit before each block is kept. (A PDF file goes into memory, as its objects are found by position; it is not put into the blob store, which would keep it as long as the presentation lives.) | P1 | M6 | U |

### 4.2 PDF lexical conventions and objects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-020 | The lexer MUST implement ISO 32000-2 §7.2: the six white-space characters, the ten delimiters, comments to end of line, and EOL as CR, LF or CR LF. | P1 | M6 | U |
| FR-IMP-021 | Numbers MUST parse integers to `long` and reals to `double` with the invariant culture, and the lexer MUST tolerate a leading `+`, a leading or trailing `.`, repeated signs (`--5` read as `-5`) and exponents, reporting `PS3104` for non-conforming forms. | P1 | M6 | U |
| FR-IMP-022 | Literal strings MUST support balanced nested parentheses, the escapes `\n \r \t \b \f \( \) \\`, one- to three-digit octal escapes, escaped line continuations, and the normalization of unescaped CR LF and CR to LF (§7.3.4.2). | P1 | M6 | U |
| FR-IMP-023 | Hexadecimal strings MUST ignore white space and treat an odd final digit as followed by `0` (§7.3.4.3). | P1 | M6 | U |
| FR-IMP-024 | Names MUST decode `#xx` escapes, MUST be compared byte-wise, and MUST be interned per document. | P1 | M6 | U |
| FR-IMP-025 | The object model MUST represent null, boolean, integer, real, string (bytes plus a hex flag), name, array, dictionary, stream and indirect-reference values as immutable internal types, and dictionary lookups MUST use the last occurrence of a duplicate key. | P1 | M6 | U |
| FR-IMP-026 | Text strings (§7.9.2.2) MUST be decoded as UTF-16BE with BOM, UTF-8 with BOM (PDF 2.0) or PDFDocEncoding otherwise, and language escape sequences inside UTF-16 strings MUST be removed and exposed as a language tag. | P1 | M6 | U |
| FR-IMP-027 | Dates (§7.9.4) MUST parse `D:YYYYMMDDHHmmSSOHH'mm` with every optional part and tolerate missing apostrophes; unparseable dates MUST become null with `PS3104`. | P2 | M6 | U |
| FR-IMP-028 | Indirect objects MUST be parsed lazily on first reference and kept in a bounded cache, and references to free, missing or out-of-range objects MUST resolve to null with `PS3103`. | P1 | M6 | U |
| FR-IMP-029 | Reference resolution MUST detect chains that return to an object already being resolved and resolve them to null with `PS3103`. | P1 | M6 | U |
| FR-IMP-030 | Streams MUST locate their data after the `stream` keyword followed by CR LF or LF (a lone CR tolerated), read `/Length` even when it is an indirect reference, and verify that `endstream` follows; on mismatch the length MUST be corrected by searching for `endstream` with `PS3102`. | P1 | M6 | U |
| FR-IMP-031 | Stream data MUST stay in the source as zero-copy ranges over the blob store until decoded, and decoding MUST stream through the filter chain without materializing intermediate stages when the filters allow it. | P1 | M6 | B |
| FR-IMP-032 | The file header (`%PDF-x.y`, §7.5.2) MUST be found within the first 1,024 bytes and the catalog `/Version` entry MUST override it when later; files without a header MUST still be parsed when the trailer can be found or rebuilt (`PS3101`). | P1 | M6 | U |

### 4.3 PDF file structure and repair

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-040 | The reader MUST locate the last `startxref` within the final 1,024 bytes, searching further back up to `Limits.MaxTrailerScanBytes` when it is absent, and read the cross-reference section it points to. | P1 | M6 | U |
| FR-IMP-041 | Cross-reference tables (§7.5.4) MUST support multiple subsections, 20-byte entries with either EOL form, tolerate 19- and 21-byte entries and the free-entry list, and ignore an object 0 entry that is not free. | P1 | M6 | U |
| FR-IMP-042 | Trailer dictionaries (§7.5.5) MUST supply `/Root`, `/Info`, `/Encrypt`, `/ID`, `/Size` and `/Prev`, and the `/Prev` chain MUST be followed for incremental updates (§7.5.6) with later sections overriding earlier ones and loop detection on offsets. | P1 | M6 | U |
| FR-IMP-043 | Cross-reference streams (§7.5.8) MUST be decoded with `/W`, `/Index` (default `[0 Size]`), `/Size` and `/Prev`, supporting entry types 0, 1 and 2, field widths of 0 to 8 bytes, and type 1 as the default when the first width is 0. | P1 | M6 | U |
| FR-IMP-044 | Hybrid-reference files MUST honour the trailer's `/XRefStm` entry, with entries from the stream taking precedence over the table section they accompany. | P1 | M6 | U |
| FR-IMP-045 | Object streams (§7.5.7) MUST parse `/N` and `/First` with the header pairs, follow `/Extends` chains with loop detection, reject stream objects stored inside object streams, and cache decoded object streams within the memory limit. | P1 | M6 | U |
| FR-IMP-046 | When the object found at a cross-reference offset has a different number or generation than the entry, the reader MUST repair that lookup (FR-IMP-050) rather than use the wrong object. | P1 | M6 | U |
| FR-IMP-047 | Linearized files MUST be read as ordinary files and hint streams MUST be ignored. | P2 | M6 | U |
| FR-IMP-050 | When cross-reference information is missing, unreadable or inconsistent, the reader MUST rebuild it by scanning the file for `N G obj` headers (keeping the last occurrence of each object), object streams and trailer dictionaries, and MUST report `PS3101` once. | P1 | M6 | U |
| FR-IMP-051 | Repair MUST reconstruct a missing trailer by locating the catalog (`/Type /Catalog` with `/Pages`) and the newest `/Info` and `/Encrypt` dictionaries found by the scan. | P1 | M6 | U |
| FR-IMP-052 | Missing `endobj` keywords MUST be tolerated by ending the object at the next `N G obj` header or `xref`, `trailer` or `startxref` keyword. | P1 | M6 | U |
| FR-IMP-053 | Repair MUST be bounded by `Limits.MaxRepairScanBytes` and MUST run at most once per document. | P1 | M6 | U |
| FR-IMP-054 | `PdfSourceInfo.Repaired` and the import report MUST state when repair happened. | P2 | M6 | U |

### 4.4 PDF filters

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-060 | Filter chains (`/Filter` name or array with matching `/DecodeParms`) MUST be applied in order, including the abbreviated names of inline images (`AHx`, `A85`, `LZW`, `Fl`, `RL`, `CCF`, `DCT`). | P1 | M6 | U |
| FR-IMP-061 | `FlateDecode` MUST use `System.IO.Compression.DeflateStream` after reading the zlib header itself, retry as raw deflate when the zlib header is missing or wrong, ignore a bad Adler-32 checksum, and keep the bytes decoded before a corruption with `PS3106`. | P1 | M6 | U |
| FR-IMP-062 | `LZWDecode` MUST implement code widths from 9 to 12 bits, the clear-table and end-of-data codes, and `/EarlyChange` 0 and 1 (default 1). | P1 | M6 | U |
| FR-IMP-063 | PNG predictors 10–15 (per-row type byte) and TIFF predictor 2 MUST be applied after Flate and LZW with `/Colors`, `/BitsPerComponent` (1, 2, 4, 8, 16) and `/Columns`. | P1 | M6 | U |
| FR-IMP-064 | `ASCIIHexDecode` and `ASCII85Decode` MUST ignore white space, honour their end markers (`>` and `~>`), expand `z` in ASCII85, and decode a final partial group. | P1 | M6 | U |
| FR-IMP-065 | `RunLengthDecode` MUST implement literal runs (length byte 0–127), repeat runs (129–255) and the end marker 128. | P1 | M6 | U |
| FR-IMP-066 | `CCITTFaxDecode` MUST map `/K` (negative: Group 4; zero: Group 3 one-dimensional; positive: Group 3 two-dimensional), `/Columns`, `/Rows`, `/EncodedByteAlign`, `/EndOfLine`, `/EndOfBlock`, `/BlackIs1` and `/DamagedRowsBeforeError` to the CCITT decoder of the TIFF codec in [14](14-pictures-imaging.md). | P1 | M6 | U |
| FR-IMP-067 | `DCTDecode` data MUST be decoded with the JPEG codec of [14](14-pictures-imaging.md), honouring `/ColorTransform` and the Adobe APP14 marker, and MUST be passed through unchanged when FR-IMP-166 allows. | P1 | M6 | U |
| FR-IMP-068 | `JPXDecode` MUST be decoded by the importer's JPEG 2000 decoder (section 6.4), including `/SMaskInData`; when decoding fails a placeholder picture MUST be inserted with `PS3113`. | P2 | M6 | U |
| FR-IMP-069 | `JBIG2Decode` MUST be decoded by the importer's JBIG2 decoder (section 6.4) with `/JBIG2Globals`; when decoding fails a placeholder picture MUST be inserted with `PS3113`. | P2 | M6 | U |
| FR-IMP-070 | The `Crypt` filter MUST select the crypt filter named in `/DecodeParms /Name`, defaulting to `Identity`. | P1 | M6 | U |
| FR-IMP-071 | An unknown filter MUST make its stream unavailable with `PS3105` naming the filter, without failing the page. | P1 | M6 | U |
| FR-IMP-072 | Streams with external file specifications (`/F`, `/FFilter`, `/FDecodeParms`) MUST be fetched only through the `IResourceResolver`; without a resolver they MUST be treated as empty with `PS3105`. | P3 | M6 | U |
| FR-IMP-073 | Every decoder MUST enforce the per-stream decoded-size limit and the decompression-ratio limit of section 8 while producing output, before growing its buffers. | P1 | M6 | F |

### 4.5 PDF standard security handler

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-080 | The standard security handler (§7.6.4) MUST support revisions 2, 3 and 4 (RC4 with 40- to 128-bit keys, and AESV2 AES-128-CBC) and revision 6 (AES-256 with the iterated SHA-256/384/512 hash of Algorithm 2.B). The deprecated revision 5 is refused with `PS3117` until its original definition is available (open question 31). | P1 | M6 | U |
| FR-IMP-081 | Authentication MUST try the empty user password first, then `Password` as the user password and as the owner password; for revision 6 the password MUST be prepared with SASLprep (RFC 4013, using the normalization of [12](12-fonts-text-layout.md)) and truncated to 127 UTF-8 bytes. | P1 | M6 | U |
| FR-IMP-082 | Strings and streams MUST be decrypted with per-object keys (RC4 and AESV2: Algorithm 1 with object number and generation, plus the `sAlT` suffix for AES; AESV3: the file key), skipping the encryption dictionary, the trailer `/ID`, cross-reference streams, signature `/Contents`, and metadata streams when `/EncryptMetadata` is false. | P1 | M6 | U |
| FR-IMP-083 | Crypt filters (§7.6.6) MUST honour `/CF`, `/StmF`, `/StrF`, `/EFF`, the methods `None`, `V2`, `AESV2` and `AESV3`, and the `Identity` filter. | P1 | M6 | U |
| FR-IMP-084 | AES decryption MUST take the IV from the first 16 bytes and remove PKCS #7 padding, and MUST keep data with invalid padding while reporting `PS3106`. | P1 | M6 | U |
| FR-IMP-085 | A missing or wrong password MUST raise `EncryptedDocumentException` or `InvalidPasswordException` ([01](01-architecture.md) §10) before any slide is created. | P1 | M6 | U |
| FR-IMP-086 | Public-key and unknown security handlers MUST raise `FeatureNotSupportedException` with `PS3117`. | P1 | M6 | U |
| FR-IMP-087 | With `PdfPermissionPolicy.Honor` and a document opened with the user password, the `Editable`, `PictureWithText` and `Auto` modes MUST require permission bit 5 (copy or extract content) and the `Picture` mode MUST require bit 3 (print); a denied import MUST raise `PowerSharpException` with `PS3118` before the target changes. | P1 | M6 | U |
| FR-IMP-088 | With `PdfPermissionPolicy.Ignore` the caller asserts its rights, and the import report MUST record which permissions were overridden. | P1 | M6 | U |
| FR-IMP-089 | Passwords and derived keys MUST NOT appear in diagnostics, exceptions, reports or telemetry, and key buffers MUST be cleared with `CryptographicOperations.ZeroMemory` after use. | P1 | M6 | U |

### 4.6 PDF document structure

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-100 | The page tree (§7.7.3) MUST be walked depth-first with cycle detection, a node-count limit and inheritance of `/Resources`, `/MediaBox`, `/CropBox` and `/Rotate`, and `/Count` MUST NOT be trusted for allocation. | P1 | M6 | U |
| FR-IMP-101 | Page boxes MUST be normalized (corners in any order), intersected with the media box, and the box selected by `PageBox` MUST fall back to the crop box and then the media box when absent or empty; a missing media box MUST default to US Letter with `PS3104`. | P1 | M6 | U |
| FR-IMP-102 | `/Rotate` MUST be normalized modulo 360 to 0, 90, 180 or 270 degrees and applied in the page-to-slide transform; other values MUST be rounded to the nearest multiple of 90 with `PS3104`. | P1 | M6 | U |
| FR-IMP-103 | `/UserUnit` MUST scale the page size and its content. | P2 | M6 | U |
| FR-IMP-104 | Page `/Contents` given as one stream or an array of streams MUST be concatenated with a separating space, and a page without content MUST produce an empty slide. | P1 | M6 | U |
| FR-IMP-105 | Named destinations MUST resolve through the catalog `/Dests` dictionary and the `/Names /Dests` name tree (§7.9.6), and explicit destinations MUST map to page objects. | P1 | M6 | U |
| FR-IMP-106 | Optional content (§8.11) MUST be evaluated with the default configuration `/OCProperties /D` (`/BaseState`, `/ON`, `/OFF`, View usage) and membership dictionaries with `/P` policies and `/VE` expressions; hidden content MUST be skipped and counted with `PS3116`. | P2 | M6 | U |
| FR-IMP-107 | Document information (`/Info`) and XMP metadata (§14.3: `dc:title`, `dc:creator`, `dc:description`, `pdf:Keywords`, `xmp:CreateDate`, `xmp:ModifyDate`) MUST be read with XMP taking precedence, and with `ImportDocumentInfo` and an empty target they MUST become the core document properties of [07](07-document-model.md). | P2 | M6 | U |
| FR-IMP-108 | Enhancement: the catalog `/Lang` and structure-element and marked-content `/Lang` entries MUST become BCP 47 language tags on imported runs, the nearest scope winning. | P2 | M6 | U |
| FR-IMP-109 | Enhancement: with `UseStructureTree`, a catalog with `/MarkInfo /Marked true` and a `/StructTreeRoot` MUST have its structure tree (§14.7) read with `/RoleMap`, PDF 2.0 namespaces and the standard structure types, and marked-content IDs MUST be linked to text and image marks through `/ParentTree` for use in section 6.7. | P2 | M6 | U |
| FR-IMP-110 | Enhancement: with `OutlinesToSections`, top-level outline items (§12.3.3) whose destinations point into the imported pages MUST become presentation sections named by the item title, starting at the slide of the destination page. | P3 | M6 | U |
| FR-IMP-111 | `Inspect` MUST report the PDF version, page count, encryption method, permissions, tagged flag, language, document information, per-page size and rotation, text presence, image-only flag, image and annotation counts, and fonts with embedding and ToUnicode presence, without decoding image data. | P1 | M6 | U |

### 4.7 PDF content streams and graphics state

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-120 | The content parser MUST tokenize operands and operators (§7.8.2), treat unknown operators as no-ops with `PS3107` (silently between `BX` and `EX`), and skip an operator whose operands have the wrong count or types. | P1 | M6 | U |
| FR-IMP-121 | The graphics state MUST track CTM, clip, stroke and fill color spaces and colors, text state, line width, cap, join, miter limit, dash pattern, rendering intent, stroke adjustment, blend mode, soft mask, stroke and fill alpha, alpha source, overprint and flatness, with `q`/`Q` save and restore (§8.4). | P1 | M6 | U |
| FR-IMP-122 | Unbalanced `Q` operators MUST be ignored, `q` operators still open at the end of a content stream MUST be closed, and nesting deeper than `Limits.MaxGraphicsStateDepth` MUST stop the page with `PS3119`. | P1 | M6 | U |
| FR-IMP-123 | `cm` MUST pre-multiply the CTM, and a non-invertible CTM MUST make painting invisible until the state is restored. | P1 | M6 | U |
| FR-IMP-124 | `gs` MUST apply the ExtGState entries `LW`, `LC`, `LJ`, `ML`, `D`, `RI`, `FL`, `SA`, `BM`, `SMask`, `CA`, `ca`, `AIS`, `OP`, `op`, `OPM` and `Font`, and MUST ignore transfer functions, halftones, black generation, undercolor removal and black-point compensation. | P1 | M6 | U |
| FR-IMP-125 | Path construction MUST implement `m`, `l`, `c`, `v`, `y`, `h` and `re` (§8.5.2), `re` producing a closed rectangle subpath. | P1 | M6 | U |
| FR-IMP-126 | Path painting MUST implement `S`, `s`, `f`, `F`, `f*`, `B`, `B*`, `b`, `b*` and `n` (§8.5.3) with the nonzero and even-odd rules, emitting one path mark per painting operator and none for an empty path. | P1 | M6 | U |
| FR-IMP-127 | Clipping (`W`, `W*`, §8.5.4) MUST intersect the clip with the current path at the next painting operator, and marks MUST carry their clip as a chain of paths in page space. | P1 | M6 | U |
| FR-IMP-128 | Line width 0 MUST be read as a hairline, and dash arrays whose entries are all zero or contain a negative value MUST be treated as solid with `PS3104`. | P1 | M6 | U |
| FR-IMP-129 | Marked content (`BMC`, `BDC`, `EMC`, `MP`, `DP`, §14.6) MUST be tracked with its properties, recognizing `/OC`, `/Artifact`, `/ActualText`, `/Alt`, `/E`, `/Lang` and `/MCID`, and an unbalanced `EMC` MUST be ignored. | P1 | M6 | U |
| FR-IMP-130 | `Do` on an image XObject MUST emit an image mark and on a form XObject MUST interpret the form (FR-IMP-245), and `sh` MUST emit a shading mark clipped to the current clip and the shading's `/BBox`. | P1 | M6 | U |
| FR-IMP-131 | A missing or wrongly typed resource MUST skip the operator that needs it with `PS3107` naming the resource. | P1 | M6 | U |

### 4.8 PDF color spaces and functions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-140 | `DeviceGray`, `DeviceRGB` and `DeviceCMYK` MUST convert to sRGB; CMYK MUST use the ICC profile of the document's output intent when present and the built-in approximation of section 6.3 otherwise. | P1 | M6 | U |
| FR-IMP-141 | `CalGray`, `CalRGB` and `Lab` (§8.6.5) MUST convert through CIE XYZ with their white point, black point, gamma and matrix to sRGB (D65) with Bradford adaptation. | P2 | M6 | U |
| FR-IMP-142 | `ICCBased` spaces MUST convert through the ICC support of [14](14-pictures-imaging.md) and fall back to `/Alternate`, then to the device space implied by `/N`, when the profile is unusable. | P1 | M6 | U |
| FR-IMP-143 | `Indexed` spaces MUST support lookup tables given as strings or streams with `hival` up to 255, clamping out-of-range indices. | P1 | M6 | U |
| FR-IMP-144 | `Separation` and `DeviceN` (including `NChannel` attributes) MUST convert through their alternate space and tint transform; the `All` colorant MUST map to gray and `None` MUST paint nothing. | P1 | M6 | U |
| FR-IMP-145 | `Pattern` spaces MUST support colored and uncolored tiling patterns and shading patterns (FR-IMP-240). | P1 | M6 | U |
| FR-IMP-146 | The color operators `CS`, `cs`, `SC`, `SCN`, `sc`, `scn`, `G`, `g`, `RG`, `rg`, `K` and `k` MUST set the space and its initial color as §8.6.8 defines, clamping out-of-range operands. | P1 | M6 | U |
| FR-IMP-147 | Functions of type 0 (sampled, 1–32 bits per sample, `/Encode`, `/Decode`, `/Size`, linear interpolation), type 2 (exponential), type 3 (stitching) and type 4 (PostScript calculator) MUST be evaluated as §7.10 defines, with `/Domain` and `/Range` clipping. | P1 | M6 | U |
| FR-IMP-148 | The type 4 calculator MUST implement every operator of §7.10.5, a 100-entry stack and an operation budget per evaluation; a violation MUST make the function return its range minimum with `PS3104`. | P1 | M6 | F |
| FR-IMP-149 | Tint transforms evaluated for image pixels MUST be cached per input value (at least 4,096 entries per function) so conversion does not re-evaluate them per pixel. | P2 | M6 | B |
| FR-IMP-150 | Default color spaces (§8.6.5.6): when the resources of the content define `DefaultGray`, `DefaultRGB` or `DefaultCMYK` with a space of the same number of components, colors, images and shadings in the matching device space MUST be read in that space; an entry that cannot be used MUST be ignored with `PS3104`. | P1 | M6 | U |

### 4.9 PDF images

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-160 | Image XObjects and inline images (`BI`/`ID`/`EI`, §8.9.7) MUST be decoded for `/BitsPerComponent` 1, 2, 4, 8 and 16 in every color space of section 4.8, honouring `/Decode` arrays. | P1 | M6 | U |
| FR-IMP-161 | Inline image data MUST end at an `EI` preceded by white space and followed by white space or a delimiter and a plausible operator, and the parser MUST use the computed data length when the filters determine it. | P1 | M6 | U |
| FR-IMP-162 | Stencil masks (`/ImageMask true`) MUST paint the current fill color or pattern through the mask, `/Decode [1 0]` inverting it. | P1 | M6 | U |
| FR-IMP-163 | Explicit masks (`/Mask` stream), color-key masks (`/Mask` array) and soft masks (`/SMask`, with `/Matte` un-premultiplication) MUST become the picture's alpha channel, resampled to the image size when their dimensions differ. | P1 | M6 | U |
| FR-IMP-164 | The image transform (the CTM mapping the unit square) MUST become the picture's bounds, rotation and flips, and a sheared image MUST become a picture of its bounding box with the image resampled into it (`PS3120`). | P1 | M6 | U |
| FR-IMP-165 | Image pixels MUST be converted to 8-bit sRGB, with alpha when masked, and stored as PNG in the blob store, except under FR-IMP-166. | P1 | M6 | U |
| FR-IMP-166 | A `DCTDecode` image in DeviceGray, DeviceRGB or an equivalent ICCBased space, with no `/Decode` inversion, no mask and no other filter, MUST be stored as its original JPEG bytes. | P1 | M6 | U |
| FR-IMP-167 | Identical decoded images MUST be stored once in the blob store and shared by every picture that uses them. | P1 | M6 | U |
| FR-IMP-168 | `/Interpolate`, `/Alternates` and `/OPI` MUST be ignored, and an image larger than `Limits.MaxImagePixels` MUST be downsampled while decoding (box filter) to fit, with `PS3119`. | P1 | M6 | U |
| FR-IMP-169 | An image that cannot be decoded MUST become a neutral gray placeholder picture with the same bounds, the alt text "Image could not be imported" and `PS3113`. | P1 | M6 | U |

### 4.10 PDF fonts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-180 | Font dictionaries of subtype `Type1`, `MMType1`, `TrueType`, `Type3` and `Type0` with `CIDFontType0` or `CIDFontType2` descendants MUST be supported (§9.6, §9.7); other subtypes MUST be read as `Type1` with a substitute font and `PS3108`. | P1 | M6 | U |
| FR-IMP-181 | Font names MUST be normalized by removing the six-letter subset tag (`ABCDEF+`) and splitting style suffixes after `,` or `-` (`Arial,Bold`, `TimesNewRomanPS-BoldItalicMT`) into family, weight and slant for matching. | P1 | M6 | U |
| FR-IMP-182 | Unembedded standard 14 fonts (§9.6.2.2) MUST map to metric-compatible substitutes through the font provider of [12](12-fonts-text-layout.md): Times to a Times-metric serif, Helvetica to a Helvetica-metric sans, Courier to a Courier-metric monospace, Symbol through the Symbol encoding to Unicode, and ZapfDingbats to the Unicode Dingbats block. | P1 | M6 | U |
| FR-IMP-183 | Glyph widths MUST come from `/Widths` with `/FirstChar`, `/LastChar` and the descriptor's `/MissingWidth`, then from the embedded program when `/Widths` is absent, then from substitute metrics for unembedded standard 14 fonts. | P1 | M6 | U |
| FR-IMP-184 | Simple-font encodings MUST support the base encodings `StandardEncoding`, `MacRomanEncoding`, `WinAnsiEncoding` and `MacExpertEncoding` (Annex D), `/Differences` arrays, and the program's built-in encoding for symbolic fonts (§9.6.5). | P1 | M6 | U |
| FR-IMP-185 | Glyph names MUST map to Unicode through the Adobe Glyph List, `uniXXXX` sequences, `uXXXX` to `uXXXXXX` names and `_`-separated ligature names, after removing suffixes that follow a `.`. | P1 | M6 | U |
| FR-IMP-186 | Simple TrueType fonts MUST map codes to glyphs as §9.6.5.4 describes: nonsymbolic fonts through the (3,1) subtable via glyph names or the (1,0) subtable; symbolic fonts through the (3,0) subtable at code plus 0xF000 or the (1,0) subtable; otherwise code equals glyph index. | P1 | M6 | U |
| FR-IMP-187 | Type 1 programs (`/FontFile`) MUST be parsed in PFB or raw form with `/Length1`, `/Length2` and `/Length3`, eexec decryption (r = 55665), charstring decryption (r = 4330, `lenIV` default 4), `/Subrs`, `/CharStrings`, `/Encoding` and `/FontMatrix`. | P1 | M6 | U |
| FR-IMP-188 | Type 1 charstrings MUST be interpreted for outlines, including `hsbw`, `sbw`, the move, line and curve operators, `closepath`, `callsubr`, `return`, `endchar`, `seac` composites through StandardEncoding, `div`, and `callothersubr`/`pop` for OtherSubrs 0–3 (flex and hint replacement), 12 and 13 (counter control, ignored) and 14–18 (the default instance of a multiple master font); hint operators MUST be ignored. | P1 | M6 | U |
| FR-IMP-189 | CFF programs (`/FontFile3` subtypes `Type1C` and `CIDFontType0C`) and OpenType programs (`/FontFile3 /Subtype /OpenType`) MUST be parsed with the CFF and OpenType parsers of [12](12-fonts-text-layout.md), including CID-keyed CFF with `FDSelect` and `FDArray`. | P1 | M6 | U |
| FR-IMP-190 | TrueType programs (`/FontFile2`) MUST be parsed with the TrueType parser of [12](12-fonts-text-layout.md) while tolerating the absence of `cmap`, `name`, `OS/2`, `post` and `hhea` tables, which subset programs often omit. | P1 | M6 | U |
| FR-IMP-191 | Type 3 glyph procedures (`/CharProcs`) MUST be interpreted as content streams under `/FontMatrix` and the text matrix, honouring `d0` (colored) and `d1` (uncolored, current fill), with resources from the font or the page and a recursion limit (`PS3119`). | P1 | M6 | U |
| FR-IMP-192 | `Type0` fonts MUST decode codes of one to four bytes through the codespace ranges of their `/Encoding` CMap (predefined name or embedded stream) into CIDs of their single descendant CIDFont. | P1 | M6 | U |
| FR-IMP-193 | CMap streams MUST support `begincodespacerange`, `begincidchar`, `begincidrange`, `beginnotdefchar`, `beginnotdefrange`, `beginbfchar`, `beginbfrange` (string and array destinations, incrementing the last byte), `usecmap` with loop detection, and `/WMode`. | P1 | M6 | U |
| FR-IMP-194 | The predefined CMaps `Identity-H` and `Identity-V` MUST be built in; other predefined CMaps (for example `UniGB-UCS2-H`, `90ms-RKSJ-H`, `UniJIS-UTF16-H`, `KSC-EUC-H`) MUST be supported when the bundled CMap resources are available (open question 2), otherwise with `PS3109` and the outline fallback. | P2 | M6 | U |
| FR-IMP-195 | CIDFont metrics MUST honour `/W` in both array forms, `/DW` (default 1000), and the vertical metrics `/W2` and `/DW2` (default `[880 -1000]`). | P1 | M6 | U |
| FR-IMP-196 | `CIDFontType2` fonts MUST map CIDs to glyphs through the `/CIDToGIDMap` stream or `Identity`. | P1 | M6 | U |
| FR-IMP-197 | ToUnicode CMaps (§9.10.3) MUST take precedence over every other Unicode source, including mappings to multi-code-point strings, except entries that map to U+0000, U+FFFD or unpaired surrogates, which fall through to FR-IMP-198. | P1 | M6 | U |
| FR-IMP-198 | Codes without a usable ToUnicode entry MUST map, in order, through the simple-font encoding and glyph names, the UCS2 CMap of the CIDFont's Adobe character collection (bundled resources), and the embedded program's `cmap` or `post` names; remaining codes MUST become U+FFFD, counted per page with `PS3109`. | P1 | M6 | U |
| FR-IMP-199 | Every PDF font MUST provide an `IFontFaceRef` ([03](03-display-list.md) §4.7) with outlines by glyph ID, advance widths, ascent and descent (descriptor or program), so that picture modes render through the display list; Type 3 glyphs MUST be emitted as sub-lists. | P1 | M6 | U |
| FR-IMP-200 | Descriptor flags (FixedPitch, Serif, Symbolic, Script, Nonsymbolic, Italic, AllCap, SmallCap, ForceBold), `/FontWeight`, `/ItalicAngle` and the name style MUST determine run bold (weight 600 or more, ForceBold, or a bold style name), italic and caps. | P1 | M6 | U |
| FR-IMP-201 | Editable text MUST use, through the font provider of [12](12-fonts-text-layout.md), an available font with the same normalized family, else a fallback chosen by classification (serif, sans, monospace, script, symbol) from the descriptor flags and OS/2 PANOSE data, and each substitution MUST be listed in `ImportReport.FontSubstitutions` with one `PS3108` per font. | P1 | M6 | U |
| FR-IMP-202 | Enhancement: `PdfTextMode.Hybrid` MUST keep a font's runs editable when the substitute's advance widths match the PDF widths of the glyphs used within 3% mean absolute deviation, and MUST convert that font's runs to outlines otherwise. A font without outlines in the file and on the machine stays editable, so that its text is not lost. | P2 | M6 | U |
| FR-IMP-203 | Enhancement: the importer MAY rebuild embedded TrueType and CFF subsets into installable fonts and embed them in the presentation ([12](12-fonts-text-layout.md) embedding formats) when their OS/2 `fsType` permits embedding, so that unavailable fonts render with their original glyphs. | P3 | M6 | U |

### 4.11 PDF text

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-220 | `BT` and `ET` MUST reset the text matrix and text line matrix, and the text state (`Tc`, `Tw`, `Tz`, `TL`, `Tf`, `Tr`, `Ts`, §9.3) MUST persist across text objects as part of the graphics state. | P1 | M6 | U |
| FR-IMP-221 | `Td`, `TD`, `Tm`, `T*`, `Tj`, `TJ` (with adjustments in thousandths of text space), `'` and `"` MUST update the text matrix by the glyph displacement of §9.4.4, applying `Tw` only to the single-byte code 32. | P1 | M6 | U |
| FR-IMP-222 | Each text-showing operator MUST emit a text mark with, per glyph, its Unicode text, glyph ID, origin and advance in page space, and, per mark, the font, effective size in page space, baseline angle, shear, fill and stroke paints, render mode, rise, alpha, clip, optional-content state and marked-content context (MCID, ActualText, Lang, Artifact). | P1 | M6 | U |
| FR-IMP-223 | Render modes 0–7 MUST be honoured: fill; stroke (run outline without fill); fill and stroke; invisible (governed by `InvisibleText`); and modes 4–7 as modes 0–3 with the text clip approximated (`PS3111`). | P1 | M6 | U |
| FR-IMP-224 | `/ActualText` (§14.9.4) MUST replace the Unicode text of every glyph in its marked-content sequence, including sequences that span several text marks. | P1 | M6 | U |
| FR-IMP-225 | Vertical writing (`/WMode 1`, `Identity-V`) MUST use the vertical metrics for glyph displacement and MUST be reconstructed as vertical text (`vert="eaVert"`). | P2 | M6 | U |
| FR-IMP-226 | Text marked as `/Artifact` MUST be flagged in its marks and MUST NOT be merged into the same text block as non-artifact text. | P2 | M6 | U |
| FR-IMP-227 | Text drawn twice or more at offsets up to 0.1 em with the same glyphs and paint (simulated bold) MUST be merged into one bold run. | P2 | M6 | U |
| FR-IMP-228 | Horizontal scaling (`Tz` other than 100) MUST be approximated by character spacing that preserves the line width, and sheared text MUST become italic for shear angles from 5° to 20° and be left upright otherwise with `PS3120`. | P2 | M6 | U |
| FR-IMP-229 | Enhancement: with a `TextRecognizer`, an image-only page (no text marks and images covering at least 50% of the page box) MUST be rendered, passed to the recognizer, and the recognized lines MUST be added as text marks in invisible render mode, so scanned pages become searchable and editable. The page is drawn with at least 300 DPI. The recognizer needs a rasterizer. | P2 | M6 | U |

### 4.12 PDF shadings, patterns, transparency and forms

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-240 | Shading types 1 to 7 (§8.7.4.5) MUST be parsed with `/ColorSpace`, `/Background` (ignored for `sh`), `/BBox`, `/Extend`, `/Domain`, `/Coords`, single or arrays of `/Function`, and mesh data with `/BitsPerCoordinate`, `/BitsPerComponent`, `/BitsPerFlag` and `/Decode`. | P1 | M6 | U |
| FR-IMP-241 | Tiling patterns (§8.7.3) MUST honour `/PaintType` 1 and 2, `/TilingType`, `/BBox`, `/XStep`, `/YStep`, `/Matrix` and `/Resources`, interpreting one cell as content. | P1 | M6 | U |
| FR-IMP-242 | Pattern matrices MUST map pattern space to the default coordinate space of the page or form in which the pattern is used, not to the CTM at painting time. | P1 | M6 | U |
| FR-IMP-243 | Constant alpha (`CA`, `ca`), the 16 standard blend modes (`Compatible` read as `Normal`, the first supported entry of a blend-mode array), and soft masks (`/S /Alpha` or `/Luminosity` with `/G`, `/BC`, and `/TR` as a table of 256 opacities; `None` resets) MUST be represented in marks and map to the display-list layer parameters of [03](03-display-list.md) §4.5. | P1 | M6 | U |
| FR-IMP-244 | Transparency groups (`/Group /S /Transparency` with `/I`, `/K`, `/CS`) MUST become group marks; knockout groups MUST be treated as non-knockout with `PS3112`. | P1 | M6 | U |
| FR-IMP-245 | Form XObjects (§8.10) MUST apply `/Matrix`, clip to `/BBox`, use their own `/Resources` (falling back to the parent's), honour `/Group`, and recurse with `Limits.MaxFormDepth` and cycle detection; reference XObjects (`/Ref`) MUST use their proxy content. | P1 | M6 | U |

### 4.13 PDF annotations and actions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-260 | Link annotations with URI actions MUST become external hyperlinks; GoTo actions and `/Dest` entries to an imported page MUST become slide-jump hyperlinks; Named actions `NextPage`, `PrevPage`, `FirstPage` and `LastPage` MUST become the matching show-jump hyperlinks; links to pages that were not imported MUST be dropped with `PS3115`. | P1 | M6 | U |
| FR-IMP-261 | A link whose `/Rect` or `/QuadPoints` cover at least half of each glyph box of a run sequence MUST set the hyperlink on those runs; otherwise the importer MUST add a transparent rectangle shape with a click hyperlink above the content. | P1 | M6 | U |
| FR-IMP-262 | URI targets MUST pass the scheme allow-list (default `http`, `https`, `mailto`); others, including `javascript:` and `file:`, MUST be dropped with `PS3121`. | P1 | M6 | U |
| FR-IMP-263 | With `LinksAndPrintableAppearances` (default), annotations other than Link and Popup that have a normal appearance stream (`/AP /N`, chosen by `/AS`), the Print flag set, and Hidden and NoView clear MUST be flattened as form XObjects placed by the algorithm of §12.5.5, widget annotations included. | P1 | M6 | U |
| FR-IMP-264 | `PdfAnnotationPolicy.LinksOnly` MUST import only links, `None` MUST import no annotations, and `AllAppearances` MUST also flatten visible non-printing annotations. | P2 | M6 | U |
| FR-IMP-265 | Enhancement: with `NotesToComments`, Text annotations (sticky notes) MUST become modern comments ([07](07-document-model.md)) on the slide, with author from `/T`, time from `/M`, text from `/Contents`, position from `/Rect`, and replies from `/IRT` chains. | P3 | M6 | U |
| FR-IMP-266 | JavaScript, Launch, SubmitForm, ResetForm, ImportData, Rendition and other actions, and the document's `/OpenAction` and `/AA` entries, MUST be ignored with one `PS3121` per action kind. | P1 | M6 | U |

### 4.14 Page-to-slide conversion

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-270 | Each selected page MUST become one slide inserted at `InsertAt` (or appended) in selection order, using `Layout` or else the first master's blank layout, which MUST be created without placeholders when missing. | P1 | M6 | U |
| FR-IMP-271 | `PageSelection.Parse` MUST accept one-based numbers and ranges (`1-3,5,9-`), keep the given order and duplicates, and reject empty, zero, negative or reversed items with `ArgumentException`; pages beyond the page count MUST be rejected before the target changes. | P1 | M6 | U |
| FR-IMP-272 | With `ResizeSlides`, the slide size MUST be set to the first selected page's box after rotation, scaled uniformly when needed to fit the slide-size range of 914,400 to 51,206,400 EMU per side. | P1 | M6 | U |
| FR-IMP-273 | Each page MUST be mapped to the slide with `Fit`: `Contain` (uniform scale, centered), `Cover` (uniform scale covering the slide, centered; pictures cropped to the slide), `Stretch` (independent scales) or `None` (scale 1, top-left). | P1 | M6 | U |
| FR-IMP-274 | Pages are opaque white: the slide background MUST be set to solid white unless `DetectBackground` finds that the first painted mark is an opaque solid fill covering at least 98% of the page box, in which case that color MUST become the background and the mark MUST NOT become a shape. | P1 | M6 | U |
| FR-IMP-275 | `Picture` mode MUST create one picture covering the mapped page box, rendered as section 7 specifies, with links imported as transparent hyperlink shapes and alt text made of the first 250 characters of the page text (or "Page N" when it has none). | P1 | M6 | U |
| FR-IMP-276 | Enhancement: `PictureWithText` mode MUST create the page picture plus the reconstructed text boxes; with `TextLayer.Transparent` (default) the picture contains all content and the text boxes are fully transparent (links stay shapes above them, because a hyperlink would show the text in the color of the theme), and with `TextLayer.Visible` the picture omits the text marks and the text boxes are visible and editable. | P2 | M6 | U |
| FR-IMP-277 | Enhancement: `Auto` mode MUST choose per page: `Editable`, unless the page would exceed `MaxShapesPerSlide`, or marks needing raster approximation cover at least 25% of the page area, or the page is image-only, in which case `PictureWithText`; the choice and its reason MUST be recorded in the report unit. | P2 | M6 | U |
| FR-IMP-278 | In `Editable` mode a page that would exceed `MaxShapesPerSlide` MUST fall back to `PictureWithText` with `PS3114`, or, without a rasterizer, keep the first `MaxShapesPerSlide` shapes with `PS3119`. | P1 | M6 | U |
| FR-IMP-279 | Picture modes and raster approximations require `Rasterizer`, a function that gets the blob store of the target and returns the rasterizer: display lists name images by their blob, so the rasterizer must read from the store that the importer fills, which a caller of `CreatePresentation` cannot know beforehand. The importer MUST call it at most once and dispose a disposable result. Without it, `Picture` and `PictureWithText` MUST fail with `FeatureNotSupportedException` before the target changes, and `Editable` MUST use the vector approximations of section 6.6 with `PS3110` or `PS3112`. | P1 | M6 | U |
| FR-IMP-280 | `CreatePresentation` MUST create a new presentation with the default master and theme of [07](07-document-model.md) and [08](08-themes-styles.md), sized to page 1, with document information imported. | P1 | M6 | U |
| FR-IMP-281 | Enhancement: with `SemanticPlaceholders` and a layout that has a title placeholder, the detected title block (section 6.7) MUST go into the title placeholder with its formatting and bounds, and on a page with exactly one remaining text block it MUST go into the body placeholder when the layout has one. | P2 | M6 | U |
| FR-IMP-282 | Enhancement: when the host supplies an `IImportFidelityProbe` (provided by `PowerSharp.Conversion` with the renderer of [25](25-raster-backend.md)), each report unit MUST carry the SSIM between the created slide's render and the page render. The probe needs a rasterizer; pages are drawn with 96 DPI. | P3 | M6 | V |

### 4.15 Editable conversion of graphics

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-290 | Path marks MUST become freeform shapes (`custGeom`) whose bounds are the path bounds in slide space (each dimension at least 1 EMU) and whose path list holds the subpaths in shape-local coordinates. | P1 | M6 | U |
| FR-IMP-291 | An axis-aligned rectangle subpath MUST become a `rect` preset shape, a single straight stroked segment MUST become a straight connector (`p:cxnSp` with preset `line`), and a closed four-curve ellipse within 0.5% of a true ellipse MUST become an `ellipse` preset shape. | P1 | M6 | U |
| FR-IMP-292 | Fill and stroke MUST map as section 5.1 specifies: solid paints with alpha, the fill rule normalized by section 6.6.2, line width scaled by the CTM's geometric-mean scale, caps, joins, miter limit, and dashes as a preset dash within 5% or a custom dash. | P1 | M6 | U |
| FR-IMP-293 | A stroke under a CTM whose singular values differ by more than a factor of 1.5 MUST be converted to a filled outline with the stroke-to-outline operation of [03](03-display-list.md) §4.2. | P1 | M6 | U |
| FR-IMP-294 | With `MergePaths`, consecutive path marks with identical paints, alpha, clip and optional-content state MUST be merged into one freeform until 2,000 segments, merging marks with alpha below 1 only when they do not overlap. | P1 | M6 | U |
| FR-IMP-295 | Axial shadings used as fills MUST become linear gradient fills whose angle is the axis direction in slide space and whose stops (at most 10) approximate the function within 2/255 per channel; `/Extend false` ends MUST be emulated with transparent stops. PDF blends in the color space of the shading and PowerPoint in light for opaque lists of two stops, or of three with equal ends ([24](24-rendering-pipeline.md) FR-SCN-094); such a list MUST get a further stop in the middle, so that PowerPoint blends it as the page does. | P1 | M6 | U |
| FR-IMP-296 | Radial shadings with concentric circles MUST become circular path gradients; other radial shadings MUST use the raster approximation. | P1 | M6 | U |
| FR-IMP-297 | Function-based and mesh shadings MUST become a picture fill rendered at `Picture.Dpi` and stretched over the shape; tiling patterns whose matrix is axis-aligned MUST become a tiled picture fill of one rendered cell; without a rasterizer both MUST become a solid fill of the average color with `PS3110`. | P1 | M6 | U |
| FR-IMP-298 | Image marks MUST become pictures, cropped by `srcRect` when the clip is an axis-aligned rectangle, and MUST become a freeform with a picture fill shaped like the clip when the clip is any other path. | P1 | M6 | U |
| FR-IMP-299 | Clipped path and text marks MUST follow section 6.6.3: marks inside the clip ignore it, marks outside are dropped, filled paths are intersected with the clip, partially clipped strokes are outlined and intersected, and partially clipped text keeps its glyphs with `PS3111`. | P1 | M6 | U |
| FR-IMP-300 | Groups with a blend mode other than `Normal`, a soft mask or knockout MUST be rendered into one picture of their bounds with a rasterizer, and otherwise drawn without the effect with `PS3112`. | P1 | M6 | U |
| FR-IMP-301 | Z-order MUST follow painting order, and shapes MUST be named by kind and sequence (`Freeform 12`, `Picture 3`, `Text 7`, `Table 2`) with sequentially allocated IDs. | P1 | M6 | U |
| FR-IMP-302 | Enhancement: graphics marks that are `/Artifact` content, or lines and rectangles without text that no structure element describes (in untagged files too), MUST be marked decorative ([09](09-shapes-geometry.md)), and images inside a `/Figure` structure element MUST take their alt text from `/Alt` or `/ActualText`. | P2 | M6 | U |
| FR-IMP-303 | Enhancement: with `GroupFormXObjects`, the shapes produced by one form XObject invocation MUST be wrapped in a group shape, forms in forms in groups in groups. A form with a single shape gets no group. | P3 | M6 | U |

### 4.16 Text reconstruction

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-310 | Text marks MUST be grouped into words, lines, paragraphs and blocks by the algorithm and thresholds of section 6.5, and `TextGrouping` MUST select whether a text box holds one line, one paragraph or one block. | P1 | M6 | U |
| FR-IMP-311 | A space MUST be inserted between glyphs whose gap exceeds the word-gap threshold when the source has no space glyph there, consecutive spaces MUST collapse to one, and glyphs overprinted at the same position MUST be deduplicated. | P1 | M6 | U |
| FR-IMP-312 | Lines MUST contain glyphs with the same writing direction, baseline angle (within 1°) and baseline (within 25% of the font size), ordered along the baseline, and lines with right-to-left letters MUST be ordered with the bidirectional algorithm of [12](12-fonts-text-layout.md). A page does not tell which letter of a line is read first, so the direction of a line with letters of both directions is the one that all other lines have, else that of at least twice as many letters, else that of most lines. | P1 | M6 | U |
| FR-IMP-313 | Reading order MUST follow the structure tree when section 6.7 applies, and otherwise the recursive XY-cut of section 6.5.4. Lines next to each other that no band separates MUST stay in text boxes of their own and be counted in the `PS3123` of the page. | P1 | M6 | U |
| FR-IMP-314 | Paragraph alignment (left, right, center, justified), first-line and hanging indents (`indent`, `marL`) and line spacing (exact points when the line pitch is consistent within 5%, otherwise single) MUST be detected from the lines of each paragraph. | P1 | M6 | U |
| FR-IMP-315 | With `DetectBullets`, a leading bullet glyph followed by a gap, or a numbering pattern (`1.`, `1)`, `(1)`, `a.`, `A)`, `i.`, `IV.`), MUST become a paragraph bullet (`buChar` with glyph and font, or `buAutoNum` with scheme and start value), be removed from the text, and set the paragraph level from indentation clusters. | P1 | M6 | U |
| FR-IMP-316 | Runs MUST split where font, size (more than 0.25 pt), color, weight or slant change, and underline, strikethrough, superscript, subscript and character spacing MUST be detected as section 6.5.6 specifies, the consumed underline and strikethrough rules not becoming shapes. A rule that goes on for more than 1 s beyond the text separates it from something and MUST stay a shape. | P1 | M6 | U |
| FR-IMP-317 | Text boxes MUST have the block's bounds widened by 2% of the font size, `wrap="square"` for wrapped paragraphs and `wrap="none"` for single lines, zero insets, top anchoring, no autofit, the baseline angle as rotation, and `vert="eaVert"` for vertical text. They MUST NOT take the text-box default of the theme (`a:txDef`), nor link shapes that for shapes. | P1 | M6 | U |
| FR-IMP-318 | Lines of one paragraph MUST be joined with a space (with nothing between CJK characters and after a hyphen between two letters, and with a soft hyphen at a line end removed), and a line ending well before the block's right edge followed by text that would have fitted MUST end the paragraph. | P1 | M6 | U |
| FR-IMP-319 | Solid text fill MUST become the run fill, axial-shading text fill a linear gradient run fill, other pattern fills the average color with `PS3110`, and stroking render modes the run outline. | P1 | M6 | U |
| FR-IMP-320 | `InvisibleTextPolicy.KeepTransparent` MUST give invisible text a fill with alpha 0, `MakeVisible` a black fill, and `Drop` MUST remove it. | P1 | M6 | U |
| FR-IMP-321 | `PdfTextMode.Outlines` MUST convert each text line to one freeform of glyph outlines for each of its paints, with the text of the line or part as alt text, and MUST create no text boxes. Each glyph MUST be an `a:path` of its own, because PowerPoint fills by the even-odd rule and glyphs that overlap in one path would get holes. A line whose glyphs have no outlines MUST be reported with `PS3120`. | P1 | M6 | U |
| FR-IMP-322 | Font sizes MUST be written in hundredths of a point, rounded to a multiple of 10 and clamped to 1–4,000 pt. | P1 | M6 | U |

### 4.17 Table detection

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-330 | With `DetectTables`, ruled tables MUST be detected as section 6.9 specifies from horizontal and vertical rules (stroked segments, or filled rectangles at most 2 pt thick) forming a grid of at least 2 × 2 cells that contains text. | P1 | M6 | U |
| FR-IMP-331 | A detected table MUST become a table shape whose column widths and row heights come from the grid, whose cells hold the reconstructed paragraphs, borders (width, color, dash) and fills of the consumed rules and filled rectangles, margins measured from the text, and vertical anchoring from the text position; missing interior rules MUST become merged cells. | P1 | M6 | U |
| FR-IMP-332 | A candidate grid MUST be rejected, leaving its content to the shape and text-box conversion, when a text line crosses a grid line, when fewer than half of its cells contain text, or when it exceeds `Limits.MaxTableCells`. Rejected grids that contain text MUST be counted in one `PS3123` per page. | P1 | M6 | U |
| FR-IMP-333 | Enhancement: with `DetectTables` and `UseStructureTree`, tagged `/Table` structure elements (`TR`, `TH`, `TD` with `/RowSpan` and `/ColSpan`) MUST define the table structure when present, with `TH` rows marked as the header row. | P2 | M6 | U |
| FR-IMP-334 | Enhancement: with `DetectUnruledTables`, text aligned in at least 3 rows and 2 columns separated by gaps of at least 1 em with consistent column alignment MUST become a borderless table. | P3 | M6 | U |

### 4.18 HTML parsing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-340 | Byte input MUST be decoded with the encoding chosen by WHATWG HTML §13.2.3.2: a BOM (UTF-8, UTF-16LE, UTF-16BE), else a prescan of the first 1,024 bytes for `<meta charset>` or `<meta http-equiv="Content-Type">`, else `FallbackEncoding` (default UTF-8); labels MUST resolve through the WHATWG Encoding Standard table, legacy encodings through `System.Text.Encoding.CodePages`, and unknown labels to the fallback with `PS3133`. | P1 | M6 | U |
| FR-IMP-341 | Invalid byte sequences MUST decode to U+FFFD, and U+0000 characters MUST be removed from text. | P1 | M6 | U |
| FR-IMP-342 | The tokenizer MUST implement these states of WHATWG HTML §13.2.5: data, RCDATA, RAWTEXT, PLAINTEXT, tag open, end tag open, tag name, the RCDATA and RAWTEXT less-than-sign and end-tag states, before, in and after attribute name, before attribute value, the three attribute-value states, after attribute value (quoted), self-closing start tag, bogus comment, markup declaration open, the comment states, DOCTYPE (consumed and discarded), CDATA (outside foreign content read as a bogus comment), and the character-reference states. | P1 | M6 | U |
| FR-IMP-343 | Tag and attribute names MUST be ASCII-lowercased, the first of duplicate attributes MUST win, and named references in attribute values without a trailing `;` followed by `=` or an ASCII alphanumeric MUST stay literal. | P1 | M6 | U |
| FR-IMP-344 | Character references MUST use the complete named-reference table of §13.5, generated at build time from the WHATWG `entities.json`, and numeric references MUST follow the numeric-character-reference-end rules (0, surrogates and values above U+10FFFF to U+FFFD; 0x80–0x9F through the windows-1252 table). | P1 | M6 | U |
| FR-IMP-345 | `title` and `textarea` MUST be read as RCDATA, `style`, `xmp`, `iframe`, `noembed`, `noframes` and `script` as RAWTEXT, and `plaintext` as PLAINTEXT; scripting is disabled, so `noscript` content MUST be parsed as normal markup. | P1 | M6 | U |
| FR-IMP-346 | The tree builder MUST implement this subset of §13.2.6: implied `html`, `head` and `body`; head-only elements routed to the head; implied end tags for `p`, `li`, `dt`, `dd`, `option`, `tr`, `td` and `th`; implied `tbody`; end tags without a matching element in scope ignored; and reconstruction of active formatting elements (`a`, `b`, `big`, `code`, `em`, `font`, `i`, `s`, `small`, `strike`, `strong`, `tt`, `u`) across block boundaries, with misnested formatting closed in stack order instead of the adoption agency algorithm. | P1 | M6 | U |
| FR-IMP-347 | Void elements (`area`, `base`, `br`, `col`, `embed`, `hr`, `img`, `input`, `link`, `meta`, `source`, `track`, `wbr`) MUST never take children, `</br>` MUST be read as `<br>`, and `</p>` without an open `p` MUST produce an empty paragraph. | P1 | M6 | U |
| FR-IMP-348 | Foreign content (`svg`, `math`) MUST be skipped with its subtree and one `PS3130` per element name. | P1 | M6 | U |
| FR-IMP-349 | Enhancement: clipboard HTML (the CF_HTML header with `StartHTML`, `EndHTML`, `StartFragment` and `EndFragment` offsets, or `<!--StartFragment-->` and `<!--EndFragment-->` comments) MUST be detected, and only the fragment imported, with the styles inherited from its ancestors in the full document. | P2 | M6 | U |
| FR-IMP-350 | Elements nested deeper than `Limits.MaxNestingDepth` (default 256) MUST be flattened into their ancestor with their text kept, and `PS3137` reported once. | P1 | M6 | F |

### 4.19 CSS subset

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-351 | `style` attributes MUST be parsed as declaration lists with the CSS Syntax Level 3 tokenizer, skipping invalid declarations individually and honouring `!important` over normal declarations. | P1 | M6 | U |
| FR-IMP-352 | Enhancement: with `ApplyStyleElements`, `<style>` blocks MUST be parsed for rules whose selectors use type, class, ID and universal selectors, compounds of these, descendant and child combinators and selector lists, cascaded by origin (UA, then `<style>`, then `style` attributes), specificity and order; `@media` blocks for `all` and `screen` MUST apply and other at-rules MUST be skipped with `PS3131`. | P2 | M6 | U |
| FR-IMP-353 | Unsupported properties MUST be ignored with one `PS3131` per property name, and invalid values MUST drop their declaration with one `PS3132` per property name. | P1 | M6 | U |
| FR-IMP-354 | `color`, the `font-*` properties, `line-height`, `text-align`, `text-indent`, `letter-spacing`, `white-space`, `direction`, `text-transform`, `list-style-type` and `visibility` MUST inherit, other supported properties MUST NOT, and `inherit`, `initial` and `unset` MUST be honoured. | P1 | M6 | U |
| FR-IMP-355 | Lengths MUST convert with `px` = 0.75 pt, `pc` = 12 pt, `in` = 72 pt, `cm`, `mm`, `Q` = 0.25 mm, `em` and `%` of the parent font size for `font-size`, `em` of the element font size elsewhere, `rem` of the base size, `ex` and `ch` = 0.5 em, and viewport units relative to the target text body when its size is known (otherwise ignored). | P1 | M6 | U |
| FR-IMP-356 | Colors MUST follow CSS Color Level 4: the named colors, `transparent`, `currentcolor`, hex forms with 3, 4, 6 and 8 digits, `rgb()` and `hsl()` in comma and space syntax with alpha, `hwb()`, and `lab()`, `lch()`, `oklab()`, `oklch()` and `color()` converted to sRGB with gamut clipping. | P1 | M6 | U |
| FR-IMP-357 | Font-size keywords MUST scale the base size by the CSS Fonts Level 4 factors (`xx-small` 3/5 to `xxx-large` 3), `smaller` and `larger` by 1/1.2 and 1.2, and `<font size>` 1–7 (and `+n`/`-n` relative to 3) MUST map to `x-small` through `xxx-large`. | P1 | M6 | U |
| FR-IMP-358 | A built-in UA style sheet derived from the rendering section of the HTML Living Standard MUST supply heading sizes and weights, list indentation, monospace for `pre`, `code`, `kbd`, `samp` and `tt`, the inline semantics of `b`, `strong`, `i`, `em`, `cite`, `var`, `dfn`, `u`, `ins`, `s`, `strike`, `del`, `sub`, `sup`, `small`, `big` and `mark`, and `center`; it MUST NOT color or underline `a`, because the theme's hyperlink formatting applies. | P1 | M6 | U |

### 4.20 HTML to text and slides

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-360 | Block elements (`p`, `div`, `h1`–`h6`, `li`, `dt`, `dd`, `blockquote`, `pre`, `address`, `center`, `section`, `article`, `header`, `footer`, `main`, `nav`, `aside`, `figure`, `figcaption`, `details`, `summary`, `hr`) MUST produce paragraph boundaries, inline content between blocks MUST form its own paragraph, and empty blocks MUST produce no paragraph unless they contain `<br>`. | P1 | M6 | U |
| FR-IMP-361 | White space MUST be processed by CSS Text Level 3 for `white-space` values `normal`, `nowrap`, `pre`, `pre-wrap`, `pre-line` and `break-spaces`, keeping tabs as tab characters and turning preserved newlines into line breaks. | P1 | M6 | U |
| FR-IMP-362 | `<br>` MUST become a line break within the paragraph, `<wbr>` MUST produce nothing, and `&shy;` MUST be kept as U+00AD. | P1 | M6 | U |
| FR-IMP-363 | Nested `ul`, `ol` and `menu` lists MUST map to paragraph levels 0–8 (deeper levels clamped to 8), `list-style-type` and the `type` attribute to bullets and numbering (section 5.2), `ol@start` to the start value, and `li@value` to a restart at that paragraph; `reversed` MUST be ignored with `PS3131`. | P1 | M6 | U |
| FR-IMP-364 | In text-body import, each table row MUST become one paragraph with cells separated by tab characters and header cells bold, and nested tables MUST be flattened. | P1 | M6 | U |
| FR-IMP-365 | `<a href>` MUST become a run hyperlink after WHATWG URL preprocessing (trim C0 controls and spaces, remove tabs and newlines, `\` to `/` for special schemes) and RFC 3986 §5.2 resolution against the base URI; schemes outside `AllowedUrlSchemes` and fragment-only references MUST keep the text without a link (`PS3134` for rejected schemes), and `title` MUST become the hyperlink tooltip. | P1 | M6 | U |
| FR-IMP-366 | `lang` attributes MUST become run language tags (well-formed BCP 47 only), and the `dir` attribute and CSS `direction` MUST set paragraph direction; `bdo` MUST be approximated by paragraph direction. | P1 | M6 | U |
| FR-IMP-367 | Elements with `display: none`, the `hidden` attribute, `visibility: hidden` or `collapse`, and the content of `head`, `template`, `script`, `style`, `noembed` and `noframes` MUST NOT be imported. | P1 | M6 | U |
| FR-IMP-368 | In text-body import, images MUST be removed with one `PS3136` under `HtmlImagePolicy.Ignore`, and replaced by their `alt` text under `AltText` and `Pictures`. | P1 | M6 | U |
| FR-IMP-369 | With `InheritTargetFormatting`, paragraphs and runs MUST declare only properties set by author CSS or by the semantic UA rules (headings, inline semantics, list indentation), never UA margins of `p`, `ul` and `ol`; without it, every computed property MUST be written explicitly. | P1 | M6 | U |
| FR-IMP-370 | Relative font sizes MUST resolve against `BaseFontSize`, else the effective font size at the insertion point, else 18 pt. | P1 | M6 | U |
| FR-IMP-380 | `ImportParagraphs` MUST append, replace all paragraphs, or insert at `InsertAtParagraph` (0 to the paragraph count) and return the created paragraphs; an index out of range MUST throw `ArgumentOutOfRangeException`. | P1 | M6 | U |
| FR-IMP-381 | Importing into a text body that holds only one empty paragraph MUST replace that paragraph instead of appending after it. | P1 | M6 | U |
| FR-IMP-382 | `ImportSlides` MUST create slides from `Layout` (default: the first layout with title and body placeholders, else the first with a body placeholder, else blank with a text box), and with `SplitAtHeadingLevel` n of 1 or more each heading of level n or less MUST start a new slide and become its title. | P1 | M6 | U |
| FR-IMP-383 | With `StartSlide`, content MUST fill that slide's body first and continue on new slides inserted after it. | P1 | M6 | U |
| FR-IMP-384 | Overflow `Split` MUST continue content on a new slide with the same layout, titled "<title> (cont.)", splitting between paragraphs when the body would overflow as measured by `TextFit` or, without it, by the capacity estimate of `TemplateView` ([38](38-ai-agent-interface.md) §5.2); a single paragraph larger than a body MUST split at sentence boundaries. `Shrink` MUST set normal autofit with the scale from `TextFit` when present, and `None` MUST leave the overflow. | P1 | M6 | U |
| FR-IMP-385 | Enhancement: with `TablesAsShapes`, each top-level `<table>` in slide import MUST become a table shape below the preceding content (or on a new slide when it does not fit), with `colspan` and `rowspan` as merges, a `th` first row as the header row, `caption` as a text box above, and cell `background-color`, `border`, `text-align` and `vertical-align` applied. | P2 | M6 | U |
| FR-IMP-386 | Enhancement: with `HtmlImagePolicy.Pictures` in slide import, `<img>` and `<figure>` MUST become pictures with bytes from the resolver (data URIs always allowed), sized from attributes, CSS or the intrinsic size and scaled to fit the content area, with `alt` as alt text (`alt=""` marking the picture decorative) and `figcaption` as a caption text box below. | P2 | M6 | U |

### 4.21 External resources

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-400 | Importers MUST request every external resource (HTML `img@src` or the first `srcset` candidate, PDF external streams) through the `IResourceResolver` of [05](05-diagnostics-limits-resources.md) with an absolute URI, and MUST NOT open files or sockets themselves. | P1 | M6 | U |
| FR-IMP-401 | Without a resolver only `data:` URLs MUST be resolved, using the WHATWG Fetch `data:` URL processor (MIME type, `;base64`, percent-decoding); other references MUST stay unresolved with `PS3135`. | P1 | M6 | U |
| FR-IMP-402 | The base URI MUST be `BaseUri` when set, else the first `<base href>` with a valid URL, else none, in which case relative references stay unresolved with `PS3135`. | P1 | M6 | U |
| FR-IMP-403 | Each resolved resource MUST be at most `Limits.MaxResourceBytes` (default 32 MiB), an import MUST resolve at most `Limits.MaxResourceCount` resources (default 256), and a non-image resource used as an image MUST be rejected with `PS3135`. | P1 | M6 | U |
| FR-IMP-404 | A refusal or exception from the resolver MUST leave the reference unresolved with `PS3135` naming the URI without user information, query or fragment, and the importer MUST NOT retry with other URIs. | P1 | M6 | U |

### 4.22 Workbook view

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-410 | `Workbook.Open` MUST read XLSX, XLSM, XLTX and XLTM packages in transitional and strict namespaces through [06](06-packaging.md) and the workbook reader of [16](16-charts-model-data.md), opening encrypted workbooks with `WorkbookOpenOptions.Password` through [32](32-security.md), and MUST ignore VBA projects and external links. | P1 | M6 | U |
| FR-IMP-411 | Worksheets and chart sheets MUST be listed in workbook order with name, index, visibility (`visible`, `hidden`, `veryHidden`) and kind; dialog and macro sheets MUST be omitted. | P1 | M6 | U |
| FR-IMP-412 | References MUST parse A1 cells with optional `$`, sheet-qualified forms with quoted names (`'Q1 ''Data'''!A1:B2`), ranges, whole columns (`A:C`) and rows (`1:3`) clipped to the used range (`PS3157`), and workbook- and sheet-scoped defined names, within columns A–XFD and rows 1–1,048,576; multi-area references MUST be rejected for tables. | P1 | M6 | U |
| FR-IMP-413 | Sheet names MUST match case-insensitively with ordinal case folding, as Excel does. | P1 | M6 | U |
| FR-IMP-414 | Cell values MUST be typed by `c@t`: `n` (default), `s` (shared string), `str`, `inlineStr`, `b`, `e` (every Excel error literal, including `#SPILL!` and `#CALC!`) and `d` (ISO 8601); absent cells MUST be `Empty`. | P1 | M6 | U |
| FR-IMP-415 | Formula cells MUST expose the formula text (expanding shared formulas relative to their anchor) and the cached value; without a cached value the formula engine of [16](16-charts-model-data.md) MUST compute it when `RecalculateMissing` is set (default), and the value MUST be `Empty` with `PS3150` otherwise. Covered cells of a merged range keep their own (empty) value; `MergedRanges` lists the ranges. | P1 | M6 | U |
| FR-IMP-416 | Rich-text shared strings MUST keep their runs with `b`, `i`, `u`, `strike`, `sz`, `color`, `rFont`, `vertAlign` and `scheme`; phonetic runs MUST be ignored. | P1 | M6 | U |
| FR-IMP-417 | Numbers formatted with a date or time format MUST convert to dates in the workbook's date system (1900, including the nonexistent 1900-02-29 at serial 60, or 1904), and serials below 0 or above 2,958,465 MUST NOT convert. | P1 | M6 | U |
| FR-IMP-418 | Hidden rows and columns, rows hidden by outline collapse and rows hidden by filters MUST be reported, and `RangeReadOptions.IncludeHidden = false` MUST skip them. | P1 | M6 | U |
| FR-IMP-419 | Column widths MUST convert from character units with the §18.3.1.13 formula and the maximum digit width of the workbook's default font (measured through [12](12-fonts-text-layout.md), 7 px at 96 DPI when unavailable), and row heights MUST come from `row@ht` or `sheetFormatPr@defaultRowHeight` (default 15 pt). | P1 | M6 | U |
| FR-IMP-420 | Merged ranges MUST be exposed per worksheet, the value of a merged range being that of its top-left cell. | P1 | M6 | U |
| FR-IMP-421 | Each cell MUST resolve its `cellXfs` entry to a `CellStyle` with font, fill, border, alignment and number format, using the referenced IDs regardless of `applyX` flags; protection MUST be ignored. | P1 | M6 | U |
| FR-IMP-422 | Colors MUST resolve `rgb` (ARGB), `theme` (indices 0–3 as lt1, dk1, lt2, dk2 then accent1–6, hlink, folHlink, from the workbook theme), `tint` by the HSL luminance rule of §18.8.19, `indexed` through the 64-entry default palette or `colors/indexedColors` (64 and 65 being system foreground and background), and `auto`. | P1 | M6 | U |
| FR-IMP-423 | Enhancement: `Workbook.FromCsv` MUST parse RFC 4180 (quoted fields, doubled quotes, CR LF or LF, newlines inside quotes), detect the delimiter (comma, semicolon, tab or vertical bar) from the first 10 lines unless set, honour a BOM (default UTF-8), and type numbers with `CsvOptions.Culture` (default invariant). | P2 | M6 | U |
| FR-IMP-424 | `Workbook.Describe` MUST return worksheets (name, kind, visibility, used range, row and column counts), charts (index, name, kind, anchor range), defined names (name, scope, reference) and tables (name, range, header row) as JSON with a published schema. | P1 | M6 | U |
| FR-IMP-425 | Enhancement: structured references to Excel tables (`Table1[#All]`, `Table1[#Data]`, `Table1[#Headers]`, `Table1[Column]`, `Table1[[#Headers],[A]:[C]]`) MUST resolve to cell ranges from the table parts. | P3 | M6 | U |
| FR-IMP-426 | `GetRange` MUST return the cells of a reference in row-major order with values, formulas, formatted text and styles. A range MUST NOT take memory for addresses that the worksheet has no cell for: `Cells` makes empty cells when they are read. | P1 | M6 | U |

### 4.23 Number formats

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-430 | Format codes MUST be evaluated by the §18.8.30 grammar: up to four sections (positive, negative, zero, text) with conditions, colors (`[Red]`, `[Color10]`), placeholders `0`, `#` and `?`, decimal point, thousands separator and scaling commas, `%`, scientific notation, fractions, quoted literals, `\` escapes, `_x` (one space), `*x` (ignored), `@` and `General`. | P1 | M6 | U |
| FR-IMP-431 | Date and time tokens (`y` to `yyyy`, `m` to `mmmmm`, `d` to `dddd`, `h`, `hh`, minutes `m` and `mm` after hours or before seconds, `s`, `ss`, fractional seconds, `AM/PM`, `A/P`, and elapsed `[h]`, `[m]`, `[s]`) MUST be supported with names from `Culture`. | P1 | M6 | U |
| FR-IMP-432 | Built-in format IDs MUST use the table of §18.8.30, and locale-dependent IDs (5–8, 14, 23–36, 41–44, 50–81) MUST resolve for `Culture` or the en-US defaults. | P1 | M6 | U |
| FR-IMP-433 | Locale and currency tags (`[$€-407]`, `[$-409]`, `[$-F800]`, `[$-F400]`) MUST set the currency symbol and the section's culture through a built-in LCID table. | P2 | M6 | U |
| FR-IMP-434 | Number display MUST use the number-format engine of [16](16-charts-model-data.md) (S16.24, FR-CHM-367): rounding to 15 significant digits and then half away from zero at the displayed precision, negative zero shown as zero, and a negative value that rounds to zero keeping its minus sign; `General` MUST show up to 11 significant digits, switching to scientific notation as Excel does. Import MUST NOT implement a second formatter. | P1 | M6 | U |
| FR-IMP-435 | Unsupported tokens (`[DBNum1]`, era and calendar codes such as `g`, `e` and `B2`) MUST use the closest supported equivalent or the raw value with `PS3151`. | P2 | M6 | U |
| FR-IMP-436 | Formatting MUST be culture-invariant by default (C7) and MUST use `Culture` only when set. | P1 | M6 | U |

### 4.24 Table import from workbooks

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-440 | `ImportTable` MUST create a table with one column per visible range column and one row per visible range row (all with `IncludeHidden`), at `Bounds` or the top-left of the slide's content area, sized from Excel widths and heights and scaled uniformly into `Bounds` when `ScaleToFitBounds`. | P1 | M6 | U |
| FR-IMP-441 | Cell text MUST be the formatted value with rich runs kept, and cell fonts (name, size, bold, italic, single and double underline, strikethrough, color, superscript and subscript) MUST map to runs. | P1 | M6 | U |
| FR-IMP-442 | Alignment MUST map as section 5.3 specifies, `general` horizontal alignment becoming right for numbers and dates, center for booleans and errors, and left for text. | P1 | M6 | U |
| FR-IMP-443 | Fills MUST map solid pattern fills to solid cell fills, other pattern fills to the nearest DrawingML preset pattern, linear gradient fills to linear gradients, and `none` to no fill. | P1 | M6 | U |
| FR-IMP-444 | Borders MUST map styles to width, dash and compound type as section 5.3 specifies, diagonal borders to `lnTlToBr` and `lnBlToTr`, and merged-range borders from the outer cells. | P1 | M6 | U |
| FR-IMP-445 | Merged ranges MUST become table merges, clipped to the imported range. | P1 | M6 | U |
| FR-IMP-446 | `FirstRowIsHeader` MUST set the table's first-row flag, and when null the first row MUST count as a header when it is bold or has a bottom border that the second row lacks. | P1 | M6 | U |
| FR-IMP-447 | Without `ApplyCellStyles` the table MUST use `TableStyle` (default: the presentation's default table style) with cell text and number formats only. | P1 | M6 | U |
| FR-IMP-448 | A range with more than `MaxCells` cells MUST be rejected with `ArgumentException` before the target changes. `MaxCells` counts the cells that are shown and is checked before the limits of the workbook. A range without a shown cell is an `ArgumentException` too. `WorkbookRefreshOptions.MaxCells` has the same rule. | P1 | M6 | U |
| FR-IMP-449 | Enhancement: `WorkbookImporter.Refresh` on a table with provenance tags MUST re-read its range, update cell text and values, add or remove trailing rows and columns, and keep slide-side formatting unless `ReapplyStyles` is set. A table that was imported by a defined name or a structured reference MUST remember that name, so that it grows with it. | P2 | M6 | U |

### 4.25 Chart import from workbooks

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-450 | Charts MUST be enumerated per worksheet from the drawing part's graphic frames that reference chart parts (`c:chart`) or chartex parts (`cx:chart` inside `mc:AlternateContent`) in document order, chart sheets exposing their single chart, each with index, name (`xdr:cNvPr@name`), kind and anchor bounds. | P1 | M6 | U |
| FR-IMP-451 | `WorkbookChartSelector` MUST select by name (case-insensitive, first match) or zero-based index, and a missing chart MUST raise `ArgumentException` listing the available names. | P1 | M6 | U |
| FR-IMP-452 | The chart part MUST be read by the ChartML reader of [16](16-charts-model-data.md) into the chart model with formatting, series formulas (`c:f`), caches and extension lists, and the chart style and color-style parts MUST be copied. | P1 | M6 | U |
| FR-IMP-453 | The default chart size MUST come from the anchor (`twoCellAnchor` from and to cells with offsets through the column widths and row heights, `oneCellAnchor` extent, `absoluteAnchor` extent), placed at the top-left of the slide's content area unless `Bounds` is set. | P1 | M6 | U |
| FR-IMP-454 | `EmbeddedWorkbookPolicy.Full` MUST embed the source workbook re-packaged as XLSX without its VBA project and external-link parts, with formulas unchanged. `EmbedWorkbook` is nullable: `null`, the default, MUST mean `Full` for a workbook that was not encrypted and `ReferencedRangesOnly` for one that was, because the embedded workbook is not encrypted; a policy that the caller names MUST be followed. `Full` also drops macro sheets and attached toolbars; formulas that name another workbook (`[n]`) stay as they are. `ReferencedRangesOnly` MUST keep hidden rows and columns hidden. | P1 | M6 | U |
| FR-IMP-455 | `ReferencedRangesOnly` MUST embed a new workbook, written by the chart workbook writer of [16](16-charts-model-data.md), that holds only the referenced cells (values and number formats) on sheets with the original names and the defined names the formulas use, so references stay valid. | P1 | M6 | U |
| FR-IMP-456 | `None` MUST import the chart with its caches and no embedded workbook. | P1 | M6 | U |
| FR-IMP-457 | With `RefreshCaches`, `c:numCache`, `c:strCache` and chartex data caches MUST be recomputed from current cell values, using the cell number format when the chart format is source-linked. | P1 | M6 | U |
| FR-IMP-458 | `UseDestinationTheme` MUST keep scheme-color and theme-font references so the chart adopts the presentation theme, and `KeepSourceColors` MUST resolve every scheme color, style-matrix reference and theme font against the workbook theme into explicit values. | P1 | M6 | U |
| FR-IMP-459 | Pivot charts MUST import as static charts with their caches and the pivot source removed (`PS3153`), and charts with external data links MUST import with their caches (`PS3154`). | P2 | M6 | U |
| FR-IMP-460 | A chart whose type the chart model of [16](16-charts-model-data.md) does not support MUST raise `FeatureNotSupportedException` with `PS3153`. | P1 | M6 | U |
| FR-IMP-461 | Enhancement: `WorkbookImporter.Refresh` on a chart with provenance tags MUST re-read its series data into the embedded workbook and caches, report series-count changes, and keep the chart's formatting. Without a policy a refresh MUST NOT embed more than the chart was given: nothing if it has no workbook, and the whole workbook only if it was imported with `Full`, its workbook still has more than the referenced cells, and the source is not encrypted. Series that come or go are the units `addedSeries:<name>` and `removedSeries:<name>` of the report. | P2 | M6 | U |

### 4.26 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-470 | The PDF, HTML and workbook importers MUST each provide an `IOperationModule` that registers the operations of section 12.3 with their schemas, validators and appliers, for hosts to add explicitly ([38](38-ai-agent-interface.md)). | P1 | M6 | U |
| FR-IMP-471 | `importPdfPages` MUST accept the parameters of section 12.3, validate them before reading the deck, and produce the same slides as `PdfImporter.ImportPages` with equivalent options. | P1 | M6 | U |
| FR-IMP-472 | `importHtml` and `importHtmlSlides` MUST accept the parameters of section 12.3 and produce the same content as `ImportParagraphs` and `ImportSlides`. | P1 | M6 | U |
| FR-IMP-473 | `importWorkbookTable` and `importWorkbookChart` MUST accept the parameters of section 12.3 and produce the same content as `WorkbookImporter.ImportTable` and `ImportChart`. | P1 | M6 | U |
| FR-IMP-474 | Enhancement: `refreshImported` MUST refresh tables and charts that carry provenance tags from a new source, as FR-IMP-449 and FR-IMP-461 specify. | P2 | M6 | U |
| FR-IMP-475 | Enhancement: `mergeTextBoxes` MUST merge two or more text boxes of one slide into the first, in reading order or the given order, keeping paragraphs and run formatting, setting the union of their bounds, and deleting the others. | P2 | M6 | U |
| FR-IMP-476 | Operation sources MUST be a blob reference registered by the host, a `data:` URI within the request size limit, or a path resolved by the host's resolver (sandboxed in MCP); operations MUST NOT accept passwords, and an encrypted source MUST fail with `PSA3103` so that the host supplies the password out of band. | P1 | M6 | U |
| FR-IMP-477 | Import operation results MUST include the created refs and the `ImportReport` as per-operation details, and a dry run MUST parse and convert the source and return the same report without changing the deck. | P1 | M6 | U |
| FR-IMP-478 | `PdfSourceInfo` and `WorkbookView` MUST be JSON documents with published schemas, deterministic for the same source, and with all source-derived text in data fields escaped as [38](38-ai-agent-interface.md) §5.4 requires. | P1 | M6 | U |
| FR-IMP-479 | Enhancement: the `Full` detail level of `DeckView` MUST include an `origin` object for every slide and shape with provenance tags, and the `Content` level MUST add nothing. | P2 | M6 | U |
| FR-IMP-480 | Lint rules PSL3101–PSL3106 (section 12.5) MUST run as core lint rules with configurable thresholds and the suggested operations listed there. | P2 | M6 | U |

## 5. Serialization mapping

Import writes the PowerSharp model; the PPTX writer of [21](21-pptx-io.md) serializes it. The rows below name the PresentationML and DrawingML that the created model nodes serialize to, so that tests can assert the XML, and they fix the conversions from the source formats.

### 5.1 PDF to PresentationML

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-IMP-001 | Every slide-space coordinate MUST come from the page-to-slide transform of section 6.1, computed in `double` and rounded to EMU once, and shapes MUST serialize `a:xfrm/a:off` and `a:ext` from the rounded values. | P1 | M6 | U |
| SR-IMP-002 | A created slide MUST serialize `p:sld/p:cSld/p:spTree` with the imported shapes in painting order, `p:clrMapOvr/a:masterClrMapping`, the layout relationship, and `p:bg/p:bgPr` with `a:solidFill/a:srgbClr` (white or the detected color) and an empty `a:effectLst`. | P1 | M6 | R |
| SR-IMP-003 | A freeform MUST serialize `p:sp` with `p:cNvPr@id`, `@name` and `@descr` (when it has alt text), `p:cNvSpPr`, `p:spPr/a:xfrm`, and `a:custGeom` with empty `a:avLst`, `a:gdLst`, `a:ahLst` and `a:cxnLst`, `a:rect l="0" t="0" r="r" b="b"`, and one `a:path` with `@w` and `@h` equal to the extent in EMU and `a:moveTo`, `a:lnTo`, `a:cubicBezTo` and `a:close` commands. | P1 | M6 | R |
| SR-IMP-004 | Fill-only marks MUST serialize `a:ln/a:noFill`, stroke-only marks MUST serialize `a:noFill` as the shape fill, and path-level `@fill` and `@stroke` attributes MUST NOT be used. | P1 | M6 | R |
| SR-IMP-005 | Solid paints MUST serialize `a:solidFill/a:srgbClr@val` as six uppercase hex digits, with `a:alpha@val` (alpha × 100,000) when alpha is below 1. | P1 | M6 | R |
| SR-IMP-006 | Strokes MUST serialize `a:ln@w` (width in EMU, hairlines as 3,175), `@cap` (`flat` for butt, `rnd` for round, `sq` for projecting square), the join as `a:miter@lim` (miter limit × 100,000), `a:round` or `a:bevel`, and the dash as `a:prstDash@val` or `a:custDash/a:ds@d@sp` in thousandths of a percent of the line width, rotated by the dash phase. A round cap lies inside the length of a custom dash in PowerPoint and outside of it in PDF, so with round caps each dash MUST be one line width longer and each gap one shorter; for round and square caps a phase inside a gap starts with the next dash. | P1 | M6 | R |
| SR-IMP-007 | Linear gradients MUST serialize `a:gradFill@rotWithShape="1"` with `a:gsLst/a:gs@pos` (0–100,000) and `a:lin@ang` (60,000ths of a degree clockwise in slide space) `@scaled="0"`, and circular gradients `a:path@path="circle"` with `a:fillToRect` locating the center in percent of the bounds. | P1 | M6 | R |
| SR-IMP-008 | Picture fills MUST serialize `a:blipFill/a:blip@r:embed` with `a:srcRect` and `a:stretch/a:fillRect`, and tiled pattern fills `a:tile@tx@ty@sx@sy` with the defaults `flip="none"` and `algn="tl"` left out, and with the scale chosen so that one tile equals the pattern cell, the PNG carrying the DPI the scale assumes. | P1 | M6 | R |
| SR-IMP-009 | Pictures MUST serialize `p:pic` with `p:cNvPr@id@name@descr`, `p:cNvPicPr/a:picLocks@noChangeAspect="1"`, `p:blipFill/a:blip@r:embed` to an image part, `a:srcRect@l@t@r@b` (thousandths of a percent) when cropped, `a:stretch/a:fillRect`, and `p:spPr` with `a:xfrm@rot@flipH@flipV` from section 6.6.4 and `a:prstGeom@prst="rect"`. | P1 | M6 | R |
| SR-IMP-010 | Image parts MUST be `/ppt/media/image{n}.png` or `.jpeg` with content types `image/png` and `image/jpeg`, one part per distinct image hash, named in order of first use. | P1 | M6 | R |
| SR-IMP-011 | Text boxes MUST serialize `p:sp` with `p:cNvSpPr@txBox="1"`, `a:prstGeom@prst="rect"`, `a:noFill`, `a:ln/a:noFill`, and `p:txBody/a:bodyPr@wrap@lIns="0"@tIns="0"@rIns="0"@bIns="0"@anchor="t"@rtlCol="0"` (plus `@vert` for vertical text) with `a:noAutofit` and an empty `a:lstStyle`. | P1 | M6 | R |
| SR-IMP-012 | Paragraphs MUST serialize `a:pPr@algn` (`l`, `ctr`, `r`, `just`), `@marL`, `@marR` (for right-aligned and centered paragraphs that are not at the edge or the middle of their block), `@indent`, `@lvl` and `@rtl`, `a:lnSpc/a:spcPts@val` for exact spacing, `a:spcBef/a:spcPts` for extra space before, and bullets as `a:buFont@typeface` with `a:buChar@char` or `a:buAutoNum@type@startAt`; paragraphs in body placeholders without a detected bullet MUST serialize `a:buNone`. | P1 | M6 | R |
| SR-IMP-013 | Runs MUST serialize `a:rPr@lang@sz@b@i@u@strike@baseline@spc@dirty="0"`, a fill (`a:solidFill` or `a:gradFill`), `a:ln` for stroked render modes, `a:latin@typeface` and, when the run contains such text, `a:ea`, `a:cs` or `a:sym`, and `a:hlinkClick`; `a:t` MUST drop characters not allowed in XML 1.0. | P1 | M6 | R |
| SR-IMP-014 | Underline MUST serialize `u="sng"`, strikethrough `strike="sngStrike"`, superscript and subscript `baseline` as rise divided by the main size × 100,000 (clamped to ±100,000), and character spacing `spc` in hundredths of a point. | P1 | M6 | R |
| SR-IMP-015 | Line breaks inside a paragraph MUST serialize `a:br` with the `a:rPr` of the preceding run. | P1 | M6 | R |
| SR-IMP-016 | External links MUST use an external hyperlink relationship; slide jumps `a:hlinkClick@action="ppaction://hlinksldjump"` with a relationship to the target slide part; and named actions `action="ppaction://hlinkshowjump?jump=nextslide"` (`previousslide`, `firstslide`, `lastslide`) without a relationship target. | P1 | M6 | R |
| SR-IMP-017 | Transparent link shapes MUST serialize a `rect` `p:sp` with a white `a:solidFill` of `a:alpha@val="0"` (a shape with `a:noFill` reacts to clicks at its outline only), `a:ln/a:noFill` and `p:cNvPr/a:hlinkClick`, named `Link n`. | P1 | M6 | R |
| SR-IMP-018 | Detected tables MUST serialize `p:graphicFrame` with `a:graphicData@uri` for tables, `a:tbl/a:tblPr` (`@firstRow` for header rows, no `a:tableStyleId`), `a:tblGrid/a:gridCol@w`, `a:tr@h`, and `a:tc` (`@gridSpan`, `@rowSpan`, `@hMerge`, `@vMerge`) with `a:txBody` and `a:tcPr@marL@marR@marT@marB@anchor` plus `a:lnL`, `a:lnR`, `a:lnT`, `a:lnB` and the cell fill. | P1 | M6 | R |
| SR-IMP-019 | Shape names MUST be `Freeform n`, `Rectangle n`, `Oval n`, `Straight Connector n`, `Picture n`, `TextBox n`, `Table n` and `Link n`, n being the shape ID. | P1 | M6 | R |
| SR-IMP-020 | Decorative marking and alt text MUST use the decorative extension and `descr` attribute mapping of [09](09-shapes-geometry.md). | P2 | M6 | R |
| SR-IMP-021 | Provenance tags MUST serialize through `p:custDataLst/p:tags@r:id` to a tags part with one `p:tag@name@val` per key ([07](07-document-model.md)). | P2 | M6 | R |
| SR-IMP-022 | Imported document information MUST serialize to `dc:title`, `dc:creator`, `dc:subject`, `cp:keywords`, `dcterms:created` and `dcterms:modified` (W3CDTF, UTC) in the core properties part. | P2 | M6 | R |
| SR-IMP-023 | Comments from sticky notes and sections from outlines MUST serialize as the modern comments and section list of [07](07-document-model.md). | P3 | M6 | R |

### 5.2 HTML and CSS to DrawingML text

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-IMP-060 | `b`, `strong` and `font-weight` of 600 or more, `bold` or `bolder` MUST set `a:rPr@b="1"`; weights of 500 or less, `normal` and `lighter` MUST set `b="0"` where the inherited value is bold. | P1 | M6 | U |
| SR-IMP-061 | `i`, `em`, `cite`, `var`, `dfn` and `font-style: italic` or `oblique` MUST set `i="1"`, and `normal` MUST set `i="0"` where the inherited value is italic. | P1 | M6 | U |
| SR-IMP-062 | `u`, `ins` and `text-decoration-line: underline` MUST set `u="sng"`, with `text-decoration-style` `double`, `dotted`, `dashed` and `wavy` giving `dbl`, `dotted`, `dash` and `wavy`, thicknesses of 2 px or more giving the heavy variants, and `none` giving `u="none"`. | P1 | M6 | U |
| SR-IMP-063 | `s`, `strike`, `del` and `line-through` MUST set `strike="sngStrike"`, and a double line-through MUST set `dblStrike`. | P1 | M6 | U |
| SR-IMP-064 | `sup` and `vertical-align: super` MUST set `baseline="30000"`, `sub` and `vertical-align: sub` MUST set `baseline="-25000"`, lengths and percentages MUST convert to percent of the font size clamped to ±100,000, and `baseline` MUST set 0. | P1 | M6 | U |
| SR-IMP-065 | `font-size` MUST set `sz` in hundredths of a point, rounded to a multiple of 10 and clamped to 100–400,000. | P1 | M6 | U |
| SR-IMP-066 | `font-family` MUST set `a:latin@typeface` (and `a:ea` or `a:cs` for text in those scripts) to the family returned by `ChooseFontFamily`, else the first non-generic family; generic families MUST map to `+mn-lt` for `system-ui`, `ui-sans-serif` and `sans-serif`, and to Times New Roman, Courier New, Comic Sans MS and Impact for `serif`, `monospace`, `cursive` and `fantasy`. | P1 | M6 | U |
| SR-IMP-067 | `color` MUST set `a:solidFill/a:srgbClr` with `a:alpha` when alpha is below 1, `transparent` MUST set alpha 0, and `currentcolor` MUST use the inherited color. | P1 | M6 | U |
| SR-IMP-068 | `background-color` on inline content and `mark` MUST set `a:highlight/a:srgbClr` (opaque), and `background-color` on blocks MUST be ignored with `PS3131`. | P1 | M6 | U |
| SR-IMP-069 | `letter-spacing` MUST set `spc` in hundredths of a point, `normal` setting 0. | P1 | M6 | U |
| SR-IMP-070 | `text-transform: uppercase` MUST set `cap="all"`, `font-variant: small-caps` and `font-variant-caps` small or all-small caps MUST set `cap="small"`, and `lowercase` and `capitalize` MUST transform the text at import with invariant casing (word starts by UAX #29). | P1 | M6 | U |
| SR-IMP-071 | `text-align` MUST set `algn`: `left` and LTR `start` to `l`, `right` and LTR `end` to `r`, `center` to `ctr`, `justify` to `just`, with `start` and `end` swapped in RTL paragraphs. | P1 | M6 | U |
| SR-IMP-072 | `line-height` MUST set `a:lnSpc`: a number n as `a:spcPct@val` = n / 1.2 × 100,000, a percentage likewise, a length as `a:spcPts`, and `normal` as no element. | P1 | M6 | U |
| SR-IMP-073 | Vertical margins and padding of blocks MUST set `a:spcBef` and `a:spcAft` in points, adjacent margins collapsing to the larger value. | P1 | M6 | U |
| SR-IMP-074 | The cumulative `margin-left` and `padding-left` of ancestors (including list indentation) MUST set `marL` and `text-indent` MUST set `indent` (EMU, negative allowed); list items MUST use a hanging indent of 342,900 EMU unless CSS sets one. | P1 | M6 | U |
| SR-IMP-075 | `direction: rtl` and `dir="rtl"` MUST set `a:pPr@rtl="1"`, and `lang` and `xml:lang` MUST set `a:rPr@lang`. | P1 | M6 | U |
| SR-IMP-076 | List markers MUST map as follows: `disc` to `a:buChar@char` U+2022 in Arial, `circle` to `o` in Courier New, `square` to U+25AA in Arial, nested `ul` cycling disc, circle, square; `decimal` and `type="1"` to `a:buAutoNum@type="arabicPeriod"`, `lower-alpha` and `a` to `alphaLcPeriod`, `upper-alpha` and `A` to `alphaUcPeriod`, `lower-roman` and `i` to `romanLcPeriod`, `upper-roman` and `I` to `romanUcPeriod`, `none` to `a:buNone`, other counter styles to `arabicPeriod` with `PS3131`, and `ol@start` to `@startAt`. | P1 | M6 | U |
| SR-IMP-077 | `h1` to `h6` MUST set bold, sizes of 2, 1.5, 1.17, 1, 0.83 and 0.67 em, and space before and after of 0.67, 0.83, 1, 1.33, 1.67 and 2.33 em. | P1 | M6 | U |
| SR-IMP-078 | `a@href` MUST set `a:rPr/a:hlinkClick@r:id` to an external hyperlink relationship with `@tooltip` from `title`. | P1 | M6 | U |
| SR-IMP-079 | `blockquote` and `dd` MUST add 381,000 EMU (40 px) to `marL` per nesting level. | P1 | M6 | U |
| SR-IMP-080 | `small` and `big` MUST scale the font size by 1/1.2 and 1.2, and `mark` MUST set the highlight to `FFFF00` and the text color to black. | P1 | M6 | U |
| SR-IMP-081 | Table shapes from HTML (FR-IMP-385) MUST serialize as SR-IMP-018 with `th` cells bold, `colspan` as `gridSpan` and `hMerge`, `rowspan` as `rowSpan` and `vMerge`, `background-color` as `a:tcPr/a:solidFill`, borders `solid`, `dashed`, `dotted` and `double` as solid, `dash`, `sysDot` and compound `dbl` lines, `vertical-align` as `anchor`, and `padding` as cell margins. | P2 | M6 | R |
| SR-IMP-082 | Pictures from HTML (FR-IMP-386) MUST serialize as SR-IMP-009 with `descr` from `alt`, and `alt=""` MUST set the decorative mark. | P2 | M6 | R |

### 5.3 SpreadsheetML to the model

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-IMP-100 | The workbook part MUST map `x:sheets/x:sheet@name@sheetId@state@r:id` to worksheets, `x:workbookPr@date1904` to the date system, and `x:definedNames/x:definedName@name@localSheetId@hidden` to defined names, with built-in `_xlnm.` names exposed without the prefix. | P1 | M6 | U |
| SR-IMP-101 | Worksheets MUST map `x:sheetFormatPr@defaultRowHeight@defaultColWidth@baseColWidth@zeroHeight`, `x:cols/x:col@min@max@width@hidden@customWidth@outlineLevel@collapsed`, and `x:sheetData/x:row@r@ht@hidden@customHeight` with `x:c@r@s@t`, `x:v`, `x:f@t@ref@si` and `x:is`; `x:dimension@ref` MUST be used only as a hint. | P1 | M6 | U |
| SR-IMP-102 | Rows and cells without `@r` MUST take the position after the previous row or cell. | P1 | M6 | U |
| SR-IMP-103 | Shared strings MUST map `x:sst/x:si` with `x:t` or `x:r/x:rPr/x:t` runs, honouring `xml:space` and decoding `_xHHHH_` escapes. | P1 | M6 | U |
| SR-IMP-104 | Styles MUST map `x:numFmts/x:numFmt@numFmtId@formatCode`; fonts (`x:b`, `x:i`, `x:strike`, `x:u@val` with `single`, `double`, `singleAccounting`, `doubleAccounting`, `x:vertAlign@val`, `x:sz@val`, `x:color`, `x:name@val`, `x:scheme@val` to theme fonts); fills (`x:patternFill@patternType` with `x:fgColor` and `x:bgColor`, `x:gradientFill@type@degree@left@right@top@bottom` with `x:stop@position`); borders (`x:left`, `x:right`, `x:top`, `x:bottom`, `x:start`, `x:end`, `x:diagonal` with `@style` and `x:color`, `@diagonalUp`, `@diagonalDown`); and `x:cellXfs/x:xf@numFmtId@fontId@fillId@borderId` with `x:alignment@horizontal@vertical@wrapText@indent@textRotation@readingOrder`. | P1 | M6 | U |
| SR-IMP-105 | Cell alignment MUST map to table cells: horizontal `left` and `fill` to `algn="l"`, `center` and `centerContinuous` to `ctr`, `right` to `r`, `justify` to `just`, `distributed` to `dist`, `general` by FR-IMP-442; vertical `top`, `center` and `bottom` to `anchor` `t`, `ctr` and `b`, `justify` and `distributed` to `t`; `indent` n to `marL` of n × 9 pt; `readingOrder="2"` to RTL paragraphs. | P1 | M6 | U |
| SR-IMP-106 | `textRotation` MUST map 0 to horizontal, 90 to `vert="vert270"`, 180 to `vert="vert"` and 255 to `vert="wordArtVert"`, and other angles to horizontal with `PS3155`. | P1 | M6 | U |
| SR-IMP-107 | Border styles MUST map to lines by the table in section 5.4, `none` to `a:noFill`, and colors by FR-IMP-422. | P1 | M6 | U |
| SR-IMP-108 | Pattern fills MUST map to `a:pattFill@prst` by the table in section 5.4 with `fgColor` as `a:fgClr` and `bgColor` as `a:bgClr`, and solid fills to `a:solidFill` of `fgColor`. | P1 | M6 | U |
| SR-IMP-109 | The workbook theme part MUST be read with the theme reader of [08](08-themes-styles.md) for color and font resolution. | P1 | M6 | U |
| SR-IMP-110 | Drawings MUST map `xdr:twoCellAnchor` (`xdr:from` and `xdr:to` with `xdr:col`, `xdr:colOff`, `xdr:row`, `xdr:rowOff`), `xdr:oneCellAnchor` with `xdr:ext@cx@cy`, and `xdr:absoluteAnchor` with `xdr:pos` and `xdr:ext`, each holding `xdr:graphicFrame` with `xdr:cNvPr@id@name@descr` and `a:graphicData` that contains `c:chart@r:id`, or `mc:AlternateContent` whose choice holds `cx:chart@r:id`. | P1 | M6 | U |
| SR-IMP-111 | Chart sheets MUST map `x:chartsheet/x:drawing@r:id` to their drawing's single chart. | P1 | M6 | U |
| SR-IMP-112 | An imported chart MUST replace the source `c:externalData` with a relationship to its new embedded package `/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xlsx` and `c:autoUpdate@val="0"`, or omit it under `EmbeddedWorkbookPolicy.None`, and MUST copy `c:userShapes` drawings. | P1 | M6 | R |
| SR-IMP-113 | Table parts MUST map `x:tableParts/x:tablePart@r:id` to `x:table@name@displayName@ref@headerRowCount@totalsRowCount` with `x:tableColumns/x:tableColumn@name`. | P2 | M6 | U |
| SR-IMP-114 | Tables imported from a range MUST serialize as SR-IMP-018 with `a:tr@h` from the scaled row height, run properties from the cell font, `a:tcPr@anchor@vert` from the alignment, and margins `marL` and `marR` of 45,720 EMU and `marT` and `marB` of 0. | P1 | M6 | R |
| SR-IMP-115 | `Workbook.FromCsv` MUST produce one worksheet named `CsvOptions.SheetName` (default `Sheet1`) whose cells use the `General` format. | P2 | M6 | U |
| SR-IMP-116 | Provenance tags of imported tables and charts MUST serialize under `p:nvGraphicFramePr/p:nvPr/p:custDataLst`. | P2 | M6 | R |

### 5.4 Border and pattern tables

| Excel border style | Width | Dash | Compound |
|---|---|---|---|
| `hair` | 0.25 pt | `sysDot` | `sng` |
| `thin` | 0.75 pt | `solid` | `sng` |
| `medium` | 1.5 pt | `solid` | `sng` |
| `thick` | 2.25 pt | `solid` | `sng` |
| `dashed` | 0.75 pt | `dash` | `sng` |
| `dotted` | 0.75 pt | `sysDot` | `sng` |
| `double` | 2.25 pt | `solid` | `dbl` |
| `mediumDashed` | 1.5 pt | `dash` | `sng` |
| `dashDot` | 0.75 pt | `dashDot` | `sng` |
| `mediumDashDot` | 1.5 pt | `dashDot` | `sng` |
| `dashDotDot` | 0.75 pt | `sysDashDotDot` | `sng` |
| `mediumDashDotDot` | 1.5 pt | `sysDashDotDot` | `sng` |
| `slantDashDot` | 1.5 pt | `dashDot` (`PS3156`) | `sng` |

| Excel pattern | DrawingML `prst` | Excel pattern | DrawingML `prst` |
|---|---|---|---|
| `gray0625` | `pct5` | `darkHorizontal` | `dkHorz` |
| `gray125` | `pct10` | `darkVertical` | `dkVert` |
| `lightGray` | `pct25` | `darkDown` | `dkDnDiag` |
| `mediumGray` | `pct50` | `darkUp` | `dkUpDiag` |
| `darkGray` | `pct75` | `darkGrid` | `smCheck` |
| `lightHorizontal` | `ltHorz` | `darkTrellis` | `trellis` |
| `lightVertical` | `ltVert` | `lightGrid` | `smGrid` |
| `lightDown` | `ltDnDiag` | `lightTrellis` | `smCheck` |
| `lightUp` | `ltUpDiag` | `solid` | solid fill |

## 6. Behaviour and algorithms

### 6.1 Page-to-slide transform

For the selected page box (x0, y0, x1, y1) after normalization, user unit u and rotation r:

1. Unrotated page size: w = (x1 − x0) · u, h = (y1 − y0) · u. Page point p maps to q = ((p.x − x0) · u, (y1 − p.y) · u), origin top-left, y down.
2. Rotation (clockwise as displayed): r = 0: (x, y); r = 90: (h − y, x); r = 180: (w − x, h − y); r = 270: (y, w − x). Rotated size (W, H) is (w, h) for 0 and 180, (h, w) for 90 and 270.
3. Fit into the slide (SW, SH) in points: `Contain` s = min(SW/W, SH/H), offset ((SW − sW)/2, (SH − sH)/2); `Cover` s = max(SW/W, SH/H) with the same centering; `Stretch` sx = SW/W, sy = SH/H, offset 0; `None` s = 1, offset 0.
4. EMU = round(points × 12,700), away from zero at .5, applied once to final shape coordinates.

The composite transform is kept as a `double` affine matrix per page. Glyph, path and image geometry are transformed by it before any shape is built.

### 6.2 Repair

1. Scan from offset 0 for `N G obj` headers. Record (number, generation, offset), keeping the last occurrence of each number.
2. Record every `trailer` dictionary and every `/Type /XRef` stream. Decode every `/Type /ObjStm` and register its objects, unless a direct object with the same number appears after it.
3. Merge trailers newest first. When `/Root` is missing, choose the `/Type /Catalog` dictionary with a `/Pages` entry whose page tree has the most pages, the last one on ties.
4. When `/Encrypt` is referenced but missing, search for a dictionary with `/Filter /Standard`. If none is found, the document is unreadable (`CorruptDocumentException`).
5. Report `PS3101` once, with the number of objects recovered.

### 6.3 Color conversion

- DeviceGray to RGB: r = g = b = gray. DeviceCMYK without an output intent: red = 1 − min(1, c + k), green = 1 − min(1, m + k), blue = 1 − min(1, y + k) (ISO 32000-2 §10.4.2). This is the built-in approximation of FR-IMP-140.
- CalGray, CalRGB and Lab: compute XYZ with the space's parameters (CalRGB: XYZ = Matrix × (A^GR, B^GG, C^GB); Lab: the CIE inverse with the white point), adapt to D65 with the Bradford matrix, convert to linear sRGB and apply the sRGB transfer function, clipping to [0, 1].
- Rendering intents are ignored; relative colorimetric is assumed.
- All conversions produce 8-bit sRGB by rounding half up from `double`.

### 6.4 JPEG 2000 and JBIG2 decoders

JPEG 2000 (ISO/IEC 15444-1): raw codestreams and JP2 files with `jp2h`, `ihdr`, `colr` (enumerated sRGB, greyscale and sYCC, and restricted ICC profiles), `pclr`, `cmap` and `cdef` (alpha channels) boxes; every progression order; tiles, tile-parts, precincts and code-block styles (bypass, reset, termination on each pass, vertically causal, segmentation symbols); the MQ decoder and EBCOT tier-1 and tier-2; reversible 5/3 and irreversible 9/7 wavelets; RCT and ICT; ROI max-shift; sub-sampled components; up to 16 bits per component; and decoding to a reduced resolution level when the target pixel budget is smaller than the image. The resolution is the highest whose pixels fit into `MaxImagePixels`, counting each four components as one pixel (`PS3119`). An `/Indexed` colour space of the image dictionary takes the samples unscaled and without the palette of the file; all other samples are scaled to 8 bits, or to 16 when a colour channel has more. Part 2 extensions, components of more than 16 bits and high-throughput coding are not supported (`PS3113`).

JBIG2 (ISO/IEC 14492), embedded organization as PDF uses it: page information, end of stripe, immediate and intermediate generic regions (MQ templates 0–3 with typical prediction, and MMR through the Group 4 decoder), generic refinement regions, symbol dictionaries and text regions (standard Huffman tables B.1–B.15 and custom tables), pattern dictionaries and halftone regions, and the combination operators OR, AND, XOR, XNOR and REPLACE. The extended template of Amendment 2 and the coloured regions of Amendment 3 are not supported; such regions are left out (`PS3106`).

Both decoders draw on a work budget that follows from `MaxImagePixels`, so that counts in small headers (tiles, layers, precincts, symbols, grid cells) cannot cause unbounded work; reaching it ends the decoding with `PS3119`. JBIG2 has no lower resolutions: a page of up to four times `MaxImagePixels` is decoded in full as single bits and then reduced like other images; rows beyond that are left out.

### 6.5 Text reconstruction

1. **Glyph boxes.** Each glyph has a baseline origin o, an advance vector a and an effective size s in slide space. Its box spans from o to o + a along the baseline and from the descent to the ascent across it (the font's values, or −0.2 s and 0.8 s).
2. **Words.** Consecutive glyphs on a line belong to one word when the gap between the end of one advance and the next origin is at most τw = max(0.1 s, 0.4 ws), where ws is the font's space width (0.25 s when unknown). A larger gap inserts a space unless the source already has one. In a line with space glyphs a gap without one needs at least 0.24 s, because it is more often a gap between spaced-out letters; in a line without any, gaps that are alike and narrower than a space raise the threshold to 1.5 times their median. Glyphs overlapping by more than 0.7 of their advance at the same position are duplicates; an advance counts as at least 0.5 s, so that the narrow letters of a shadow are recognized like the wide ones.
3. **Lines.** Glyphs with the same direction and baseline angle are sorted by their perpendicular baseline offset. Glyphs join a line when the baseline offset differs by at most 0.25 · min(s1, s2), or when a smaller glyph's box overlaps the line's box vertically by at least half (superscripts and subscripts), and when the gap along the baseline is at most 3 s. Larger gaps split the line into segments, unless a single space glyph fills the gap. In vertical text all characters stand on the middle of the column. Three or more wide characters that follow each other in the content, one mark each, and stand under each other are a column of vertical text that was written with a horizontal font.
4. **Blocks.** A recursive XY-cut splits the page's line segments by the widest empty band: vertical bands at least max(1.5 × median size, 10 pt) wide that span the region, or horizontal bands at least 1.5 × the median line pitch high. The widest band wins, vertical bands on ties. A vertical band that is narrower than the gap that splits lines counts when it goes through at least 3 lines and both sides are at least 5 s wide. Leaves are blocks, ordered top to bottom and then left to right (right to left when most lines are right-to-left).
5. **Paragraphs.** Within a block, a new paragraph starts when the line pitch exceeds 1.3 × the block's median pitch, when the size changes by more than 15%, when the line starts with a bullet or numbering pattern, when the previous line ends before 85% of the block width and with sentence-final punctuation, or when the alignment changes. Alignment is left when at least 80% of line starts fall within ±0.5 s of the block's left edge, right when line ends do, center when midpoints do while both edges vary, and justified when both edges align on all lines but the last.
6. **Run attributes.** A rule (filled rectangle or stroked line) at most 0.12 s thick, covering at least half a run's width, from 0.05 s above to 0.25 s below the baseline, is an underline. One from 0.2 s to 0.45 s above the baseline is a strikethrough. Glyphs at most 0.8 × the line's main size whose baseline is raised or lowered by at least 0.2 × the main size are superscript or subscript. Extra spacing per glyph beyond the font advance becomes `spc`.
7. **Geometry.** The baseline angle, rounded to 0.1°, becomes the text box rotation, and bounds are computed in the rotated frame.

### 6.6 Editable graphics

1. **Paths.** Subpaths are transformed to slide space. The shape bounds are their bounding box, and local coordinates are relative to its top-left corner. A subpath of four axis-aligned line segments (within 0.01 pt) is a rectangle. Four cubic segments matching the ellipse constant 0.5523 within 0.5% form an ellipse.
2. **Fill-rule normalization.** Closed subpaths are flattened (0.1 pt tolerance) to classify containment and self-intersection. For even-odd fills, subpaths are re-oriented so that orientation alternates with nesting depth, which makes nonzero and even-odd agree. For nonzero fills, nested subpaths of the same orientation, and self-intersecting subpaths, are replaced by their union (`PathGeometry.Union`, [03](03-display-list.md) §4.2). Self-intersecting even-odd subpaths are kept with `PS3122`. The output therefore renders the same under either rule (open question 4).
3. **Clipping.** The clip chain is reduced to a region with a conservative bounding box. A mark whose bounds lie inside the region ignores the clip, and one whose bounds are disjoint from it is dropped. Otherwise, filled paths are intersected with the flattened clip polygon (0.1 pt tolerance, curves becoming line segments), strokes are outlined first and then intersected, images become a freeform shaped like the clip with a picture fill, and text keeps its glyphs (glyphs fully outside are dropped) with `PS3111`.
4. **Image placement.** With unit image coordinates (s, t), t down, slide point = A(s, t) for the composite affine A. Let ex = A(1, 0) − A(0, 0) and ey = A(0, 1) − A(0, 0). When |ex · ey| ≤ 0.001 |ex| |ey|, the rotation is atan2(ex.y, ex.x), the extent is (|ex|, |ey|), the picture is flipped horizontally when ex × ey < 0 (with the rotation adjusted by 180°), and the offset is A(0.5, 0.5) minus half the extent. Otherwise the image is sheared and is resampled into its bounding box (`PS3120`).
5. **Gradients.** The axial axis P0 → P1 is projected on the gradient direction. With t_min and t_max the projections of the shape's extreme corners, a PDF stop at parameter t maps to position (proj(P0 + t (P1 − P0)) − t_min) / (t_max − t_min). The function is sampled at 32 points, refined where the color error exceeds 2/255, and reduced to at most 10 stops by recursive maximum-error simplification. Ends without `/Extend` get transparent pad stops.
6. **Raster approximation.** Only the marks of the affected group or mark are rendered, at `Picture.Dpi` with a transparent background, into a PNG with alpha placed at their bounds.

### 6.7 Tagged PDF and titles

When FR-IMP-109 applies, the structure elements whose content items reference MCIDs on the page define the order and grouping. `Title`, `H` and `H1`–`H6` become heading paragraphs, the first `Title` or `H1` becoming the title block. `P`, `Span`, `Note` and `Caption` become paragraphs. `L`, `LI`, `Lbl` and `LBody` become bulleted or numbered paragraphs with the level of list nesting. `Table`, `TR`, `TH` and `TD` define tables (FR-IMP-333). `Figure` supplies alt text, and `Artifact` content is decorative. Role maps are followed up to 8 steps, stopping at cycles. Content not referenced by the structure tree is appended in XY-cut order.

Without structure, or when the structure of the page has no `Title` or `H1`, the title block is the block in the top 30% of the page with the largest font size, at least 1.3 × the median body size, at most 3 lines and not an artifact (topmost on ties). The title block feeds `SemanticPlaceholders` and the slide title reported in `DeckView`.

### 6.8 `Auto` mode

For each page the importer computes the projected shape count, the fraction of the page area covered by marks that need raster approximation (union of their bounds), and whether the page is image-only. The rule of FR-IMP-277 picks the mode, and the report unit records `ModeUsed` and `FallbackReason` (`shapeLimit`, `rasterArea`, `imageOnly`).

### 6.9 Ruled-table detection

1. Collect rules: stroked segments within 0.5° of horizontal or vertical, and filled rectangles at most 2 pt thick. Merge collinear rules that overlap or are within 1 pt.
2. Build the graph of horizontal and vertical rules that intersect within 1 pt, and take its connected components. Lines thicker than 6 pt are areas and no rules.
3. A component with at least three horizontal and three vertical lines (after clustering coordinates within 1 pt) defines a grid. When all horizontal lines start, or end, at the same place beyond the outermost vertical line, the table is open at that side and the side counts as a vertical line without a border. Rules whose edges are at most 1 pt apart are one line, up to 6 pt in all, and are written as a `dbl` border. A rule that goes on outside of the grid, or covers less than half of every side that it touches, rejects the grid, because it would get lost.
4. Each grid rectangle is a cell. Adjacent cells merge where the rule along their shared edge is missing for more than half of its length; when merged cells are no rectangle the grid is rejected.
5. Text lines are first separated at the grid lines that lie in their spaces, and then assigned to the cell containing their center. A line crossing a grid line with a letter or inside a word rejects the grid (FR-IMP-332), and so does text of another direction inside of it.
6. A filled rectangle becomes the fill of every cell of which it covers at least 0.8, when it covers no other cell in part, and the rules along each cell edge become its borders. A path is consumed as a whole or not at all: a grid that uses only a part of one is rejected, and so is a grid whose fills would hide other content or whose text other content would hide.
7. The alignment of single lines comes from the texts of their column. The first row is a header (`@firstRow`) when its text is bold or its cells are filled and the second row differs. Empty cells in low rows get no vertical margins and a small `a:endParaRPr@sz`, because PowerPoint makes rows higher that have no room for an empty paragraph.
8. A page takes at most 10,000,000 comparisons; beyond that it has no tables (`PS3119`).

### 6.10 HTML flow into slides

1. Parse and style the document into a sequence of blocks (paragraphs with levels) and, for the enhancements, table and picture items.
2. Start at `StartSlide`, or at a new slide created from the layout at `InsertAt`.
3. Each heading of level `SplitAtHeadingLevel` or less starts a new slide (unless the current slide is still empty) and fills its title placeholder.
4. Blocks are appended to the body placeholder. After each block the fit is measured with `TextFit`, or with the capacity estimate (average character width 0.5 em and line height 1.2 em at the effective size).
5. On overflow with `Split`, the last block moves to a continuation slide titled "<title> (cont.)". A block that does not fit an empty body is split at sentence boundaries (`.`, `?`, `!` followed by a space and an uppercase letter or the end, and `。`), then at spaces.
6. With `Shrink`, the body gets normal autofit, with `fontScale` and `lnSpcReduction` from `TextFit` when available.
7. Tables and pictures are placed below the text when the remaining body height fits them at full width, otherwise on a continuation slide.

#### Rules of the HTML import that the tables above leave open

**Blocks and white space.**

- One trailing line break of a paragraph is dropped, as in browsers. U+2028 and U+2029 are line breaks. Characters that XML cannot hold are dropped, lone surrogates become U+FFFD.
- Adjoining margins collapse: the larger one is written on its side, and 0 on the other when both are declared. Margins of `html` and `body` from the user-agent style sheet are never written.
- A paragraph with `bdo` gets the direction only when all of its text is in the element; otherwise PS3130 "bdo".

**Formatting.**

- The `font-size: smaller` of `sub` and `sup` from the user-agent style sheet is not written: the baseline shift makes the text smaller. Percentages of `vertical-align` relate to the line height and then to the font size; other keywords give PS3131 "vertical-align".
- A highlight is the background color of inline text without alpha. Backgrounds of blocks and cells in a text body give PS3131 "background-color".
- `-apple-system` and the `ui-*` families map to the generic families. Without `InheritTargetFormatting`, text with no declared family gets the theme font.
- A `text-decoration` writes only the lines that it draws; `none` writes `u="none"` and no `strike`.

**Lists and links.**

- List items hang by 342,900 EMU; `marL` is at least that. Continuation paragraphs of an item have no bullet and no indentation. Each numbered paragraph declares the start of its sequence; an interruption or a new number starts a new sequence. An `li` without a list is a list of its own.
- A relative link without a base keeps its text only (PS3134, scheme "relative"). The base is `BaseUri`, else `base` (http and https only), else the SourceURL of a clipboard text (http and https only). `file:` resources are read by the resolver only when the base is a `file:` address.
- `q` gets quotation marks.

**Tables and images in text.**

- Rows stand in the order caption, thead, bodies, tfoot. Blocks and nested tables in a cell are separated by spaces.
- An image that cannot be resolved in the mode Pictures becomes its alternative text; without one PS3136 is reported.

**Slides.**

- The title keeps only the author's CSS of its heading, not the size and weight of the user agent. A heading without a title placeholder becomes the first paragraph of the text.
- Text after a table or a picture goes to a continuation slide whatever `Overflow` says, so that the order is kept. A continuation slide has the layout of the slide before it when that has a body.
- The body placeholder is made as high as its text when shapes stand below it, and is removed when it is empty and covered.
- `StartSlide` gets the title of the first heading only when its title and body are vacant; otherwise text is appended.
- `Shrink` always declares `normAutofit`; a scale is written only when a text fit service measures one.
- Without a text fit service the space is estimated with 0.5 em per character and 1.2 em per line.
- A table larger than a slide stays whole and runs over.

**Table shapes.**

- Borders follow `border-collapse: collapse` with the conflict rules of CSS 2.2 section 17.6.2.1; groove, ridge, inset and outset are solid. Backgrounds of rows, groups and the table show through.
- Rows and columns in which no cell starts are left out. A table over `TableLimits` becomes one paragraph per row (PS3130 "table").
- Column widths come from CSS, attributes and `col`, else from the length of the text (4 to 40 characters).

### 6.11 Workbook rules

- Column width (§18.3.1.13): pixels = Truncate(((256 · width + Truncate(128 / MDW)) / 256) · MDW), MDW being the maximum digit width in pixels at 96 DPI; points = pixels · 0.75. The default width is `defaultColWidth`, else `baseColWidth` (default 8) characters plus 5 pixels of padding and gridline.
- Tint (§18.8.19), with HLSMAX = 255: for tint < 0, L' = L · (1 + tint); for tint > 0, L' = L · (1 − tint) + (HLSMAX − HLSMAX · (1 − tint)).
- Date serials, 1900 system: 0 is the fictitious 1900-01-00, 1 to 59 count from 1899-12-31, 60 is the fictitious 1900-02-29, and serials above 60 count from 1899-12-30; 1904 system: days from 1904-01-01. The fraction is the time of day, rounded to the millisecond.
- Theme color indices in SpreadsheetML list lt1 and dk1 (and lt2 and dk2) in the opposite order to the DrawingML color scheme; the swap is applied when resolving.

### 6.12 HTML tree-construction subset

| Insertion mode | Treatment |
|---|---|
| initial, before html, before head, in head, after head | As specified, except that `script`, `style`, `template` and `noscript` (with scripting disabled) are consumed as described in FR-IMP-345 |
| in body | As specified for supported elements; unknown elements act as inline `span` containers; `select`, `form`, `input`, `button`, `object`, `embed`, `iframe`, `frameset` and `video` content is skipped |
| in table, in table body, in row, in cell, in caption, in column group | Simplified: text outside cells is foster-parented into a paragraph before the table; implied `tbody`, `tr` and cell end tags as specified |
| in select, in frameset, after frameset, in template | Content skipped |
| after body, after after body | Trailing content appended to the body |

## 7. Rendering rules

These rules govern the page pictures of the `Picture`, `PictureWithText` and `Auto` modes and the raster approximations of the editable mode. The slides that import creates are rendered by [24](24-scene-construction.md) like any others.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-IMP-001 | Page pictures MUST be rendered by building a display list ([03](03-display-list.md)) from the page content (path marks to `FillPath` and `StrokePath`, image marks to `DrawImage`, text marks to `DrawGlyphRun` or Type 3 sub-lists, group marks to `PushLayer`, clips to `PushClip`) and rasterizing it with the `IRasterIslandRenderer` in options; the importer MUST NOT contain a separate rasterizer. | P1 | M6 | V |
| RR-IMP-002 | The picture size MUST be the mapped page size in inches × `Picture.Dpi` (default 150), reduced uniformly to `Picture.MaxPixels` (default 16,000,000). | P1 | M6 | U |
| RR-IMP-003 | Nonzero and even-odd fill rules MUST be preserved in the display list. | P1 | M6 | V |
| RR-IMP-004 | Zero-width strokes MUST render as display-list hairlines. | P1 | M6 | V |
| RR-IMP-005 | Stroke adjustment, flatness, smoothness, overprint, transfer functions, halftones and rendering intents MUST be ignored. | P1 | M6 | V |
| RR-IMP-006 | Invisible text MUST NOT be drawn, and the clipping render modes MUST draw their glyphs as the matching non-clipping mode. | P1 | M6 | V |
| RR-IMP-007 | Axial and radial shadings MUST become display-list linear and radial gradient paints whose stops follow the function within 1/255 per channel; function-based and mesh shadings MUST be subdivided into flat-shaded patches no larger than one device pixel or differing by at most 2/255 per channel, inside the shading's clip. | P1 | M6 | V |
| RR-IMP-008 | Tiling patterns MUST become display-list pattern paints with the cell as a sub-list, the step and the pattern matrix, and uncolored patterns MUST use the current fill color. | P1 | M6 | V |
| RR-IMP-009 | Soft masks MUST become display-list alpha or luminosity masks from the mask group's sub-list, using `/BC` as the backdrop of luminosity masks. | P1 | M6 | V |
| RR-IMP-010 | Blend modes MUST map one-to-one to the 16 display-list blend modes, and knockout groups MUST render as non-knockout groups. | P1 | M6 | V |
| RR-IMP-011 | Images MUST be sampled with bilinear interpolation, and with the high-quality mode of [03](03-display-list.md) §6.4 when downscaled by more than 2×. | P1 | M6 | V |
| RR-IMP-012 | Page pictures MUST have an opaque white background and be encoded as RGB PNG without alpha (or JPEG at `JpegQuality`), carrying the rendering DPI and the sRGB color space in their metadata. | P1 | M6 | U |
| RR-IMP-013 | With `TextLayer.Visible`, text marks MUST be omitted from the page picture. | P2 | M6 | V |
| RR-IMP-014 | Raster approximations in editable mode MUST render only the affected marks, with a transparent background, into a PNG with alpha cropped to their bounds. | P1 | M6 | V |
| RR-IMP-015 | Flattened annotation appearances MUST render as part of the page content, and hidden optional content MUST NOT render. | P1 | M6 | V |
| RR-IMP-016 | Placeholders for undecodable images MUST render as `BFBFBF` rectangles. | P1 | M6 | V |

## 8. Errors, limits and security

### 8.1 Exceptions

| Exception | When |
|---|---|
| `UnsupportedFormatException` | The source is not a PDF, HTML, workbook or CSV source as the entry point expects |
| `CorruptDocumentException` | A PDF has no usable catalog or page tree after repair; a workbook package lacks its workbook part |
| `EncryptedDocumentException`, `InvalidPasswordException` | Encrypted PDF or workbook without or with a wrong password |
| `FeatureNotSupportedException` | Public-key or unknown PDF security handler (`PS3117`); picture mode without a rasterizer; chart type outside the chart model (`PS3153`) |
| `PowerSharpException` with `PS3118` | PDF permissions deny the requested mode under `PdfPermissionPolicy.Honor` |
| `ResourceLimitExceededException` | A document-wide limit of section 8.2 marked "throws" |
| `ArgumentException` and subclasses | Invalid page selection, range, sheet, chart selector or insertion index |
| `OperationCanceledException` | Cancellation |

### 8.2 Limits

| Limit | Default | On excess |
|---|---|---|
| `PdfImportLimits.MaxFileBytes` | 2 GiB | throws |
| `MaxObjects` | 5,000,000 | throws |
| `MaxXrefSections` (`/Prev` chain length) | 1,000 | remaining sections ignored, `PS3119` |
| `MaxTrailerScanBytes` | 1 MiB | repair |
| `MaxRepairScanBytes` | 2 GiB | throws |
| `MaxObjectNesting` (arrays and dictionaries) | 256 | object truncated, `PS3119` |
| `MaxStringBytes` | 32 MiB | string truncated, `PS3119` |
| `MaxStreamDecodedBytes` | 512 MiB | stream truncated, `PS3119` |
| `MaxTotalDecodedBytes` | 4 GiB per import | throws |
| `MaxDecompressionRatio` (when output exceeds 1 MiB) | 1,000 : 1 | stream truncated, `PS3119` |
| `MaxObjectStreamObjects` (`/N`) | 100,000 | remaining objects ignored, `PS3119` |
| `MaxPages` per import | 10,000 | throws `ResourceLimitExceededException` |
| `MaxPageTreeNodes` | 1,000,000 | throws |
| `MaxOperatorsPerPage` | 10,000,000 | page truncated, `PS3119` |
| `MaxGraphicsStateDepth` | 256 | page truncated, `PS3119` |
| `MaxFormDepth` / `MaxType3Depth` / `MaxPatternDepth` | 32 / 8 / 8 | nested content skipped, `PS3119` |
| `MaxImagePixels` (decoded, per image) | 100,000,000 | downsampled while decoding, `PS3119` |
| `MaxFunctionSamples` / `MaxType4Operations` | 16,777,216 / 100,000 per evaluation | function returns range minimum, `PS3104` |
| `MaxCMapRanges` | 1,000,000 | remaining ranges ignored, `PS3119` |
| `MaxFonts` / `MaxGlyphsPerPage` | 10,000 / 2,000,000 | substitute font / page truncated, `PS3119` |
| `MaxTableCells` | 10,000 | candidate rejected |
| `MaxPathStepsPerPage` | 50,000,000 | the steps of uniting and cutting outlines in the editable mode; the path is kept as it is, without its clip or union (`PS3119`) |
| `HtmlImportLimits.MaxInputChars` | 16,777,216 | throws |
| `MaxNestingDepth` / `MaxAttributesPerElement` | 256 / 1,024 | flattened / extra attributes dropped, `PS3137` |
| `MaxParagraphs` / `MaxSlides` | 100,000 / 1,000 | throws |
| `MaxStyleBytes` (all `<style>` content) | 4 MiB | remaining rules ignored, `PS3131` |
| `MaxResourceBytes` / `MaxResourceCount` | 32 MiB / 256 | resource unresolved, `PS3135` |
| `WorkbookLimits.MaxCellsRead` | 50,000,000 | throws |
| `MaxSharedStrings` / `MaxStyles` | 10,000,000 / 65,000 | throws |
| `MaxFormulaChars` | 8,192 | formula ignored, cached value used |

Package-level limits (ZIP entries, compression ratio, XML depth) come from [05](05-diagnostics-limits-resources.md) and [06](06-packaging.md) and apply to workbooks.

### 8.3 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMP-500 | Every limit of section 8.2 MUST be enforced with its default, MUST be configurable through the limits record of its importer, and MUST behave as the "On excess" column states. | P1 | M6 | U |
| FR-IMP-501 | Import into an existing presentation MUST be atomic: when an exception escapes after content was created, the importer MUST roll back through the operations-engine transaction of [38](38-ai-agent-interface.md), leaving the target's content unchanged. | P1 | M6 | U |
| FR-IMP-502 | Workbook XML MUST be read with the safe XML reader factory of [06](06-packaging.md) (DTDs prohibited, no external resolution), and PDF XMP metadata MUST be parsed the same way. | P1 | M6 | U |
| FR-IMP-503 | Recursion in PDF structures (page tree, form XObjects, Type 3 glyphs, patterns, `usecmap`, `/Extends`, `/Prev`, role maps, outline trees) MUST be guarded by both a depth limit and a visited set. | P1 | M6 | F |
| FR-IMP-504 | Provenance tags and reports MUST NOT contain file paths, user names or URIs with user information; sources MUST be identified by content hash only. | P1 | M6 | U |
| FR-IMP-505 | Each diagnostic code of section 8.4 MUST be registered in the diagnostics code registry of [05](05-diagnostics-limits-resources.md) with severity and a remediation text, and repeated diagnostics MUST be aggregated per page with a count. | P1 | M6 | U |
| FR-IMP-506 | Font programs, ICC profiles and image data from sources MUST be parsed only through bounds-checked readers, and a parse failure MUST affect only the font, profile or image concerned. | P1 | M6 | F |

### 8.4 Diagnostic codes

| Code | Name | Meaning |
|---|---|---|
| PS3101 | PdfXrefRepaired | Cross-reference rebuilt by scanning; {objects} objects recovered |
| PS3102 | PdfStreamLengthCorrected | Stream `/Length` wrong; corrected |
| PS3103 | PdfObjectMissing | Missing, free or cyclic reference read as null |
| PS3104 | PdfSyntaxRecovered | Non-conforming syntax or value tolerated |
| PS3105 | PdfFilterUnsupported | Unknown filter or unavailable external stream: {filter} |
| PS3106 | PdfDecodeError | Corrupt or truncated stream data; partial data used |
| PS3107 | PdfOperatorSkipped | Unknown operator, bad operands or missing resource: {name} |
| PS3108 | PdfFontSubstituted | Font not embedded or unusable; substitute used |
| PS3109 | PdfUnmappedGlyphs | Glyphs without Unicode mapping (count per page) |
| PS3110 | PdfPaintApproximated | Shading or pattern approximated |
| PS3111 | PdfClipApproximated | Clip ignored for partially clipped text or text clip |
| PS3112 | PdfTransparencyApproximated | Blend mode, soft mask or knockout approximated or dropped |
| PS3113 | PdfImageUnsupported | Image could not be decoded; placeholder inserted |
| PS3114 | PdfPageFallback | Page converted with a fallback mode |
| PS3115 | PdfLinkDropped | Link to a page that was not imported |
| PS3116 | PdfOptionalContentHidden | Hidden optional content skipped |
| PS3117 | PdfSecurityUnsupported | Security handler not supported |
| PS3118 | PdfPermissionDenied | Permissions deny the requested mode |
| PS3119 | PdfLimitReached | A limit truncated or skipped content |
| PS3120 | PdfGeometryApproximated | Sheared image or text, or horizontal scaling, approximated |
| PS3121 | PdfActionIgnored | Action or URI scheme not imported |
| PS3122 | PdfFillRuleApproximated | Self-intersecting even-odd fill kept as is |
| PS3123 | PdfStructureUnclear | The structure of the page is unclear; {grids} grids of lines stay drawings, and {lines} lines of text stay in text boxes of their own (information, once per page) |
| PS3130 | HtmlElementIgnored | Element not supported (once per element name) |
| PS3131 | HtmlCssIgnored | CSS property, at-rule or value form not supported (once per name) |
| PS3132 | HtmlCssValueInvalid | Invalid CSS value (once per property) |
| PS3133 | HtmlEncodingFallback | Unknown or failing encoding; fallback used |
| PS3134 | HtmlUrlRejected | URL scheme not allowed: {scheme} |
| PS3135 | ImportResourceUnavailable | External resource not resolved or rejected: {uri}, without user information, query and fragment |
| PS3136 | HtmlImageDropped | Image omitted from a text body |
| PS3137 | HtmlStructureLimited | Nesting or attribute limit reached |
| PS3150 | WorkbookValueMissing | Formula without cached value and not recalculated |
| PS3151 | WorkbookNumberFormatApproximated | Format token not supported |
| PS3152 | WorkbookConditionalFormattingIgnored | Conditional formatting not applied |
| PS3153 | WorkbookChartUnsupported | Pivot source dropped or chart type unsupported |
| PS3154 | WorkbookExternalLink | External data link not followed; caches used |
| PS3155 | WorkbookRotationApproximated | Text rotation not representable |
| PS3156 | WorkbookBorderApproximated | Border style approximated |
| PS3157 | WorkbookRangeClipped | Whole-row or whole-column reference clipped to the used range |

## 9. Non-functional requirements

Budgets are measured with the methodology and reference machine of [35](35-nfr-performance.md), single-threaded after warm-up unless stated.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-IMP-001 | Editable import of a born-digital page with about 3,000 glyphs, 200 paths and 2 images MUST take at most 40 ms. | P2 | M7 | B |
| NFR-IMP-002 | `Picture` import of a US Letter page at 150 DPI with the managed rasterizer MUST take at most 120 ms. | P2 | M7 | B |
| NFR-IMP-003 | Opening a 1,000-page PDF (trailer, cross-reference and page tree, no content interpretation) MUST take at most 150 ms and allocate at most 50 MB. | P2 | M7 | B |
| NFR-IMP-004 | Importing a 500-page PDF MUST keep peak managed memory at most 256 MB above the size of the images kept in the deck, by processing pages one at a time with bounded caches. | P2 | M7 | B |
| NFR-IMP-005 | Page interpretation MAY run in parallel up to `MaxDegreeOfParallelism`, with slide creation serialized in page order, and the result MUST equal sequential import byte for byte. | P2 | M7 | U |
| NFR-IMP-006 | HTML import of a 100 KB document MUST take at most 15 ms, and the tokenizer MUST sustain at least 50 MB/s. | P2 | M7 | B |
| NFR-IMP-007 | Opening and describing a 10 MB workbook MUST take at most 300 ms, importing a 1,000-cell table at most 20 ms, and importing a chart at most 30 ms. | P2 | M7 | B |
| NFR-IMP-008 | Compiled number formats MUST format at least 2,000,000 values per second. | P3 | M7 | B |
| NFR-IMP-009 | All import code MUST be NativeAOT- and trim-compatible, with source-generated JSON and no reflection. | P1 | M6 | C |
| NFR-IMP-010 | Cancellation MUST be observed within 50 ms during PDF interpretation, HTML parsing and workbook reading. | P2 | M6 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-IMP-001 | Lexer and object tests MUST cover every syntax form of ISO 32000-2 §7.2–7.3 and the tolerated malformed variants of section 4.2. | P1 | M6 | U |
| TR-IMP-002 | A test-only PDF builder MUST generate files with classic tables, cross-reference streams, hybrid references, three incremental updates and object streams with `/Extends`, plus damaged variants (truncated, shifted offsets, missing trailer and `startxref`, wrong `/Length`, missing `endobj`), each with expected objects. | P1 | M6 | U |
| TR-IMP-003 | Every filter MUST have reference-vector tests, predictors all PNG types and TIFF predictor 2, CCITT Group 3 and Group 4 fixtures, and JPEG 2000 and JBIG2 fixtures generated at corpus build time by external encoders ([36](36-testing-conformance.md) corpus pipeline). | P1 | M6 | U |
| TR-IMP-004 | Decryption tests MUST cover RC4 40-bit and 128-bit, AESV2, AESV3 revisions 5 and 6, user and owner passwords, `/EncryptMetadata false`, crypt filters and `Identity`, using files from an external encryption tool and from the PDF export of [27](27-pdf-export.md). | P1 | M6 | U |
| TR-IMP-005 | Font tests MUST cover Type 1 in PFB and PFA form with `seac` and flex, bare and CID-keyed CFF, symbolic and nonsymbolic TrueType, Type 3, embedded CMaps with `usecmap`, ToUnicode edge cases and glyph-name mapping, each against expected Unicode text. | P1 | M6 | U |
| TR-IMP-006 | A round-trip suite MUST export the PPTX corpus to PDF ([27](27-pdf-export.md)) and import it in editable mode, requiring at least 99% of characters recovered in order, equal slide and picture counts, and median SSIM at least 0.90 against the source slide renders. | P1 | M6 | R |
| TR-IMP-007 | A PDF import corpus (born-digital from office suites and TeX, scanned, vector-heavy, tagged, multi-column, CJK, RTL, encrypted) MUST be rendered in editable and picture modes and compared with reference renders from the external PDF renderer chosen in [36](36-testing-conformance.md): picture mode median SSIM at least 0.98, editable mode at least 0.90. | P1 | M6 | V |
| TR-IMP-008 | Text reconstruction MUST be scored against ground truth on the born-digital corpus: character error rate at most 0.5%, paragraph F1 at least 0.90, and correct block reading order for at least 95% of multi-column pages (structure tree used where tagged). | P1 | M6 | B |
| TR-IMP-009 | Ruled-table detection MUST reach cell-level precision of at least 0.90 and recall of at least 0.80 on the ruled-table corpus. | P1 | M6 | B |
| TR-IMP-010 | Fuzz harnesses ([36](36-testing-conformance.md)) MUST exist for the PDF lexer and cross-reference reader, object streams, each filter, the content interpreter, the Type 1, CFF and CMap parsers, type 4 functions, the JPEG 2000 and JBIG2 decoders, the HTML tokenizer and tree builder, the CSS parser, the workbook reader, the number-format parser and the CSV parser, and nightly runs MUST report no crash, hang or limit violation. | P1 | M6 | F |
| TR-IMP-011 | The html5lib tokenizer tests for the implemented states (licensed through the corpus pipeline) MUST pass at 98% or more, with every failure listed as a known deviation. | P1 | M6 | U |
| TR-IMP-012 | HTML conversion MUST have snapshot tests of `DeckView` at the `Style` level for every supported element and property, and for clipboard fragments captured from common browsers and word processors by the team. | P1 | M6 | U |
| TR-IMP-013 | Workbook tests MUST use team-made Excel files covering number formats (at least 500 cases with the strings Excel displays), styles, merges, hidden rows and columns, both date systems, rich text, defined names, chart sheets and every chart type of [16](16-charts-model-data.md). | P1 | M6 | U |
| TR-IMP-014 | Every imported chart and table MUST open in PowerPoint without repair, the embedded workbook MUST open in Excel, and chart renders MUST match the chart images Excel exported for the same fixtures at SSIM 0.95 or more. | P1 | M6 | M |
| TR-IMP-015 | Importing the same source twice, and on every Tier 1 RID, MUST produce byte-identical PPTX output. | P1 | M6 | R |
| TR-IMP-016 | Each limit of section 8.2 MUST have a test with an input that exceeds it, asserting the stated behaviour within bounded time and memory. | P1 | M6 | U |
| TR-IMP-017 | Fault-injection tests MUST fail imports after a given number of created shapes and assert that the target's content is unchanged. | P1 | M6 | U |
| TR-IMP-018 | Each import operation MUST have tests for valid apply, every validation error code, dry run and rollback, using the operation test kit of [38](38-ai-agent-interface.md). | P1 | M6 | U |
| TR-IMP-019 | Lint rules PSL3101–PSL3106 MUST have positive and negative fixtures, and their suggested operations MUST be shown to clear or reduce the finding. | P2 | M6 | U |

Epic exit criteria: all P1 rows of this chapter pass; the round-trip, visual and text-accuracy targets of TR-IMP-006 to TR-IMP-009 hold on the corpus; fuzzing is clean for seven consecutive nightly runs; every imported fixture opens in PowerPoint without repair.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Import.PdfImportOptions` | `PdfImportOptions` record used by `PdfImporter.ImportPages`, `ImportPagesAsync` and `CreatePresentation` | FR-IMP-270..282, FR-IMP-330..334 | P1 | `DetectTables` maps to `PdfImportOptions.DetectTables`. The slide-collection members `AddFromPdf` map to `PdfImporter.ImportPages`. PowerSharp adds modes, page selection, fit, text grouping, structure-tree use and OCR hooks. |
| `Import.ExcelWorkbookImporter` | `WorkbookImporter.ImportTable`, `ImportChart`, `Refresh` | FR-IMP-440..461 | P1 | Positions are `Rect2D` values; `embedAllWorkbook` maps to `EmbeddedWorkbookPolicy`; overloads taking paths or streams open a `Workbook` first. |
| `Excel.ExcelDataWorkbook`, `Excel.IExcelDataWorkbook` | `Workbook` with `Worksheet` | FR-IMP-410..426 | P1 | `GetCells(reference, skipHidden)` maps to `GetRange` with `IncludeHidden`; `GetCell` overloads to `Workbook.GetCell` and `Worksheet.GetCell`; `GetChartsFromWorksheet` to `Worksheet.Charts`; `GetWorksheetNames` to `Worksheets`. One sealed class, no interface. |
| `Excel.ExcelDataCell`, `Excel.IExcelDataCell` | `WorkbookCell` (readonly record struct) with `CellValue` | FR-IMP-414..417, FR-IMP-430..436 | P1 | Typed value instead of `object`; `Name` is the A1 address; zero-based `Row` and `Column` in `CellAddress`. |
| `Import.IExternalResourceResolver`, `Import.ExternalResourceResolver` | `IResourceResolver` of [05](05-diagnostics-limits-resources.md), with `data:` URIs resolved by default | FR-IMP-400..404 | P1 | The same resolver serves SVG pictures ([14](14-pictures-imaging.md)) and HTML import; no network access unless the caller's resolver provides it. |
| `Import.IHtmlExternalResolver`, `Import.HtmlExternalResolver` | `IResourceResolver` of [05](05-diagnostics-limits-resources.md) | FR-IMP-400..404 | P1 | Obsolete in the inventory; no separate HTML resolver type. The paragraph-collection and slide-collection `AddFromHtml` and `InsertFromHtml` members map to `HtmlImporter.ImportParagraphs` and `ImportSlides` (`useSlideWithIndexAsStart` to `StartSlide`). |

## 12. AI surface

### 12.1 `DeckView` fields

Imported content is ordinary slides, shapes, tables and charts, so it appears through the fields of the owning chapters at every detail level. Import adds one field at the `Full` level: `origin` on slides and shapes that carry provenance tags.

```json
{ "ref": "slide:263/shape:14", "origin": { "kind": "pdf", "source": "9f2c41aa", "page": 3, "importerVersion": "1.0.0" } }
{ "ref": "slide:270/shape:5",  "origin": { "kind": "workbook", "source": "51d0e7c3", "range": "Sales!A1:F12" } }
{ "ref": "slide:271/shape:2",  "origin": { "kind": "workbook", "source": "51d0e7c3", "sheet": "Sales", "chart": "Chart 2" } }
```

`source` is the first 8 hex digits of the source's SHA-256. `importerVersion` is written for every kind. Import adds no ref steps.

### 12.2 Source views

`PdfImporter.Inspect` (section 3.5) and `Workbook.Describe` (FR-IMP-424) return JSON documents with published schemas. Agents call them through the `describe_import_source` tool of [39](39-ai-services-mcp.md) before choosing a mode, a page selection, a range or a chart. Text from sources (titles, sheet names, chart names) is document content and follows [38](38-ai-agent-interface.md) §5.4.

### 12.3 Operations

`SourceRef` is one of `{ "blob": "<sha256>" }` (registered by the host, or 8 to 64 hexadecimal digits of the hash of a blob in the presentation, with or without `blob:`), `{ "dataUri": "data:…" }` (within the request size limit) or `{ "path": "…" }` (resolved by the host's resolver; sandboxed by the MCP server). `Bounds` is the bounds object of the shape operations of [09](09-shapes-geometry.md). Every operation returns the created refs and its `ImportReport` in the per-operation details.

| Operation | Parameters (type, range, default) | Validation and errors |
|---|---|---|
| `importPdfPages` | `source` SourceRef; `pages` string selection (default `"all"`); `mode` `editable`, `picture`, `pictureWithText` or `auto` (default `editable`); `position` integer 0 to slide count (default append); `layout` layout ref; `fit` `contain`, `cover`, `stretch` or `none`; `resizeSlides` boolean; `textGrouping` `lines`, `paragraphs` or `blocks`; `textMode` `editable`, `outlines` or `hybrid`; `detectTables` boolean (false); `semanticPlaceholders` boolean (false); `recordProvenance` boolean (true) | Source unavailable `PSA3101`; not a PDF or corrupt `PSA3102`; encrypted `PSA3103`; selection malformed or out of range `PSA3104`; permissions deny the mode `PSA3105`; more than 200 pages per operation `PSA3110`; picture mode without a rasterizer in the host `PSA3113`; layout not found `PSA3803` |
| `importHtml` | `target` ref to a shape with a text body or its `text` step; `html` string up to 1 MiB, or `source` SourceRef; `insert` `append`, `replace` or `at` (default `append`); `paragraph` integer for `at`; `baseUri` string; `images` `ignore` or `altText`; `inheritFormatting` boolean (true) | Target missing `PSA3803`; target without a text body `PSA3804`; `paragraph` out of range `PSA3806`; input larger than 1 MiB `PSA3110`; source problems `PSA3101`/`PSA3102` |
| `importHtmlSlides` | `html` or `source`; `position` integer; `startSlide` slide ref; `layout` layout ref; `splitAtHeading` integer 0–6 (default 1); `overflow` `split`, `shrink` or `none`; `tablesAsShapes` boolean (true); `images` `ignore`, `altText` or `pictures` | Layout without a body placeholder `PSA3111`; more than 200 slides produced `PSA3110`; plus the errors of `importHtml` |
| `importWorkbookTable` | `source` SourceRef; `range` string (A1 reference or defined name); `slide` slide ref; `bounds` Bounds (optional); `applyCellStyles` boolean (true); `firstRowIsHeader` boolean or null; `includeHidden` boolean (false); `recordProvenance` boolean (true). The source can also be CSV, by media type or extension | Workbook encrypted `PSA3103`; sheet not found `PSA3106` (with the sheet names in `expected`); range malformed or multi-area `PSA3107`; more than 10,000 cells `PSA3108` |
| `importWorkbookChart` | `source` SourceRef; `sheet` string; `chart` string name or integer index; `slide` slide ref; `bounds` Bounds (optional); `embedWorkbook` `full`, `referencedRanges` or `none` (default `full`); `themeColors` `destination` or `source`; `refreshCaches` boolean (true); `recordProvenance` boolean (true) | Sheet not found `PSA3106`; chart not found `PSA3109` (with the chart names in `expected`); unsupported chart type `PSA3102` |
| `refreshImported` | `target` ref to a table or chart; `source` SourceRef; `reapplyStyles` boolean (false) | Target without provenance tags, or source of a different kind `PSA3114`; range or chart no longer present `PSA3107`/`PSA3109`; more than 10,000 cells `PSA3108` |
| `mergeTextBoxes` | `targets` array of 2–100 shape refs on one slide; `order` `reading` or `given` (default `reading`; hidden text boxes come last) | A target missing `PSA3803`; not a text box, inside a different group, or on another slide `PSA3112` |

The operations of the HTML import:

- `importHtml` has `overrideLocks` as the other text operations. `images` does not take `pictures` there (PSA3805).
- The limit of 200 slides is checked by importing into a copy when the text has more than 800 characters.
- The hosts add `HtmlImportOperationModule.Instance` and `PdfImportOperationModule` themselves (FR-IMP-470). A host that can draw pages gives its rasterizer to `PdfImportOperationModule.Create`; without one the modes `picture` and `pictureWithText` are refused (PSA3113). A layout that is not found gives PSA3803 for a ref and PSA0712 for a name or a type. `ImportOperations.Registry` of `PowerSharp.Conversion` has the operations of the core and of both packages, with the managed rasterizer; the command line and the MCP server use it. The MCP server resolves `path` through its sandbox (spec 39), and the command `apply` in the folder of the batch and below it (the current folder when the batch comes from the standard input). Both do so for the import operations and `describe_import_source` only; pictures, media and links by path stay refused.

### 12.4 Operation error codes

| Code | Meaning | Hint given to the agent |
|---|---|---|
| PSA3101 | Import source unavailable | Name a blob registered by the host, a `data:` URI, or a path inside the allowed roots |
| PSA3102 | Source invalid or unsupported | Check the source kind with `describe_import_source` |
| PSA3103 | Source is encrypted | Ask the user to supply the password to the host; agents never pass passwords |
| PSA3104 | Page selection invalid | Use one-based pages within the page count reported by `describe_import_source` |
| PSA3105 | PDF permissions deny the mode | Use `picture` mode if printing is allowed, or ask for the owner password |
| PSA3106 | Worksheet not found | Choose one of the names in `expected` |
| PSA3107 | Cell range invalid | Use a single-area A1 reference or a defined name |
| PSA3108 | Cell range too large | Import a smaller range or split it across slides |
| PSA3109 | Chart not found | Choose one of the chart names in `expected` |
| PSA3110 | Input too large for one operation | Split the import into several operations |
| PSA3111 | Layout unsuitable | Pick a layout with a body placeholder from `describe_template` |
| PSA3112 | Text boxes cannot be merged | Merge text boxes of one slide and one group only |
| PSA3113 | Mode unavailable in this host | Use `editable` mode |
| PSA3114 | Target not refreshable | Re-import with `recordProvenance: true` |

### 12.5 Lint rules

| Rule | Severity | Package | Checks | Threshold (default) | Suggested fix |
|---|---|---|---|---|---|
| PSL3101 | info | core | Slide created by PDF import holds many shapes | more than 500 shapes | Text only: import the page again with `mode: "pictureWithText"`. The finding names the page and has no suggested operation, because `importPdfPages` is in another package and the presentation does not hold the source file |
| PSL3102 | warning | core | Text contains U+FFFD or private-use characters produced by import | 1 or more | Text only, as PSL3101: import the page again with `textMode: "outlines"` or `"hybrid"` |
| PSL3103 | info | core | Fragmented text: adjacent single-line text boxes with the same formatting that read as one paragraph or column | 3 or more boxes | `mergeTextBoxes` with those targets |
| PSL3104 | info | core | Imported page picture without a text layer (not searchable) | any | Text only, as PSL3101: import again with `mode: "pictureWithText"` (with an OCR-capable host) |
| PSL3105 | info | core | Chart imported without an embedded workbook (data not editable) | any | Text only: import again with an embedded workbook; `refreshImported` has no member for it |
| PSL3106 | info | core | Imported text uses a font that was substituted on import: the import of a PDF page writes the names of the fonts it replaced into the slide tag `PowerSharp.Import.SubstitutedFonts`, which the rule reads | any | `formatText` with a theme font |

PSL3810 ([38](38-ai-agent-interface.md)) covers missing alt text on imported pictures.

## 13. Open questions

1. Contract for whole-page rasterization: use `IRasterIslandRenderer` from the display-list contract, or add a reference from `PowerSharp.Import.Pdf` to `PowerSharp.Rendering`. Default: the interface. Decided by E03 and E25 with E31.
2. Bundled Adobe data: the Adobe Glyph List and the predefined CMap and CID-to-Unicode resources (BSD-3-Clause), and the Core 14 AFM metrics. Default: bundle the AGL and the CMap resources with notices in THIRD-PARTY-NOTICES; use substitute-font metrics instead of AFM files. Owner decides. Tracked as D-079.
3. Location of the JPEG 2000 and JBIG2 decoders: internal to `PowerSharp.Import.Pdf` or public codecs in `PowerSharp.Imaging`. Default: internal. Decided by E14 and E31.
4. PowerPoint's fill rule for custom geometry with several subpaths. Default: always normalize (section 6.6.2), which is correct under either rule; E31 measures PowerPoint and LibreOffice renders to see whether normalization can be skipped.
5. Default mode for scanned documents in `CreatePresentation`. Default: `Editable`, with `Auto` recommended in docs. Epic decides.
6. Final namespace of the workbook types. Resolved by D-006 (docs/api/namespaces.md C6): `PowerSharp.Spreadsheet.Import`; `PowerSharp.Spreadsheets` is dropped.
7. HTML tables in text-body import: tab-separated paragraphs (default) or a table shape created next to the text body. Epic decides.
8. Default `PdfPermissionPolicy`. Default: `Honor`. Owner decides. Tracked as D-080.
9. Legacy XLS (BIFF8) workbooks for Excel import. Default: not supported (P3). Owner decides. Tracked as D-081.
10. Sharing encoding tables and filter code with the PDF writer of [27](27-pdf-export.md) through source-linked internal files under `src/Shared/Pdf/`. Default: share tables only. Decided by E27 and E31.
11. External reference renderer for the PDF visual corpus. Default: chosen in E36 among tools available to CI. Owner approves. Tracked as D-123.
12. CMYK conversion without an output intent: the formula of section 6.3, or a bundled CMYK profile with a redistributable license. Default: the formula. Owner decides. Tracked as D-082.
13. Decided by E31: the view types of section 3.7 are `WorkbookSheet` and `WorkbookRange`, because `Worksheet` and `CellRange` are the names of the chart-workbook types of [16](16-charts-model-data.md) and a program that uses both namespaces would find them ambiguous.
14. Decided by E31: `Bounds` and `AnchorBounds` of section 3.7 are `Rect2D` values of `PowerSharp.Primitives.Geometry` ([04](04-core-primitives.md)).
15. `ImportReport` uses `ImportSourceKind` and `FontSubstitution`, which no chapter declares, and `PdfImportOptions.Pages` uses a one-based `PageSelection` that differs from the `PageSelection` of [24](24-scene-construction.md) (zero-based, `PowerSharp.Rendering`), a package `PowerSharp.Import.Pdf` does not reference. Declare `ImportSourceKind` and `FontSubstitution` next to `ImportReport` in `PowerSharp.Formats`, and rename the PDF type (for example `PdfPageSelection`) in `PowerSharp.Import.Pdf`. Decides: E31.
16. Malformed PDF numbers, found by T31.02.01. FR-IMP-021 lists a leading `+` and a leading or trailing `.` among the forms to tolerate, but ISO 32000-2 §7.3.3 allows all three (`+123.6`, `4.`, `-.002`), so the lexer reports PS3104 only for repeated signs (the first sign wins), exponents, digits-less signs or periods (read as 0), trailing characters after a number (the longest valid number is taken and a new token starts), integers beyond `long` (read as reals) and unterminated strings. FR-IMP-021 should name these forms.
17. Encoding labels without a .NET decoder, found by T31.24.01. FR-IMP-340 does not say how to treat a label in the Encoding Standard's table whose encoding has no .NET decoder (ISO-8859-10, -14 and -16); the default treats it as unknown, falls back and reports PS3133. FR-IMP-341 does not say whether MaxInputChars counts before or after NUL removal; the default counts before. The shared framework's code pages still differ from the standard's indexes at a few single-byte positions (ISO-8859-7, ISO-8859-8, macintosh, x-mac-cyrillic) and in invalid-sequence handling of multi-byte encodings; E31 decides whether to ship index tables.
18. Malformed PDF strings and names, found by T31.02.02. FR-IMP-022 to FR-IMP-024 do not say what to do with a malformed `#` in a name (kept literally, PS3104), `#00` which §7.3.5 forbids (decoded to a zero byte, PS3104), or non-hex bytes in a hex string (skipped, PS3104 once per string); MaxStringBytes also bounds names, which section 8.2 does not state.
19. HTML tokenizer, found by T31.24.02. The current Living Standard adds processing-instruction states (section 13.2.5.72 to 76) that FR-IMP-342 does not list; they are implemented per ADR-0008, so `<?php ...?>` is a PI token, and §6.12 does not say what the tree builder does with PI tokens (assumed ignored); older html5lib tests expect bogus comments, so T31.24.08 must list them as known deviations or use newer tests. §8.4 has no diagnostic code for tokenizer parse errors, which are counted but not reported. FR-IMP-344 says the entity table is generated at build time from `entities.json`; the repository keeps a checked-in table generated from the cached standard.
20. HTML tree builder, found by T31.24.04. Closing misnested formatting in stack order instead of the adoption agency algorithm loses structure (in `<b>a<div>b</b>c</div>` the c leaves the div). The current Living Standard inserts processing instructions as nodes, against open question 19's assumption that they are ignored. Skipping `form` imports nothing from pages that wrap the body in a form, such as WebForms pages. FR-IMP-345 does not mention `template` (skipped with PS3130), PS3130's template has no placeholder for the element name, and `nobr` is not a formatting element here. §8.2 has no element-count limit although rebuilding formatting elements can multiply nodes; rebuilt elements are capped at the input length and reported as PS3137. Nesting depth counts a body child as 1, and documents are never in quirks mode.
21. PDF syntax recovery, found by T31.02.04 and T31.02.06. §8.2's "object truncated" for MaxObjectNesting is undefined (the too-deep container reads as null and parsing resumes after it), and FR-IMP-030 does not say whether a lone CR or spaces after `stream` are reported (PS3104). Recovery for stray delimiters, non-name keys, unknown keywords, out-of-range references and empty objects is unspecified. A date without an offset is read as universal time, second 60 becomes 59, and offsets beyond 14 hours are dropped. PDFDocEncoding exists twice, because Export.Pdf's table is internal.
22. CSS declarations, found by T31.24.05. §8.2 has no CSS limits, so block nesting reuses MaxNestingDepth (PS3137) and internal caps of 65,536 value tokens and 65,536 declarations apply. The chapter has no list of supported properties; DeclarationParser.DefaultSupportedProperties is compiled from FR-IMP-354, SR-IMP-060 to 081 and FR-IMP-361, 366, 367, 385 and 386, without the font shorthand, and T31.24.07 should reconcile it. FR-IMP-353 does not say how to report a declaration without a property name (one PS3132 under the empty name), and FR-IMP-352 mentions at-rules only for style blocks (style attributes skip them with PS3131).
23. Lazy object store, found by T31.02.05. No cache size is specified (4,096 objects, counted by number). It is unclear what counts toward MaxObjects; every load counts, including reloads after eviction and objects from object streams. Nested loads are capped at eight with PS3103, which §8.2 does not list. The store reads from memory because the parser takes one span, so a file of exactly the 2 GiB MaxFileBytes is one byte too large, and a temp-file source would need windowed parsing.
24. CSS values, found by T31.24.06. The chapter has no length table beyond FR-IMP-355's sentence; the CSS Values 4 factors are used, and it does not say what percentages mean outside font-size or what "ignored" means for viewport units (reported as PS3131). FR-IMP-356 asks for gamut clipping, while CSS Color 4 recommends chroma reduction; clipping is implemented. The legacy colour parser that <font color> and bgcolor need is not assigned to any task; T31.24.07 should take it.
25. Test PDF builder, found by T31.03.01. The chapter does not define how a hybrid-reference file hides compressed objects in its table; the builder lists them as free in the table and only the compressed objects in the /XRefStm stream, with the stream object itself in use.
26. Cascade, found by T31.24.07. FR-IMP-352 lists no attribute selectors, pseudo-classes, sibling combinators or namespaces, so rules using them are dropped whole with PS3131. MaxStyleBytes counts characters, like the tokenizer's other limits. Defaults chosen where the chapter is silent: a percentage line-height stays a ratio, auto margins compute to 0, flex and grid map to block, and revert is unsupported. Internal caps on rules (250,000), selectors (1,000,000), prelude tokens and selector work (2^27) have no rows in §8.2. Each property records its origin so converters can follow FR-IMP-369; the ApplyStyleElements option and the legacy colour parser of open question 24 are added here.
27. Cross-reference tables, found by T31.03.02. FR-IMP-041 does not say which tolerated deviations are reported (PS3104 once per section with a count) or how MaxObjects applies to table entries (checked against the claimed count). When the last revision's startxref is blanked, an earlier one becomes the last and is used; detecting that is left to the chain or repair task. Offsets are not adjusted for junk before %PDF-, and the quirk of a subsection starting at 1 whose first entry is object 0 is not handled.
28. Trailer chain, found by T31.03.03. FR-IMP-042 and FR-IMP-503 do not say what a /Prev loop reports; it is PS3104, keeping what was merged. An unreadable older section fails the whole chain into repair rather than silently dropping older objects. /XRefStm entries win over the table's even where the table lists the object in use, per FR-IMP-044. /Prev 0, an integral real /Prev and a too-small /Size are tolerated with PS3104. Open question 27 is handled in the chain: a trailer or cross-reference stream after the found startxref gives LaterRevisionFound and repair. Stream-only files go to repair until the cross-reference stream reader lands.
29. Stream filters, found by S31.04. Flate reads the zlib header itself and decompresses with `DeflateStream`, because `ZLibStream` cannot go on after a bad header or checksum. The ratio limit is measured over the whole chain against the encoded stream; it does not apply to CCITT and DCT, whose output is bounded by `MaxImagePixels`, since a blank fax page exceeds any ratio. A chain has at most 32 filters (an internal cap, reported as PS3105). A missing end marker of ASCIIHex, ASCII85 and RunLength is not reported; a missing end-of-data code of LZW and truncated Flate data are PS3106. Invalid predictor parameters leave the data unpredicted. A single `/DecodeParms` dictionary for several filters is ignored. Without `/ColorTransform` and APP14 the rule of the JPEG codec stays (component ids R, G and B mean RGB), which differs from the default of 1 in ISO 32000-2 for such files.
30. Encryption, found by S31.05. RC4 is that of the core and SASLprep moved from the PDF export to `PowerSharp.Text`, so neither has a second copy here. When the empty user password opens a file, the password of the caller is still tried as the owner password, because that lifts the permissions; if it fails too, the file stays open with the user rights. A `/P` that differs from the encrypted `/Perms` counts only where both permit, with PS3106. The dictionary of a file whose version, key length or entries are invalid, and a platform without MD5 or AES (browsers), give PS3117. A missing or wrong password has the code PSA3103 like the other loaders ([32](32-security.md)). `PdfImportMode` and `PdfPermissionPolicy` are internal until `PdfImportOptions` exists. The object store applies the `Crypt` filter of a stream when it decrypts it, and the filter pipeline passes it through at the start of a chain only. `ImportReport.OverriddenPermissions` holds `copy` or `print`.
31. Encryption revision 5, found by T31.05.02. ISO 32000-2 deprecates revision 5, and no source that the project may use gives its password hash. The document needed is the original of the Adobe Supplement to ISO 32000, BaseVersion 1.7, ExtensionLevel 3, from Adobe; the copy at the address in `docs/standards/README.md` is gone, and the Level 5 supplement that adobe.com still has does not describe encryption. Until the original is at hand, a file with `/V 5 /R 5` ends with `FeatureNotSupportedException` and PS3117.
32. File structure and repair, found by S31.03. A cross-reference row of an undefined type, with offset 0 or with a number out of range reads as free (PS3104 with a count); a stream that holds fewer rows than `/Index` names goes to repair. One wrong entry is repaired from the scan without a rebuild, only for objects stored directly and only with the same generation. In a full repair the objects of an object stream count as defined where the stream is, so a later direct definition wins. Without a usable `/Root` the catalog with the most pages is used, the last on ties. A trailer that names a lost encryption dictionary, when the scan finds none, ends in `CorruptDocumentException`, as does a file without a catalog that has `/Pages`; data without a header and without objects ends in `UnsupportedFormatException` (PSA3102). The document level codes of these exceptions are not in section 8.1; PS3103 is used. Object streams are cached up to 64 MiB of decoded data and `/Extends` is followed through at most 64 streams, two internal caps without rows in section 8.2. PS3101 now states the number of objects found.
33. External streams, found by T31.04.07. They are read through the `ResourceResolutionService` with kind `Other` and purpose `Import`. `/F` with a name as its value is not a file specification, because some files write the abbreviated filter key of inline images there. External data is not decrypted.
34. Content and graphics state, found by S31.07. An empty clip path clips everything. Marked-content sequences are followed 256 levels deep, and decoded forms are cached up to 64 MiB, two internal caps without rows in section 8.2. A form that paints itself is skipped with PS3104. `ContentInterpreter.InterpretNested` runs the content of Type 3 glyphs, tiling cells and soft-mask groups, whose operators count against the page that was interpreted last.
35. Colors, found by S31.08. CMYK profiles convert through FR-IMG-615 since T31.08.02, both in `ICCBased` spaces and as the output intent of DeviceCMYK. FR-IMP-150 adds the default color spaces of ISO 32000-2 section 8.6.5.6, which the chapter had left out; they are also used for a device space that is the base or alternate of another space, which is our reading of that section. The black point of CalGray and CalRGB has no effect. A tint transform that cannot be used makes the highest tint a gray (PS3104). At most 8 output intents are looked at, an internal cap.
36. Images, found by S31.09. FR-IMP-163 scales a mask to the size of its image, so a fine mask over a coarse image, common in scans that separate text from background, loses its detail; scaling the image up instead would keep it. `/Matte` is taken out in sRGB, which is exact only for DeviceGray and DeviceRGB. A stencil mask painted with a pattern keeps its opacity and a reference to the pattern, which is painted with the patterns (FR-IMP-242). FR-IMP-166 does not name two cases in which a viewer shows the file differently: `/ColorTransform 0` with three components, which is stored as PNG here, and a JPEG file whose own ICC profile or Exif orientation PDF ignores, which is stored as it is. Rows missing from the data are white (PS3106) and count against `MaxTotalDecodedBytes`; data without one whole row gives the placeholder. A resampled sheared image has at most four times the pixels of its source.
37. Text, found by S31.13. `/ActualText` of a sequence goes to the first visible glyph in it and the other glyphs have no text. Text that clips (render modes 4 to 7) is drawn like text that does not, and mode 7 draws nothing; the clip itself is left out with PS3111. The drawings of Type 3 glyphs are cached up to 4,096 per page, repeated glyphs that simulate bold are looked for in the last 8 marks, and a shear below 0.5 degrees counts as none, three internal values without rows in section 8.2.
38. Shadings, patterns and transparency, found by S31.14. Every patch and triangle of a mesh starts at a byte boundary, and `MaxOperatorsPerPage` also limits the size of a mesh. FR-IMP-243 ignored `/TR`; the display list has transfer tables, so it is followed now, and only a function that cannot be read is left out with PS3112. `/ExtGState` of a shading pattern is ignored, and so is `/CS` of a group: groups are blended in sRGB.
39. Annotations, found by S31.14. The flags NoZoom and NoRotate have no effect. An `/OpenAction` that is an array is a destination and is ignored without a report; one that is an action is reported, also `GoTo`. Text that is invisible takes no link, because it may not be imported; its link becomes a shape. At most 5,000,000 comparisons of links with glyphs are made for a page, an internal cap, and the links behind it become shapes.
40. Page pictures, found by S31.15. The rasterizer in the options has to read images from the blob store of the target presentation, which callers cannot reach (`ImageMaterializerOptions.Blobs` is required and `Presentation.Blobs` is internal), so `PdfImportOptions.Rasterizer` needs a factory that gets the store, or `IslandRequest` needs to carry it. Default: E31 decides with S31.19. FR-IMP-279 names no code for the missing rasterizer; the general code of a failed read is used. A side of a picture has at most 65,500 pixels, the limit of JPEG. The flat patches of a page are limited to 200,000 (PS3110), and patches overlap by half a pixel, so a mesh is that much larger at its outline. A page with more than a display list holds loses the marks at its end (PS3119). A cell of a tiling pattern that is larger than its step is repeated at most 8 times in each direction (PS3110). An area and its line with different opacities are drawn one after the other (PS3112). A link becomes one shape for each of its `/QuadPoints`. TR-IMP-007 has neither a corpus nor reference renders yet (D-123); until then the suite writes the conformance scenes with the PDF export, imports them and compares them with the scenes, whose layers hint bounds in their own space although `LayerParams.Bounds` is in page space.
41. Fonts, found by S31.11 and S31.12. Defaults chosen: Type 1 programs are converted to CFF with an em of 1000 units, so that the font engine has one path for outlines and the exporters get a program that they can embed; the format of an embedded program is found from its content, not from the key or `/Subtype`; one program is loaded once for all fonts of the file that use it. Symbol and ZapfDingbats keep their own encoding when `/Encoding` names another one, because the standard gives them no other names. A code without a full match in the codespace takes the length of the best partial match (§9.7.6.3). `usecmap` follows at most 16 levels, a CMap has at most 256 codespace ranges, and ToUnicode mappings in codes of another length than that of the font still count. A glyph after `d1` paints its lines with the fill of the text as well. FR-IMP-202 does not say what the 3% is relative to: it is the sum of the absolute differences over the sum of the widths of the file, for the glyphs that are shown, and a glyph that the substitute lacks counts with its full width. FR-IMP-182 names no families: the order of the candidates is in `StandardFonts`, those with the metrics of the originals first. The encodings of Annex D are a table of the project (`eng/adobe/encodings.txt`), compiled by the same tool as the glyph list.
42. Structure and extras, found by S31.21 and S31.22. Defaults chosen: the structure tree is read 256 levels deep, an internal cap without a row in section 8.2 (PS3104). A list whose numbers start again becomes a text box of its own, because `startAt` alone does not restart a list; in table cells such items stay plain text. After an import into the middle of a section, the slides behind the imported ones get a section of the same name, so that they do not fall into the last section of the outline. With `NotesToComments` the icons of the notes are not drawn, hidden notes are left out except as replies, notes with a `/StateModel` (reviews) are skipped, and a note without `/T` has the author "Unknown". A tagged table whose cells do not stand where its rows and columns say stays text.

