# 27. PDF export

Status: Draft 0.1 · Area code: PDF · Epic: [E27](../backlog/E27-pdf-export.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [05](05-diagnostics-limits-resources.md), [07](07-document-model.md), [12](12-fonts-text-layout.md), [14](14-pictures-imaging.md), [24](24-scene-construction.md), [25](25-raster-backend.md), [32](32-security.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- The `PowerSharp.Export.Pdf` package: a PDF writer that consumes display lists ([03](03-display-list.md)) produced by scene construction ([24](24-scene-construction.md)) and writes PDF 2.0 (ISO 32000-2:2020) and PDF 1.4–1.7 files. PDF 2.0 is a first-class output version; PDF 1.7 is the default for consumer compatibility (justified in section 6.1).
- The PDF writer core (pinned story S27.01): object model and serialization, streams and filters, classic cross-reference tables and cross-reference streams, object streams, the deterministic file identifier, page tree, resource dictionaries and content-stream generation from display-list commands.
- Graphics: color spaces, transparency (graphics state parameter dictionaries, transparency groups, soft masks, the 16 blend modes), shadings with exponential and stitching functions, tiling patterns, Form XObjects for reused sub-lists, raster islands for capabilities PDF lacks.
- Images: DCT pass-through, Flate with PNG predictors, alpha as soft-mask images, color-key masks, resolution reduction, JPEG re-encoding quality, the smallest-encoding choice, metafiles drawn as vectors or as PNG.
- Fonts: CIDFontType2 and CIDFontType0 descendants of Type 0 fonts with Identity-H, subsetting and full embedding, ToUnicode CMaps from cluster maps, glyph widths, OS/2 `fsType` handling with outline fallback, synthetic bold and oblique, color glyphs, non-embedded common fonts for ASCII text.
- Navigation and metadata: link annotations, document outline from slide titles and sections, page labels, named destinations, viewer preferences, document information dictionary and XMP metadata.
- Conformance: PDF/A-1a, 1b, 2a, 2b, 2u, 3a, 3b, 3u, PDF/A-4, 4f and 4e (transparency flattening for PDF/A-1, sRGB output intent with a generated ICC profile, embedded OLE data as associated files for PDF/A-3 and PDF/A-4f), PDF/UA-1 and PDF/UA-2 tagging and reading order, Well-Tagged PDF (WTPDF 1.0) declarations, MathML associated files for formulas, and output designed to pass veraPDF with zero findings in every declared conformance level.
- Security: the standard security handler with RC4 40-bit, RC4 128-bit, AES-128 and AES-256 (revision 6), and every permission flag.
- Enhancement: PAdES baseline signatures (B-B, B-T, B-LT, B-LTA) on exported PDFs, with signing, timestamping and revocation data supplied by caller callbacks (section 6.16).
- Page sources: slides, notes pages, handout pages and comment layouts as produced by scene construction; hidden-slide selection; slide frames.
- Output: page-by-page streaming to seekable and non-seekable streams, cancellation and progress.
- The shared export pipeline types used by every exporter in chapters 27–30 (section 3.3): page selection, runtime options, multi-file output targets, slide-frame decoration and the rectangle-gradient decomposition.
- The export AI surface: the `exportPresentation` request envelope shared by all formats, the PDF parameters, `describeExportFormats`, export preflight lint rules and the `ExportResult` JSON (section 12).

Out of scope:

- How model objects become display lists, including notes, handout and comment page layouts ([24](24-scene-construction.md)).
- Font parsing, subsetting algorithms and font-program formats ([12](12-fonts-text-layout.md)); this chapter specifies how subsets are embedded.
- Image decoding, resampling and the raster-island renderer ([14](14-pictures-imaging.md), [25](25-raster-backend.md)).
- PDF import ([31](31-import.md)).
- Interactive forms (AcroForm fields other than the signature field of section 6.16), JavaScript, rich media and 3D annotations, PDF/X and PDF/E: not produced (P3; see open questions).
- C2PA provenance manifests and AI-disclosure marking embedded in exported PDFs, and document sanitization before export: chapter 40. This chapter only provides the hook through which chapter 40 adds an associated file and XMP properties (FR-PDF-286).
- Linearized ("fast web view") files: P3.
- SWF export ([37](37-compat-out-of-scope.md)).

## 2. Normative references

Latest-standards policy (ADR-0008): the newest edition is normative; older editions are supported for compatibility output.

- ISO 32000-2:2020 (PDF 2.0, normative), with ISO 32000-1:2008 (PDF 1.7) for the 1.x compatibility output:
  §7.3 (objects: §7.3.4 strings, §7.3.5 names, §7.3.7 dictionaries, §7.3.8 streams, §7.3.10 indirect objects), §7.4 (filters: §7.4.4 FlateDecode and predictor functions, §7.4.8 DCTDecode), §7.5 (file structure: §7.5.2 header, §7.5.4 cross-reference table, §7.5.5 trailer, §7.5.7 object streams, §7.5.8 cross-reference streams), §7.6 (encryption; standard security handler, algorithms 1–13 and 2.A/2.B), §7.7 (document structure: §7.7.2 catalog, §7.7.3 page tree, §7.7.4 name dictionary), §7.8 (content streams and resources), §7.9.2 (text strings), §7.9.4 (dates), §7.10 (functions: type 2 and type 3), §7.11 (file specifications, embedded file streams), §8.4 (graphics state), §8.5 (paths), §8.6 (colour spaces), §8.7 (patterns and shadings), §8.9 (images, colour-key masking), §8.10 (Form XObjects), §9.3 (text state, rendering modes), §9.4 (text objects), §9.6.2 (standard Type 1 fonts), §9.7 (composite fonts, CIDFonts, CMaps), §9.8 (font descriptors), §9.9 (embedded font programs), §9.10 (extraction of text content, ToUnicode CMaps), §11 (transparency: blend modes, groups, soft masks), §12.2 (viewer preferences), §12.3.2 (destinations), §12.3.3 (document outline), §12.4.2 (page labels), §12.5.6.5 (link annotations), §12.6.4 (action types: GoTo, URI, Named), §14.3 (metadata), §14.6 (marked content), §14.7 (logical structure), §14.8 (tagged PDF, standard structure types, artifacts), §14.9 (alternate descriptions, replacement text, language), §14.11.5 (output intents), §14.13 (associated files).
- ISO 19005-4:2020 (PDF/A-4, 4f, 4e; normative for archival output), ISO 19005-3:2012 (PDF/A-3), ISO 19005-2:2011 (PDF/A-2), ISO 19005-1:2005 (PDF/A-1); the veraPDF validation profiles for each part and conformance level are the executable reference for the tests.
- ISO 14289-2:2024 (PDF/UA-2, normative for accessible output) with the PDF 2.0 standard structure namespace (ISO 32000-2 §14.8.6), ISO 14289-1:2014 (PDF/UA-1) and the Matterhorn Protocol 1.1 (failure conditions used as PDF/UA-1 test checkpoints).
- PDF Association: Well-Tagged PDF (WTPDF) 1.0 (accessibility and reuse conformance) and PDF Declarations (XMP `pdfd:declarations`).
- ETSI EN 319 142-1 (PAdES baseline signatures, latest version), ETSI EN 319 122-1 (CAdES baseline), RFC 5652 (CMS), RFC 5035 (ESS signing-certificate-v2), RFC 3161 (time-stamp protocol); ISO 32000-2 §12.8 (digital signatures, including the document security store dictionary `DSS` and document timestamps).
- W3C MathML 4 / MathML Core (formula associated files, media type `application/mathml+xml`).
- Adobe Supplement to ISO 32000, BaseVersion 1.7, ExtensionLevel 3 (AES-256, superseded) and ExtensionLevel 8 (AES-256 revision 6, as later standardized in ISO 32000-2).
- ICC.1:2001-04 (ICC profile format version 2.1), IEC 61966-2-1:1999 (sRGB).
- RFC 1950 (zlib), RFC 1951 (deflate), RFC 1321 (MD5), RFC 4013 (SASLprep), RFC 6838 (media types), RFC 9562 (name-based UUIDs).
- ITU-T T.81 (JPEG) and the Adobe APP14 marker convention; ISO/IEC 15948 (PNG filter types).
- ISO/IEC 14496-22 (Open Font Format) / OpenType 1.9.1: `OS/2.fsType`, `glyf`, `loca`, `CFF `, `hmtx`, `cmap`, `post`, `COLR`/`CPAL`, `CBDT`/`CBLC`, `sbix`.
- XMP: ISO 16684-1:2019; Dublin Core, PDF, XMP basic, XMP media management, `pdfaid` and `pdfuaid` schemas.

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Writer core | The internal object layer (`PdfObjectWriter`) that numbers, serializes, compresses and encrypts objects and writes the cross-reference section. It knows nothing about display lists. |
| Page emitter | Translates one `DisplayList` into a content stream plus resource dictionary and page-level objects (annotations, structure content). |
| Deferred object | An object whose number is allocated when first referenced but whose body is written at `EndDocument` (fonts, deferred images, outline, structure tree, catalog). |
| Raster island | A layer rasterized by `IRasterIslandRenderer` ([03](03-display-list.md) §5.1) and drawn as an image with a soft mask. |
| Profile | The effective constraint set derived from `PdfCompliance` (version, PDF/A part and level, PDF/UA): what is allowed, required and forced. |
| Preflight | Lint over the deck for a target export profile, without writing output (section 12). |

### 3.2 Invariants

1. Every byte of output comes from display lists, document properties and options. The exporter never walks shapes to draw (AP4, FR-ARC-060).
2. Unencrypted output is deterministic (constraint C8): same display lists, options and fonts give byte-identical files. Encrypted output is deterministic only when a deterministic random source is supplied (FR-PDF-379).
3. Content streams use the display-list coordinate system after one page-level flip (`1 0 0 -1 0 H cm`), so the page emitter writes display-list coordinates unchanged.
4. Every object number is allocated in order of first reference, starting at 1 for the catalog and 2 for the page tree root.
5. A profile is resolved once per export. Options that conflict with the profile are rejected before any byte is written, except where section 6.1 defines an automatic adjustment with a diagnostic.

### 3.3 Shared export pipeline types (`PowerSharp.Rendering.Export`)

These types are shared by the PDF, XPS, SVG/EMF and web exporters (chapters 27–30). They live in `PowerSharp.Rendering` because every exporter references it.

```csharp
namespace PowerSharp.Rendering.Export;

// Which slides an export covers. Numbers are 1-based slide positions; refs use ElementRef (chapter 38).
public sealed record ExportPageSelection
{
    public static ExportPageSelection All { get; }                         // every slide in deck order
    public static ExportPageSelection FromPositions(params int[] positions);
    public static ExportPageSelection FromRefs(IReadOnlyList<ElementRef> slides);
    public static ExportPageSelection Parse(string ranges);               // "1-3,5,8-" (open-ended range allowed)
    public bool IncludeHidden { get; init; }                              // default false
    public IReadOnlyList<int> Resolve(Presentation p);                    // ordered, de-duplicated slide positions
}

public sealed record ExportRuntimeOptions
{
    public IDiagnosticsSink? Diagnostics { get; init; }
    public IProgress<ExportProgress>? Progress { get; init; }
    public int MaxDegreeOfParallelism { get; init; } = 1;                // scene construction in parallel, output in order
    public TimeProvider Time { get; init; } = TimeProvider.System;       // used only where section 6 says so
    public ResourceLimits? Limits { get; init; }                         // chapter 05
}

public readonly record struct ExportProgress(int PagesDone, int PageCount, string Phase); // "scene", "write", "fonts", "finish"

// Multi-file outputs (SVG resources, HTML, Markdown, XAML). Single-stream exports (PDF, XPS, EMF) write to a Stream.
public interface IExportOutput
{
    Stream CreateFile(string relativePath, string contentType);           // forward slashes; validated (FR-PDF-008)
    bool Exists(string relativePath);
}
public sealed class DirectoryExportOutput : IExportOutput { public DirectoryExportOutput(string root, bool overwrite = false); }
public sealed class ZipExportOutput : IExportOutput, IDisposable { public ZipExportOutput(Stream zip, bool leaveOpen = false); }
public sealed class MemoryExportOutput : IExportOutput { public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Files { get; } }

// Page decoration applied by fixed-layout exporters before backend rendering.
public static class SlideFrameDecorator
{
    public static DisplayList AddFrame(DisplayList page, SlideFrameStyle style); // artifact-tagged stroke, section 6.12
}
public sealed record SlideFrameStyle(ColorF Color, float WidthPoints = 1f);

// Exact vector form of RectGradientPaint (section 6.6), used by PDF, XPS and SVG.
public static class RectGradientDecomposition
{
    public static IReadOnlyList<RectGradientWedge> Decompose(RectGradientPaint paint, RectangleF coverBounds);
}
public readonly record struct RectGradientWedge(PathGeometry Region, PointF AxisStart, PointF AxisEnd);

// Common result fields; each exporter derives its own result record by composition.
public sealed record ExportSummary(string Format, int PageCount, long BytesWritten, IReadOnlyList<Diagnostic> Diagnostics);
```

### 3.4 PDF options and result

```csharp
namespace PowerSharp.Export.Pdf;

public static class PdfExport
{
    public static PdfExportResult SaveAsPdf(this Presentation presentation, Stream output, PdfExportOptions? options = null, CancellationToken ct = default);
    public static PdfExportResult SaveAsPdf(this Presentation presentation, string path, PdfExportOptions? options = null, CancellationToken ct = default);
    public static ValueTask<PdfExportResult> SaveAsPdfAsync(this Presentation presentation, Stream output, PdfExportOptions? options = null, CancellationToken ct = default);
    public static PdfExportResult SaveAsPdf(this Slide slide, Stream output, PdfExportOptions? options = null, CancellationToken ct = default);
    public static PdfProfile ResolveProfile(PdfExportOptions options);   // effective constraints, for preflight and tests
}

public sealed record PdfExportOptions
{
    public PdfCompliance Compliance { get; init; } = PdfCompliance.Pdf17;
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;
    public PageLayoutOptions Layout { get; init; } = SlidePageLayout.Default;    // chapter 24: slides, notes, handouts, comments
    public RenderOptions Rendering { get; init; } = new();                       // chapter 24: fonts, ink, ligatures, island DPI
    public SlideFrameStyle? SlideFrame { get; init; }                             // null = no frame
    public bool PagePerBuildStep { get; init; }                                   // Enhancement, P2: one page per animation click step
    public PdfFontOptions Fonts { get; init; } = new();
    public PdfImageOptions Images { get; init; } = new();
    public PdfCompressionOptions Compression { get; init; } = new();
    public PdfNavigationOptions Navigation { get; init; } = new();
    public PdfMetadataOptions Metadata { get; init; } = new();
    public PdfAccessibilityOptions Accessibility { get; init; } = new();
    public PdfAttachmentOptions Attachments { get; init; } = new();
    public PdfEncryptionOptions? Encryption { get; init; }                        // null = not encrypted
    public PdfSignatureOptions? Signature { get; init; }                          // Enhancement, P2: PAdES baseline signature
    public IPdfExportExtension? Extension { get; init; }                          // hook for chapter 40 (provenance, disclosure)
    public ExportRuntimeOptions Runtime { get; init; } = new();
    public void Validate();                                                       // throws ArgumentException naming the property
}

public readonly record struct PdfCompliance(
    PdfVersion Version, PdfAPart PdfA = PdfAPart.None, PdfUaPart PdfUa = PdfUaPart.None, WtpdfConformance Wtpdf = WtpdfConformance.None)
{
    public static PdfCompliance Pdf14 { get; } public static PdfCompliance Pdf15 { get; }
    public static PdfCompliance Pdf16 { get; } public static PdfCompliance Pdf17 { get; }   // default
    public static PdfCompliance Pdf20 { get; }
    public static PdfCompliance PdfA1a { get; } public static PdfCompliance PdfA1b { get; }
    public static PdfCompliance PdfA2a { get; } public static PdfCompliance PdfA2b { get; } public static PdfCompliance PdfA2u { get; }
    public static PdfCompliance PdfA3a { get; } public static PdfCompliance PdfA3b { get; } public static PdfCompliance PdfA3u { get; }
    public static PdfCompliance PdfA4 { get; } public static PdfCompliance PdfA4f { get; } public static PdfCompliance PdfA4e { get; }
    public static PdfCompliance PdfUa1 { get; }                                   // PDF 1.7 + PDF/UA-1
    public static PdfCompliance PdfUa2 { get; }                                   // PDF 2.0 + PDF/UA-2 + WTPDF accessibility
    public static PdfCompliance Parse(string token);                              // "pdf-1.7", "pdf-2.0", "pdfa-2b", "pdfa-4+pdfua-2", ...
    public override string ToString();                                            // canonical token, the inverse of Parse
}
public enum PdfVersion { Pdf14, Pdf15, Pdf16, Pdf17, Pdf20 }
public enum PdfAPart { None, A1a, A1b, A2a, A2b, A2u, A3a, A3b, A3u, A4, A4f, A4e }
public enum PdfUaPart { None, Ua1, Ua2 }
public enum WtpdfConformance { None, Accessibility, Reuse, AccessibilityAndReuse }

public sealed record PdfFontOptions
{
    public PdfFontEmbedding Embedding { get; init; } = PdfFontEmbedding.Subset;  // Subset, Full
    public bool EmbedCommonFontsForAscii { get; init; } = true;                  // false: ASCII-only runs in common families use non-embedded simple fonts
    public IReadOnlyList<string> AdditionalCommonFamilies { get; init; } = [];   // extends the base-14 family set (section 6.9)
    public RestrictedFontHandling Restricted { get; init; } = RestrictedFontHandling.Outline; // Outline, Raster, Error
    public SyntheticStyleRendering SyntheticStyles { get; init; } = SyntheticStyleRendering.TextOperators; // TextOperators, Outlines, Raster
    public bool ColorGlyphs { get; init; } = true;                               // COLR/CBDT/sbix glyphs drawn in color (section 6.10)
}
public enum PdfFontEmbedding { Subset, Full }
// RestrictedFontHandling { Outline, Raster, Error } is the enum of PowerSharp.Rendering.Export that all vector exports share
public enum SyntheticStyleRendering { TextOperators, Outlines, Raster }

public sealed record PdfImageOptions
{
    public int JpegQuality { get; init; } = 95;                                  // 1..100, used whenever an image is (re)encoded as JPEG
    public float? SufficientResolution { get; init; } = 300f;                    // DPI cap at placed size; null = keep source resolution
    public PdfImageCompression Compression { get; init; } = PdfImageCompression.Auto; // Auto, Lossless, Jpeg, Smallest
    public bool PassThroughJpeg { get; init; } = true;
    public ColorKeyMask? TransparentColor { get; init; }                         // null = no color-key masking
    public bool MetafilesAsPng { get; init; }                                    // EMF/WMF drawn as PNG instead of vectors
    public float MetafileRasterDpi { get; init; } = 300f;                        // 72..1200
    public float RasterIslandDpi { get; init; } = 300f;                          // 72..1200, capped by limits (chapter 05)
    public bool InvisibleTextOverIslands { get; init; } = true;                  // keep rasterized text searchable
}
public enum PdfImageCompression { Auto, Lossless, Jpeg, Smallest }
public sealed record ColorKeyMask(ColorF Color, int Tolerance = 0);              // tolerance per 8-bit channel, 0..64

public sealed record PdfCompressionOptions
{
    public PdfStreamCompression ContentStreams { get; init; } = PdfStreamCompression.Flate; // None, Flate
    public CompressionLevel Level { get; init; } = CompressionLevel.Optimal;     // System.IO.Compression
    public bool ObjectStreams { get; init; } = true;                             // ignored below PDF 1.5 and for PDF/A-1
    public int MaxObjectsPerObjectStream { get; init; } = 100;                   // 1..1000
}
public enum PdfStreamCompression { None, Flate }

public sealed record PdfNavigationOptions
{
    public PdfOutlineMode Outlines { get; init; } = PdfOutlineMode.SectionsAndSlides; // None, Slides, SectionsAndSlides
    public string OutlineFallbackTitle { get; init; } = "Slide {0}";             // {0} = slide number
    public bool OutlineOpen { get; init; } = true;
    public bool PageLabels { get; init; } = true;
    public bool Links { get; init; } = true;
    public bool NamedDestinations { get; init; }                                 // "slide-<sldId>" entries
    public PdfPageMode PageMode { get; init; } = PdfPageMode.Auto;               // Auto, UseNone, UseOutlines, FullScreen
    public bool DisplayDocTitle { get; init; } = true;
    public bool PageTransitions { get; init; }                                   // P2: slide transitions as /Trans (section 6.15)
    public bool CommentsAsAnnotations { get; init; }                             // Enhancement, P2: slide comments as Text annotations
}

public sealed record PdfMetadataOptions
{
    public string? Title { get; init; } public string? Author { get; init; }    // null = from document properties (chapter 07)
    public string? Subject { get; init; } public string? Keywords { get; init; }
    public string? Creator { get; init; }                                        // null = application name from extended properties
    public string? Producer { get; init; }                                       // null = "PowerSharp <informational version>"
    public DateTimeOffset? Created { get; init; } public DateTimeOffset? Modified { get; init; } // null = from core properties
    public string? Language { get; init; }                                       // BCP 47; null = presentation default language
    public bool WriteXmp { get; init; } = true;                                  // forced true for PDF/A and PDF/UA
    public bool IncludeCustomProperties { get; init; }                           // custom document properties as Info keys
    public Guid? DocumentId { get; init; }                                       // xmpMM:DocumentID; null = derived (section 6.13)
}

public sealed record PdfAccessibilityOptions
{
    public bool Tagged { get; init; } = true;                                    // Enhancement: accessible by default; forced for PDF/A level a, PDF/UA, WTPDF
    public bool ActualTextForRtl { get; init; } = true;                          // logical-order ActualText for right-to-left runs
    public bool TagNotesAsAside { get; init; } = true;                           // speaker notes: Aside (2.0) or Sect titled "Notes" (1.x)
    public bool MathMLForFormulas { get; init; } = true;                         // MathML associated file on Formula elements (PDF 2.0)
    public bool LayoutAttributes { get; init; } = true;                          // BBox and placement attributes on Figure, Formula, Table
}

public sealed record PdfAttachmentOptions
{
    public bool EmbedOleData { get; init; }                                      // OLE payloads as embedded files (section 6.14)
    public bool FileAttachmentAnnotations { get; init; }                         // P2: paperclip annotation at the OLE frame
}

public sealed record PdfEncryptionOptions
{
    public SecretValue? UserPassword { get; init; }                              // null = opens without a password; a SecretValue as IR-SEC-002 asks
    public SecretValue? OwnerPassword { get; init; }                             // null = random 32-byte owner password
    public PdfEncryptionAlgorithm Algorithm { get; init; } = PdfEncryptionAlgorithm.Aes256;
    public PdfPermissions Permissions { get; init; } = PdfPermissions.All;
    public bool EncryptMetadata { get; init; } = true;                           // honoured for AES only
    public PdfRandomFill? Random { get; init; }                                  // null = RandomNumberGenerator.Fill
}
public delegate void PdfRandomFill(Span<byte> destination);
public enum PdfEncryptionAlgorithm { Rc4With40BitKey, Rc4With128BitKey, Aes128, Aes256 }

[Flags]
public enum PdfPermissions
{
    None = 0, Print = 4, Modify = 8, Copy = 16, Annotate = 32,
    FillForms = 256, ExtractForAccessibility = 512, Assemble = 1024, PrintHighQuality = 2048,
    All = Print | Modify | Copy | Annotate | FillForms | ExtractForAccessibility | Assemble | PrintHighQuality,
}

// Enhancement (P2): PAdES baseline signatures. No network access: timestamps and revocation data come from callbacks.
public sealed record PdfSignatureOptions
{
    public required PdfSigner Signer { get; init; }                               // certificate chain + signing callback
    public PadesLevel Level { get; init; } = PadesLevel.BB;                       // BB, BT, BLT, BLTA
    public HashAlgorithmName Digest { get; init; } = HashAlgorithmName.SHA256;    // SHA256, SHA384, SHA512
    public PdfTimestampCallback? Timestamp { get; init; }                         // required for BT, BLT, BLTA
    public PdfValidationDataCallback? ValidationData { get; init; }               // required for BLT, BLTA (certs, OCSP, CRL)
    public string? Reason { get; init; } public string? Location { get; init; } public string? ContactInfo { get; init; }
    public DateTimeOffset? SigningTime { get; init; }                             // null = ExportRuntimeOptions.Time
    public int ReservedContentsBytes { get; init; } = 16384;                      // CMS placeholder size, 4096..262144
}
public enum PadesLevel { BB, BT, BLT, BLTA }
public sealed class PdfSigner
{
    public static PdfSigner FromCertificate(X509Certificate2 certificateWithPrivateKey, X509Certificate2Collection? chain = null);
    public static PdfSigner FromCallback(X509Certificate2 certificate, X509Certificate2Collection? chain,
        Func<ReadOnlyMemory<byte>, HashAlgorithmName, CancellationToken, ValueTask<byte[]>> signDigest); // HSM, cloud KMS
}
public delegate ValueTask<byte[]> PdfTimestampCallback(ReadOnlyMemory<byte> timestampRequestDer, CancellationToken ct); // returns RFC 3161 response
public delegate ValueTask<PdfValidationData> PdfValidationDataCallback(IReadOnlyList<X509Certificate2> chain, CancellationToken ct);
public sealed record PdfValidationData(IReadOnlyList<byte[]> Certificates, IReadOnlyList<byte[]> OcspResponses, IReadOnlyList<byte[]> Crls);

// Extension hook used by chapter 40 (provenance manifests, AI-disclosure marking). Called once at EndDocument.
public interface IPdfExportExtension
{
    void OnFinishDocument(PdfExtensionContext context);   // may add associated files and XMP properties; nothing else
}
public sealed class PdfExtensionContext
{
    public void AddAssociatedFile(string fileName, string mediaType, ReadOnlyMemory<byte> data, PdfAfRelationship relationship, string? description = null);
    public void AddXmpProperty(string namespaceUri, string prefix, string name, string value);
    public ReadOnlySpan<byte> ContentDigestSha256 { get; }                        // over the bytes written so far
}
public enum PdfAfRelationship { Source, Data, Alternative, Supplement, EncryptedPayload, FormData, Schema, Unspecified }

public sealed record PdfExportResult(
    ExportSummary Summary, PdfCompliance Compliance, ReadOnlyMemory<byte> FileId, PdfExportStatistics Statistics);
public sealed record PdfExportStatistics(
    int FontsSubset, int FontsFull, int FontsOutlined, int FontsNotEmbedded,
    int ImagesPassedThrough, int ImagesFlate, int ImagesJpeg, int ImagesDownsampled,
    int RasterIslands, long RasterIslandPixels, int FormXObjects, int LinkAnnotations,
    int OutlineItems, int StructureElements, int EmbeddedFiles);
```

### 3.5 Internal writer types (not public)

`PdfObjectWriter` (numbering, offsets, compression, encryption hook, cross-reference output), `PdfValueWriter` (numbers, names, strings, arrays, dictionaries), `PdfContentWriter` (operators with graphics-state tracking), `PdfResourceScope` (per page or per Form XObject resource names), `PdfFontRegistry`, `PdfImageRegistry`, `PdfStructureBuilder`, `PdfSecurityHandler`. They live in `src/PowerSharp.Export.Pdf/Writer/` and are covered by unit tests through `InternalsVisibleTo`.

## 4. Functional requirements

### 4.1 Entry points, options and profile

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-PDF-001 | `PowerSharp.Export.Pdf` MUST provide the `SaveAsPdf` extension methods of section 3.4 for `Presentation` (stream, path, async stream) and `Slide` (stream), each with at most one options parameter and a `CancellationToken`. | P0 | M3 | A |
| IR-PDF-002 | `PdfExportOptions` and its component records MUST be sealed records with `init` properties, and `Validate()` MUST reject `JpegQuality` outside 1–100, `SufficientResolution` outside 36–2400, `MetafileRasterDpi` and `RasterIslandDpi` outside 72–1200, `ColorKeyMask.Tolerance` outside 0–64, `MaxObjectsPerObjectStream` outside 1–1000 and `ReservedContentsBytes` outside 4096–262144 with an `ArgumentException` naming the property. | P0 | M3 | U |
| IR-PDF-003 | `PdfCompliance.Parse` and `ToString` MUST round-trip every preset token and every valid combination; an unknown token MUST throw `FormatException` listing the valid tokens. | P0 | M3 | U |
| IR-PDF-004 | `PdfExport.ResolveProfile` MUST return the effective profile (version, PDF/A part, PDF/UA part, WTPDF level, forced settings and disabled features with the reason for each) without writing output. | P0 | M3 | U |
| IR-PDF-005 | `PdfExportResult` MUST report the export summary, the effective compliance, the file identifier and every statistic listed in section 3.4. | P0 | M3 | U |
| IR-PDF-006 | The PDF exporter MUST implement `IPageExporter` (01 §5) and MUST be reachable from `PowerSharp.Conversion` without reflection. | P0 | M3 | U |
| IR-PDF-007 | Writer-core types (section 3.5) MUST be internal; the public surface MUST be limited to the entry points, options, result and extension types of section 3.4. | P1 | M3 | A |
| FR-PDF-001 | Default options (PDF 1.7, subset fonts, Flate content streams, object streams, outline from sections and slides, page labels, links, no encryption) MUST produce a file that opens without a repair prompt in every viewer of the conformance viewer set (TR-PDF-010). | P0 | M3 | V, C |
| FR-PDF-002 | The path overload MUST write to a temporary file in the target directory and move it into place only after `EndDocument` succeeds, so a failed or cancelled export never leaves a partial file at the target path. | P1 | M3 | U |
| FR-PDF-003 | Exporting MUST NOT mutate the presentation or change `Presentation.Version` (01 §8). | P0 | M3 | U |
| FR-PDF-004 | Exporting one `Slide` MUST produce the same page content as exporting the deck with only that slide selected; links to other slides MUST then be dropped with `PS2721`. | P1 | M3 | U |
| FR-PDF-005 | Options that conflict with the resolved profile MUST be rejected with `PdfExportException` code `PS2701` before any byte is written, except the automatic adjustments of section 6.1, each of which MUST emit `PS2702` (info) naming the setting and the value used. | P0 | M3 | U |
| FR-PDF-006 | `SaveAsPdfAsync` MUST write output with asynchronous stream calls and MUST observe cancellation between pages and inside image encoding, font subsetting and raster-island rendering. | P1 | M3 | U |
| FR-PDF-007 | For unencrypted, unsigned output, identical display lists, options (including the `TimeProvider`) and fonts MUST produce byte-identical files on every platform and for every `MaxDegreeOfParallelism` value. | P0 | M3 | U, R |
| FR-PDF-008 | `IExportOutput` implementations MUST reject relative paths that are rooted, contain `..` or empty segments, backslashes, colons, NUL or other control characters, or exceed 260 UTF-16 code units; `DirectoryExportOutput` MUST also reject paths that resolve outside its root after link resolution and MUST refuse to overwrite existing files unless constructed with `overwrite: true`. | P0 | M3 | U |
| FR-PDF-009 | `ExportPageSelection.Parse` MUST accept comma-separated positions and ranges with an optional open end (`3-`), ignore whitespace, de-duplicate while keeping first-occurrence order, and reject zero, negative, reversed and non-numeric items with `FormatException`. | P0 | M3 | U |

### 4.2 Page sources and selection

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-010 | The exporter MUST obtain pages from scene construction ([24](24-scene-construction.md)) using the page selection and `PageLayoutOptions` (slides, notes pages, handout pages, comment layouts) and MUST NOT lay out notes, handouts or comments itself. | P0 | M3 | A |
| FR-PDF-011 | Hidden slides MUST be excluded unless `Pages.IncludeHidden` is true; an excluded slide MUST NOT produce a page, outline item, page label or link destination. | P0 | M3 | U |
| FR-PDF-012 | Each page's `/MediaBox` MUST be `[0 0 W H]` with W and H the display list's `PageSize` in points; `/CropBox`, `/BleedBox`, `/TrimBox` and `/ArtBox` MUST be omitted. | P0 | M3 | U |
| FR-PDF-013 | A page side outside 3–14,400 points MUST be written with `/UserUnit` (PDF 1.6 and later) so the MediaBox falls inside the range; for PDF 1.4, PDF 1.5 and PDF/A-1 such a page MUST be rejected with `PS2703`. | P2 | M3 | U |
| FR-PDF-014 | A display list `Background` color MUST be painted as a full-page rectangle at the start of the page content inside a `Background` artifact. | P0 | M3 | U |
| FR-PDF-015 | When `SlideFrame` is set, slide pages MUST receive a frame from `SlideFrameDecorator`; frames around slide images on handout pages MUST come from the handout layout options of [24](24-scene-construction.md), not from this option. | P1 | M3 | V |
| FR-PDF-016 | `SlideFrameDecorator.AddFrame` MUST append a stroke of the given color and width, inset by half the width so it stays on the page, wrapped in a `Layout` artifact, and MUST return a new display list without changing the input. | P1 | M3 | U |
| FR-PDF-017 | `ExportPageSelection.FromRefs` MUST resolve each ref to a slide of the exported presentation; a ref to another scope or a missing slide MUST throw `ArgumentException` naming the ref. | P0 | M3 | U |
| FR-PDF-018 | Pages MUST follow the selection order, which defaults to deck order; an explicit order such as `5,1` MUST produce pages in that order. | P1 | M3 | U |
| FR-PDF-019 | A selection that yields no pages (for example only hidden slides) MUST fail with `PS2704` instead of writing a document without pages. | P0 | M3 | U |

### 4.3 Writer core: file structure (S27.01)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-020 | The header MUST be `%PDF-1.4` … `%PDF-1.7` or `%PDF-2.0` for the effective version, followed by LF and a comment line of `%` and the four bytes 0xE2 0xE3 0xCF 0xD3, then LF. | P0 | M3 | U |
| FR-PDF-021 | The writer MUST use LF as the only end-of-line marker outside binary data and MUST end the file with `%%EOF` and exactly one LF. | P0 | M3 | U |
| FR-PDF-022 | Indirect objects MUST be written as `n 0 obj` … `endobj` with generation 0; object numbers MUST be allocated in first-reference order with 1 for the catalog and 2 for the page tree root, and MUST be dense at `EndDocument`. | P0 | M3 | U |
| FR-PDF-023 | Every stream MUST carry an exact direct integer `/Length` computed after filtering and encryption; `stream` MUST be followed by LF and `endstream` MUST be preceded by LF. | P0 | M3 | U |
| FR-PDF-024 | Classic cross-reference tables MUST have one subsection starting at object 0, 20-byte entries ending in space and LF, and entry 0 equal to `0000000000 65535 f`. | P0 | M3 | U |
| FR-PDF-025 | The trailer MUST contain `/Size`, `/Root`, `/ID` and, when present, `/Info` and `/Encrypt`, followed by `startxref`, the byte offset of the cross-reference section and `%%EOF`. | P0 | M3 | U |
| FR-PDF-026 | For PDF 1.5 and later (except PDF/A-1) with object streams enabled, the writer MUST write a cross-reference stream (`/Type /XRef`) with minimal `/W` field widths, an `/Index` covering every object, the trailer keys in its dictionary, and Flate compression with the PNG Up predictor (`/Predictor 12`). | P0 | M3 | U |
| FR-PDF-027 | Object streams (`/Type /ObjStm`, `/N`, `/First`) MUST hold only non-stream objects, at most `MaxObjectsPerObjectStream` each, and MUST NOT hold the encryption dictionary, the signature dictionary or the signature field. | P0 | M3 | U |
| FR-PDF-028 | Objects MUST enter object streams in allocation order, and an object stream MUST be written as soon as it is full or at `EndDocument`. | P1 | M3 | U |
| FR-PDF-029 | `/ID` MUST be two identical 16-byte hex strings; for unencrypted output its value MUST be the MD5 of all bytes written before the cross-reference section, and for encrypted output it MUST be computed before the first encrypted object as section 6.3 specifies. | P0 | M3 | U |
| FR-PDF-030 | Numbers MUST be formatted culture-invariantly: integers without a plus sign; reals rounded to 1/10,000 (1/1,000,000 inside function and ICC data), without exponent, trailing zeros or trailing point, and with `-0` written as `0`. | P0 | M3 | U |
| FR-PDF-031 | Names MUST escape bytes outside 0x21–0x7E and the delimiters `#()<>[]{}/%` as `#hh` and MUST NOT exceed 127 bytes; resource names MUST be short ASCII names (`F1`, `Im3`, `GS2`, `Sh4`, `P5`, `X6`, `MC7`) unique within their resource dictionary. | P0 | M3 | U |
| FR-PDF-032 | Text strings MUST be written as literal strings when every character is printable ASCII and as UTF-16BE with a byte-order mark otherwise (for every version, including PDF 2.0, for consumer compatibility). | P0 | M3 | U |
| FR-PDF-033 | Literal strings MUST escape `\`, `(` and `)` and write bytes below 0x20 or above 0x7E as three-digit octal escapes; identifiers, encrypted strings and signature contents MUST be hex strings. | P0 | M3 | U |
| FR-PDF-034 | Dates MUST be written as `D:YYYYMMDDHHmmSS` followed by `Z` for UTC or by the source offset as `+HH'mm` (PDF 2.0) or `+HH'mm'` (PDF 1.x). | P1 | M3 | U |
| FR-PDF-035 | The page tree MUST be balanced with at most 64 kids per node and correct `/Count` values; a deck of up to 64 pages MUST use a single `/Pages` node. | P1 | M3 | U |
| FR-PDF-036 | Each page object MUST contain `/Type /Page`, `/Parent`, `/MediaBox`, `/Resources` and exactly one `/Contents` stream, plus `/Annots`, `/StructParents`, `/Tabs`, `/Group`, `/Trans` and `/AF` only when used. | P0 | M3 | U |
| FR-PDF-037 | Resource dictionaries MUST list exactly the resources their content stream uses (`/Font`, `/XObject`, `/ExtGState`, `/Shading`, `/Pattern`, `/ColorSpace`, `/Properties`) and MUST NOT contain `/ProcSet`. | P1 | M3 | U |
| FR-PDF-038 | The writer MUST work on non-seekable output by counting bytes itself, and MUST NOT seek the output except to patch a signature placeholder (section 6.16). | P0 | M3 | U |
| FR-PDF-039 | The writer MUST NOT write incremental updates or free entries other than object 0, except the signature-related incremental sections of PAdES B-LT and B-LTA (section 6.16). | P0 | M3 | U |
| FR-PDF-040 | Deferred objects MUST be written at `EndDocument` after the last page, in this order: deferred images, fonts, structure tree, outline, name trees, metadata, output intent, information dictionary, catalog. | P0 | M3 | U |
| FR-PDF-041 | The catalog MUST contain `/Type /Catalog` and `/Pages`, and only when used `/Outlines`, `/PageMode`, `/PageLabels`, `/Names`, `/Metadata`, `/OutputIntents`, `/StructTreeRoot`, `/MarkInfo`, `/Lang`, `/ViewerPreferences`, `/AF`, `/AcroForm` (signature only), `/Extensions` and `/DSS`. | P0 | M3 | U |
| FR-PDF-042 | Content, cross-reference and object streams MUST follow `PdfCompressionOptions`; font programs, ICC profiles, embedded files and Flate images MUST always be compressed; XMP metadata streams MUST NOT be filtered. | P0 | M3 | U |
| FR-PDF-043 | The writer MUST keep values within the profile's implementation limits (for PDF 1.4 and PDF/A-1: reals within ±32,767, strings up to 65,535 bytes, arrays up to 8,191 elements, dictionaries up to 4,095 entries, 8,388,607 indirect objects; for PDF/A-2 and PDF/A-3, ISO 19005-2 section 6.1.13: strings up to 32,767 bytes, 8,388,607 indirect objects); a value that cannot be kept in range MUST be clamped with `PS2706` (warning). | P1 | M3 | U |
| FR-PDF-044 | Number trees and name trees (`/PageLabels`, `/ParentTree`, `/Dests`, `/EmbeddedFiles`) MUST be split into intermediate nodes of at most 64 entries with `/Limits`, so no array exceeds the PDF/A-1 limit. | P1 | M3 | U |
| FR-PDF-045 | Every written object MUST be reachable from the trailer; an internal reachability check MUST run in Debug builds and in tests. | P1 | M3 | U |

### 4.4 Content streams

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-050 | The page emitter MUST translate display-list commands in order, mirror the scoped commands with `q`/`Q`, and MUST start every page content stream with `1 0 0 -1 0 H cm` (H = page height in points). | P0 | M3 | U |
| FR-PDF-051 | `PushTransform` MUST emit `q` and `M11 M12 M21 M22 M31 M32 cm`; `PopTransform` MUST emit `Q`; consecutive transforms with no painting between them SHOULD be folded into one `cm`. | P0 | M3 | U |
| FR-PDF-052 | `PushClip` MUST emit `q`, the path and `W n` (NonZero) or `W* n` (EvenOdd); `PopClip` MUST emit `Q`; the antialias flag MUST be ignored. | P0 | M3 | U |
| FR-PDF-053 | Path verbs MUST map to `m`, `l`, `c` and `h`; `QuadTo` MUST become the exactly equivalent cubic; a closed axis-aligned four-point rectangle SHOULD be written with `re`. | P0 | M3 | U |
| FR-PDF-054 | `FillPath` with a solid paint MUST emit the path and `f` (NonZero) or `f*` (EvenOdd); other paints MUST follow section 6.5. | P0 | M3 | U |
| FR-PDF-055 | `StrokePath` MUST set `w`, `J` (Flat 0, Round 1, Square 2), `j` (Miter 0, Round 1, Bevel 2), `M` and `d` from the `StrokeStyle` and emit the path with `S`; a hairline (width 0) MUST be written as `0 w`. | P0 | M3 | U |
| FR-PDF-056 | A dashed stroke with `CapsOnDashes = false` MUST be converted with `PathGeometry` dash and stroke-to-outline into a filled path, because PDF applies caps to every dash. The outline has only the dashes near the page, except in content that is drawn in several places. A stroke with more than 50,000 dashes there is a raster island, as in SVG, EMF and XPS. | P1 | M3 | U, V |
| FR-PDF-057 | The graphics-state tracker MUST omit operators that set a value already in effect (colors, line parameters, dash, ExtGState) and MUST restore its knowledge on `Q`. | P1 | M3 | U |
| FR-PDF-058 | A `FillPath` immediately followed by a `StrokePath` of the same path with solid paints SHOULD be written as one `B` or `B*` operation. | P2 | M3 | U |
| FR-PDF-059 | `DrawGlyphRun` MUST be written inside `BT`/`ET` with `Tf`, `Tm` and `TJ` following section 6.8; `Tc`, `Tw`, `Tz`, `TL` and `Ts` MUST stay at their defaults. | P0 | M3 | U |
| FR-PDF-060 | `DrawImage` MUST emit `q`, the mapping matrix combined with the image-space flip of section 6.4 as `cm`, an ExtGState when opacity is below 1, `Do` and `Q`; a source rectangle other than the unit square MUST be applied as a clip plus an adjusted matrix without re-encoding the image. | P0 | M3 | U, V |
| FR-PDF-061 | `DrawList` MUST emit `q`, the sub-list matrix as `cm`, either `Do` of the sub-list's Form XObject (FR-PDF-131) or the inlined commands, and `Q`. | P0 | M3 | U |
| FR-PDF-062 | With tagging enabled, `BeginTag`/`EndTag` MUST become `BDC` with an `/MCID` property list and `EMC` (section 6.11); with tagging disabled they MUST be ignored. | P0 | M3 | U |
| FR-PDF-063 | With tagging enabled, `BeginArtifact`/`EndArtifact` MUST become `/Artifact` `BDC` sequences with `/Type` `/Background`, `/Pagination` or `/Layout`, and `EMC`. | P0 | M3 | U |
| FR-PDF-064 | `Link` commands MUST draw nothing and MUST produce link annotations (section 4.11). | P0 | M3 | U |
| FR-PDF-065 | Marked-content sequences MUST be balanced within each content stream and MUST enclose whole `BT`/`ET` text objects rather than start or end inside them. | P0 | M3 | U |
| FR-PDF-066 | The emitter MUST keep the `q` nesting depth within 28 for PDF 1.4 and PDF/A-1 to PDF/A-3 (ISO 19005-2 section 6.1.13) by folding transforms; when the limit would still be exceeded, the deepest subtree MUST be drawn as a raster island with `PS2707` (warning). | P2 | M3 | U |
| FR-PDF-067 | Uncompressed content streams (`ContentStreams = None`) MUST put one operator with its operands per line so they can be diffed in tests. | P2 | M3 | U |

### 4.5 Color

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-080 | Solid colors MUST be written as DeviceRGB (`rg`, `RG`) with components rounded to 1/10,000; alpha below 1 MUST be applied through an ExtGState (section 4.6). | P0 | M3 | U |
| FR-PDF-081 | Under PDF/A, DeviceRGB and DeviceGray MUST be used only together with the sRGB output intent (FR-PDF-300), and DeviceCMYK MUST NOT be used. | P0 | M3 | C |
| FR-PDF-082 | Grayscale images MUST use DeviceGray; images with a valid embedded ICC profile MUST use `ICCBased` with `/N` equal to the component count and `/Alternate` DeviceGray, DeviceRGB or DeviceCMYK, written once per profile hash. | P0 | M3 | U |
| FR-PDF-083 | Palette images with at most 256 entries MUST be written as `/Indexed /DeviceRGB` with the palette as the lookup string and unexpanded index samples. | P1 | M3 | U |
| FR-PDF-084 | CMYK and YCCK JPEG images MUST pass through as DeviceCMYK (or `ICCBased` with their embedded profile) with `/Decode [1 0 1 0 1 0 1 0]` when an Adobe APP14 marker indicates inverted samples; under PDF/A without an embedded CMYK profile they MUST be converted to sRGB (FR-PDF-153). | P1 | M3 | U, V |
| FR-PDF-085 | ICC profile streams and Indexed lookup tables MUST be written once per document as indirect objects and referenced by name from each resource dictionary that uses them. | P1 | M3 | U |
| FR-PDF-086 | An embedded ICC profile that fails validation in [14](14-pictures-imaging.md) MUST be dropped, and the image MUST be written in the device space for its component count with `PS2709` (warning). | P1 | M3 | U |
| FR-PDF-087 | Color components outside [0, 1] reaching the writer MUST be clamped silently. | P2 | M3 | U |

### 4.6 Transparency

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-090 | Constant opacity on fills, strokes, glyph runs and images MUST be applied with ExtGState dictionaries (`/ca` non-stroking, `/CA` stroking) interned by value. | P0 | M3 | U |
| FR-PDF-091 | `PushLayer` MUST become a transparency group Form XObject (`/Group << /S /Transparency /I isolated /K false /CS /DeviceRGB >>`, `/BBox` from `LayerParams.Bounds` or the computed content bounds) painted with an ExtGState that sets `/CA` and `/ca` to the layer opacity, `/BM` and `/SMask`. | P0 | M3 | U, V |
| FR-PDF-092 | A layer with Normal blend, no mask, no effects and opacity 1 MUST be written inline without a group; a layer whose content is a single painting command MAY be written inline with its opacity applied to that command. | P1 | M3 | U |
| FR-PDF-093 | Blend modes MUST map one-to-one to the PDF names Normal, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn, HardLight, SoftLight, Difference, Exclusion, Hue, Saturation, Color and Luminosity. | P0 | M3 | U, V |
| FR-PDF-094 | Soft masks MUST be written as `/SMask << /Type /Mask /S /Alpha >>` or `/S /Luminosity` with `/G` a transparency group Form XObject of the mask sub-list (with `/CS /DeviceRGB` for luminosity masks). | P0 | M3 | U, V |
| FR-PDF-095 | A layer's `ClipPathId` MUST be applied as a clip around the group invocation, not inside the group. | P0 | M3 | U |
| FR-PDF-096 | Layers with an `EffectStack` MUST be drawn as raster islands at `RasterIslandDpi`, confined to the layer bounds (FR-DLS-071), as an 8-bit RGB image with an 8-bit DeviceGray SMask; surrounding content MUST stay vector. | P0 | M3 | V |
| FR-PDF-097 | When `InvisibleTextOverIslands` is true, glyph runs inside a raster island MUST also be written over the island with text rendering mode 3, so the text stays searchable, selectable and taggable. | P1 | M3 | U |
| FR-PDF-098 | Pages that contain transparency (groups, soft masks, non-Normal blend modes, opacity below 1 or SMask images) MUST carry `/Group << /S /Transparency /CS /DeviceRGB >>`. | P1 | M3 | U |
| FR-PDF-099 | Knockout groups MUST NOT be produced (`/K false`), because the display list has no knockout semantics. | P2 | M3 | U |
| FR-PDF-100 | Raster-island images MUST be deduplicated by pixel hash, and islands drawn at the same position on several pages (for example a shadow on a layout shape) MUST share one image object. | P1 | M3 | U |
| FR-PDF-101 | The PDF backend MUST declare `BlendModes`, `SoftMasks`, `RectGradients`, `PatternPaint`, `ImageTiling`, `TextAsGlyphs`, `Links`, `StructureTags` and `Isolation`, and not `Effects` or `ShapeGradients`; for PDF/A-1 it MUST declare only `PatternPaint`, `ImageTiling`, `TextAsGlyphs`, `Links` and `StructureTags`. | P0 | M3 | U |
| FR-PDF-102 | For PDF/A-1, transparency MUST be flattened as section 6.7 specifies: each transparent layer and its backdrop region are rendered opaque into one island image without a mask, and content painted later stays vector. | P0 | M3 | V, C |
| FR-PDF-103 | Raster-island resolution MUST be `RasterIslandDpi`, reduced when needed so the island stays within the raster-island pixel limit of [05](05-diagnostics-limits-resources.md), with `PS2710` (info) when reduced. | P1 | M3 | U |

### 4.7 Shadings and gradients

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-110 | `LinearGradientPaint` MUST be written as an axial shading (`/ShadingType 2`, `/ColorSpace /DeviceRGB`, `/Coords`, `/Domain [0 1]`, `/Extend [true true]` for pad) painted with `sh` inside the fill clip, with the paint transform applied by `cm` (section 6.5). | P0 | M3 | U, V |
| FR-PDF-111 | `RadialGradientPaint` MUST be written as a radial shading (`/ShadingType 3`, `/Coords [fx fy fr cx cy r]`) painted the same way. | P0 | M3 | U, V |
| FR-PDF-112 | Two stops MUST become one type 2 function (`/C0`, `/C1`, `/N 1`); three or more MUST become a type 3 stitching function of type 2 sub-functions with `/Bounds` and `/Encode`; equal offsets MUST produce a zero-width segment that renders a hard edge. | P0 | M3 | U |
| FR-PDF-113 | When the first stop is above 0 or the last below 1, the end colors MUST be extended to 0 and 1. | P0 | M3 | U |
| FR-PDF-114 | Gradients with stop alpha below 1 MUST be written as an opaque color shading plus a luminosity soft mask whose shading has the same geometry and a DeviceGray function of the stop alphas. | P0 | M3 | V |
| FR-PDF-115 | Repeat and reflect extend modes MUST be written by widening the shading domain to cover the fill bounds with a stitching function of repeated segments (reflect: alternating `/Encode [1 0]`); when more than 1,024 repetitions would be needed the fill MUST be a raster island with `PS2711` (info). | P1 | M3 | U, V |
| FR-PDF-116 | `LinearSrgb` interpolation MUST be approximated with inserted intermediate stops so the per-channel error against linear-light interpolation is at most 1/255. | P2 | M3 | U |
| FR-PDF-117 | `RectGradientPaint` MUST be written exactly as up to four axial shadings clipped to the wedges from `RectGradientDecomposition` plus a solid fill of the focus rectangle, all intersected with the fill path (section 6.6). | P0 | M3 | U, V |
| FR-PDF-118 | `ShapeGradientPaint` MUST be drawn as a raster island of the fill only, clipped to the path, with the outline and other content kept vector (03 §5.2). | P0 | M3 | V |
| FR-PDF-119 | Gradient strokes MUST be converted to a fill path with stroke-to-outline and painted like a gradient fill; gradient glyph fills MUST clip with text rendering mode 7 and paint with `sh`. A gradient fill or stroke whose shape is a hairline that no fill path can stand for is drawn as a raster island. | P0 | M3 | U, V |
| FR-PDF-120 | Shadings and functions MUST be interned by structural equality across the whole document. | P1 | M3 | U |

### 4.8 Patterns and reuse

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-130 | `PatternPaint` MUST be written as a colored tiling pattern (`/PatternType 1`, `/PaintType 1`, `/TilingType 1`) with `/BBox`, `/XStep` and `/YStep` from the tile rectangle, the tile sub-list or tile image as its content, and `/Matrix` equal to the paint transform times the CTM at the point of use relative to the page's default space. | P0 | M3 | U, V |
| FR-PDF-131 | A sub-list drawn by more than one `DrawList` command in the document MUST be written once as a Form XObject (`/Subtype /Form`, `/BBox` = sub-list bounds, own resources) and invoked with `Do`; a sub-list used once MAY be inlined. | P0 | M3 | U |
| FR-PDF-132 | Tiling patterns MUST be interned by (paint resource, effective matrix), because the pattern matrix depends on the CTM. | P1 | M3 | U |
| FR-PDF-133 | `ImagePaint` MUST become a tiling pattern of the image for tile mode Tile, a pattern of 2×1, 1×2 or 2×2 mirrored copies for FlipX, FlipY and FlipXY, and a clipped `Do` for mode None, with alignment and scale from the paint. | P0 | M3 | V |
| FR-PDF-134 | A pattern whose tile is smaller than 0.5 pt, or that would need more than 1,000,000 tiles to cover the fill bounds, MUST be replaced by a raster island with `PS2712` (info). | P2 | M3 | U |
| FR-PDF-135 | Form XObjects MUST carry their own minimal resource dictionaries and MUST NOT rely on inherited page resources. | P0 | M3 | U |
| FR-PDF-136 | Sub-lists that contain structure tags MUST be inlined into each page, so MCIDs are always page-level; only untagged or artifact-only sub-lists MAY be shared as Form XObjects. | P0 | M3 | U, C |

### 4.9 Images

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-140 | Image XObjects MUST be interned by (blob ID, crop, effect-chain hash, target pixel size, color handling, mask mode), so an image used on many slides is written once per distinct rendition. | P0 | M3 | U |
| FR-PDF-141 | Image objects MUST be deferred: the object number is allocated at first use, the largest target pixel size over all uses is recorded, and the image is encoded and written at `EndDocument`, so page streaming never holds image bytes. | P0 | M3 | U, B |
| FR-PDF-142 | A JPEG source MUST pass through unchanged as `/Filter /DCTDecode` when `PassThroughJpeg` is true, `ImageResource.IsPassThroughEligible` is true, the stream is 8-bit baseline or progressive Huffman-coded with 1, 3 or 4 components, and no downsampling or color conversion applies. | P0 | M3 | U |
| FR-PDF-143 | JPEG sources that are 12-bit, arithmetic-coded, lossless or hierarchical MUST be decoded and re-encoded according to the compression mode, with `PS2713` (info). | P1 | M3 | U |
| FR-PDF-144 | Lossless images MUST be Flate-encoded with PNG predictors (`/DecodeParms << /Predictor 15 /Colors n /BitsPerComponent b /Columns w >>`), choosing per row the PNG filter with the smallest sum of absolute values. | P0 | M3 | U |
| FR-PDF-145 | Images with alpha MUST be written as a color image plus an `/SMask` image (DeviceGray, Flate); a fully opaque alpha channel MUST be dropped, and an alpha channel with only the values 0 and 255 SHOULD become a 1-bit SMask. | P0 | M3 | U |
| FR-PDF-146 | Compression mode `Auto` MUST pass eligible JPEG through, re-encode JPEG sources that need processing (effects, crop, downsampling, conversion) as JPEG at `JpegQuality`, and encode every other image losslessly. | P0 | M3 | U |
| FR-PDF-147 | Mode `Lossless` MUST Flate-encode every image that is not passed through; mode `Jpeg` MUST JPEG-encode every opaque color or gray image that is not passed through; alpha data MUST always be lossless. | P0 | M3 | U |
| FR-PDF-148 | Mode `Smallest` MUST produce the Flate, JPEG (at `JpegQuality`) and, when eligible, pass-through encodings of each image and keep the smallest, choosing Flate on ties. | P1 | M3 | U |
| FR-PDF-149 | With `SufficientResolution` set, an image whose effective resolution at its largest placed size exceeds 1.1 × `SufficientResolution` on either axis MUST be downsampled to exactly `SufficientResolution` with the high-quality resampler of [25](25-raster-backend.md), keeping the aspect ratio; images MUST NOT be upsampled. | P0 | M3 | U |
| FR-PDF-150 | Effective resolution MUST be computed per image axis as source pixels divided by the destination side length in inches, using the side lengths of the destination parallelogram in page space. | P0 | M3 | U |
| FR-PDF-151 | `TransparentColor` MUST be applied as a color-key `/Mask [min max …]` of the key color ± `Tolerance` per channel on opaque RGB and gray images, and MUST be ignored with `PS2714` (info) for images that already have alpha. | P1 | M3 | U |
| FR-PDF-152 | Interpolation `Nearest` MUST omit `/Interpolate`; other modes MUST write `/Interpolate true`, except under PDF/A where `/Interpolate true` MUST NOT be written and an image enlarged more than four times SHOULD instead be pre-resampled with the requested filter. | P1 | M3 | U, C |
| FR-PDF-153 | Under PDF/A, CMYK images without an embedded profile, and images in any color space the output intent does not cover, MUST be converted to sRGB before encoding. | P0 | M3 | C |
| FR-PDF-154 | 16-bit images MUST be reduced to 8 bits per component; 1-, 2- and 4-bit gray and palette images MUST keep their bit depth. | P1 | M3 | U |
| FR-PDF-155 | Vector images (EMF, WMF and SVG sources that carry a sub-list) MUST be written as interned Form XObjects of their sub-list, except that with `MetafilesAsPng` EMF and WMF sources MUST be rasterized at `MetafileRasterDpi` for their placed size and embedded losslessly; SVG sources stay vector. | P0 | M3 | U, V |
| FR-PDF-156 | Crops and image effects MUST be materialized through `IImageMaterializer` at the target pixel size; the writer MUST NOT implement image effects itself. | P0 | M3 | A |
| FR-PDF-157 | Image dictionaries MUST contain `/Width`, `/Height`, `/ColorSpace`, `/BitsPerComponent` and the filter parameters, and MUST NOT contain `/Intent`, `/Alternates`, `/OPI` or `/Name`. | P1 | M3 | U, C |
| FR-PDF-158 | An image whose target size is below one pixel MUST be skipped with `PS2715` (info); an image above the raster pixel limit of [05](05-diagnostics-limits-resources.md) MUST be downsampled to the limit with `PS2716` (warning). | P1 | M3 | U |
| FR-PDF-159 | Enhancement: JPEG re-encoding SHOULD use optimized Huffman tables, and 4:2:0 chroma subsampling below quality 90 and 4:4:4 at 90 and above, to cut size without visible loss; the encoder MUST stay deterministic. | P2 | M3 | B |
| FR-PDF-160 | Enhancement: images that differ in encoded bytes but decode to identical pixels SHOULD be deduplicated by decoded-pixel hash when they are not passed through. | P2 | M3 | U |
| FR-PDF-161 | JPEG and PNG-predictor encoding MUST use the managed encoders of [14](14-pictures-imaging.md) and [25](25-raster-backend.md); the PDF package MUST NOT contain its own image codecs. | P0 | M3 | A |

### 4.10 Fonts and text

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-180 | Every glyph run MUST be drawn with text operators using a Type 0 font with `/Encoding /Identity-H` and one descendant CIDFont, unless its font is restricted (FR-PDF-195), synthetic styles force another rendering (FR-PDF-205) or the run uses a non-embedded common font (FR-PDF-200). | P0 | M3 | U |
| FR-PDF-181 | Fonts with TrueType outlines MUST be embedded as `/CIDFontType2` with `/FontFile2`, `/CIDToGIDMap /Identity` and CID equal to glyph ID. | P0 | M3 | U, C |
| FR-PDF-182 | Fonts with CFF outlines MUST be embedded as `/CIDFontType0` with `/FontFile3 /Subtype /CIDFontType0C` holding a CID-keyed CFF (name-keyed CFF converted with ROS Adobe-Identity-0 and CID equal to glyph ID); outside PDF/A-1, PDF 1.6 and later output MAY embed the OpenType file as `/FontFile3 /Subtype /OpenType`. | P0 | M3 | U, C |
| FR-PDF-183 | `/CIDSystemInfo` MUST be `<< /Registry (Adobe) /Ordering (Identity) /Supplement 0 >>`. | P0 | M3 | U |
| FR-PDF-184 | Subset fonts MUST contain only the glyphs used in the document plus glyph 0 and composite-glyph components, MUST keep glyph IDs, and MUST be named `ABCDEF+PostScriptName` with a six-letter uppercase tag derived from a hash of the font identity and glyph set. | P0 | M3 | U |
| FR-PDF-185 | Full embedding (`Embedding = Full`, or `fsType` bit 0x0100 no-subsetting) MUST embed the complete font program, as a standalone font when the source is a collection, without a subset tag. | P0 | M3 | U |
| FR-PDF-186 | There MUST be one Type 0 font per (font face, embedding mode) for the whole document; glyph usage MUST accumulate across pages and the font program MUST be written at `EndDocument`. | P0 | M3 | U |
| FR-PDF-187 | `/W` MUST give every used glyph's advance from `hmtx` in 1/1000 em, using `c [w1 w2 …]` for consecutive CIDs and `c1 c2 w` for equal-width runs, with `/DW` set to the most frequent width. | P0 | M3 | U, C |
| FR-PDF-188 | Font descriptors MUST contain `/FontName`, `/Flags` (Symbolic for CIDFonts; FixedPitch, Serif and Italic from `post`, `OS/2` and `head`), `/FontBBox`, `/ItalicAngle`, `/Ascent`, `/Descent`, `/CapHeight` (70% of the ascent when `OS/2` has none), `/StemV` (from `usWeightClass` by a fixed table) and the font file reference. | P0 | M3 | U, C |
| FR-PDF-189 | Every Type 0 font MUST have a ToUnicode CMap built from the glyph runs' cluster maps as section 6.9 specifies, including one-glyph-to-many-code-points entries for ligatures. | P0 | M3 | U, C |
| FR-PDF-190 | When one glyph ID maps to different text in different clusters, the ToUnicode entry MUST use the first mapping in document order, and every other occurrence MUST be wrapped in a `/Span << /ActualText … >>` sequence. A capital glyph that stands for a lower-case letter (synthesized small capitals) MUST always have ActualText and only a weak ToUnicode mapping (section 6.9), so that the capital keeps its own text elsewhere. | P0 | M3 | U |
| FR-PDF-191 | A glyph without a Unicode mapping MUST be mapped to its cluster text when available and to U+FFFD otherwise; under PDF/A level u or a, PDF/UA and WTPDF its run MUST also carry ActualText from the source text. | P0 | M3 | U, C |
| FR-PDF-192 | Glyph 0 (`.notdef`) MUST NOT be shown with text operators under PDF/A-2, PDF/A-3, PDF/A-4 and PDF/UA; it MUST be drawn as an outline path with ActualText instead. | P0 | M3 | C |
| FR-PDF-193 | Right-to-left runs MUST be written in the visual order the display list positions them and, when `ActualTextForRtl` is true or tagging is on, wrapped in a `/Span` whose ActualText is the run's logical-order source text. The default stays true: PDFium (measured in Edge 159, select all, Hebrew and Arabic words) gives the logical order with and without it; Poppler's `pdftotext` reverses the letters of a word that has such an ActualText, because it orders the replacement text like glyphs, so a check with that tool sets the option to false on an untagged file. | P1 | M3 | U |
| FR-PDF-194 | Vertical runs MUST use Identity-H with one `Tm` per glyph carrying its position and, for vertical-rotated orientation, a 90° rotation; Identity-V MUST NOT be used. | P1 | M3 | U, V |
| FR-PDF-195 | Fonts whose `fsType` forbids embedding (restricted license 0x0002 with no less restrictive bit, or bitmap-only 0x0200) MUST NOT be embedded; their runs MUST be drawn per `Restricted`: `Outline` as filled glyph paths with ActualText, `Raster` as a raster island with invisible text in an embeddable fallback font, `Error` as a failure with `PS2717`. | P0 | M3 | U |
| FR-PDF-196 | Installable (0x0000), preview-and-print (0x0004) and editable (0x0008) fonts MUST be embedded. | P0 | M3 | U |
| FR-PDF-197 | Outline fallback MUST draw each glyph outline from `IFontFaceRef.GetOutline` with the run's fill and stroke paints and the run's structure tag, so the page looks the same and text extraction works through ActualText. | P0 | M3 | U, V |
| FR-PDF-198 | Synthetic bold MUST be written with rendering mode 2, line width equal to the run's synthetic stroke width and stroke color equal to the fill color; a run that is also stroked MUST be drawn as outlines. | P0 | M3 | V |
| FR-PDF-199 | Synthetic oblique MUST be written as a skew in the run's text matrix (`1 0 tan(angle) 1` in text space). | P0 | M3 | V |
| FR-PDF-200 | When `EmbedCommonFontsForAscii` is false and the profile allows non-embedded fonts, a run whose characters are all in 0x20–0x7E, whose glyphs map one-to-one through `cmap` and whose family is in the common set (section 6.9) MUST use a non-embedded simple font (`/Subtype /TrueType`, or the standard Type 1 name for base-14 families) with `/WinAnsiEncoding` and `/Widths` for codes 32–126; other runs of that family MUST still be embedded. | P1 | M3 | U |
| FR-PDF-201 | PDF/A, PDF/UA and WTPDF output MUST embed every font, including fonts used only with rendering mode 3, and MUST override `EmbedCommonFontsForAscii = false` with `PS2702`. | P0 | M3 | C |
| FR-PDF-202 | When `ColorGlyphs` is true, color glyphs (COLR/CPAL, CBDT/CBLC, sbix) MUST be drawn as vector paths in their palette colors or as images, with the text of the run as invisible text (section 6.10); when false, the monochrome outlines MUST be shown with text operators. | P1 | M3 | V |
| FR-PDF-203 | `TJ` adjustments MUST be computed against absolute target positions (section 6.8), so rounding error never exceeds 0.001 em at any glyph of a run. | P0 | M3 | U |
| FR-PDF-204 | A run with per-glyph vertical offsets MUST end the current `TJ` array and set a new `Tm` at each change of vertical offset. | P0 | M3 | U |
| FR-PDF-205 | `SyntheticStyles = Outlines` MUST draw synthetic bold and oblique runs as outline paths with ActualText; `Raster` MUST draw them as raster islands with invisible text. | P2 | M3 | U |
| FR-PDF-206 | Text rendering modes MUST be 0 (fill), 1 (stroke), 2 (fill and stroke), 3 (invisible) and 7 (clip); a run whose fill or stroke paint is not solid MUST use mode 7 clipping for the fill and outline conversion for the stroke. Mode 2 is used only when fill and stroke are solid and opaque, and synthetic bold (mode 2 in the fill color) only for a solid opaque fill without a stroke; otherwise the fill or the stroke would show through the other, so the stroke is drawn as an outline path after the text, or a bold run as an outline path with ActualText. A run under `Restricted = Raster` or `SyntheticStyles = Raster` whose paint is not solid is drawn as an outline path with ActualText. | P0 | M3 | U |
| FR-PDF-207 | `PushClipGlyphs` MUST be written as a text object with rendering mode 7 inside `q`, so the glyph clip applies until the matching `Q`. | P0 | M3 | U, V |
| FR-PDF-208 | Font subsets MUST come from the subsetter of [12](12-fonts-text-layout.md) and MUST pass its validation; on subsetting failure the font MUST be fully embedded with `PS2718` (warning), and a font program that cannot be read MUST fall back to outlines with `PS2719` (warning). | P0 | M3 | U |
| FR-PDF-209 | For PDF/A-1, CIDFont subsets MUST carry a `/CIDSet` stream listing exactly the CIDs present; other profiles MUST omit `/CIDSet`. | P0 | M3 | C |
| FR-PDF-210 | Under PDF/A-1, a font whose `/W` array would exceed 8,191 elements MUST be split into several Type 0 fonts with disjoint glyph sets. | P2 | M3 | U |
| FR-PDF-211 | Collections and variable fonts MUST be embedded as the single face or static instance the run uses, instantiated by [12](12-fonts-text-layout.md) at the run's axis values. | P1 | M3 | U |
| FR-PDF-212 | Fonts MUST be interned by face identity (font program hash, face index, variation coordinates), never by family name. | P0 | M3 | U |
| FR-PDF-213 | A run whose fill is fully transparent and that has no stroke MUST be written with rendering mode 3 instead of being dropped, so its text stays extractable. | P2 | M3 | U |

### 4.11 Links and destinations

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-230 | Each `Link` command MUST produce a link annotation (`/Subtype /Link`) whose `/Rect` is the bounding box of the region path in default user space, with `/Border [0 0 0]`, `/F 4` and no appearance dictionary. | P0 | M3 | U, C |
| FR-PDF-231 | `LinkTarget.Uri` MUST become a URI action (`/S /URI`) with the target converted from IRI to a 7-bit URI by percent-encoding (RFC 3987 §3.1); `javascript:`, `vbscript:` and `data:` targets MUST be dropped with `PS2720` (warning); `file:` and relative targets MUST be kept as URI actions. | P0 | M3 | U |
| FR-PDF-232 | `LinkTarget.Page` MUST become the explicit destination `[page /Fit]` of the page that shows the target slide in the current layout; a target slide that is not exported MUST drop the link with `PS2721` (info). | P0 | M3 | U |
| FR-PDF-233 | Named actions MUST map NextPage, PreviousPage, FirstPage and LastPage to `/S /Named` with `/N /NextPage`, `/PrevPage`, `/FirstPage` and `/LastPage`; `EndShow` has no PDF equivalent and MUST be dropped with `PS2722` (info). | P0 | M3 | U |
| FR-PDF-234 | `LinkTarget.Email` MUST become a URI action with a `mailto:` URI whose address and subject are percent-encoded (RFC 6068). | P0 | M3 | U |
| FR-PDF-235 | For PDF 1.6 and later (not PDF/A-1), a link region that is not an axis-aligned rectangle MUST also carry `/QuadPoints` with one quadrilateral per region subpath bounding parallelogram. | P2 | M3 | U |
| FR-PDF-236 | A link whose region has zero area after transformation MUST be dropped with `PS2723` (info). | P2 | M3 | U |
| FR-PDF-237 | With tagging enabled, each link annotation MUST have `/StructParent`, a `Link` structure element that holds the link text's marked content and an object reference (`/Type /OBJR`) to the annotation, and `/Contents` with the screen tip or, when absent, the link text. | P0 | M3 | C |
| FR-PDF-238 | `/Annots` MUST list annotations in structure order, and tagged pages with annotations MUST set `/Tabs /S`. | P0 | M3 | C |
| FR-PDF-239 | With `NamedDestinations`, the Names dictionary MUST hold a `/Dests` name tree with one entry `slide-<sldId>` per exported slide, keys sorted in byte order. | P2 | M3 | U |

### 4.12 Outline, page labels and viewer settings

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-250 | With `Outlines = Slides`, the outline MUST contain one item per exported slide in page order, titled with the slide's effective title text (line breaks and tabs folded to single spaces, trimmed, at most 255 characters), or with `OutlineFallbackTitle` formatted with the slide number when the slide has no title text. | P0 | M3 | U |
| FR-PDF-251 | With `SectionsAndSlides`, top-level items MUST be the sections in deck order, named by section name, with their exported slides as children; sections without exported slides MUST be omitted; a section item's destination MUST be its first exported slide; decks without sections MUST produce the `Slides` outline. | P0 | M3 | U |
| FR-PDF-252 | Outline items MUST carry `/Title`, `/Parent`, `/Prev`, `/Next`, `/First`, `/Last`, `/Count` (positive when `OutlineOpen`, negative otherwise) and `/Dest [page /Fit]`. | P0 | M3 | U |
| FR-PDF-253 | For notes and handout layouts, outline items MUST point to the page that shows the slide (its notes page, or the handout page containing its image). | P1 | M3 | U |
| FR-PDF-254 | `PageMode = Auto` MUST write `/PageMode /UseOutlines` when an outline exists and omit the key otherwise; explicit modes MUST be written as given. | P1 | M3 | U |
| FR-PDF-255 | Enhancement: slide layouts SHOULD set `/OpenAction [first page /Fit]` and `/PageLayout /SinglePage`, so the document opens one whole slide at a time like a presentation. | P2 | M3 | U |
| FR-PDF-260 | With `PageLabels`, the catalog MUST carry `/PageLabels` with decimal ranges (`/S /D`) whose `/St` values make each page label equal to the slide number it shows (including the deck's first-slide-number offset, [07](07-document-model.md)), starting a new range at each discontinuity. | P1 | M3 | U |
| FR-PDF-261 | Notes pages MUST carry their slide's number as label; handout pages MUST use labels with prefix `Handout ` and decimal numbers from 1. | P2 | M3 | U |
| FR-PDF-262 | When every page label equals its page index plus one, `/PageLabels` MUST be omitted. | P2 | M3 | U |
| FR-PDF-263 | `DisplayDocTitle` MUST write `/ViewerPreferences << /DisplayDocTitle true >>`; it MUST be forced for PDF/UA and WTPDF. | P1 | M3 | U, C |
| FR-PDF-264 | With `PageTransitions` (P2, not under PDF/A), slide transitions MUST be written as page `/Trans` dictionaries mapped per section 6.15, and slide auto-advance times as `/Dur`. | P2 | M3 | U |

### 4.13 Metadata

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-270 | For PDF 1.x, the information dictionary MUST contain `/Title`, `/Author`, `/Subject`, `/Keywords`, `/Creator`, `/Producer`, `/CreationDate` and `/ModDate` from `PdfMetadataOptions`, or from the core and extended document properties ([07](07-document-model.md)) when an option is null; empty values MUST be omitted. | P0 | M3 | U |
| FR-PDF-271 | For PDF 2.0, the information dictionary MUST contain only `/CreationDate` and `/ModDate` (ISO 32000-2 deprecates the other keys) and all other metadata MUST be carried by XMP; for PDF/A-4 there MUST be no information dictionary (section 6.1.3 of ISO 19005-4:2020 allows one only together with `/PieceInfo` in the catalog). | P0 | M3 | U, C |
| FR-PDF-272 | XMP MUST be written as an unfiltered `/Type /Metadata /Subtype /XML` stream referenced from the catalog when `WriteXmp` is true or the profile requires it, as a UTF-8 packet with the standard `xpacket` header and a read-only (`end="r"`) trailer. | P0 | M3 | U, C |
| FR-PDF-273 | XMP MUST contain `dc:title` (x-default), `dc:creator`, `dc:description`, `dc:format` (`application/pdf`), `dc:language`, `pdf:Keywords`, `pdf:Producer`, `xmp:CreatorTool`, `xmp:CreateDate`, `xmp:ModifyDate`, `xmp:MetadataDate`, `xmpMM:DocumentID` and `xmpMM:InstanceID` (`uuid:` URNs) when values exist, plus the identification required by the profile. | P0 | M3 | U, C |
| FR-PDF-274 | Information-dictionary and XMP values MUST be equivalent as PDF/A requires: Title with `dc:title`, Author with a single `dc:creator` entry, Subject with `dc:description`, Keywords with `pdf:Keywords`, Creator with `xmp:CreatorTool`, Producer with `pdf:Producer`, and dates with the XMP dates at the same instant and offset. | P0 | M3 | C |
| FR-PDF-275 | Dates MUST come only from options or document properties; when neither provides one, the date keys MUST be omitted and the clock MUST NOT be read (C8). The signing time (section 6.16) is the only exception. | P0 | M3 | U |
| FR-PDF-276 | `Producer` MUST default to `PowerSharp` followed by the informational version without build metadata; `Creator` MUST default to the application name from extended properties and be omitted when absent. | P1 | M3 | U |
| FR-PDF-277 | `/Lang` MUST be written from the option `Metadata.Language`, else from the document in the order of SR-PDF-006; for PDF/UA, WTPDF and PDF/A level a, a missing language MUST fail the export with `PS2724` before any byte is written. | P0 | M3 | U, C |
| FR-PDF-278 | With `IncludeCustomProperties`, custom document properties of text, number, boolean and date type MUST be written as additional information-dictionary keys (PDF 1.x) and as XMP properties in the PowerSharp custom-properties schema, declared through the PDF/A extension schema container for PDF/A-1, 2 and 3. | P2 | M3 | U, C |
| FR-PDF-279 | `xmpMM:DocumentID` MUST be `DocumentId` when set, otherwise a name-based UUID (RFC 9562 version 5) of the presentation's document identifier property, or of the SHA-256 of all page content streams when the deck has none; `xmpMM:InstanceID` MUST be a name-based UUID of the file identifier. | P1 | M3 | U |
| FR-PDF-280 | XMP MUST be serialized deterministically (fixed prefixes, fixed property order, fixed whitespace), with characters not allowed in XML 1.0 removed and `PS2725` (info) emitted once. | P0 | M3 | U |
| FR-PDF-281 | Enhancement: XMP SHOULD include `xmpTPg:NPages` with the page count. | P2 | M3 | U |
| FR-PDF-286 | `IPdfExportExtension.OnFinishDocument` MUST be called once after the last page and before metadata is written, and MUST only be able to add associated files and XMP properties; an addition the profile forbids (associated files under PDF/A-1, PDF/A-2 or PDF/A-4 without f) MUST fail with `PS2726`. Chapter 40 uses this hook. | P1 | M3 | U |

### 4.14 PDF/A

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-290 | A PDF/A profile MUST force its base version (PDF/A-1: 1.4; PDF/A-2 and PDF/A-3: 1.7; PDF/A-4: 2.0), full font embedding of every used font, XMP with identification, the output intent and no encryption; `Encryption` together with PDF/A MUST be rejected with `PS2701`. | P0 | M3 | U, C |
| FR-PDF-291 | PDF/A-1 MUST NOT use object streams, cross-reference streams, transparency (flattened per FR-PDF-102), optional content, `/QuadPoints` or any feature introduced after PDF 1.4. | P0 | M3 | C |
| FR-PDF-292 | Identification MUST be `pdfaid:part` and `pdfaid:conformance` (`A`, `B` or `U`) for parts 1–3, and `pdfaid:part` 4 with `pdfaid:rev` 2020 for PDF/A-4, plus `pdfaid:conformance` `F` or `E` only for 4f and 4e. | P0 | M3 | C |
| FR-PDF-293 | Level a (1a, 2a, 3a) MUST force tagging (section 4.15) and Unicode mapping of all text; level u (2u, 3u) MUST force Unicode mapping (FR-PDF-191) without requiring tags. | P0 | M3 | C |
| FR-PDF-294 | PDF/A-2, PDF/A-3 and PDF/A-4 MUST keep transparency, blend modes and soft masks as vector constructs with the page group of FR-PDF-098. | P0 | M3 | C |
| FR-PDF-295 | PDF/A-3 and PDF/A-4f with `EmbedOleData` MUST embed OLE payloads as associated files (section 6.14) referenced from the catalog `/AF` and from the `/AF` of each page that shows the object. | P1 | M3 | C |
| FR-PDF-296 | PDF/A-1, PDF/A-2 and PDF/A-4 without f MUST NOT embed files; `EmbedOleData` MUST then be ignored with `PS2702`. | P1 | M3 | U |
| FR-PDF-297 | When PDF/A-4f is requested and no file is embedded, the exporter MUST write the PDF/A-4 identification instead, with `PS2702`. | P2 | M3 | U |
| FR-PDF-298 | PDF/A-4e MUST be written like PDF/A-4 with `pdfaid:conformance` `E`; PowerSharp produces no 3D or rich-media content. | P3 | M3 | C |
| FR-PDF-299 | For PDF/A-1, 2 and 3, every XMP property outside the predefined schemas MUST be declared with the PDF/A extension schema container (`pdfaExtension:schemas`). | P1 | M3 | C |
| FR-PDF-300 | Every PDF/A file MUST carry one output intent `/Type /OutputIntent /S /GTS_PDFA1` with `/OutputConditionIdentifier (sRGB IEC61966-2.1)`, `/Info` with the same text, and `/DestOutputProfile` referencing the generated sRGB profile stream (`/N 3`). | P0 | M3 | C |
| FR-PDF-301 | The generated sRGB profile MUST be an ICC version 2.1 display profile with deterministic bytes, smaller than 4 KiB, built from the IEC 61966-2-1 parameters as section 6.13 specifies and valid for every PDF/A part. | P0 | M3 | U, C |
| FR-PDF-302 | PDF/A output MUST NOT contain JavaScript, Launch, Sound, Movie, ResetForm, ImportData or Hide actions, named actions other than the four page-navigation names, additional-actions (`/AA`) dictionaries, LZW data, external streams, `/Alternates`, `/OPI`, PostScript XObjects or transfer functions. | P0 | M3 | C |
| FR-PDF-303 | Under PDF/A-1, ExtGState dictionaries MUST NOT contain `/SMask` other than `/None`, `/CA` or `/ca` other than 1 or `/BM` other than Normal; under every PDF/A part they MUST NOT contain `/TR`, `/TR2` or `/HT`. | P0 | M3 | C |
| FR-PDF-304 | Annotations under PDF/A MUST set the Print flag and clear the Hidden, Invisible, ToggleNoView and NoView flags. | P0 | M3 | C |
| FR-PDF-305 | Enhancement: output MUST be designed to pass veraPDF with zero findings in every declared conformance level; every rule of the declared PDF/A, PDF/UA and WTPDF profiles MUST be met by construction, and when a rule cannot be met (for example `Restricted = Error` on an unembeddable font) the export MUST fail instead of writing a file that claims conformance. Under PDF/UA and PDF/A level a the structure of each slide is compared with its shapes, and a title without a heading, visible bullets without a list, a table without a Table element or paragraphs that share an element fail with `PS2701` naming the slide. | P0 | M3 | C |

### 4.15 Tagged PDF, PDF/UA and WTPDF

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-330 | Enhancement: tagging MUST be on by default (`Tagged = true`) and forced for PDF/A level a, PDF/UA-1, PDF/UA-2 and WTPDF; tagged output MUST contain `/StructTreeRoot` (`/K`, `/ParentTree`, `/ParentTreeNextKey`), `/MarkInfo << /Marked true >>` and page `/StructParents` keys. | P1 | M3 | U, C |
| FR-PDF-331 | The writer MUST create one `Document` root; each page's top-level tags from scene construction (`Part` or `Sect`) MUST become its children in page order, and a page-level `Document` tag MUST be merged into the root. | P0 | M3 | U |
| FR-PDF-332 | Reading order MUST be the order in which scene construction emits tags ([24](24-scene-construction.md)), except that siblings with a reading-order index follow it (FR-DLS-104); the writer MUST NOT reorder structure elements otherwise. | P0 | M3 | U |
| FR-PDF-333 | Each tagged marked-content sequence MUST receive a page-unique MCID, and the parent tree MUST map each page's `/StructParents` key to an array whose index n is the structure element that owns MCID n. | P0 | M3 | U, C |
| FR-PDF-334 | Structure types MUST map one-to-one from `StructureTag` roles (Document, Part, Sect, H1–H6, P, Span, L, LI, Lbl, LBody, Table, TR, TH, TD, Figure, Caption, Formula, Note, Link) for PDF 1.x; PDF 2.0 output MUST use the PDF 2.0 namespace with the role substitutions of section 6.11. | P0 | M3 | U, C |
| FR-PDF-335 | Tag attributes MUST become `/Alt`, `/ActualText`, `/Lang`, `/T` and, with `LayoutAttributes`, a Layout attribute object with `/BBox` (default user space) on Figure, Formula and Table. | P0 | M3 | U, C |
| FR-PDF-336 | Under PDF/UA, WTPDF and PDF/A level a, a Figure or Formula without alternate text MUST fail the export with `PS2728` listing the element refs; decorative pictures arrive as artifacts and are not affected. | P0 | M3 | U, C |
| FR-PDF-337 | TH elements MUST carry a Table attribute object with `/Scope` (`/Column` or `/Row`) from the tag attributes, and spanned cells MUST carry `/RowSpan` and `/ColSpan`. | P0 | M3 | C |
| FR-PDF-338 | L elements MUST carry a List attribute object with `/ListNumbering` (`/Disc`, `/Circle`, `/Square`, `/Decimal`, `/UpperRoman`, `/LowerRoman`, `/UpperAlpha`, `/LowerAlpha` or `/None`) from the bullet type, and each LI MUST hold Lbl and LBody children. | P1 | M3 | C |
| FR-PDF-339 | Heading levels MUST NOT skip within the structure tree; under PDF/UA a skipped level in scene output MUST fail with `PS2729` naming the slide. | P1 | M3 | C |
| FR-PDF-340 | Artifact content MUST NOT appear in the structure tree; under PDF/UA and WTPDF, content outside every tag and artifact MUST be wrapped as a `Layout` artifact with `PS2730` (warning), so no content is left unmarked. | P0 | M3 | C |
| FR-PDF-341 | PDF/UA-1 output MUST write `pdfuaid:part` 1 (declared through the PDF/A extension schema when combined with PDF/A-1, 2 or 3), `dc:title` and `/DisplayDocTitle true`, and MUST use PDF 1.7. A document without a title takes the title of its first slide that has one, with `PS2702` (`Title`); without any title the export MUST fail with `PS2701`. | P0 | M3 | C |
| FR-PDF-342 | PDF/UA-2 output MUST write `pdfuaid:part` 2 and `pdfuaid:rev` 2024, the `%PDF-2.0` header, and structure elements in the PDF 2.0 namespace declared in the structure tree root's `/Namespaces`. | P1 | M3 | C |
| FR-PDF-343 | WTPDF output MUST declare the requested WTPDF 1.0 accessibility and reuse conformance as PDF Declarations in XMP (`pdfd:declarations`), and MUST force PDF 2.0 and the tagging rules of PDF/UA-2. | P1 | M3 | C |
| FR-PDF-344 | For tagged PDF 2.0 output with `MathMLForFormulas`, each Formula element whose tag carries MathML (from OMML through [19](19-math.md)) MUST carry `/AF` with an embedded file (`/AFRelationship /Supplement`, media type `application/mathml+xml`, name `formula-<n>.mml`); PDF 1.x output and formulas without MathML MUST rely on `/Alt` only. | P1 | M3 | U, C |
| FR-PDF-345 | On notes pages, the slide image MUST be a Figure whose alternate text is the slide's title text (or the fallback title), and with `TagNotesAsAside` the notes text MUST be wrapped in `Aside` (PDF 2.0) or in a `Sect` titled `Notes` (PDF 1.x). | P1 | M3 | U |
| FR-PDF-346 | On handout pages, each slide image MUST be a Figure with the slide's title text as alternate text, and handout headers, footers and page numbers MUST be artifacts. | P1 | M3 | U |
| FR-PDF-347 | A structure element MUST carry `/Lang` when its content's language differs from its parent's, and a run with a differing language inside an element MUST be wrapped in a Span with `/Lang`. | P1 | M3 | C |
| FR-PDF-348 | In Debug builds and tests the writer MUST verify that every MCID is referenced exactly once from the parent tree and that every structure element with page content carries `/Pg`. | P1 | M3 | U |

### 4.16 Encryption

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-360 | Encryption MUST use the standard security handler (`/Filter /Standard`): `Rc4With40BitKey` as `/V 1 /R 2 /Length 40`; `Rc4With128BitKey` as `/V 2 /R 3 /Length 128`; `Aes128` as `/V 4 /R 4` with crypt filter `/StdCF` (`/CFM /AESV2 /Length 16`); `Aes256` as `/V 5 /R 6` with `/StdCF` (`/CFM /AESV3 /Length 32`), and `/StmF` and `/StrF` set to `/StdCF` for crypt-filter handlers. | P0 | M3 | U, C |
| FR-PDF-361 | The writer MUST raise the version when the algorithm needs it (RC4 128-bit: 1.4; AES-128: 1.6; AES-256: 1.7 with `/Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 8 >> >>`, or 2.0) with `PS2702`. | P0 | M3 | U |
| FR-PDF-362 | PDF 2.0 output MUST accept only `Aes256`; RC4 and AES-128 with PDF 2.0 MUST be rejected with `PS2701`. | P0 | M3 | U |
| FR-PDF-363 | For revisions 2–4, `/O`, `/U` and the file key MUST be computed with the standard algorithms (padding string, MD5, RC4, 50 MD5 and 20 RC4 iterations for revision 3 and 4), using `/O`, `/P`, the first `/ID` string and, for revision 4 with `EncryptMetadata = false`, the 0xFFFFFFFF suffix. | P0 | M3 | U |
| FR-PDF-364 | For revision 6, the file key MUST be 32 random bytes, and `/U`, `/UE`, `/O`, `/OE` and `/Perms` MUST be computed with the revision 6 algorithms and the hash of algorithm 2.B, using 8-byte validation and key salts from the random source. | P0 | M3 | U |
| FR-PDF-365 | Revision 6 passwords MUST be prepared with SASLprep (RFC 4013, using the Unicode normalization of `PowerSharp.Text`) and truncated to 127 UTF-8 bytes; revision 2–4 passwords MUST be PDFDocEncoding truncated to 32 bytes, and characters outside PDFDocEncoding MUST be rejected with `PS2731`. | P0 | M3 | U |
| FR-PDF-366 | A null `OwnerPassword` MUST be replaced by 32 random bytes in base64url so permissions cannot be lifted with an empty owner password; an owner password equal to the user password MUST emit `PS2732` (warning). | P0 | M3 | U |
| FR-PDF-367 | `/P` MUST be the signed 32-bit value of 0xFFFFF0C0 OR the permission flags for revisions 3–6, and of 0xFFFFFFC0 OR (flags AND 0x3C) for revision 2; requesting FillForms, ExtractForAccessibility, Assemble or PrintHighQuality with revision 2 MUST emit `PS2733` (info). | P0 | M3 | U |
| FR-PDF-368 | `PrintHighQuality` without `Print` MUST emit `PS2734` (warning), because the high-quality bit has no effect without the print bit. | P2 | M3 | U |
| FR-PDF-369 | PDF/UA and WTPDF with encryption MUST force `ExtractForAccessibility` with `PS2702`, so assistive technology can read the content (ISO 14289-1 §7.16). | P0 | M3 | U, C |
| FR-PDF-370 | Strings and streams MUST be encrypted with per-object keys (revisions 2–4: MD5 of file key, object number as 3 bytes and generation as 2 bytes little-endian, plus `sAlT` for AES, truncated to min(n + 5, 16) bytes) using RC4 or AES-128-CBC; revision 6 MUST use the file key with AES-256-CBC; AES data MUST start with a random 16-byte IV and use PKCS#7 padding. | P0 | M3 | U |
| FR-PDF-371 | The `/ID` strings, the encryption dictionary, cross-reference streams, signature `/Contents` and objects inside object streams (the object stream is encrypted as a whole) MUST NOT be encrypted individually; with AES and `EncryptMetadata = false`, the XMP stream MUST use the `/Identity` crypt filter. | P0 | M3 | U |
| FR-PDF-372 | `EncryptMetadata = false` with an RC4 algorithm MUST be ignored with `PS2702`, because revisions 2 and 3 always encrypt metadata. | P1 | M3 | U |
| FR-PDF-373 | Cryptography MUST use `System.Security.Cryptography` (MD5, SHA-256/384/512, AES); RC4 MUST be a managed implementation in `PowerSharp.Export.Pdf`; where the platform throws `PlatformNotSupportedException` (browser-wasm) encryption MUST fail with `PS2735` unless the managed fallbacks of [32](32-security.md) are present. | P1 | M3 | U |
| FR-PDF-374 | Encryption MUST be applied by the writer core after compression and before `/Length` is computed, so page emitters never handle it. | P0 | M3 | U |
| FR-PDF-375 | For encrypted output, `/ID` MUST be 16 bytes from the random source, or the MD5 of `DocumentId` when set, generated before the first object is written. | P0 | M3 | U |
| FR-PDF-376 | Encryption MUST NOT disable object streams or tagging. | P1 | M3 | U |
| FR-PDF-377 | Passwords MUST NOT appear in diagnostics, exceptions, telemetry or results; option records MUST redact password properties in their generated `ToString`. | P0 | M3 | U |
| FR-PDF-378 | Enhancement: the default algorithm MUST be `Aes256`, and choosing an RC4 algorithm MUST emit `PS2736` (warning: weak encryption). | P1 | M3 | U |
| FR-PDF-379 | With a deterministic `Random` callback, encrypted output MUST be byte-identical across runs; without one, `RandomNumberGenerator.Fill` MUST be used. | P1 | M3 | U |

### 4.17 Compression

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-390 | `ContentStreams = Flate` MUST compress page content streams and Form XObject content with zlib (RFC 1950) at `Level`; `None` MUST leave them unfiltered. | P0 | M3 | U |
| FR-PDF-391 | Compressed output MUST be byte-stable across RIDs and CPU feature sets for the same runtime version, verified by a cross-RID golden test; if the platform deflater is not stable, the writer MUST use the deterministic managed deflate encoder shared with [06](06-packaging.md). | P0 | M3 | U |
| FR-PDF-392 | With image compression `Smallest`, Flate image streams MUST use `CompressionLevel.SmallestSize`. | P2 | M3 | U |
| FR-PDF-393 | Object streams and cross-reference streams MUST be Flate-compressed whatever `ContentStreams` says. | P1 | M3 | U |

### 4.18 Layouts, media, OLE and comments

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-400 | Notes, handout and comment layouts MUST be requested from scene construction with `PageLayoutOptions` unchanged, and each resulting page MUST use the page size its display list carries (for example the notes page size). | P0 | M3 | U, V |
| FR-PDF-401 | Ink options and font-ligature settings MUST pass to scene construction through `RenderOptions` unchanged. | P1 | M3 | U |
| FR-PDF-402 | Audio and video frames MUST be drawn as their poster image (or the scene's media placeholder) and MUST NOT embed media data; `PS2737` (info) MUST be emitted once per export that contains media. | P1 | M3 | U |
| FR-PDF-403 | Outside PDF/A, `EmbedOleData` MUST embed each OLE payload once (deduplicated by blob ID) in the `/EmbeddedFiles` name tree with a file specification (`/F` and `/UF` from the embedded file name or `object-<n>.<ext>` derived from the ProgID), `/Desc` with the slide and shape name, and for PDF 2.0 also as an associated file. | P1 | M3 | U |
| FR-PDF-404 | With `FileAttachmentAnnotations` (P2), each OLE frame MUST also get a `/FileAttachment` annotation at its bounds with `/FS`, `/Contents`, `/Name /Paperclip` and an appearance stream. | P2 | M3 | U |
| FR-PDF-406 | Enhancement: with `PagePerBuildStep`, each slide MUST produce one page per settled click-step state from `SlideTimeline.GetStepStates()` ([20](20-animation-transitions.md)), all sharing the slide's page label and outline item (pointing to the first), with the structure tags on the last state's page and the content of earlier step pages marked as artifacts, so animated builds survive in print without duplicating the reading order. In a tagged file the earlier step pages have no links; no file has comments or embedded files on them. The first page has the transition, the last the automatic advance. Notes pages and handouts show slides at rest; the option is then reported with PS2702. | P2 | M4 | V |
| FR-PDF-405 | Enhancement: with `CommentsAsAnnotations` (P2), each slide comment MUST become a `/Text` annotation at the comment's anchor with `/Contents` (comment text and replies), `/T` (author), `/M` (comment date), `/Name /Comment`, `/F 4` and an appearance stream, tagged as `Annot` when tagging is on. | P2 | M3 | U, C |

### 4.19 Streaming, parallelism and progress

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-430 | Each page MUST be written as soon as its display list is complete (content stream, page object, annotations), after which the display list MUST be released; state kept after a page MUST be limited to object offsets, font glyph sets, image references, structure data and outline entries. | P0 | M3 | B |
| FR-PDF-431 | With `MaxDegreeOfParallelism` above 1, scene construction of up to that many pages MUST run concurrently while the writer serializes pages strictly in page order, and the output MUST be identical to a sequential export. | P1 | M3 | U |
| FR-PDF-432 | Progress MUST be reported once per page for the `scene` and `write` phases and once for the `fonts` and `finish` phases. | P1 | M3 | U |
| FR-PDF-433 | Cancellation MUST take effect within one page or 100 ms of image, font or island work, MUST throw `OperationCanceledException`, and MUST leave the caller's stream open; the path overload MUST delete its temporary file. | P0 | M3 | U |
| FR-PDF-434 | The writer MUST NOT buffer more than 1 MiB of serialized output beyond the object being written, except for object streams and the signature case of FR-PDF-468. | P1 | M3 | B |
| FR-PDF-435 | Each exported page MUST produce an `export page` activity (tags `format=pdf`, `page`, `islands`) and the `bytes written`, `pages exported`, `raster islands` and `fonts embedded` meter instruments (FR-ARC-085). | P1 | M3 | U |

### 4.20 PDF 2.0 output

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-440 | PDF 2.0 output MUST be first-class: every requirement in this chapter MUST hold for `PdfVersion.Pdf20`, with the header `%PDF-2.0` and without constructs ISO 32000-2 deprecates (information-dictionary keys other than the dates, `/ProcSet`, RC4, AES-128, the `Compatible` blend mode). | P0 | M3 | U, C |
| FR-PDF-441 | Tagged PDF 2.0 output MUST declare the PDF 2.0 structure namespace in the structure tree root's `/Namespaces`, set `/NS` on every structure element, and apply the role substitutions of section 6.11. | P1 | M3 | C |
| FR-PDF-442 | PDF 2.0 output MUST attach OLE data (when embedded) and MathML as associated files at document, page and structure-element level. | P1 | M3 | U |
| FR-PDF-443 | The default version MUST be PDF 1.7 (section 6.1); `PdfCompliance.Pdf20` and every profile built on ISO 32000-2 (PDF/A-4, PDF/UA-2, WTPDF) MUST select PDF 2.0. | P0 | M3 | U |

### 4.21 Signatures (Enhancement)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-460 | Enhancement: with `Signature` set, the exporter MUST sign the finished document with a PAdES baseline signature (ETSI EN 319 142-1) of the requested level. | P2 | M3 | U, C |
| FR-PDF-461 | The signature MUST use an invisible signature field: catalog `/AcroForm << /Fields [field] /SigFlags 3 >>`, a field `/FT /Sig` with `/T (Signature1)` and `/V` the signature dictionary, and a widget on the first page with `/Rect [0 0 0 0]` and `/F 132`, tagged as `Form` with an object reference when tagging is on and the file is not PDF 2.0; in PDF 2.0 the widget, which has no size, is an artifact. For PDF/A-1 the widget has an empty appearance (ISO 19005-1 section 6.9). | P2 | M3 | U, C |
| FR-PDF-462 | The signature dictionary MUST be `/Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached` with `/ByteRange` covering the whole file except the `/Contents` hex string, `/Contents` holding the CMS, `/M` the signing time and `/Reason`, `/Location` and `/ContactInfo` when set. | P2 | M3 | U, C |
| FR-PDF-463 | The CMS MUST be detached `SignedData` with the signer certificate and chain and the signed attributes content-type, message-digest and signing-certificate-v2 (RFC 5035), without signing-time; it MUST be written from the digest of the byte range and the signature of the `PdfSigner`, for keys of a certificate and for remote keys alike, because `SignedCms` signs only a document that is one array in memory (FR-PDF-468), and MUST be checked against the certificate before anything is written. | P2 | M3 | U |
| FR-PDF-464 | Levels B-T and above MUST add a signature time-stamp token (unsigned attribute) obtained by passing an RFC 3161 request built with `Rfc3161TimestampRequest` to the `Timestamp` callback; the library MUST NOT open network connections. | P2 | M3 | U |
| FR-PDF-465 | B-LT MUST append an incremental update with a `/DSS` dictionary (`/Certs`, `/OCSPs`, `/CRLs`) holding the data from the `ValidationData` callback, which is called for the chain of the signature and for the certificates of its time-stamp. | P2 | M3 | U, C |
| FR-PDF-466 | B-LTA MUST append a further incremental update with a document time-stamp (`/Type /DocTimeStamp /SubFilter /ETSI.RFC3161`) from the `Timestamp` callback. Its field is `Signature2`, written without a value in the first revision, so that the update changes neither the catalog nor the page. | P2 | M3 | U, C |
| FR-PDF-467 | When the CMS does not fit `ReservedContentsBytes`, the export MUST fail with `PS2738` stating the required size. | P2 | M3 | U |
| FR-PDF-468 | Signing MUST buffer the document in the blob store (memory or temporary file within limits), whatever the output is, and copy it to the output after the placeholders are patched, so that a signature that fails leaves no unsigned file. | P2 | M3 | U |
| FR-PDF-469 | Signatures MUST be allowed with every PDF/A and PDF/UA profile and with encryption. | P2 | M3 | C |

### 4.22 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PDF-480 | `ExportOperations.ExecuteAsync` in `PowerSharp.Conversion`, the implementation of `IPresentationExporter` (section 12.7), MUST accept the `exportPresentation` request of section 12.2, validate it with the operations engine's schema and semantic validation ([38](38-ai-agent-interface.md) §6.2), and MUST NOT mutate the deck or record history. | P0 | M3 | U |
| FR-PDF-481 | The request envelope MUST support `format` (`pdf`, `xps`, `svg`, `emf`, `png`, `jpeg`, `tiff`, `gif`, `html`, `html5`, `markdown`, `xaml`, `frames`), `slides`, `includeHidden`, `layout`, `output`, `ifMatchVersion` and `dryRun`; a format whose package is not referenced MUST fail with `PSA2701` listing the available formats. | P0 | M3 | U |
| FR-PDF-482 | The `pdf` parameter object MUST cover every `PdfExportOptions` capability that is not a callback (section 12.2), so an agent can do everything the typed API can (AI1). | P0 | M3 | U |
| FR-PDF-483 | Passwords and signing keys MUST be passed only as references resolved by the host's `IExportSecretResolver` (`PowerSharp.Ai.Export`, section 12.7); inline secret values MUST be rejected with `PSA2705` unless the host sets `AllowInlineSecrets`, and secrets MUST NOT appear in results, errors, diagnostics or history. | P0 | M3 | U |
| FR-PDF-484 | Output targets MUST be resolved by the host's `IExportOutputResolver` (`PowerSharp.Ai.Export`, section 12.7; in the MCP server the sandbox of [39](39-ai-services-mcp.md)); the operation MUST NOT open paths itself, and a refused target MUST fail with `PSA2704`. | P0 | M3 | U |
| FR-PDF-485 | `dryRun` MUST resolve the profile, run export preflight lint and count pages without rendering or writing, and MUST return the normal result shape with `written: false`. Notes that go on to another page count as one page. | P0 | M3 | U |
| FR-PDF-486 | `ExportResult` JSON MUST contain format, page count, bytes written, output descriptor (target, media type, SHA-256), effective compliance token, adjustments, diagnostics (code, severity, message, ref), statistics and preflight findings. | P0 | M3 | U |
| FR-PDF-487 | `describeExportFormats` MUST list the available formats with media types, option schema IDs, compliance tokens, layout kinds and defaults. | P1 | M3 | U |
| FR-PDF-488 | Export preflight rules PSL2701–PSL2709 (section 12.5) MUST run in `DeckLinter` under the profile `export:<format>[:<compliance>]` and MUST return the suggested operations section 12.5 lists. | P1 | M3 | U |
| FR-PDF-489 | Every `PSA27xx` and `PSL27xx` code MUST have a catalog entry with remediation text (FR-AIX-091). | P0 | M3 | C |
| FR-PDF-490 | `DeckView` at `Full` detail MUST include the `export` summary of section 12.1. | P1 | M3 | U |
| FR-PDF-491 | The CLI `convert` command, the MCP tool `export_presentation` and the `PowerSharp.Ai` tool of the same name MUST all execute `ExportOperations.ExecuteAsync` (the two tools through `IPresentationExporter`, FR-PDF-494), so all paths behave identically (FR-ARC-090). | P0 | M3 | U |
| FR-PDF-492 | `ifMatchVersion` MUST reject an export of a deck that changed since the agent read it with `PSA3801`. | P1 | M3 | U |
| FR-PDF-493 | Validation errors MUST carry JSON Pointers into the request (for example `/pdf/images/jpegQuality`), expected and found values and a hint (FR-AIX-034). | P0 | M3 | U |
| FR-PDF-494 | `IPresentationExporter`, `ExportHostServices`, `IExportOutputResolver` and `IExportSecretResolver` MUST be declared in the `PowerSharp.Ai` assembly, namespace `PowerSharp.Ai.Export`; `ExportOperations` in `PowerSharp.Conversion` MUST implement `IPresentationExporter`; and `PowerSharp.Ai` MUST NOT reference `PowerSharp.Conversion`. The `export_presentation` tool MUST be offered only when a host has set `ToolsetOptions.Exporter`, which `PowerSharp.Mcp` and `PowerSharp.Agents` do with `ExportOperations.Default` ([39](39-ai-services-mcp.md) §4.1). | P0 | M3 | A, U |

## 5. Serialization mapping

The PDF writer maps display-list content, document properties and options to PDF objects. There is no reading direction. Defaults below are the values written when the source supplies nothing.

### 5.1 Document-level objects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PDF-001 | The catalog MUST be object 1 and MUST map: page tree → `/Pages 2 0 R`; outline → `/Outlines`; page mode → `/PageMode`; labels → `/PageLabels`; destinations and embedded files → `/Names << /Dests /EmbeddedFiles >>`; XMP → `/Metadata`; PDF/A → `/OutputIntents [oi]`; tagging → `/StructTreeRoot` and `/MarkInfo << /Marked true >>`; language → `/Lang`; viewer settings → `/ViewerPreferences`; AES-256 with PDF 1.7 → `/Extensions`; associated files → `/AF`; signature → `/AcroForm`; PAdES B-LT → `/DSS`. | P0 | M3 | U |
| SR-PDF-002 | Page tree nodes MUST be `<< /Type /Pages /Kids [...] /Count n >>`, with `/Parent` on every non-root node; no inheritable page attributes (`/Resources`, `/MediaBox`, `/Rotate`) MUST be placed on tree nodes. | P0 | M3 | U |
| SR-PDF-003 | A page MUST map `DisplayList.PageSize` → `/MediaBox [0 0 W H]`, the content stream → `/Contents`, used resources → `/Resources`, links and annotations → `/Annots`, structure key → `/StructParents`, transparency use → `/Group`, tagged annotations → `/Tabs /S`, transitions → `/Trans` and `/Dur`, page-level associated files → `/AF`; `/Rotate` MUST NOT be written. | P0 | M3 | U |
| SR-PDF-004 | Document properties MUST map to the information dictionary as: core `dc:title` → `/Title`; core `dc:creator` → `/Author`; core `dc:subject` → `/Subject`; core `cp:keywords` → `/Keywords`; extended `Application` → `/Creator`; PowerSharp version → `/Producer`; core `dcterms:created` → `/CreationDate`; core `dcterms:modified` → `/ModDate` ([07](07-document-model.md)). | P0 | M3 | U |
| SR-PDF-005 | The same properties MUST map to XMP as: Title → `dc:title` (`rdf:Alt`, `xml:lang="x-default"`); Author → `dc:creator` (`rdf:Seq` with one entry); Subject → `dc:description` (`rdf:Alt`); Keywords → `pdf:Keywords`; Creator → `xmp:CreatorTool`; Producer → `pdf:Producer`; created → `xmp:CreateDate`; modified → `xmp:ModifyDate` and `xmp:MetadataDate`; language → `dc:language` (`rdf:Bag`). | P0 | M3 | U, C |
| SR-PDF-006 | The document language MUST map from `Metadata.Language`, else from the default text style (level 1), else from the language of the core properties, else from that of the first text run, to catalog `/Lang` as a BCP 47 tag. | P0 | M3 | U |
| SR-PDF-007 | PDF/A profiles MUST map to `<< /Type /OutputIntent /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB IEC61966-2.1) /Info (sRGB IEC61966-2.1) /RegistryName (http://www.color.org) /DestOutputProfile icc >>`. | P0 | M3 | C |
| SR-PDF-008 | PDF/A identification MUST map to XMP `pdfaid:part`, `pdfaid:conformance` and, for part 4, `pdfaid:rev`; PDF/UA to `pdfuaid:part` and, for part 2, `pdfuaid:rev`; WTPDF to `pdfd:declarations` entries. | P0 | M3 | C |
| SR-PDF-009 | `PdfEncryptionOptions` MUST map to the encryption dictionary keys `/Filter /Standard`, `/V`, `/R`, `/Length`, `/O`, `/U`, `/P`, `/EncryptMetadata` (revision 4 and 6 only, written only when false), `/CF`, `/StmF`, `/StrF` and, for revision 6, `/OE`, `/UE` and `/Perms`. | P0 | M3 | U |

### 5.2 Display-list commands to content operators

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PDF-020 | `PushTransform(m)` MUST map to `q m11 m12 m21 m22 m31 m32 cm` and `PopTransform` to `Q`. | P0 | M3 | U |
| SR-PDF-021 | `PushClip(path, rule)` MUST map to `q path W n` (NonZero) or `q path W* n` (EvenOdd), and `PopClip` to `Q`. | P0 | M3 | U |
| SR-PDF-022 | `PushClipGlyphs(run)` MUST map to `q BT 7 Tr … ET` with the run's glyphs, and its `PopClip` to `Q`. | P0 | M3 | U |
| SR-PDF-023 | `PushLayer(p)` … `PopLayer` MUST map to `q [clip] /GSn gs /Xn Do Q`, where `Xn` is the transparency group of the layer content and `GSn` carries `/CA`, `/ca`, `/BM` and `/SMask`; layer elision follows FR-PDF-092. | P0 | M3 | U |
| SR-PDF-024 | `FillPath(path, paint, rule)` MUST map to `path f` or `path f*` for solid paints, and to `q path W n [cm] /Shn sh Q` (or the pattern form of section 6.5) for other paints. | P0 | M3 | U |
| SR-PDF-025 | `StrokePath(path, stroke, paint)` MUST map to `w J j M d` (changed values only), the stroke color and `path S`. | P0 | M3 | U |
| SR-PDF-026 | `DrawImage(image, m, src, interp, opacity)` MUST map to `q [clip] [/GSn gs] m' cm /Imn Do Q` with m' from section 6.4. | P0 | M3 | U |
| SR-PDF-027 | `DrawGlyphRun(run, fill, stroke)` MUST map to `BT [Tr] /Fn s Tf a b c d e f Tm [<hex> adj <hex> …] TJ ET` per section 6.8. | P0 | M3 | U |
| SR-PDF-028 | `DrawList(sub, m)` MUST map to `q m cm /Xn Do Q` or to inlined content. | P0 | M3 | U |
| SR-PDF-029 | `BeginTag(tag)` … `EndTag` MUST map to `/Role << /MCID n >> BDC` … `EMC` per content stream segment, with `/ActualText` or `/Lang` in the property list when the tag is a Span that carries them. | P0 | M3 | U |
| SR-PDF-030 | `BeginArtifact(kind)` … `EndArtifact` MUST map to `/Artifact << /Type /Background >> BDC` (background), `<< /Type /Pagination >>` (pagination: slide numbers, headers, footers, dates) or `<< /Type /Layout >>` (layout decoration, frames) and `EMC`. | P0 | M3 | U |
| SR-PDF-031 | `Link(region, target)` MUST map to a link annotation object in `/Annots` and to no content operators. | P0 | M3 | U |

### 5.3 Paints, strokes and layers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PDF-040 | `SolidPaint(c)` MUST map to `r g b rg` (fill) or `r g b RG` (stroke), plus an ExtGState with `/ca` or `/CA` = c.A when c.A is below 1. | P0 | M3 | U |
| SR-PDF-041 | `LinearGradientPaint` MUST map start and end to `/Coords [x0 y0 x1 y1]`, stops to `/Function`, extend pad to `/Extend [true true]`, and the paint transform to `cm` before `sh`. | P0 | M3 | U |
| SR-PDF-042 | `RadialGradientPaint` MUST map focal center and radius and center and radius to `/Coords [fx fy fr cx cy r]` with the same function and extend rules. | P0 | M3 | U |
| SR-PDF-043 | `RectGradientPaint` MUST map to up to four `/ShadingType 2` shadings, one per wedge from `RectGradientDecomposition`, each with `/Coords` from the wedge axis. | P0 | M3 | U |
| SR-PDF-044 | `ShapeGradientPaint` MUST map to a raster-island image clipped to the fill path. | P0 | M3 | U |
| SR-PDF-045 | `PatternPaint` MUST map tile rect → `/BBox` and `/XStep` `/YStep`, tile content → pattern content stream, transform × CTM → `/Matrix`. | P0 | M3 | U |
| SR-PDF-046 | `ImagePaint` MUST map tile mode None → clipped `Do`; Tile, FlipX, FlipY, FlipXY → tiling pattern with one, two or four image copies; alignment and scale → pattern matrix. | P0 | M3 | U |
| SR-PDF-050 | `StrokeStyle` MUST map width → `w` (0 for hairline), cap Flat/Round/Square → `0`/`1`/`2 J`, join Miter/Round/Bevel → `0`/`1`/`2 j`, miter limit → `M` (default 10), dash array and offset → `[a b …] o d` (empty array `[] 0 d` when solid), `CapsOnDashes = false` with dashes → outline conversion. | P0 | M3 | U |
| SR-PDF-060 | `LayerParams` MUST map Opacity → `/CA` and `/ca`, Blend → `/BM`, Isolated → group `/I`, ClipPathId → clip around the invocation, Mask → `/SMask`, Effects → raster island, Bounds → group `/BBox` (default: content bounds). | P0 | M3 | U |

### 5.4 Images, glyph runs, links and structure

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PDF-070 | `ImageResource` MUST map JPEG pass-through → `/Filter /DCTDecode` with `/ColorSpace` from the component count (and `/Decode` for inverted Adobe CMYK); other raster → `/Filter /FlateDecode` with PNG predictor parameters; alpha → `/SMask`; ICC profile → `ICCBased`; palette → `Indexed`; vector images → Form XObject or PNG (FR-PDF-155). | P0 | M3 | U |
| SR-PDF-080 | `GlyphRun` MUST map font face → Type 0 font resource; em size → `Tf` size; glyph IDs → two-byte big-endian codes in hex strings; advances → `TJ` adjustments; offsets → new `Tm`; vertical orientation → per-glyph rotated `Tm`; bidi level → ActualText span for odd levels; synthetic bold → `2 Tr` with `w`; oblique → skewed `Tm`; language → structure `/Lang`; cluster map → ToUnicode entries and ActualText spans. | P0 | M3 | U |
| SR-PDF-090 | `LinkTarget` MUST map `Uri` → `/A << /S /URI /URI (…) >>`; `Page(i)` → `/Dest [page /Fit]`; `NamedAction` → `/A << /S /Named /N /NextPage >>` (or `/PrevPage`, `/FirstPage`, `/LastPage`); `Email` → URI action with `mailto:`. | P0 | M3 | U |
| SR-PDF-100 | `StructureTag` roles MUST map to structure types per the role table below, and attributes MUST map alternate text → `/Alt`, actual text → `/ActualText`, language → `/Lang`, title → `/T`, bounding box → Layout `/BBox`. | P0 | M3 | U, C |
| SR-PDF-110 | `PdfPermissions` MUST map to `/P` bits as in the permission table below. | P0 | M3 | U |

Role table (PDF 1.x structure type → PDF 2.0 namespace type):

| Display-list role | PDF 1.7 | PDF 2.0 | Notes |
|---|---|---|---|
| Document | Document | Document | One root per file |
| Part | Part | Part | Scene may use Part for a slide |
| Sect | Sect | Sect | One per slide by default |
| H1–H6 | H1–H6 | H1–H6 | Slide title is H1 |
| P, Span | P, Span | P, Span | |
| L, LI, Lbl, LBody | same | same | List numbering attribute |
| Table, TR, TH, TD | same | same | Scope, RowSpan, ColSpan |
| Figure, Caption, Formula | same | same | Alt required under PDF/UA |
| Note | Note (with `/ID`) | FENote | Speaker notes use Aside or Sect (FR-PDF-345) |
| Link | Link | Link | OBJR to the annotation |

Permission table (`/P` bit positions, 1-based):

| PowerSharp flag | Bit | Value | Meaning |
|---|---|---|---|
| `Print` | 3 | 4 | Print the document |
| `Modify` | 4 | 8 | Modify contents |
| `Copy` | 5 | 16 | Copy or extract text and graphics |
| `Annotate` | 6 | 32 | Add or modify annotations and fill fields |
| `FillForms` | 9 | 256 | Fill existing form fields (revision 3+) |
| `ExtractForAccessibility` | 10 | 512 | Extract for accessibility (revision 3+) |
| `Assemble` | 11 | 1024 | Insert, rotate, delete pages, bookmarks (revision 3+) |
| `PrintHighQuality` | 12 | 2048 | Faithful high-resolution printing (revision 3+) |

## 6. Behaviour and algorithms

### 6.1 Profile resolution

Default version. The default is PDF 1.7 (ISO 32000-1). Reasons: every PDF consumer in use reads it, including print RIPs, archive ingest systems and older libraries that reject or mishandle `%PDF-2.0`; PowerPoint's own export produces it, so users comparing outputs see equivalent files; the most requested conformance levels in procurement and accessibility rules (PDF/A-2 and PDF/UA-1) are built on it; and the writer uses one object model for 1.7 and 2.0, so choosing PDF 2.0 is a single option with no loss of features. PDF 2.0 is first-class and is selected automatically by PDF/A-4, PDF/UA-2 and WTPDF. The default is revisited at M7 against the consumer compatibility suite (open question 1).

Supported combinations. PDF/A-1a/1b alone; PDF/A-2a/2b/2u and PDF/A-3a/3b/3u alone or with PDF/UA-1 (PDF 1.7); PDF/A-4, 4f and 4e alone or with PDF/UA-2 and WTPDF (PDF 2.0); PDF/UA-1 alone (PDF 1.7); PDF/UA-2 with or without WTPDF (PDF 2.0). Every other combination (for example PDF/A-1 with PDF/UA, PDF/UA-1 with PDF 2.0, PDF/UA-2 with PDF/A-2 or PDF/A-3, WTPDF with PDF 1.x) fails with `PS2701`.

Forced settings per profile:

| Setting | PDF/A-1 | PDF/A-2, 3 | PDF/A-4, 4f, 4e | PDF/UA-1 | PDF/UA-2, WTPDF |
|---|---|---|---|---|---|
| Version | 1.4 | 1.7 | 2.0 | 1.7 | 2.0 |
| Fonts | all embedded | all embedded | all embedded | all embedded | all embedded |
| Tagging | level a only | level a only | optional | on | on |
| XMP | on | on | on | on | on |
| Output intent | sRGB | sRGB | sRGB | not required | not required |
| Object and xref streams | off | allowed | allowed | allowed | allowed |
| Transparency | flattened | vector | vector | vector | vector |
| Encryption | rejected | rejected | rejected | allowed, accessibility bit forced | allowed, accessibility bit forced |
| Embedded files | rejected | 3 only | 4f only | allowed | allowed |
| Page transitions | off | off | off | allowed | allowed |

Automatic adjustments, each reported once with `PS2702` (info): version raised for an encryption algorithm (never for `/UserUnit`: FR-PDF-013 rejects such a page below PDF 1.6 with `PS2703`); object streams disabled below 1.5 or for PDF/A-1; `EmbedCommonFontsForAscii = false` overridden; `EmbedOleData` ignored; PDF/A-4f without embedded files written as PDF/A-4; `ExtractForAccessibility` forced; `EncryptMetadata = false` ignored for RC4; `DisplayDocTitle`, `Tagged` and `WriteXmp` forced; `PageTransitions` disabled.

### 6.2 Export pipeline

1. Validate options; resolve the profile (section 6.1); fail on conflicts before writing.
2. Resolve the page selection and layout into an ordered page list and count. Fail with `PS2704` when empty. For PDF/UA, WTPDF and PDF/A level a, fail with `PS2724` when no language is known.
3. `BeginDocument`: write the header; reserve objects 1 (catalog) and 2 (page tree root); when encrypting, create `/ID`, the file key and the encryption dictionary first.
4. For each page in order (scene construction may run ahead by up to `MaxDegreeOfParallelism` pages in a bounded queue): apply the slide frame; emit the content stream with a fresh resource scope; create link annotations; record structure elements, outline entries and page labels; write the page object; release the display list.
5. `EndDocument`: encode deferred images; subset and embed fonts; write the structure tree, outline and name trees; call the extension hook; write XMP, the output intent, the information dictionary and the catalog; write remaining object streams, the cross-reference section and the trailer.
6. Signing (when requested): patch the signature placeholder, then append the B-LT and B-LTA incremental updates (section 6.16).

### 6.3 File identifier and determinism

- Unencrypted: an incremental MD5 runs over every byte written before the cross-reference section; both `/ID` entries are its 16-byte digest. Any change in content changes the identifier; identical input gives an identical identifier.
- Encrypted: the identifier is needed before the first object (it feeds the file key for revisions 2–4), so it is 16 bytes from the random source, or MD5 of the UTF-8 `DocumentId` when one is set.
- Object numbers, resource names, subset tags, structure MCIDs, outline order and XMP UUIDs derive only from content and options. Hash-based names use SHA-256 truncated as needed; no `Random`, `Guid.NewGuid` or clock reads exist in the writer.
- MD5 is used only for `/ID` and the revision 2–4 algorithms that require it; where the platform lacks MD5 (browser-wasm), a managed MD5 in `PowerSharp.Export.Pdf` is used.

### 6.4 Coordinates, text space and image space

- Page content starts with `1 0 0 -1 0 H cm`, so display-list coordinates (points, origin top-left, y down) are written unchanged.
- Text: with the flipped CTM, glyphs need a text matrix with a negative d term to stay upright. For a run with baseline origin (x, y) and synthetic skew k = tan(oblique angle), `Tm = 1 0 k -1 x y` and `Tf` carries the em size. A glyph point (gx, gy) in text space (y up) lands at (x + gx + k·gy, y − gy).
- Images: PDF image space puts the first sample row at the top of the unit square when y points up, which is (0, 1). The display-list matrix m maps the unit square with (0, 0) at the image's top-left. The writer therefore uses m' = F × m with F = `1 0 0 -1 0 1`, written as one `cm`.
- Form XObjects, patterns and soft-mask groups use the coordinate system in effect where they are invoked, so their `/BBox` values are in display-list units.
- Link `/Rect` and `/QuadPoints` are in default user space (y up): a display-list point (x, y) maps to (x, H − y).

### 6.5 Painting non-solid paints

1. Gradient fill: `q`, path, `W n` (or `W* n`), paint transform as `cm`, `/Shn sh`, `Q`. The shading covers the clip because `/Extend` is true at both ends, or because the domain was widened for repeat and reflect.
2. Gradient with alpha stops: as step 1, but after the paint transform `cm` set an ExtGState whose `/SMask` is a luminosity group containing a DeviceGray shading with the same `/Coords` and a function of the stop alphas. The mask group's `/BBox` is the fill bounds transformed by the inverse paint transform, so mask and color shading share coordinates.
3. Repeat and reflect, axial: project the fill-bounds corners (in paint space) onto the axis to get t_min and t_max; n0 = floor(t_min), n1 = ceil(t_max); set `/Domain [n0 n1]`, move `/Coords` to P0 + n0·(P1 − P0) and P0 + n1·(P1 − P0), and use a stitching function of n1 − n0 copies of the stop function with `/Bounds` at the integers and `/Encode [0 1]` (repeat) or alternating `[0 1]` and `[1 0]` (reflect).
4. Repeat and reflect, radial: find the smallest integer n1 such that the circle at t = n1 (center f + n1·(c − f), radius fr + n1·(r − fr)) contains all fill-bounds corners; use `/Domain [0 n1]` and that end circle.
5. Pattern fill: set the color space `/Pattern cs`, `/Pn scn`, then fill the path; the pattern matrix includes the CTM at the point of use (FR-PDF-130).
6. Image paint with tile mode None: `q`, path clip, image matrix, `Do`, `Q`.
7. Glyph run with a non-solid fill: `q`, `BT 7 Tr` glyphs `ET` (adds glyph outlines to the clip), then paint as in steps 1–6, `Q`.

### 6.6 Rectangle gradient decomposition

`RectGradientPaint` defines t(p) = max(tx, ty), where for focus rectangle F = [fl, fr] × [ft, fb] and bounds B = [bl, br] × [bt, bb] (B contains F), tx = (fl − x)/(fl − bl) left of F, (x − fr)/(br − fr) right of F, 0 between; ty likewise. The two terms are equal on the four lines joining each corner of F to the matching corner of B, so the plane outside F splits into four wedges, each with a color that depends on one coordinate only:

| Wedge | Polygon (before extension) | Axis (t = 0 to t = 1) |
|---|---|---|
| Left | (bl, bt), (fl, ft), (fl, fb), (bl, bb) | x = fl to x = bl |
| Right | (fr, ft), (br, bt), (br, bb), (fr, fb) | x = fr to x = br |
| Top | (bl, bt), (br, bt), (fr, ft), (fl, ft) | y = ft to y = bt |
| Bottom | (fl, fb), (fr, fb), (br, bb), (bl, bb) | y = fb to y = bb |

`Decompose` extends each wedge's two outer vertices along the corner lines until the polygon covers `coverBounds` (the fill path's bounds), drops a wedge whose margin is zero (fl = bl and so on), and returns each wedge with its axis. Each wedge is painted as an axial shading with `/Extend [true true]` (pad beyond B), clipped to wedge ∩ fill path; F itself is filled with the color at t = 0. The result is exact; it is shared by PDF, XPS and SVG.

### 6.7 Transparency flattening for PDF/A-1

1. Expand the page's command stream (sub-lists inlined for analysis).
2. Mark transparent nodes: layers with opacity below 1, non-Normal blend, a soft mask or effects; images with non-binary alpha; paints with alpha below 1. Images with binary alpha are not transparent: they use an explicit `/Mask` image (stencil), which PDF/A-1 allows; when such an image is resampled, its alpha is cut at 128. Whatever the fallback planner would draw as a raster island with transparent pixels (gradients without a PDF shading, vector pictures and runs drawn as pixels) is a transparent node too.
3. Compute each transparent node's conservative page-space bounds (including effect extents) and merge overlapping bounds into regions (bounding rectangles of connected overlap components). If the regions cover more than half the page, use one region for the whole page.
4. For each region R, the island image is the rendering of all page content, in order, up to and including the last transparent node intersecting R, clipped to R, fully opaque, at `RasterIslandDpi`. When that node is inside a clip that another node of R is not inside, the content up to the end of that clip belongs to the island too, because the clip would cut the island. More than 32 regions become the whole page.
5. Emit the page: content is written as usual, except that transparent nodes are not written as vectors; at the position of the last transparent node of R, the opaque island image for R is drawn. Content painted earlier inside R remains in the file underneath (so its text stays extractable); content painted later stays vector on top.
6. Text inside flattened transparent nodes is written again over the island with rendering mode 3 (FR-PDF-097).

### 6.8 Text positioning

Inputs per run: font units per em U, `hmtx` advances aᵢ, em size s (points), display advances dᵢ, offsets (oxᵢ, oyᵢ), origin (x0, y0). A distance of at most 0.5 thousandths of an em gets no adjustment, which keeps the bound and saves the numbers that rounding to `/W` would cause. The width the viewer will use for glyph i is wᵢ = round(aᵢ·1000/U), the same integer written in `/W`.

1. Targets: Xᵢ = Σ(j < i) dⱼ + oxᵢ and Yᵢ = oyᵢ (points along and across the baseline). Glyphs are written in the display list's storage order whatever the advance sign.
2. Start: `BT`, `Tf`, `Tm` at (x0 + X₀, y0 + Y₀); pen = X₀.
3. For each glyph i: if |Yᵢ − Ycurrent| > 0.0005 em, end the current `TJ`, write a new `Tm` at (x0 + Xᵢ, y0 + Yᵢ) and set pen = Xᵢ. Otherwise compute adj = round3((pen − Xᵢ)·1000/s); if |adj| > 32,000 start a new `Tm` as above; if |adj| > 0.5 append it to the `TJ` array and set pen = pen − adj·s/1000. Then append the glyph code and set pen = pen + wᵢ·s/1000.
4. Consecutive glyph codes without adjustments share one hex string. Codes are two-byte big-endian glyph IDs.

Because each adjustment is computed from the absolute target and the pen as the viewer computes it (with rounded widths and adjustments), the error at any glyph is at most 0.0005 em and does not accumulate (FR-PDF-203).

### 6.9 Font embedding decisions and ToUnicode

Embedding permission from `OS/2.fsType` (OpenType: bits 0–3 are exclusive from table version 3; for older tables, when several are set, the least restrictive applies):

| fsType (bits 0–3) | Permission | PDF action |
|---|---|---|
| 0x0000 | Installable | Embed (subset or full) |
| 0x0008 set | Editable | Embed |
| 0x0004 set, 0x0008 clear | Preview and print | Embed |
| only 0x0002 | Restricted license | Do not embed; apply `Restricted` (outline, raster or error) |
| bit 0x0100 | No subsetting | Embed the full font |
| bit 0x0200 | Bitmap embedding only | Do not embed outlines; apply `Restricted` |

Common font set for non-embedded ASCII text (FR-PDF-200). The base-14 families map as follows; additional families come from `AdditionalCommonFamilies` (case-insensitive family names) and are written as non-embedded `/TrueType` fonts with a font descriptor. Symbol fonts (Symbol, Wingdings, Webdings, ZapfDingbats) are never written non-embedded, because their encodings do not follow WinAnsi.

| Family in the deck | Regular / Bold / Italic / Bold italic |
|---|---|
| Arial, Helvetica | Helvetica, Helvetica-Bold, Helvetica-Oblique, Helvetica-BoldOblique |
| Times New Roman, Times | Times-Roman, Times-Bold, Times-Italic, Times-BoldItalic |
| Courier New, Courier | Courier, Courier-Bold, Courier-Oblique, Courier-BoldOblique |

Non-embedded simple fonts always carry `/FirstChar 32 /LastChar 126 /Widths` from the font used for layout, so positions do not depend on the viewer's substitute.

Font descriptor values (FR-PDF-188), the same for embedded and non-embedded fonts. `/Flags` is Symbolic (4) for every CIDFont and Nonsymbolic (32) for a non-embedded simple font; FixedPitch (1) comes from `post` `isFixedPitch`; Serif (2) from `OS/2` `sFamilyClass` classes 1 to 5 and 7 (for class 0, from PANOSE family type 2 with serif style 2 to 10); Italic (64) from `OS/2` `fsSelection`, `head` `macStyle` or a non-zero `post` italic angle. `/Ascent` and `/Descent` come from `hhea` (the descent never positive), `/CapHeight` from `OS/2` `sCapHeight` or 70% of the ascent when the table has none, and `/FontBBox` from the `head` box widened to whole thousandths of an em (the box from the descent to the ascent when `head` has no box of positive size). `/StemV` comes from `usWeightClass` rounded to the nearest class of 100 (halves up, clamped to 100 to 900) by this fixed table:

| usWeightClass | 100 | 200 | 300 | 400 | 500 | 600 | 700 | 800 | 900 |
|---|---|---|---|---|---|---|---|---|---|
| `/StemV` | 50 | 60 | 70 | 80 | 100 | 120 | 140 | 160 | 180 |

The table is anchored on the standard stem widths of the base-14 Helvetica and Times metrics (about 85 regular and 140 bold) and rises by 10 per class below Regular and 20 per class above it. Viewers read `/StemV` only to pick a substitute, so any monotone table conforms; a fixed one keeps the output deterministic.

`/W` under PDF/A-1 (FR-PDF-210): the 8,191 elements of an array are counted conservatively as every number of `/W` plus every nested array as one element (an entry `c [w1 … wn]` is n + 2, an entry `c1 c2 w` is 3); when that count exceeds 8,191 the font is split: glyphs go to the last font of the face, in the order in which the pages first show them, until one no longer fits, and that one starts a further Type 0 font with its own `/DW`. The order is that of first use, not of glyph IDs, because pages are written before all glyphs of the document are known.

ToUnicode construction per Type 0 font:

1. For every shown glyph, take its cluster from the run's cluster map: the source text range and the glyphs it produced.
2. A cluster with one glyph maps that glyph to the cluster text (one or more code points, for example a ligature `fi` to U+0066 U+0069).
3. A cluster with several glyphs maps its first glyph in logical order to the whole cluster text; the other glyphs map to their own reverse-`cmap` code point when one exists and are left unmapped otherwise, and the cluster is wrapped in a `/Span` with ActualText so extraction is exact. Mappings from such clusters are weak: when a one-glyph cluster anywhere in the document maps the same glyph, that mapping is written instead, because the uses in clusters have ActualText anyway. Control characters (tabs, line breaks) become spaces in mappings and ActualText.
4. The first mapping of a glyph in document order wins; later conflicting uses get ActualText spans (FR-PDF-190).
5. The CMap is written as `/CIDInit /ProcSet findresource begin`, `/CMapName /Adobe-Identity-UCS`, `/CMapType 2`, codespace `<0000> <FFFF>`, then `bfrange` entries for runs of consecutive CIDs with consecutive single code points and `bfchar` entries for the rest, at most 100 entries per block, values in UTF-16BE (surrogate pairs above U+FFFF).

Subset tags: the six letters are the first six bytes of SHA-256(font identity ‖ glyph set), each taken modulo 26 and added to `A`. The font identity is the SHA-256 content hash of the font program (32 bytes), the face index (4 bytes), the number of variation coordinates (2 bytes) and each normalized variation coordinate (the F2DOT14 value as 4 signed bytes; trailing zero coordinates are dropped, so a static face and the default instance of a variable face have none); the glyph set is the glyph IDs that the document shows with the font, ascending and each once, 2 bytes each (glyph 0 and composite components are in the subset but not in the tag); all numbers are big-endian. Reason: the content hash tells apart files with the same family name, the face index tells apart the members of a collection that share one hash, and the coordinates tell apart the instances of one variable face, which are separate static programs (FR-PDF-211); descriptive fields such as name or weight are left out because they derive from the program and would tie the tag to font-database metadata; the coordinate count makes the input prefix-free so that a coordinate is never read as two glyph IDs. A full font (`Embedding = Full`, `fsType` bit 0x0100, or a subset replaced by the whole program after `PS2718`) has no tag and its base font name is the bare PostScript name.

CIDSet (FR-PDF-209): under PDF/A-1 the descriptor of a CIDFont subset carries `/CIDSet`, a stream of one bit per CID with bit `0x80 >> (cid mod 8)` of byte `cid / 8` set for each CID that the font program holds (CID equals glyph ID): the shown glyphs, glyph 0 and the components of composite or accented glyphs that the subsetter kept, not the empty placeholders of the retained numbering; it ends at the byte of the highest CID. Full fonts and every other profile have no `/CIDSet`.

### 6.10 Color glyphs

- The scene decides which glyphs have colors ([12 §6.17](12-fonts-text-layout.md)) and draws them as sub-lists; `PdfFontOptions.ColorGlyphs = false` sets `RenderOptions.ColorGlyphs` to `Never`.
- COLR version 0: each layer (glyph ID, palette index) is drawn in order as a filled outline in its CPAL color (palette 0); index 0xFFFF uses the color of the run's fill, opaque.
- COLR version 1: the paint graph is converted to display-list paints by [12](12-fonts-text-layout.md) and written with the paint rules of section 6.5.
- CBDT/CBLC and sbix: the bitmap (PNG) is drawn as an image scaled to the glyph's metrics box.
- OpenType SVG glyphs: drawn through the SVG interpreter of [14](14-pictures-imaging.md) as a sub-list (P2).
- Every color-glyph sequence is followed by its text in rendering mode 3 (invisible) from the embedded font, with `/Span` ActualText where ToUnicode is not enough, and the run's structure tag is kept.

### 6.11 Structure tree construction

1. Per page, keep a stack of open structure elements whose bottom is the document root. `BeginTag` creates an element with the tag's role and attributes as a child of the stack top; `EndTag` pops it.
2. Each contiguous content segment inside the current element gets the next MCID of the page; the element's `/K` lists MCIDs (integers, with `/Pg`) and child elements in order.
3. `StructParents` keys are allocated in encounter order: one per page when the page starts, one per annotation when it is created; `/ParentTreeNextKey` is the next free key.
4. PDF 2.0 output: the structure tree root carries `/Namespaces [ns]` with `ns = << /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>`, every element carries `/NS ns`, and Note becomes FENote.
5. Layout `/BBox` attributes are in default user space (`[llx lly urx ury]`).
6. List numbering comes from the bullet: auto-numbered Arabic schemes → `/Decimal`, upper and lower Roman → `/UpperRoman`, `/LowerRoman`, upper and lower alphabetic → `/UpperAlpha`, `/LowerAlpha`; bullet characters U+2022 → `/Disc`, U+25CB → `/Circle`, U+25A0 and U+25AA → `/Square`; picture bullets and other characters → `/None`.
7. Tags never span pages; scene construction closes every tag on the page that opened it.

### 6.12 Slide frame

`SlideFrameStyle` defaults to black and 1 pt. The frame path is the rectangle [w/2, w/2, W − w, H − w] for page size W × H and width w, stroked with flat caps and miter joins inside a `Layout` artifact, appended after all page content.

### 6.13 Generated sRGB profile and XMP

- Profile: ICC version 2.1 (`0x02100000`), class `mntr`, data color space `RGB `, PCS `XYZ `, rendering intent perceptual, illuminant D50, a fixed creation date (2026-01-01T00:00:00) for determinism, creator signature `PSHP`. Tags: `desc` ("sRGB IEC61966-2.1"), `cprt` ("No copyright, use freely"), `wtpt` (D65: 0.9505, 1.0000, 1.0891), `rXYZ`/`gXYZ`/`bXYZ` (Bradford-adapted to D50: R 0.4361, 0.2225, 0.0139; G 0.3851, 0.7169, 0.0971; B 0.1431, 0.0606, 0.7141), and `rTRC`/`gTRC`/`bTRC` sharing one 1,024-entry `curv` table of the IEC 61966-2-1 transfer function. The bytes are generated by code from these constants, not shipped as a file.
- XMP: one `rdf:Description` with fixed prefixes (`dc`, `pdf`, `xmp`, `xmpMM`, `xmpTPg`, `pdfaid`, `pdfuaid`, `pdfd`, `pdfaExtension`, `pdfaSchema`, `pdfaProperty`) and properties in that order; UUIDs are written as `uuid:` URNs in lowercase.

### 6.14 Embedded OLE data and associated files

- File specification: `<< /Type /Filespec /F (name) /UF (name) /Desc (slide n, shape name) /AFRelationship /Data /EF << /F s /UF s >> >>`.
- Embedded file stream: `<< /Type /EmbeddedFile /Subtype /<media type> /Params << /Size n /CheckSum <MD5> /ModDate (date) >> /Filter /FlateDecode >>`, with `/ModDate` from the document's modification date or, when absent, from `ExportRuntimeOptions.Time` (the only clock read in export, deterministic with a fixed provider).
- Media types by ProgID: `Excel.Sheet.12` → `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` (`.xlsx`), `Word.Document.12` → `…wordprocessingml.document` (`.docx`), `PowerPoint.Show.12` → `…presentationml.presentation` (`.pptx`), OLE Package objects → by the packaged file's extension, everything else → `application/octet-stream` (`.bin`).
- Names: the packaged file name when available, else `object-<n>.<ext>`; collisions get `-2`, `-3` suffixes; `/EmbeddedFiles` keys are the names in byte order.
- Payloads are deduplicated by content; every page that shows the object lists the file specification in its `/AF`, and the catalog `/AF` lists all of them.

### 6.15 Page transitions (P2)

| Transition ([20](20-animation-transitions.md)) | `/S` | Parameters |
|---|---|---|
| Fade, Dissolve | `/Fade`, `/Dissolve` | — |
| Push, Cover, Pull | `/Push`, `/Cover`, `/Uncover` | `/Di` 0, 90, 180 or 270 from the direction |
| Wipe | `/Wipe` | `/Di` |
| Split | `/Split` | `/Dm /H` or `/V`, `/M /I` or `/O` |
| Blinds, Random bars | `/Blinds` | `/Dm` |
| Zoom, Box | `/Box` | `/M /I` or `/O` |
| Fly through | `/Fly` | `/Di`, `/SS 1` |
| Glitter | `/Glitter` | `/Di` |
| Cut, None | `/R` | — |
| Any other (Morph, Vortex, …) | `/Fade` | — |

`/D` is the transition duration in seconds (default 1). `/Dur` is the advance-after time when the slide advances on time.

### 6.16 Signing (Enhancement)

1. Write the document with the signature dictionary as a top-level object whose `/Contents` is a placeholder of 2 × `ReservedContentsBytes` hex zeros and whose `/ByteRange` is a fixed-width placeholder.
2. After `%%EOF`, compute `/ByteRange [0 a b c]` (a = offset of `<` of `/Contents`, b = offset after `>`, c = length − b) and patch it in place.
3. Hash both ranges with `Digest`; build the signed attributes; obtain the signature from the local key or the `PdfSigner` callback; build the CMS; for B-T and above, time-stamp the signature value through the `Timestamp` callback and add the token as an unsigned attribute.
4. Write the CMS as hex into the placeholder, padded with zeros; fail with `PS2738` when it does not fit.
5. B-LT: append an incremental update with the `/DSS` dictionary, an updated catalog and a cross-reference section of the same style with `/Prev`.
6. B-LTA: append a further incremental update with a document time-stamp field, widget and `/Type /DocTimeStamp` dictionary, and repeat steps 2–4 for it.

### 6.17 Raster islands

1. Bounds: the layer bounds (including effect extents) intersected with the page; for shape gradients, the fill path bounds.
2. Pixel size: ceil(bounds × `RasterIslandDpi` / 72) per axis, scaled down proportionally to the raster-island pixel limit when needed (`PS2710`).
3. Render the subtree with `IRasterIslandRenderer` into premultiplied RGBA, then un-premultiply (color = 0 where alpha = 0) for PDF's non-premultiplied image and SMask.
4. Write the color image (DeviceRGB, Flate) and the SMask (DeviceGray, Flate) as deferred images deduplicated by pixel hash, and draw them with the image-space flip of section 6.4 in place of the subtree.
5. For PDF/A-1 islands (section 6.7) the image is opaque and has no SMask.

## 7. Rendering rules

The reference for appearance is the managed rasterizer rendering the same display list ([25](25-raster-backend.md)); a PDF viewer rendering the exported file must agree with it.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-PDF-001 | Pages of the visual corpus rendered by each viewer of the conformance viewer set at 150 DPI MUST reach SSIM ≥ 0.98 (median) and ≥ 0.95 (p05) against the managed rasterizer's rendering of the same display lists. The conformance scenes MUST reach the same limits as a set of their own. A scene that consists mainly of edges, hairlines, tiles or enlarged pictures is compared at 600 or 1200 DPI, with 8 or 16 times the pixels in enlarged pictures, on both sides; the test lists each with its reason. No scene is left out. The standard leaves edge coverage, thin strokes and the resampling of pictures to the viewer: such a difference has a width in pixels, a fault has one in points, so more pixels per point shrink the first and keep the second (D-176). | P0 | M3 | V |
| RR-PDF-002 | Axial and radial gradients MUST reproduce the display-list color at every point within 2/255 per channel for sRGB interpolation (03 §6.5), including hard stops and pad, repeat and reflect extension. | P0 | M3 | V |
| RR-PDF-003 | Rectangle-gradient wedges MUST overlap their neighbours by 0.05 pt across shared diagonals, so viewers do not show anti-aliasing seams; the overlap does not change color because both wedges have the same value on the diagonal. | P0 | M3 | V |
| RR-PDF-004 | Strokes MUST render with the widths, caps, joins, miter limits and dash phases of 03 §6.3; PDF line width 0 is the thinnest device line, which matches the display-list hairline. | P0 | M3 | V |
| RR-PDF-005 | Glyph origins in the PDF MUST lie within 0.001 em of the display-list positions (section 6.8). | P0 | M3 | U |
| RR-PDF-006 | Synthetic bold strokes MUST use round joins and a width equal to the run's synthetic stroke width, matching the raster backend's synthetic-bold stroker. | P1 | M3 | V |
| RR-PDF-007 | Transparency groups MUST composite in DeviceRGB (gamma-encoded sRGB), matching the raster compositing space of 03 §6.2. | P0 | M3 | V |
| RR-PDF-008 | Luminosity soft masks MUST show the luminosity of FR-RAS-205 (BT.709). A PDF viewer computes 0.30 R + 0.59 G + 0.11 B from DeviceRGB colors, so the writer MUST write the paints of such a mask as grays of their BT.709 luminance (D-177); a mismatch found by the visual corpus is a defect in either backend. | P1 | M3 | V |
| RR-PDF-009 | Raster islands rendered at 300 DPI MUST be indistinguishable from the vector rendering at 150 DPI viewing (SSIM ≥ 0.99 over the island region). | P1 | M3 | V |
| RR-PDF-010 | Images MUST be placed so their sample grid maps exactly onto the destination parallelogram of the `DrawImage` matrix and source rectangle. | P0 | M3 | V |
| RR-PDF-011 | DeviceRGB colors MUST appear as sRGB in color-managed viewers: PDF/A files carry the sRGB output intent, and other files rely on viewers treating DeviceRGB as sRGB. | P1 | M3 | V |
| RR-PDF-012 | Overprint MUST never be enabled (`/OP` and `/op` are not written). | P1 | M3 | U |
| RR-PDF-013 | Text rendered as outlines (restricted fonts, `.notdef` glyphs, color glyphs) MUST be visually identical to the same text rendered with embedded fonts (SSIM ≥ 0.995 over the text bounds). | P1 | M3 | V |
| RR-PDF-014 | Flattened PDF/A-1 pages MUST match the vector rendering of the same page in PDF/A-2b with SSIM ≥ 0.98. | P1 | M3 | V |

## 8. Errors, limits and security

### 8.1 Diagnostic codes

| Code | Severity | Meaning |
|---|---|---|
| PS2701 | error | Option conflicts with the resolved profile (unsupported combination, encryption with PDF/A, RC4 with PDF 2.0, …) |
| PS2702 | info | Automatic adjustment applied (setting and value named) |
| PS2703 | error | Page size outside 3–14,400 pt and `/UserUnit` not available |
| PS2704 | error | The selection produces no pages |
| PS2705 | error | Export resource limit reached (pages, objects, buffered signing size) |
| PS2706 | warning | Value clamped to an implementation limit |
| PS2707 | warning | Nesting limit reached; subtree rasterized |
| PS2708 | warning | Display-list resource missing or invalid; command skipped |
| PS2709 | warning | Invalid embedded ICC profile dropped |
| PS2710 | info | Raster island resolution reduced to the pixel limit |
| PS2711 | info | Gradient repetition limit reached; fill rasterized |
| PS2712 | info | Pattern tile too small or too many tiles; fill rasterized |
| PS2713 | info | JPEG variant cannot pass through; re-encoded |
| PS2714 | info | Color-key mask ignored for an image with alpha |
| PS2715 | info | Image below one pixel at target size skipped |
| PS2716 | warning | Image above the pixel limit downsampled |
| PS2717 | error | Font may not be embedded and `Restricted = Error` |
| PS2718 | warning | Subsetting failed; font embedded in full |
| PS2719 | warning | Font program unreadable; text drawn as outlines |
| PS2720 | warning | Link with a forbidden scheme dropped |
| PS2721 | info | Link to a slide that is not exported dropped |
| PS2722 | info | End-show action has no PDF equivalent; dropped |
| PS2723 | info | Link region with zero area dropped |
| PS2724 | error | Document language unknown for a profile that requires it |
| PS2725 | info | Characters not allowed in XML removed from metadata |
| PS2726 | error | Extension added content the profile forbids |
| PS2727 | info | Formula has no MathML; alternate text only |
| PS2728 | error | Figure or formula without alternate text under an accessibility profile |
| PS2729 | error | Heading levels skip under PDF/UA |
| PS2730 | warning | Untagged content wrapped as an artifact |
| PS2731 | error | Password contains characters the algorithm cannot encode |
| PS2732 | warning | Owner password equals user password; permissions not enforceable |
| PS2733 | info | Permission flags ignored by revision 2 |
| PS2734 | warning | High-quality print permission without print permission |
| PS2735 | error | Encryption not available on this platform |
| PS2736 | warning | Weak (RC4) encryption requested |
| PS2737 | info | Media not embedded; poster frames drawn |
| PS2738 | error | Signature does not fit the reserved space (required size given) |

Failures with severity error throw `PdfExportException` (derived from `PowerSharpException`) carrying the code, or `ResourceLimitExceededException` for `PS2705`.

### 8.2 Limits

| Limit | Default | Source |
|---|---|---|
| Pages per export | 100,000 | `ResourceLimits` ([05](05-diagnostics-limits-resources.md)) |
| Indirect objects | 8,388,607 (PDF/A-1, PDF 1.4), else 2^31 − 1 | ISO 32000 implementation limits |
| Raster-island pixels | the raster limit of [05](05-diagnostics-limits-resources.md) (default 64 megapixels per island) | FR-PDF-103 |
| Gradient repetitions | 1,024 per fill | FR-PDF-115 |
| Pattern tiles | 1,000,000 per fill | FR-PDF-134 |
| Glyphs per font | 65,535 | Identity-H code space |
| Signing buffer | blob-store limits | FR-PDF-468 |
| XMP packet | 1 MiB | metadata size bound |

### 8.3 Security

- The exporter never performs network I/O: URIs are written, never fetched; time-stamps and revocation data come only from caller callbacks.
- No JavaScript is ever written (`/JS`, `/JavaScript` name trees, script actions); link schemes are filtered (FR-PDF-231).
- Passwords and keys are never logged, traced or included in results or exceptions (FR-PDF-377, FR-PDF-483).
- Embedded OLE payloads are copied as stored and never parsed or executed; embedding them distributes them, which the API documentation states.
- Font programs, including fully embedded ones, are validated by [12](12-fonts-text-layout.md) before they are written; a font that fails validation is drawn as outlines (FR-PDF-208), so malformed font data from a deck is never copied into the PDF.
- Encryption needs randomness, so encrypted output is deterministic only with an injected random source, which is meant for tests.
- Every expensive construct (islands, repeated gradients, tiled patterns, nesting) is bounded (section 8.2).

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-PDF-001 | Exporting the 50-slide reference deck of the benchmark corpus with default options MUST take under 1.5 s single-threaded on the reference CI machine after warm-up, excluding first font loading. | P1 | M3 | B |
| NFR-PDF-002 | Peak managed memory while exporting a 500-slide deck MUST stay under 64 MB plus the largest single decoded image, and MUST NOT grow with slide count beyond per-page bookkeeping (under 2 KB per page). | P0 | M3 | B |
| NFR-PDF-003 | Over the benchmark corpus, default output size MUST be at most 120% of PowerPoint's own PDF export (median), and with `Compression = Smallest` and `SufficientResolution = 150` at most 80%. | P1 | M3 | B |
| NFR-PDF-004 | With `MaxDegreeOfParallelism = 4` on a 4-core machine, a 100-slide export MUST be at least 2.5 times faster than sequential export. | P1 | M3 | B |
| NFR-PDF-005 | Subsetting a 20 MB CJK font to 3,000 glyphs and writing it MUST take under 150 ms. | P1 | M3 | B |
| NFR-PDF-006 | Writer allocations per typical slide (40 shapes, 500 glyphs, images excluded) MUST be under 256 KB. | P2 | M3 | B |
| NFR-PDF-007 | AES-256 encryption MUST add less than 10% to export time. | P2 | M3 | B |
| NFR-PDF-008 | `PowerSharp.Export.Pdf` MUST be NativeAOT and trimming compatible with zero warnings and MUST add under 3 MB to a trimmed AOT app. | P0 | M3 | C |
| NFR-PDF-009 | Concurrent exports of the same unmodified presentation from several threads MUST be safe and produce the same bytes as sequential exports. | P0 | M3 | U |
| NFR-PDF-010 | With `MaxDegreeOfParallelism = 1`, the header and first page MUST reach the output before the second page's scene is built. | P2 | M3 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-PDF-001 | Writer-core unit tests MUST cover golden serialization of numbers, names, strings, dates, arrays and dictionaries, classic and stream cross-reference sections, object streams and the `/ID` computation. | P0 | M3 | U |
| TR-PDF-002 | Content-stream snapshot tests MUST export each display-list conformance scene (S03.12) with `ContentStreams = None` and compare the operators with golden text files, one scene per command, paint, stroke and layer kind. | P0 | M3 | U |
| TR-PDF-003 | Every corpus export MUST pass an independent structural check (qpdf `--check` as a CI tool, pending owner approval) and reload through the PDF parser of [31](31-import.md) with no errors. | P0 | M3 | C |
| TR-PDF-010 | The conformance viewer set (pdfium, Poppler `pdftoppm` and MuPDF `mutool draw` as CI tools, pending owner approval; Adobe Acrobat Reader manually per release) MUST render the visual corpus for RR-PDF-001. | P0 | M3 | V, M |
| TR-PDF-020 | veraPDF MUST report zero failed rules for exports of the conformance corpus in every supported level: PDF/A-1a, 1b, 2a, 2b, 2u, 3a, 3b, 3u, 4, 4f, 4e, PDF/UA-1, PDF/UA-2 and WTPDF. | P0 | M3 | C |
| TR-PDF-021 | PDF/UA-1 tests MUST map each automated Matterhorn checkpoint to a fixture deck that exercises it; PDF/UA-2 and WTPDF tests MUST use the veraPDF PDF/UA-2 and WTPDF profiles. | P0 | M3 | C |
| TR-PDF-022 | Encryption tests MUST open every algorithm's output with both passwords through an independent implementation (qpdf `--decrypt`) and the parser of [31](31-import.md), and MUST check each permission bit. The qpdf half runs from M3; the parser half runs once the [31] standard security handler exists (M6, T31.05.07). | P0 | M3 | C |
| TR-PDF-023 | Determinism tests MUST export each corpus deck twice per run and on the Windows, Linux and macOS legs, and MUST find byte-identical unencrypted output, also with `MaxDegreeOfParallelism = 4`. | P0 | M3 | U |
| TR-PDF-024 | Text-extraction tests MUST extract text from exports of the multilingual text corpus (Latin, Greek, Cyrillic, CJK, Arabic, Hebrew, Devanagari, Thai, emoji) and match the source text after normalization with at least 99.5% character accuracy. | P0 | M3 | U |
| TR-PDF-025 | Image tests MUST verify byte-identical JPEG pass-through, downsampled resolution within 1% of `SufficientResolution`, the `Smallest` choice, alpha SMasks, color-key masks and CMYK handling. | P0 | M3 | U |
| TR-PDF-026 | Fuzz tests MUST export randomly generated display lists (S36.06) and require structurally valid output or a documented error code, never an unhandled exception. | P1 | M3 | F |
| TR-PDF-027 | Signature tests MUST verify each PAdES level with `SignedCms.CheckSignature`, `/ByteRange` coverage and an independent PAdES validator run as a CI tool (owner decision). | P2 | M3 | C |
| TR-PDF-028 | Benchmarks MUST measure every NFR-PDF row on the benchmark corpus and fail the nightly run on a regression of more than 10%. The gate fails on sizes and allocations; times only warn, as in TR-SVG-013, because they vary from machine to machine. | P1 | M3 | B |
| TR-PDF-029 | AI-surface tests MUST cover request schema validation, every `PSA27xx` error, dry run, secret redaction, output-resolver refusal and positive and negative fixtures for every `PSL27xx` rule, including that suggested operations clear the finding. | P0 | M3 | U |
| TR-PDF-030 | Epic E27 MUST NOT close until TR-PDF-001 to TR-PDF-025 and TR-PDF-029 are green on Tier 1 RIDs, RR-PDF-001 is met, veraPDF reports zero failures for every level in TR-PDF-020, and NFR-PDF-001, NFR-PDF-002 and NFR-PDF-008 are met. | P0 | M3 | C |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| Export.IPdfOptions | `PdfExportOptions` (sealed record; no interface) | IR-PDF-001, IR-PDF-002 | P0 | Interface-per-class is not reproduced (ADR-0001); every member maps as listed for `Export.PdfOptions` |
| Export.PdfOptions | `PdfExportOptions` and its component records | IR-PDF-002, FR-PDF-001..493 | P0 | SlidesLayoutOptions → `Layout` ([24](24-scene-construction.md)); InkOptions → `Rendering` ink settings; ShowHiddenSlides → `Pages.IncludeHidden`; TextCompression → `Compression.ContentStreams`; BestImagesCompressionRatio → `Images.Compression = Smallest`; EmbedTrueTypeFontsForASCII → `Fonts.EmbedCommonFontsForAscii`; AdditionalCommonFontFamilies → `Fonts.AdditionalCommonFamilies`; EmbedFullFonts → `Fonts.Embedding = Full`; RasterizeUnsupportedFontStyles → `Fonts.SyntheticStyles = Raster`; JpegQuality → `Images.JpegQuality`; Compliance → `Compliance`; Password → `Encryption.UserPassword`; AccessPermissions → `Encryption.Permissions`; SaveMetafilesAsPng → `Images.MetafilesAsPng`; SufficientResolution → `Images.SufficientResolution`; DrawSlidesFrame → `SlideFrame`; ImageTransparentColor and ApplyImageTransparent → `Images.TransparentColor`; IncludeOleData → `Attachments.EmbedOleData`; base `SaveOptions` members are mapped in [21](21-pptx-io.md) |
| Export.PdfAccessPermissions | `PdfPermissions` | FR-PDF-367, SR-PDF-110 | P0 | None → `None`; PrintDocument → `Print`; ModifyContent → `Modify`; CopyTextAndGraphics → `Copy`; AddOrModifyFields → `Annotate`; FillExistingFields → `FillForms`; ExtractTextAndGraphics → `ExtractForAccessibility`; AssembleDocument → `Assemble`; HighQualityPrint → `PrintHighQuality`; bit values are the PDF `/P` bits |
| Export.PdfCompliance | `PdfCompliance` (version, PDF/A part, PDF/UA part, WTPDF) | FR-PDF-290..305, FR-PDF-341..343, FR-PDF-440..443 | P0 | Pdf15/Pdf16/Pdf17 → `PdfCompliance.Pdf15`/`Pdf16`/`Pdf17`; PdfA1b, PdfA1a, PdfA2b, PdfA2a, PdfA2u, PdfA3b, PdfA3a → presets of the same name; PdfUa → `PdfUa1`. Beyond parity: `Pdf20`, `PdfA3u`, `PdfA4`, `PdfA4f`, `PdfA4e`, `PdfUa2`, WTPDF and PDF/A + PDF/UA combinations |
| Export.PdfTextCompression | `PdfStreamCompression` on `PdfCompressionOptions.ContentStreams` | FR-PDF-390 | P0 | None → `None`; Flate → `Flate` |

## 12. AI surface

Exports do not change the deck, so they are not `Apply` operations. They are requests executed by `ExportOperations.ExecuteAsync` (`PowerSharp.Conversion`), validated by the operations engine's schema and semantic pipeline and answered with the same error envelope (`OpError`, [38](38-ai-agent-interface.md) §6.3). `ExportOperations` implements the interface `IPresentationExporter`, which `PowerSharp.Ai` declares (section 12.7) so that the Ai assembly never references `PowerSharp.Conversion`. The MCP tool `export_presentation`, the `PowerSharp.Ai` tool of the same name and the CLI `convert` command all reach `ExportOperations.ExecuteAsync` (FR-PDF-491): the CLI directly, the tool through the exporter that `PowerSharp.Mcp` or `PowerSharp.Agents` wires into the Ai tool set. This chapter owns the envelope shared by every format; chapters 28–30 add their format objects.

### 12.1 DeckView contributions

| Detail level | Fields added by this chapter |
|---|---|
| Outline, Content, Layout, Style | none |
| Full | `export`: `title` (`{ "text": … }`, the document title property), `language` (BCP 47 or null), `hiddenSlides` (count), `oleObjects` (count), `media` (count), and, when a font provider is configured, `fonts`: array of `{ "name", "style", "embedding": "installable" / "editable" / "previewPrint" / "restricted" / "bitmapOnly", "noSubsetting", "available" }`; a font that is not there has only `name` and `available: false`, and the font that takes its place is listed on its own |

Document-derived strings stay in `text` and `name` fields ([38](38-ai-agent-interface.md) §5.4). This chapter adds no `ElementRef` steps.

### 12.2 `exportPresentation` request

Envelope (shared by all formats):

| Field | Type | Values and range | Default | Errors |
|---|---|---|---|---|
| `format` | string | `pdf`, `xps`, `svg`, `emf`, `png`, `jpeg`, `tiff`, `gif`, `html`, `html5`, `markdown`, `xaml`, `frames` | required | `PSA2701` |
| `slides` | array of slide refs, or a range string | refs per [38](38-ai-agent-interface.md) §4 (aliases allowed); string per `ExportPageSelection.Parse` | all slides | `PSA2702` |
| `includeHidden` | boolean | | false | |
| `layout` | object | `kind`: `slides`, `notes`, `handout`; `handout`: `{ slidesPerPage: 1, 2, 3, 4, 6 or 9, order: "horizontal" or "vertical", frameSlides, slideNumbers }`; `notes`: `{ position: "none", "full" or "truncated" }`; `comments`: `{ position: "none", "bottom" or "right", includeNoAuthor }` (semantics in [24](24-scene-construction.md)) | `{ kind: "slides" }` | `PSA3805` |
| `slideFrame` | boolean | | false | |
| `output` | object | `{ target: string resolved by the host, overwrite: boolean }` | required unless `dryRun` | `PSA2704` |
| `ifMatchVersion` | integer | deck version from a previous read | none | `PSA3801` |
| `dryRun` | boolean | | false | |
| `pdf` | object | PDF parameters below | `{}` | `PSA3805`, `PSA3806`, `PSA2703` |

PDF parameters (`pdf` object):

| Field | Type | Values and range | Default |
|---|---|---|---|
| `compliance` | string | `pdf-1.4` … `pdf-1.7`, `pdf-2.0`, `pdfa-1a`, `pdfa-1b`, `pdfa-2a`, `pdfa-2b`, `pdfa-2u`, `pdfa-3a`, `pdfa-3b`, `pdfa-3u`, `pdfa-4`, `pdfa-4f`, `pdfa-4e`, `pdfua-1`, `pdfua-2`, combined with `+` (for example `pdfa-2a+pdfua-1`, `pdfa-4+pdfua-2+wtpdf-accessibility`) | `pdf-1.7` |
| `fonts.embedding` | string | `subset`, `full` | `subset` |
| `fonts.embedCommonFontsForAscii` | boolean | | true |
| `fonts.additionalCommonFamilies` | array of string | at most 64 names of at most 64 characters | `[]` |
| `fonts.restricted` | string | `outline`, `raster`, `error` | `outline` |
| `fonts.syntheticStyles` | string | `textOperators`, `outlines`, `raster` | `textOperators` |
| `fonts.colorGlyphs` | boolean | | true |
| `images.jpegQuality` | integer | 1–100 | 95 |
| `images.sufficientResolution` | number or null | 36–2400 | 300 |
| `images.compression` | string | `auto`, `lossless`, `jpeg`, `smallest` | `auto` |
| `images.passThroughJpeg` | boolean | | true |
| `images.transparentColor` | object or null | `{ color: "#RRGGBB", tolerance: 0–64 }` | null |
| `images.metafilesAsPng`, `images.metafileRasterDpi`, `images.rasterIslandDpi`, `images.invisibleTextOverIslands` | boolean, number 72–1200, number 72–1200, boolean | | false, 300, 300, true |
| `compression.contentStreams`, `compression.level`, `compression.objectStreams`, `compression.maxObjectsPerObjectStream` | string `none`/`flate`, string `fastest`/`optimal`/`smallest`, boolean, integer 1–1000 | | `flate`, `optimal`, true, 100 |
| `navigation.outlines` | string | `none`, `slides`, `sectionsAndSlides` | `sectionsAndSlides` |
| `navigation.outlineFallbackTitle`, `navigation.outlineOpen`, `navigation.pageLabels`, `navigation.links`, `navigation.namedDestinations`, `navigation.displayDocTitle`, `navigation.pageTransitions`, `navigation.commentsAsAnnotations` | string of at most 64 characters with at most one `{0}`, then booleans | | `Slide {0}`, true, true, true, false, true, false, false |
| `navigation.pageMode` | string | `auto`, `useNone`, `useOutlines`, `fullScreen` | `auto` |
| `metadata.title`, `.author`, `.subject`, `.keywords`, `.creator`, `.producer` | string | at most 1,000 characters | from document properties |
| `metadata.created`, `metadata.modified` | string | RFC 3339 date-time | from document properties |
| `metadata.language` | string | BCP 47 tag | deck default language |
| `metadata.writeXmp`, `metadata.includeCustomProperties` | boolean | | true, false |
| `metadata.documentId` | string | UUID | derived |
| `accessibility.tagged`, `.actualTextForRtl`, `.tagNotesAsAside`, `.mathMLForFormulas`, `.layoutAttributes` | boolean | | true each |
| `attachments.embedOleData`, `attachments.fileAttachmentAnnotations` | boolean | | false, false |
| `encryption.algorithm` | string | `rc4-40`, `rc4-128`, `aes-128`, `aes-256` | `aes-256` |
| `encryption.userPasswordRef`, `encryption.ownerPasswordRef` | string | host secret references | required, null |
| `encryption.permissions` | array of string | `print`, `modify`, `copy`, `annotate`, `fillForms`, `extractForAccessibility`, `assemble`, `printHighQuality` | all |
| `encryption.encryptMetadata` | boolean | | true |
| `signature.certificateRef`, `.level`, `.digest`, `.reason`, `.location`, `.contactInfo`, `.reservedContentsBytes` | string, `b-b`/`b-t`/`b-lt`/`b-lta`, `sha256`/`sha384`/`sha512`, strings of at most 1,000 characters, integer 4096–262144 | | required, `b-b`, `sha256`, null, null, null, 16384 |

Callbacks (signing keys, time-stamp and validation-data services, extension hooks) are configured by the host, never sent in requests. Inline secret values are refused (FR-PDF-483).

A request makes one file. When a format writes several (images of several slides, XAML, Markdown with pictures, frames), the target ends in `.zip` and the file is a ZIP file whose entry names do not come from the deck; another target is refused with `PSA2704` and a hint.

Semantic validation, in order: format available → selection resolves to at least one page → layout valid for the format → compliance token parses → option combination fits the profile (section 6.1) → secrets resolve → output target accepted → accessibility prerequisites (language, alternate text, title) for accessibility profiles.

### 12.3 `describeExportFormats`

Read-only request with no parameters. Result: `formats`, an array of `{ format, mediaType, extension, package, available, multiFile, optionsSchema, layouts, compliance }`, where `optionsSchema` is the `$id` of the format object's JSON schema ([38](38-ai-agent-interface.md) §11) and `compliance` lists the PDF tokens. `mediaTypes` lists every media type of a format that has several.

### 12.4 Operation errors

| Code | When | Hint and suggested operations |
|---|---|---|
| PSA2701 | Unknown format, or its package is not referenced | Lists available formats |
| PSA2702 | Selection invalid or empty (bad range, non-slide ref, only hidden slides) | Suggests `includeHidden: true` when every selected slide is hidden |
| PSA2703 | Option combination conflicts with the compliance profile | Names the conflicting fields and a compatible alternative (for example remove `encryption` or use `pdf-1.7`) |
| PSA2704 | Output target missing or refused by the host | States the allowed roots when the host provides them |
| PSA2705 | Inline secret refused, or a secret reference cannot be resolved | Asks for a host secret reference |
| PSA2706 | Accessibility prerequisite missing (language, alternate text, document title) | `suggestedOps`: `setProperties` with `language` or `title`, `setAltText` per offending ref |
| PSA2707 | A font cannot be embedded and `fonts.restricted` is `error` | Lists fonts and run refs; suggests `fonts.restricted: "outline"` or `formatText` with an embeddable font |
| PSA2708 | Export failed while writing | Carries the `PS27xx` diagnostic code |
| PSA2709 | Export cancelled, or a host time or size budget exceeded | States the budget |
| PSA2710 | `signature` requested but the host has no signing service for `certificateRef` | Asks the user to configure signing |

### 12.5 Export preflight lint

Preflight runs `DeckLinter` with profile `export:<format>[:<compliance>]` (for example `export:pdf:pdfa-2b`). The tool `lint_presentation` takes the profile in the argument `ruleSet`. Under accessibility profiles, the generic rules PSL3801 (no title), PSL3810 (missing alternate text) and PSL3812 (table header) are raised to severity error because the export would fail.

| Rule | Severity | Package | Checks | Threshold | Suggested fix |
|---|---|---|---|---|---|
| PSL2701 | warning | rendering | A font used in the deck may not be embedded (`fsType` restricted or bitmap-only); its text will be drawn as outlines or pixels | any run | `formatText` on the affected runs with the theme's body or heading font when that is embeddable |
| PSL2702 | info | rendering | PDF/A-1 target: transparent content will be flattened into images | at least one region; reports count and page-area percentage | none; hint suggests `pdfa-2b` |
| PSL2703 | warning | core | Hyperlink targets a slide that is hidden or not selected, so the link will be dropped | any | `setSlideHidden` with `hidden: false` on the target, or `setHyperlink` with no target |
| PSL2704 | warning | core | Hyperlink uses `javascript:`, `vbscript:` or `data:` and will be dropped | any | `setHyperlink` with no target |
| PSL2705 | info | rendering | Picture resolution at placed size exceeds 1.1 × `sufficientResolution`; reports the estimated saving | above threshold | none |
| PSL2706 | error | core | Accessibility profile without a document language | missing | `setProperties` with `language` set to the dominant text language |
| PSL2707 | error | core | Accessibility profile without a document title property | empty | `setProperties` with `title` set to the first slide's title text |
| PSL2708 | info | core | OLE objects present, embedding requested, and the profile forbids embedded files | count | none; hint suggests `pdfa-3b` or `pdfa-4f` |
| PSL2709 | info | core | Audio or video present; the PDF will show poster frames only | count | none |

### 12.6 `ExportResult`

```json
{
  "format": "pdf", "written": true, "pageCount": 24, "bytesWritten": 1830442,
  "output": { "target": "out/deck.pdf", "mediaType": "application/pdf", "sha256": "…" },
  "compliance": "pdfa-2b",
  "adjustments": [ { "code": "PS2702", "setting": "pdf.fonts.embedCommonFontsForAscii", "value": true } ],
  "diagnostics": [ { "code": "PS2720", "severity": "warning", "message": "Link with scheme javascript: dropped.", "ref": "slide:261/shape:7" } ],
  "statistics": { "fontsSubset": 3, "imagesPassedThrough": 11, "rasterIslands": 2, "linkAnnotations": 9, "outlineItems": 27 },
  "preflight": []
}
```

`output.link` is the address that the host gives, and a missing `output` leaves the member out. `diagnosticsOmitted` counts what is over 100 diagnostics. `preflight` has the findings of the profile `export:<format>[:<compliance>]` as `lint_presentation` returns them, at most 20 for each rule. A dry run also runs the rules that need the exporter (PSL2801, PSL2901 to PSL2903, PSL3001), which write each slide to nowhere; a real export leaves them out, because its diagnostics and statistics say the same.

### 12.7 Interface and wiring (`PowerSharp.Ai.Export`)

`PowerSharp.Ai` (L5) offers the `export_presentation` tool but cannot reference `PowerSharp.Conversion` (L6), where the all-format dispatch lives (01 §3). The contract therefore sits in `PowerSharp.Ai`, in the namespace `PowerSharp.Ai.Export`, and `PowerSharp.Conversion` implements it:

```csharp
namespace PowerSharp.Ai.Export;                // assembly PowerSharp.Ai

public interface IPresentationExporter
{
    // exportPresentation (12.2) in; ExportResult (12.6) or an OpError envelope (38 §6.3) out. Never mutates the deck or records history.
    ValueTask<JsonElement> ExecuteAsync(Presentation presentation, JsonElement request, ExportHostServices host, CancellationToken ct = default);
    JsonElement DescribeFormats();             // describeExportFormats (12.3)
}

public sealed record ExportHostServices(IExportOutputResolver Outputs, IExportSecretResolver Secrets)
{
    public bool AllowInlineSecrets { get; init; }                     // FR-PDF-483; default false
    public long MaxOutputBytes { get; init; }                         // default 1 GiB
    public TimeSpan? MaxDuration { get; init; }
    public IProgress<ProgressInfo>? Progress { get; init; }
}
// ExportOutputTarget is an abstract class: Link, Replaces, OpenAsync(mediaType, ct), CommitAsync(ct), DisposeAsync()
public interface IExportOutputResolver        // refuses with null (PSA2704); the MCP sandbox of 39 §7.3 or the artifact store of 41 implements it
{
    ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct);
}
public interface IExportSecretResolver        // references only (FR-PDF-483); same SecretValue contract as ISecretProvider (32)
{
    SecretValue? Resolve(string reference);
}
```

```csharp
namespace PowerSharp.Conversion;               // assembly PowerSharp.Conversion

public sealed class ExportOperations : IPresentationExporter
{
    public static ExportOperations Default { get; }
    public ValueTask<JsonElement> ExecuteAsync(Presentation presentation, JsonElement request, ExportHostServices host, CancellationToken ct = default);
    public JsonElement DescribeFormats();
}
```

Wiring: a host that wants the tool sets `ToolsetOptions.Exporter` (39 §4.1). `PowerSharp.Mcp` sets it to `ExportOperations.Default` with its sandbox as `IExportOutputResolver`; `PowerSharp.Agents` sets it to the same instance with a resolver that writes only into the workspace's artifact store (FR-AGT-166). The CLI calls `ExportOperations` directly. A host that does not set it does not offer the tool, and `PowerSharp.Ai` still builds and runs without any exporter package.

## 13. Open questions

1. Default version: PDF 1.7 now (section 6.1); switch the default to PDF 2.0 at M7 if the consumer compatibility suite passes on every listed consumer. Owner decides. Tracked as D-066.
2. CI tools beyond veraPDF (qpdf, pdfium, Poppler, MuPDF, an independent PAdES validator): chapter 02 §2.2 lists only veraPDF. Proposed: approve all as CI-only tools. Owner decides. Tracked as D-067.
3. Default for restricted-license fonts: `Outline` (common practice) or `Raster`. Drawing outlines of fonts whose license forbids embedding may still conflict with some licenses. Proposed: `Outline`, with the licence question put to counsel together with D-011. Owner and counsel decide. Tracked as D-120.
4. Deterministic deflate across CPUs (FR-PDF-391): if the runtime's zlib output differs by CPU feature set, a managed deterministic deflater is needed, shared with [06](06-packaging.md). E06 and E27 decide after the golden test.
5. Synthetic-bold stroke joins (RR-PDF-006): round joins proposed; E25 confirms the raster backend uses the same.
6. WTPDF declaration URIs and the PDF/A-4f-without-files rule (FR-PDF-297): confirm against the published WTPDF 1.0 text and veraPDF profiles. Written now: `http://pdfa.org/declarations/wtpdf#accessibility1.0` and `http://pdfa.org/declarations/wtpdf#reuse1.0`, as element text. E27 decides.
7. MathML for formulas (FR-PDF-344) needs `StructureTag` to carry a MathML payload produced from OMML; this requires an addition to [03](03-display-list.md) and [24](24-scene-construction.md). Lead decides. Tracked as D-121.
8. Tagging on by default (FR-PDF-330) adds roughly 5–15% to file size and export time. Proposed: keep it on (accessible by default). Owner decides. Tracked as D-068.
9. PDF/UA-1 combined with PDF/A-1a is rejected; support it only if users ask. API review decides.
10. Linearized output (P3) and comment annotations default (off). API review decides.
11. The slide frame (FR-PDF-015, section 6.12) wraps the page in a `DrawList` sub-list, so the page-level elements, tags and links of the framed list sit inside the sub-list, while FR-PDF-015 applies the frame before recording structure elements and link annotations. Proposed: apply the frame after structure and annotations are recorded, drawing it as the last artifact of the page. Owner decides. Tracked as D-156.
12. Transparency groups, found by T27.05.02. FR-PDF-092 says an opacity-1, Normal, unmasked layer is written in place, but an isolated layer whose content holds a non-Normal blend layer is kept as a group, since isolation changes the result. The document writer passes no opacity binding yet, so colour alpha is still refused there and single-command layers are not inlined until T27.04.01 is wired in. The q-nesting limit is counted per stream, so groups can exceed the PDF 1.4 depth of 28 across a Do. The page /Group (FR-PDF-098) is left to T27.05.04 and must also see groups inside forms, and the visual scenes of the task wait for a visual harness.
13. Soft masks and page groups, found by T27.05.03 and T27.05.04. RR-PDF-008 says PDF and the raster backend share 0.30/0.59/0.11 mask luminosity, but SoftMaskRenderer uses BT.709 weights (spec 25 §6.4), so saturated masks differ by a few percent. FR-PDF-094 is silent on the transfer table, written as a sampled /TR function, on /I for mask groups (true), and on whether PDF/A 2 to 4 accept a non-identity /TR. Content with colour alpha still throws until the opacity binding is wired into the document writer. The visual scenes need a PDF rasterizer in the harness.
14. Raster islands, found by T27.05.05. Invisible text over islands is written only when a font resolver is set, which waits for text output (S27.10), and uses one Tm and Tj per glyph rather than §6.8's TJ. Transparent islands under PDF/A-1 throw naming T27.15.03, and the nesting-depth fallback names T27.15.04. RectGradients, ImageTiling and TextAsGlyphs are left out of the declared capabilities until their writers exist. No image XObject writer existed, so the island writer writes its own image and SMask. PS2710 may follow the planner's PS0301 for the same island; the chapter does not say whether both should appear.
15. Stop functions and pattern limits, found by T27.06.01 and T27.07.04. A separate DeviceRGB colour function and alpha function interpolate colour straight, while the reference evaluator premultiplies; it is exact when one end of a segment is transparent; between two partial alphas inserted stops keep it within one 255th. FR-PDF-112's one function for two stops counts after padding to the domain ends. FR-PDF-134 does not say which space 0.5 pt is measured in; page points are used. Pattern fills and strokes over the limits, and tiled image paints, are drawn as raster islands when the page is written: a fill in the clip of its path, a stroke as pixels. The size is that on the page, through Form XObjects and patterns; a shared Form XObject is measured where it is drawn first. The island of a page stops at the page edge. A tile that would round to no width or height in the file becomes an island too. For PDF/A-1 the flattener makes the islands, because they must be opaque. Patterns in soft masks are measured at the size of the page.
16. Gradient shadings, found by T27.06.02 and T27.06.07. PdfPageEmitter still refuses gradient fills: wiring needs one shared StopFunctionBuilder and GradientFillWriter per document passed to every page-emitter creator (document writer, Form XObject registry, tiling pattern, layer and soft-mask writers), layer opacity folded in and clamped values reported as PS2706. Translucent stops wait for T27.06.03 and repeat or reflect for T27.06.04. Degenerate gradients become solid fills or paint nothing, following the reference evaluator beyond FR-PDF-110 and 111. FR-PDF-116 does not say what happens when inserted stops reach the function limit; refinement stops at 4,094 stops. Different stop lists that build the same function give two identical shading objects.
17. Transparent and extended gradients, found by T27.06.03 and T27.06.04. A repeat or reflect fill needing more than 1,024 copies is refused rather than drawn as a PS2711 raster island, because Graphics has no per-fill island hook (the same gap blocks PS2712); until then the paint-radial-focal-points scene, whose focal point lies on the end circle, does not export. §6.5 step 4 is wrong for a positive focal radius whose circle meets the bounds, since points inside it repeat too; the domain extends to max(-r0/dr, floor of the lowest parameter). It is silent on shrinking circles and cones. Premultiplied colours between two partial alphas keep the straight-alpha approximation. PDF/A-1 alpha gradients wait for FR-PDF-102 flattening.
18. Rectangle gradients and paint routing, found by T27.06.05 and T27.06.06. With a soft mask per wedge, rectangle gradients with transparent stops would paint the overlap strips twice; one mask built from grey wedges of the same geometry would be exact. Hairline gradient strokes are refused, since a hairline has no outline; a shading pattern as stroke colour would be exact. The emitter cannot make per-fill raster islands for unplanned shape or sweep gradients, because IslandImageResource is internal to Graphics and IslandRequest cannot name one command inside a sub-list or group. §6.6 does not say where a wedge axis sits across the wedge, and RR-PDF-003's 0.05 overlap is applied in paint units, not points. The 800 percent seam renders and the gradient-text scene are not yet added.
