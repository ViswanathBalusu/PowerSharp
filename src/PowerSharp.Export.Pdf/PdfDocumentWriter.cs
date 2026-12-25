// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using PowerSharp.Export.Pdf.Attachments;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Signing;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Text;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// The settings of a <see cref="PdfDocumentWriter"/>. They stand in for the parts of the resolved profile and of <c>PdfExportOptions</c>
/// (spec 27 section 3.4) that the writer core needs, until the options and the profile resolver of S27.03 exist.
/// </summary>
internal sealed record PdfDocumentWriterSettings
{
    /// <summary>Gets the default settings: PDF 1.7, Flate content streams, object streams of up to 100 objects, no diagnostics.</summary>
    public static PdfDocumentWriterSettings Default { get; } = new();

    /// <summary>Gets the major version of the file: 1 or 2.</summary>
    public int MajorVersion { get; init; } = 1;

    /// <summary>Gets the minor version of the file: 4 to 7 for PDF 1.x, 0 for PDF 2.0.</summary>
    public int MinorVersion { get; init; } = 7;

    /// <summary>Gets the date of embedded files that have none (<c>/ModDate</c>, section 6.14).</summary>
    public DateTimeOffset FileDate { get; init; }

    /// <summary>Gets a value that tells whether object streams and a cross-reference stream are wanted; they are used only from PDF 1.5 (FR-PDF-026).</summary>
    public bool ObjectStreams { get; init; } = true;

    /// <summary>Gets the most objects that one object stream holds: 1 to 1,000 (<c>MaxObjectsPerObjectStream</c>).</summary>
    public int MaxObjectsPerObjectStream { get; init; } = ObjectStreamPacker.DefaultObjectsPerStream;

    /// <summary>Gets a value that tells whether content streams are Flate compressed; uncompressed ones put one operator on each line (FR-PDF-067).</summary>
    public bool CompressContentStreams { get; init; } = true;

    /// <summary>Gets the Flate level of every compressed stream; object and cross-reference streams are always compressed (FR-PDF-042).</summary>
    public CompressionLevel CompressionLevel { get; init; } = CompressionLevel.Optimal;

    /// <summary>Gets the reporter of the writer's diagnostics, or <see langword="null"/> to report nothing.</summary>
    public DiagnosticsReporter? Diagnostics { get; init; }

    /// <summary>Gets the resolved values of the information dictionary (T27.14.01), or <see langword="null"/> or an empty value to write none.</summary>
    public PdfInformation? Information { get; init; }

    /// <summary>Gets what the XMP packet carries besides the information values (T27.14.02), or <see langword="null"/> to write no XMP.</summary>
    public XmpMetadata? Xmp { get; init; }

    /// <summary>
    /// Gets the custom document properties for the information dictionary (PDF 1.x) and the PowerSharp custom-properties schema of XMP, or
    /// empty for none (T27.14.03, FR-PDF-278). The caller applies <c>IncludeCustomProperties</c>; PDF/A-1, 2 and 3 get the extension schema declaration.
    /// </summary>
    public IReadOnlyList<PdfCustomProperty> CustomProperties { get; init; } = [];

    /// <summary>
    /// Gets a value that tells whether the writer fills <c>xmpMM:DocumentID</c> and <c>xmpMM:InstanceID</c> with name-based UUIDs where
    /// <see cref="Xmp"/> sets none (T27.14.03, FR-PDF-279, <see cref="XmpIdentifiers"/>).
    /// </summary>
    public bool DeriveXmpIdentifiers { get; init; }

    /// <summary>Gets the presentation's document identifier property (core <c>dc:identifier</c>) from which the derived <c>xmpMM:DocumentID</c> is computed, or <see langword="null"/> or empty to derive it from the page content.</summary>
    public string? DocumentIdentifier { get; init; }

    /// <summary>Gets the document language as a BCP 47 tag for the catalog <c>/Lang</c> and <c>dc:language</c> (T27.14.04, <see cref="LanguageResolver"/>), or <see langword="null"/> or empty for none.</summary>
    public string? Language { get; init; }

    /// <summary>Gets a value that tells whether the profile needs a document language (PDF/UA, WTPDF, PDF/A level a): <see cref="PdfDocumentWriter.BeginDocument"/> then fails with <c>PS2724</c> when <see cref="Language"/> is empty (FR-PDF-277).</summary>
    public bool RequireLanguage { get; init; }

    /// <summary>Gets the name of the profile for the messages of <c>PS2724</c>, or <see langword="null"/> for a general wording.</summary>
    public string? ProfileName { get; init; }

    /// <summary>Gets the keys that the information dictionary may carry (T27.14.04, FR-PDF-271), or <see langword="null"/> to choose by version and profile: every key for PDF 1.x, the dates for PDF 2.0 and <c>/ModDate</c> for PDF/A-4.</summary>
    public PdfInformationKeys? InformationKeys { get; init; }

    /// <summary>Gets the extension that is called once before the metadata is written (T27.14.05, FR-PDF-286), or <see langword="null"/> for none.</summary>
    public IPdfExportExtension? Extension { get; init; }

    /// <summary>
    /// Gets the encryption of the file (S27.18), or <see langword="null"/> for none. The writer raises the version that the algorithm needs
    /// (FR-PDF-361), fails with <c>PS2701</c> for an algorithm that PDF 2.0 or a PDF/A profile does not allow (FR-PDF-290, FR-PDF-362), writes
    /// the encryption dictionary as the first object after the header and encrypts every string and stream after that (FR-PDF-374).
    /// </summary>
    public PdfEncryptionSettings? Encryption { get; init; }

    /// <summary>Gets the signature field to write, or <see langword="null"/> for none. The caller signs the finished file (<see cref="PdfDocumentWriter.Revision"/>, S27.21).</summary>
    public PdfSignatureFieldSettings? Signature { get; init; }

    /// <summary>
    /// Gets the renderer of the raster islands that the planner makes of what PDF cannot express (T27.05.05, FR-PDF-096), or
    /// <see langword="null"/> for the managed rasterizer (<see cref="ManagedRasterBackend"/>), created when the first island is drawn.
    /// </summary>
    public IRasterIslandRenderer? IslandRenderer { get; init; }

    /// <summary>Gets <c>RasterIslandDpi</c>, 72 to 1,200, or <see langword="null"/> to render islands at the resolution the planner chose (FR-PDF-103).</summary>
    public float? RasterIslandDpi { get; init; }

    /// <summary>Gets the most pixels of one raster island, the raster-island limit of spec 05 (FR-PDF-103); islands above it are rendered at a lower resolution with <c>PS2710</c>.</summary>
    public long RasterIslandPixelLimit { get; init; } = ResourceLimits.Server.MaxRasterIslandPixels;

    /// <summary>Gets <c>InvisibleTextOverIslands</c>: whether the glyph runs inside raster islands are written over them with text rendering mode 3 (FR-PDF-097).</summary>
    public bool InvisibleTextOverIslands { get; init; } = true;

    /// <summary>Gets the font and text settings of the options. The writer takes the profile and the reporter from its other settings.</summary>
    public PdfTextSettings Text { get; init; } = PdfTextSettings.Default;

    /// <summary>Gets the source of the pixels of pictures, or <see langword="null"/> when the pages have none.</summary>
    public IImageMaterializer? ImageMaterializer { get; init; }

    /// <summary>Gets <c>SufficientResolution</c>: the dots per inch above which pictures are reduced (FR-PDF-149), or <see langword="null"/> to keep the pixels of the source.</summary>
    public float? ImageResolution { get; init; }

    /// <summary>Gets the other image options (S27.08): compression, JPEG files, color keys, limits and the blobs of the pictures.</summary>
    public PdfImageSettings ImageSettings { get; init; } = new();

    /// <summary>Gets <c>MetafileRasterDpi</c> when EMF and WMF pictures are drawn as pixels (<c>MetafilesAsPng</c>), else <see langword="null"/>.</summary>
    public float? MetafileRasterDpi { get; init; }

    /// <summary>Gets whether tags and artifacts become marked content and a structure tree (S27.16).</summary>
    public bool Tagged { get; init; }

    /// <summary>Gets a value indicating whether formulas of a tagged PDF 2.0 file have their MathML as an associated file (FR-PDF-344).</summary>
    public bool MathMLForFormulas { get; init; } = true;

    /// <summary>Gets whether figures, formulas and tables carry their bounds in the structure tree (FR-PDF-335).</summary>
    public bool LayoutAttributes { get; init; } = true;

    /// <summary>Gets whether the catalog asks viewers to show the title of the document (FR-PDF-263).</summary>
    public bool DisplayDocTitle { get; init; }

    /// <summary>Gets what viewers show when they open the document (FR-PDF-254).</summary>
    public CatalogPageMode PageMode { get; init; }
}

/// <summary>
/// The PDF backend of the display list (spec 03 section 5, spec 27 section 6.2): <see cref="BeginDocument"/> writes the header,
/// <see cref="RenderPage"/> writes one content stream and one page object per page as the pages stream in, and <see cref="EndDocument"/>
/// writes the page tree, the catalog, the remaining object streams, the file identifier and the cross-reference section.
/// </summary>
/// <remarks>
/// <para>
/// <b>File structure.</b> The output is written forward only through a <see cref="CountingOutput"/>, so a non-seekable stream gets the same
/// bytes as a <see cref="MemoryStream"/> (FR-PDF-038). With object streams (PDF 1.5 and later, <see cref="PdfDocumentWriterSettings.ObjectStreams"/>)
/// the page objects, the page tree and the catalog are packed and the file ends with a cross-reference stream (FR-PDF-026 to FR-PDF-028);
/// otherwise every object is top level and the file ends with the classic table and trailer (FR-PDF-024, FR-PDF-025). Content streams are
/// never packed. The <c>/ID</c> is the MD5 of every byte before the cross-reference section (FR-PDF-029), so two exports of the same pages
/// with the same settings are byte-identical (FR-PDF-007). Object numbers follow first reference: 1 is the catalog, 2 the page-tree root,
/// then for each page its page object and its content stream (FR-PDF-022).
/// </para>
/// <para>
/// <b>Pages.</b> <see cref="PdfPageEmitter"/> translates each page; what it cannot write yet is listed there and throws
/// <see cref="NotSupportedException"/>. <see cref="Capabilities"/> is <see cref="PdfBackendCapabilities.For"/> the PDF/A part of the profile
/// (T27.05.05, FR-PDF-101): links and structure tags, which the emitter ignores until their stories land, pattern paints as tiling patterns
/// (T27.07.02), and outside PDF/A-1 blend modes, soft masks and isolated groups as transparency groups (S27.05) and rectangle gradients as
/// clipped axial shadings (T27.06.05); linear and radial gradients, which have no capability flag, are shadings too, all through one
/// <see cref="NonSolidPaintRouter"/> of the document whose shadings and functions are interned across the pages (FR-PDF-120); every other construct is
/// rewritten by the shared planner (effects, composite operators and shape gradients become raster islands, which
/// <see cref="RasterIslandWriter"/> draws as images with a soft mask). A value clamped to the implementation limits of the profile is reported
/// as <c>PS2706</c> once per page.
/// </para>
/// <para>
/// <b>Life cycle.</b> One document per instance: <see cref="BeginDocument"/>, <see cref="RenderPage"/> for each page in order,
/// <see cref="EndDocument"/>. A call out of order throws <see cref="InvalidOperationException"/>; after a failed or canceled call the
/// document is abandoned and every further call throws. The writer neither flushes nor closes the output before <see cref="EndDocument"/>
/// and never closes it; <see cref="Dispose"/> returns the pooled buffers. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class PdfDocumentWriter : IDisplayListBackend, IDisposable
{
    private const int InitialContentCapacity = 16 * 1024;

    private readonly Stream _destination;
    private readonly PdfDocumentWriterSettings _settings;
    private readonly PdfContentWriterSettings _contentSettings;
    private State _state;
    private FileIdentifier? _identifier;
    private Stream? _hashing;
    private CountingOutput? _output;
    private PdfObjectWriter? _objects;
    private PdfStreamWriter? _streams;
    private ObjectStreamPacker? _packer;
    private PageTreeBuilder? _pages;
    private FormXObjectRegistry? _forms;
    private TilingPatternWriter? _patterns;
    private LayerWriter? _layers;
    private SoftMaskWriter? _softMasks;
    private RasterIslandWriter? _islands;
    private PatternLimits? _patternLimits;
    private NonSolidPaintRouter? _paints;
    private PageTransparencyTracker? _transparency;
    private PdfStructureBuilder? _structure;
    private ExtGStateRegistry? _states;
    private PdfFontRegistry? _fonts;
    private PdfTextWriter? _text;
    private bool _prePassDone;
    private PooledBufferWriter? _content;
    private byte[]? _fileId;
    private string? _language;
    private RunningSha256Stream? _extensionDigest;
    private XmpIdentifiers.ContentDigest? _contentDigest;
    private readonly List<PdfAssociatedFileRequest> _extensionFiles = [];
    private AssociatedFileWriter? _files;
    private PdfAConstraintChecker? _checker;
    private readonly PdfEncryptionVersion _encryptionVersion;
    private PdfSecurityHandler? _security;
    private int _encryptObjectNumber;
    private int _clampedTexts;
    private TransparencyFlattener? _flattener;

    /// <summary>Creates a writer.</summary>
    /// <param name="output">The destination; it must be writable and need not be seekable. The writer never closes it.</param>
    /// <param name="settings">The settings, or <see langword="null"/> for <see cref="PdfDocumentWriterSettings.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> is not writable.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The version is none of 1.4 to 1.7 and 2.0, the object-stream size is outside 1 to 1,000, or the compression level is not defined.</exception>
    public PdfDocumentWriter(Stream output, PdfDocumentWriterSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream must be writable.", nameof(output));
        }

        settings ??= PdfDocumentWriterSettings.Default;
        bool validVersion = (settings.MajorVersion == 1 && settings.MinorVersion is >= 4 and <= 7) || (settings.MajorVersion == 2 && settings.MinorVersion == 0);
        if (!validVersion)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings),
                string.Create(CultureInfo.InvariantCulture, $"{settings.MajorVersion}.{settings.MinorVersion}"),
                "The PDF version must be 1.4 to 1.7 or 2.0.");
        }

        if (settings.MaxObjectsPerObjectStream is < 1 or > ObjectStreamPacker.MaxAllowedObjectsPerStream)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.MaxObjectsPerObjectStream, "MaxObjectsPerObjectStream must be 1 to 1000.");
        }

        if (!Enum.IsDefined(settings.CompressionLevel))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.CompressionLevel, "The compression level is not defined.");
        }

        if (settings.RasterIslandDpi is { } islandDpi && !(islandDpi >= RasterIslandWriterSettings.MinimumDpi && islandDpi <= RasterIslandWriterSettings.MaximumDpi))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), islandDpi, "RasterIslandDpi must be 72 to 1200.");
        }

        if (settings.RasterIslandPixelLimit < IslandResolution.MinimumPixelLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.RasterIslandPixelLimit, "RasterIslandPixelLimit must be at least 16.");
        }

        if (settings.Encryption is { } encryption)
        {
            // FR-PDF-361: the version that the algorithm needs replaces the requested one before anything depends on it (object streams, date form, header).
            _encryptionVersion = PdfSecurityHandler.ResolveVersion(encryption.Algorithm, settings.MajorVersion, settings.MinorVersion);
            if (!_encryptionVersion.Conflict)
            {
                settings = settings with { MajorVersion = _encryptionVersion.Major, MinorVersion = _encryptionVersion.Minor };
            }
        }

        _destination = output;
        _settings = settings;
        UsesObjectStreams = ObjectStreamPacker.Decide(settings.MajorVersion, settings.MinorVersion, settings.ObjectStreams, pdfA1: PdfAPart == 1) == ObjectStreamDecision.Enabled;

        // FR-PDF-043 and FR-PDF-066: PDF 1.4 keeps reals within ±32,767 and the q nesting within 28.
        bool pdf14 = settings.MajorVersion == 1 && settings.MinorVersion == 4;
        _contentSettings = new PdfContentWriterSettings
        {
            OneOperatorPerLine = !settings.CompressContentStreams,
            MaxSaveDepth = LimitsSaveDepth ? PdfContentWriterSettings.Pdf14MaxSaveDepth : int.MaxValue,
            MaxRealMagnitude = pdf14 ? PdfContentWriterSettings.Pdf14MaxRealMagnitude : PdfContentWriterSettings.DefaultMaxRealMagnitude,
        };
    }

    private enum State
    {
        NotStarted,
        Open,
        Finished,
        Abandoned,
    }

    /// <summary>Gets the constructs that the planner leaves to the writer: <see cref="PdfBackendCapabilities.For"/> the PDF/A part of the profile (FR-PDF-101).</summary>
    public BackendCapabilities Capabilities => PdfBackendCapabilities.For(PdfAPart);

    /// <summary>Gets the writer of the pictures of the document, or <see langword="null"/> without a materializer or before <see cref="BeginDocument"/>.</summary>
    public PdfPictureWriter? Images => _islands?.Images;

    /// <summary>Gets or sets the annotations of the page that is rendered next.</summary>
    public ReadOnlyMemory<int> NextPageAnnotations { get; set; }

    /// <summary>Gets or sets the links of the page that is rendered next, whose annotations follow <see cref="NextPageAnnotations"/>.</summary>
    public IReadOnlyList<PdfPageLink> NextPageLinks { get; set; } = [];

    /// <summary>Gets or sets the transition of the page that is rendered next (FR-PDF-264).</summary>
    public PdfPageTransition? NextPageTransition { get; set; }

    /// <summary>Gets or sets a value indicating whether the next page is one artifact in a tagged file, whatever its display list says (FR-PDF-406).</summary>
    public bool NextPageIsArtifact { get; set; }

    /// <summary>Gets or sets the seconds after which a viewer leaves the page that is rendered next, its <c>/Dur</c>.</summary>
    public double? NextPageAdvanceAfter { get; set; }

    /// <summary>Gets or sets the annotations of the next page that are not links.</summary>
    internal IReadOnlyList<PdfPageAnnotation> NextPageMarkups { get; set; } = [];

    /// <summary>Gets the spelling of dates in the version of the file.</summary>
    internal PdfDateForm DateForm => Mode.DateForm;

    /// <summary>Gets what the version changes in the file.</summary>
    internal Pdf20Mode Mode => Pdf20Mode.Of(_settings);

    /// <summary>Gets a value indicating whether a file that was to be PDF/A-4f became PDF/A-4, because nothing is embedded (FR-PDF-297).</summary>
    internal bool IsSettledAsPdfA4 { get; private set; }

    /// <summary>Gets or sets what <see cref="EndDocument"/> changes in the catalog: outline, labels, destinations and viewer settings.</summary>
    public Func<PdfCatalogEntries, PdfCatalogEntries>? CatalogAdditions { get; set; }

    /// <summary>Gets whether link annotations may have <c>/QuadPoints</c>: PDF 1.6 or later, not PDF/A-1 (FR-PDF-235).</summary>
    public bool HasQuadPoints => Mode.HasQuadPoints;

    /// <summary>Gets the object layer of the open document.</summary>
    /// <exception cref="InvalidOperationException">No document is open.</exception>
    public PdfObjectWriter Objects => _objects ?? throw new InvalidOperationException("No document is open; call BeginDocument first.");

    /// <summary>Gets the object number of a page, which may still be to be written.</summary>
    public int GetPageObjectNumber(int pageIndex)
    {
        RequireOpen();
        return _pages!.GetPageObjectNumber(pageIndex);
    }

    /// <summary>Gets the destination that shows a page, which may still be to be written.</summary>
    /// <param name="pageIndex">The index of the page.</param>
    /// <param name="contentIndex">The index of the page whose structure element the destination names in tagged PDF 2.0.</param>
    internal PageDestination GetDestination(int pageIndex, int contentIndex)
    {
        int page = GetPageObjectNumber(pageIndex);
        return _structure is { } structure && Mode.HasStructureDestinations
            ? new PageDestination(page, structure.GetSectionNumber(contentIndex, GetPageObjectNumber(contentIndex), _objects!))
            : new PageDestination(page);
    }

    /// <summary>Writes an object with a new number.</summary>
    /// <param name="body">Writes the value of the object.</param>
    /// <returns>The object number.</returns>
    public int WriteObject(Action<PdfValueWriter> body)
    {
        RequireOpen();
        int number = _objects!.AllocateObjectNumber();
        body(_packer!.BeginObject(number));
        _packer.EndObject();
        return number;
    }

    /// <summary>Hands the buffered bytes to the output stream.</summary>
    public void Flush()
    {
        _output?.Flush();
    }

    /// <summary>Gets or sets the token that cancels the work of <see cref="EndDocument"/>.</summary>
    public CancellationToken FinishToken { get; set; }

    /// <summary>Gets the pixels of the raster islands drawn so far.</summary>
    public long RasterIslandPixelCount => _islands?.PixelCount ?? 0;

    /// <summary>Gets the number of raster islands drawn so far (T27.05.05).</summary>
    public int RasterIslandCount => _islands?.IslandCount ?? 0;

    /// <summary>Gets the number of distinct raster-island images written so far; islands with the same pixels share one (FR-PDF-100).</summary>
    public int RasterIslandImageCount => _islands?.ImageCount ?? 0;

    // The PDF/A part that the XMP identification claims, 0 for none; it decides the transparency of the profile.
    private int PdfAPart => _settings.Xmp?.Identification?.PdfAPart ?? 0;

    /// <summary>Gets a value that tells whether the file uses object streams and a cross-reference stream.</summary>
    public bool UsesObjectStreams { get; }

    /// <summary>
    /// Gets a value that tells whether <c>q</c> nests at most 28 deep: in PDF 1.4 and in PDF/A-1 to PDF/A-3 (FR-PDF-066; ISO 19005-1 section 6.1.12,
    /// ISO 19005-2 section 6.1.13).
    /// </summary>
    public bool LimitsSaveDepth => _settings is { MajorVersion: 1, MinorVersion: 4 } || PdfAPart is >= 1 and <= 3;

    /// <summary>Gets the structure of the pages written so far, or <see langword="null"/> without tagging.</summary>
    internal PdfStructureBuilder? Structure => _structure;

    /// <summary>Gets the embedded files of the open document.</summary>
    internal AssociatedFileWriter Files => _files ?? throw new InvalidOperationException("No document is open; call BeginDocument first.");

    /// <summary>
    /// Replaces what the profile cannot have by raster islands: the transparency of PDF/A-1 (FR-PDF-102) and content that nests deeper than
    /// <c>q</c> may (FR-PDF-066). It comes before the fallback planner, which works on what is left.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="dpi">The resolution of the islands.</param>
    /// <param name="limits">The limits of the operation, or <see langword="null"/> for the default ones.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>The page to plan and to render: the same one when the profile allows all of it.</returns>
    public DisplayList PrepareForProfile(DisplayList page, float dpi, ResourceLimits? limits, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        RequireOpen();
        if (!LimitsSaveDepth)
        {
            return page;
        }

        ProfileIslandSettings settings = new(dpi, _settings.RasterIslandPixelLimit, _settings.InvisibleTextOverIslands, limits, _settings.Diagnostics);
        if (PdfAPart == 1)
        {
            _flattener ??= new TransparencyFlattener(_settings.ImageMaterializer, _settings.ImageSettings, image => _islands!.Images?.Vectors.IsRasterized(image) == true, _text!.IsRasterized, _patternLimits);
            _patternLimits!.PageIndex = _pages!.PageCount;
            return _flattener.Flatten(page, settings, ct);
        }

        return NestingFallback.Rewrite(page, settings);
    }

    /// <summary>Gets the number of structure elements, which is known after <see cref="EndDocument"/>.</summary>
    public int StructureElementCount => _structure?.ElementCount ?? 0;

    /// <summary>Gets the number of pages written so far.</summary>
    public int PageCount => _pages?.PageCount ?? 0;

    /// <summary>Gets the number of bytes written so far, buffered ones included.</summary>
    public long BytesWritten => _output?.Position ?? 0;

    /// <summary>Gets the number of sub-lists written as Form XObjects so far (T27.07.01).</summary>
    public int FormXObjectCount => _forms?.FormCount ?? 0;

    /// <summary>Gets the number of tiling patterns written so far (T27.07.02).</summary>
    public int TilingPatternCount => _patterns?.PatternCount ?? 0;

    /// <summary>Gets the fonts of the document (T27.09.01, FR-PDF-186): the page emitter interns the faces of its glyph runs here, and <see cref="EndDocument"/> has the bodies written in the fonts phase.</summary>
    /// <exception cref="InvalidOperationException">No document was begun.</exception>
    internal PdfFontRegistry Fonts => _fonts ?? throw new InvalidOperationException("No document is open; call BeginDocument first.");

    /// <summary>
    /// Gets the writer of the raster islands (T27.05.05). Its <see cref="RasterIslandWriter.TextWriter"/> writes the glyph runs inside islands as
    /// invisible text in the fonts of the document (FR-PDF-097).
    /// </summary>
    /// <exception cref="InvalidOperationException">No document was begun.</exception>
    internal RasterIslandWriter Islands => _islands ?? throw new InvalidOperationException("No document is open; call BeginDocument first.");

    /// <summary>Gets the text of the document (S27.10).</summary>
    /// <exception cref="InvalidOperationException">No document was begun.</exception>
    internal PdfTextWriter Text => _text ?? throw new InvalidOperationException("No document is open; call BeginDocument first.");

    /// <summary>Gets the associated files that the export extension asked for, in the order of the calls; filled when <see cref="EndDocument"/> has called the extension. The associated-file writer (T27.19.01) writes them.</summary>
    internal IReadOnlyList<PdfAssociatedFileRequest> ExtensionAssociatedFiles => _extensionFiles;

    /// <summary>Gets the writer of the signature field, or <see langword="null"/> without a signature.</summary>
    internal SignatureFieldWriter? SignatureFields { get; private set; }

    /// <summary>Gets the places of the signature in the finished file (FR-PDF-462).</summary>
    internal SignaturePlaceholder SignaturePlaces { get; private set; }

    /// <summary>Gets the finished file for the incremental updates of its signature, or <see langword="null"/> before <see cref="EndDocument"/> has succeeded.</summary>
    internal PdfRevision? Revision { get; private set; }

    /// <summary>Gets the 16 bytes of the file identifier once <see cref="EndDocument"/> has succeeded, or <see langword="null"/> before.</summary>
    public ReadOnlyMemory<byte>? FileId => _fileId;

    /// <summary>Writes the header and prepares the object layer.</summary>
    /// <param name="info">The document description; the metadata stories (S27.14) write its title, author and language.</param>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A document was begun already.</exception>
    public void BeginDocument(DocumentInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (_state != State.NotStarted)
        {
            throw new InvalidOperationException("A PDF document writer writes one document; BeginDocument was called already.");
        }

        // T27.14.04: FR-PDF-277 fails the export before any byte is written when the profile needs a language and none is known.
        _language = LanguageResolver.Resolve(_settings.Language, null, null, _settings.RequireLanguage, _settings.ProfileName ?? "the export profile", _settings.Diagnostics);
        PrepareEncryption();
        _structure = _settings.Tagged ? new PdfStructureBuilder(new StructureAttributeWriter(_settings.LayoutAttributes, Mode.HasStructureNamespaces), Mode.HasStructureNamespaces) { Language = _language } : null;
        _state = State.Abandoned;
        _identifier = new FileIdentifier();
        Stream sink = _destination;
        if (_settings.Extension is not null)
        {
            // T27.14.05: the digest that the extension reads covers the bytes written so far, so it sees them before the file identifier does.
            _extensionDigest = new RunningSha256Stream(sink);
            sink = _extensionDigest;
        }

        _hashing = _identifier.CreateStream(sink);
        if (_settings.DeriveXmpIdentifiers && _settings.Xmp is { DocumentId: null } && string.IsNullOrEmpty(_settings.DocumentIdentifier))
        {
            _contentDigest = new XmpIdentifiers.ContentDigest();
        }

        _output = new CountingOutput(_hashing);
        _objects = new PdfObjectWriter(_output);
        _checker = PdfAConstraintChecker.Create(_settings.Xmp?.Identification, _settings.Diagnostics);
        _objects.Values.Observer = _checker;
        _objects.Values.MaxTextStringBytes = MaxTextStringBytes;
        _files = new AssociatedFileWriter(_objects, _settings.FileDate, DateForm);
        _streams = new PdfStreamWriter(_objects, _settings.CompressionLevel);
        _packer = new ObjectStreamPacker(_objects, _streams, _settings.MaxObjectsPerObjectStream, UsesObjectStreams);
        _pages = new PageTreeBuilder(_objects, _packer);
        PdfStreamFilter contentFilter = _settings.CompressContentStreams ? PdfStreamFilter.Flate : PdfStreamFilter.None;

        // T27.05.04: the tracker learns which ExtGState dictionaries, groups, Form XObjects and patterns use transparency, so that a page that draws one gets its page group.
        _transparency = new PageTransparencyTracker();

        // T27.05.02: layers with an opacity below 1 become transparency groups, and T27.04.01: colors with an alpha below 1 use an ExtGState. The
        // registry knows the PDF/A part, which refuses them in PDF/A-1. Every content stream names the states in resources of its own (FR-PDF-135).
        var states = new ExtGStateRegistry(_objects, PdfAPart, _transparency);
        _states = states;
        Func<PdfResourceScope, OpacityStateBinding?> opacityStates = resources => new OpacityStateBinding(states, resources);
        _forms = new FormXObjectRegistry(_objects, _streams, _contentSettings, contentFilter, opacityStates: opacityStates);
        _patterns = new TilingPatternWriter(_objects, _streams, _contentSettings, contentFilter, _forms, opacityStates: opacityStates);
        _forms.Patterns = _patterns;
        _forms.Transparency = _transparency;
        _patterns.Transparency = _transparency;
        _layers = new LayerWriter(_objects, _streams, _contentSettings, contentFilter, states, _forms, _patterns, opacityStates: opacityStates);

        // T27.05.05: the raster islands of what PDF cannot express; every emitter that is given the layer writer draws them. PDF/A-1 islands must be opaque.
        _islands = new RasterIslandWriter(
            _objects,
            _streams,
            _settings.IslandRenderer ?? new LazyIslandRenderer(_settings.ImageMaterializer),
            new RasterIslandWriterSettings
            {
                Dpi = _settings.RasterIslandDpi,
                PixelLimit = _settings.RasterIslandPixelLimit,
                Opaque = PdfAPart == 1,
                InvisibleText = _settings.InvisibleTextOverIslands,
                Diagnostics = _settings.Diagnostics,
            },
            _transparency);
        if (_settings.ImageMaterializer is { } materializer)
        {
            PdfImageSettings images = _settings.ImageSettings with
            {
                Resolution = _settings.ImageResolution,
                Level = _settings.CompressionLevel,
                PdfAPart = PdfAPart,
                Diagnostics = _settings.Diagnostics,
            };
            _islands.Images = new PdfPictureWriter(
                new PdfImageRegistry(_objects, _streams, materializer, images, _transparency),
                states,
                new VectorImageWriter(_islands, _settings.IslandRenderer ?? new LazyIslandRenderer(_settings.ImageMaterializer), _settings.MetafileRasterDpi, _settings.RasterIslandPixelLimit),
                new ImagePaintWriter(_objects, _streams, _contentSettings, contentFilter, _transparency));
        }

        _layers.Islands = _islands;
        _patternLimits = new PatternLimits(_settings.Diagnostics);
        if (PdfAPart != 1)
        {
            // PDF/A-1 allows no island with transparent pixels: the flattener takes these fills before (T27.15.03).
            _layers.PatternIslands = new PatternIslandWriter(_islands, _patternLimits, _settings.Text.IslandDpi);
        }

        // S27.06: one function builder and one shading writer for the whole document, so that shadings and functions are interned across every
        // content stream (FR-PDF-120); every emitter that is given the layer writer routes its gradients through them.
        // T27.06.03: gradients with transparent stops paint under a luminosity soft mask drawn by the same writer for the whole document.
        var alphaMasks = new AlphaGradientWriter(_objects, _streams, states, contentFilter, _contentSettings);
        _paints = new NonSolidPaintRouter(new GradientFillWriter(_objects, new StopFunctionBuilder(_objects), _contentSettings.MaxRealMagnitude, alphaMasks, new GradientExtension(_objects, _settings.Diagnostics)));
        _layers.Paints = _paints;
        _forms.Layers = _layers;
        _patterns.Layers = _layers;

        // T27.05.03: the soft masks of layers; the mask content may hold layers and shared sub-lists of its own.
        _softMasks = new SoftMaskWriter(_objects, _streams, _contentSettings, contentFilter, _forms, _patterns, opacityStates: opacityStates) { Layers = _layers };
        _layers.SoftMasks = _softMasks.Write;
        CreateText(contentFilter);
        PdfFileStructure.WriteHeader(_output, _settings.MajorVersion, _settings.MinorVersion);
        WriteEncryptionDictionary();
        if (_settings.Signature is { } signature)
        {
            SignatureFields = new SignatureFieldWriter(_objects, signature, DateForm);
        }

        _state = State.Open;
    }

    /// <summary>
    /// The pre-pass of the Form XObject reuse (T27.07.01, FR-PDF-131): counts the sub-lists that a page draws, so that a sub-list that the
    /// document draws more than once on different pages is written once. Call it for every page, in the form in which <see cref="RenderPage"/>
    /// receives it (after planning), after <see cref="BeginDocument"/> and before the first <see cref="RenderPage"/>; the writer then does
    /// not count the pages it renders. Without a pre-pass each page is counted as it arrives, so a sub-list is shared from its second use on.
    /// </summary>
    /// <param name="page">The page, rewritten for <see cref="Capabilities"/>.</param>
    /// <param name="ct">Checked while the page is scanned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No document is open, or a page was rendered already.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public void CountSubListUses(DisplayList page, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        RequireOpen();
        if (_pages!.PageCount != 0)
        {
            throw new InvalidOperationException("The sub-list pre-pass must count every page before the first page is rendered.");
        }

        _prePassDone = true;
        _forms!.CountPage(page, ct);
    }

    /// <summary>Writes the content stream and the page object of the next page.</summary>
    /// <param name="page">The page, rewritten for <see cref="Capabilities"/>.</param>
    /// <param name="ct">Checked before the page and between its commands.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The page has no positive size or its scopes are not balanced.</exception>
    /// <exception cref="NotSupportedException">The page uses a construct whose writer belongs to a later story.</exception>
    /// <exception cref="InvalidOperationException">No document is open.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled; the document is abandoned.</exception>
    /// <exception cref="DiagnosticAbortedException">A diagnostic aborted the export.</exception>
    public void RenderPage(DisplayList page, CancellationToken ct)
    {
        RenderScaledPage(page, 1, ct);
    }

    /// <summary>Writes a page whose unit is not one point (FR-PDF-013).</summary>
    /// <param name="page">The page, already divided by the unit.</param>
    /// <param name="userUnit">The size of one unit of <paramref name="page"/> in points.</param>
    /// <param name="ct">A token that cancels the work.</param>
    public void RenderScaledPage(DisplayList page, double userUnit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        RequireOpen();
        _state = State.Abandoned;
        ct.ThrowIfCancellationRequested();

        // FR-PDF-022: the page tree refers to the page before the page refers to its content stream.
        int pageIndex = _pages!.PageCount;
        _ = _pages.GetPageObjectNumber(pageIndex);
        int contentsNumber = _objects!.AllocateObjectNumber();

        PooledBufferWriter buffer = _content ??= new PooledBufferWriter(InitialContentCapacity);
        buffer.Reset();
        var resources = new PdfResourceScope();
        PdfContentWriter content = new(buffer, _contentSettings with { OpacityStates = new OpacityStateBinding(_states!, resources) });
        if (!_prePassDone)
        {
            _forms!.CountPage(page, ct);
        }

        _islands!.PageIndex = pageIndex;
        _patternLimits!.PageIndex = pageIndex;
        _paints!.Gradients.Extension.PageIndex = pageIndex;
        _text!.BeginPage(page);
        if (_islands.Images is { } images)
        {
            images.UserUnit = userUnit;
            images.PageIndex = pageIndex;
        }

        MarkedContentWriter? tags = BeginStructure(content, pageIndex, page.PageSize.Height);
        PdfPageEmitter emitter = new(content, resources, _forms, _patterns, _layers)
        {
            Tags = tags,
            IsBackgroundOpaque = PdfAPart == 1,
            Placement = new StreamPlacement(new PdfMatrix(userUnit, 0, 0, userUnit, 0, 0), IsShared: false) { UserUnit = (float)userUnit },
        };
        if (NextPageIsArtifact)
        {
            tags?.BeginArtifact(ArtifactKind.Layout);
        }

        emitter.EmitPage(page, ct);
        if (NextPageIsArtifact)
        {
            tags?.EndArtifact();
        }

        _contentDigest?.Append(buffer.WrittenSpan);

        PdfStreamFilter filter = _settings.CompressContentStreams ? PdfStreamFilter.Flate : PdfStreamFilter.None;
        _ = _streams!.Write(contentsNumber, buffer.WrittenSpan, filter);

        // FR-PDF-098: the page group of a page that uses transparency, in its own content or through a group, Form XObject or pattern it draws.
        int[] annotations = [.. NextPageAnnotations.Span, .. WriteLinks(tags), .. WriteMarkups(tags, pageIndex), .. WriteSignatureFields(pageIndex)];
        bool pageGroup = PdfAPart != 1 && _transparency!.Uses(emitter.Resources);
        _ = _pages.AddPage(new PdfPageEntry(page.PageSize.Width, page.PageSize.Height, contentsNumber, emitter.Resources, annotations, StructParents: tags?.Key, TabOrderFollowsStructure: tags is not null && annotations.Length > 0, TransitionObject: NextPageTransition is { } transition ? PageTransitionWriter.Write(_objects, transition) : 0, AdvanceAfterSeconds: NextPageAdvanceAfter, TransparencyGroup: pageGroup, UserUnit: userUnit, AssociatedFiles: _files!.GetPageFiles(pageIndex)));
        NextPageAnnotations = default;
        NextPageLinks = [];
        NextPageMarkups = [];
        NextPageTransition = null;
        NextPageAdvanceAfter = null;
        NextPageIsArtifact = false;

        ReportClampedValues(pageIndex, content.ClampedValueCount + _forms!.TakeClampedValueCount() + _patterns!.TakeClampedValueCount() + _layers!.TakeClampedValueCount() + _softMasks!.TakeClampedValueCount() + _paints!.TakeClampedValueCount());
        _state = State.Open;
    }

    /// <summary>Writes the page tree, the catalog, the last object stream, the file identifier and the cross-reference section, and flushes the output.</summary>
    /// <exception cref="InvalidOperationException">No document is open, or no page was rendered (a PDF needs at least one page).</exception>
    public void EndDocument()
    {
        RequireOpen();
        if (_pages!.PageCount == 0)
        {
            throw new InvalidOperationException("A PDF document needs at least one page; render a page before EndDocument.");
        }

        _state = State.Abandoned;
        PdfObjectWriter objects = _objects!;
        ObjectStreamPacker packer = _packer!;
        CountingOutput output = _output!;

        // FR-PDF-040: the page tree right after the last page, the catalog last; the stories in between add their phases.
        DeferredObjectQueue deferred = new();
        deferred.Add(PdfDeferredPhase.PageTree, _pages.Finish);
        if (_islands!.Images is { } pictures)
        {
            // FR-PDF-141: the images are encoded now that the largest size of each is known.
            deferred.Add(PdfDeferredPhase.Images, () => pictures.Registry.WriteAll(FinishToken));
        }

        _fonts!.Schedule(deferred);
        _text!.Schedule(deferred);
        int structureNumber = 0;
        if (_structure is { } structure)
        {
            deferred.Add(
                PdfDeferredPhase.StructureTree,
                () =>
                {
                    if (Mode.HasElementFiles && _settings.MathMLForFormulas)
                    {
                        MathMlAssociatedFiles.Attach(structure.Arrange(), _files!, _settings.Xmp?.Identification, _settings.Diagnostics);
                    }

                    structureNumber = structure.Write(objects, packer);
                });
        }

        int infoNumber = 0;
        PdfInformation? information = Shorten(WithCustomEntries(_settings.Information, out CustomPropertyOutput custom));
        int xmpNumber = 0;
        XmpMetadata? xmp = _settings.Xmp;
        if (xmp is not null || _settings.Extension is not null)
        {
            // T27.14.02: the XMP stream is written before the information dictionary, which then takes the values that agree with it (FR-PDF-274).
            deferred.Add(
                PdfDeferredPhase.Metadata,
                () =>
                {
                    // T27.14.05: the extension runs once, before the packet is built, and its XMP properties go into the packet (FR-PDF-286).
                    IReadOnlyList<XmpProperty> additions = RunExtension(xmp);
                    if (xmp is null)
                    {
                        return;
                    }

                    // FR-PDF-297: every embedded file is known now.
                    XmpIdentification? identification = PdfA4Profile.Settle(xmp.Identification, _files!.Count, _settings.Diagnostics);
                    IsSettledAsPdfA4 = identification != xmp.Identification;
                    xmp = xmp with { Identification = identification };
                    XmpPacket packet = XmpWriter.Build(information, ComposeXmp(xmp, custom, additions), _pages.PageCount, _settings.Diagnostics);
                    information = packet.Information;
                    xmpNumber = objects.AllocateObjectNumber();
                    _ = XmpWriter.WriteStream(objects, _streams!, xmpNumber, packet.Content.Span, _security?.MetadataUsesIdentityFilter ?? false);
                });
        }

        if (information is not null && (Mode.HasInformation || _settings.InformationKeys is not null))
        {
            // T27.14.01: the information dictionary is numbered when it is written, after the objects that precede it (FR-PDF-040).
            PdfInformationKeys keys = ResolveInformationKeys();
            deferred.Add(
                PdfDeferredPhase.Information,
                () =>
                {
                    if (information is null || InfoDictionaryWriter.Restrict(information, keys) is not { IsEmpty: false } resolved)
                    {
                        return;
                    }

                    infoNumber = objects.AllocateObjectNumber();
                    InfoDictionaryWriter.Write(objects, infoNumber, resolved, DateForm, packer, keys);
                });
        }

        int[] intents = [];
        int embedded = 0;
        deferred.Add(
            PdfDeferredPhase.OutputIntent,
            () =>
            {
                // The files of the extension are known since the metadata was written.
                embedded = _files!.Write(_streams!, packer);
                if (PdfAPart > 0)
                {
                    intents = [OutputIntentWriter.Write(objects, _streams!, packer)];
                }
            });
        var catalog = new PdfCatalogEntries { Language = _language, AdobeExtensionLevel = _encryptionVersion.AdobeExtensionLevel, DisplayDocTitle = _settings.DisplayDocTitle, PageMode = _settings.PageMode };
        catalog = CatalogAdditions?.Invoke(catalog) ?? catalog;
        deferred.Add(
            PdfDeferredPhase.Catalog,
            () =>
            {
                int form = 0;
                if (SignatureFields is { } fields)
                {
                    SignaturePlaces = fields.WriteDictionary();
                    form = fields.WriteForm(packer);
                }

                catalog = catalog with { OutputIntents = intents, EmbeddedFiles = embedded, AssociatedFiles = _files!.GetFiles(), Metadata = xmpNumber, StructTreeRoot = structureNumber, Marked = structureNumber != 0, AcroForm = form };
                CatalogWriter.Write(objects, catalog, packer);
            });
        _fonts.CancellationToken = FinishToken;
        deferred.WriteAll(FinishToken);
        _checker?.Finish(objects.ObjectCount);
        ReportClampedValues(null, _clampedTexts + objects.Values.ClampedStringCount + packer.ClampedStringCount);

        // FR-PDF-028 and FR-PDF-029: the last object stream belongs to the bytes that the identifier covers.
        byte[] fileId = new byte[PdfFileStructure.FileIdentifierLength];
        long crossReference;
        if (packer.Enabled)
        {
            packer.Flush();
            FillFileIdentifier(fileId);
            crossReference = CrossReferenceStream.Write(objects, _streams!, packer, fileId, infoNumber, _encryptObjectNumber);
        }
        else
        {
            FillFileIdentifier(fileId);
            crossReference = PdfFileStructure.WriteTrailer(objects, fileId, infoNumber, _encryptObjectNumber);
        }

        output.Flush();
        _fileId = fileId;
        Revision = new PdfRevision
        {
            ObjectCount = objects.ObjectCount,
            CrossReferenceOffset = crossReference,
            FileId = fileId,
            InfoObject = infoNumber,
            EncryptObject = _encryptObjectNumber,
            Encryption = _security,
            HasCrossReferenceStream = packer.Enabled,
            Catalog = catalog,
            CompressionLevel = _settings.CompressionLevel,
        };
        _state = State.Finished;
    }

    /// <summary>Returns the pooled buffers; the output stream stays open. Disposing twice is allowed.</summary>
    public void Dispose()
    {
        _content?.Dispose();
        _content = null;
        _packer?.Dispose();
        _streams?.Dispose();
        _output?.Dispose();
        _hashing?.Dispose();
        _extensionDigest?.Dispose();
        _contentDigest?.Dispose();
        _identifier?.Dispose();
        _security?.Dispose();
        if (_state == State.Open)
        {
            _state = State.Abandoned;
        }
    }

    // FR-PDF-029 and FR-PDF-375: the identifier of an encrypted file is fixed before the first object, otherwise it is the MD5 of the bytes written so far.
    private void FillFileIdentifier(Span<byte> destination)
    {
        if (_security is not null)
        {
            _security.FileId.CopyTo(destination);
        }
        else
        {
            _identifier!.GetIdentifier(_output!, destination);
        }
    }

    // S27.18: checks the encryption against the version and the profile and builds the security handler, before a byte is written.
    private void PrepareEncryption()
    {
        if (_settings.Encryption is not { } encryption)
        {
            return;
        }

        DiagnosticsReporter? reporter = _settings.Diagnostics;
        PdfSecurityHandler.RequireCompatible(_encryptionVersion, reporter);
        if (_settings.Xmp?.Identification is { PdfAPart: > 0 })
        {
            PdfExportException.Throw(reporter, DiagnosticDescriptors.OptionConflictsWithResolvedProfile, "PDF/A profiles do not allow encryption.");
        }

        PdfSecurityHandler.ReportVersionRaised(_encryptionVersion, reporter);
        bool accessibility = encryption.AccessibilityProfile || _settings.Xmp?.Identification is { PdfUaPart: > 0 };
        _security = PdfSecurityHandler.Create(encryption with { AccessibilityProfile = accessibility }, _settings.Xmp?.DocumentId, reporter);
    }

    // Spec 27 section 6.2 step 3: the encryption dictionary is the first object after the header, and every string and stream after it is encrypted.
    private void WriteEncryptionDictionary()
    {
        if (_security is null)
        {
            return;
        }

        _encryptObjectNumber = _objects!.AllocateObjectNumber();
        PdfValueWriter values = _packer!.BeginObject(_encryptObjectNumber, ObjectStreamExclusion.EncryptionDictionary);
        _security.WriteEncryptionDictionary(values);
        _packer.EndObject();
        _objects.EncryptionHook = _security;
    }

    // S27.09 to S27.11: the fonts, their writers and the text that every content stream of the document shows.
    private void CreateText(PdfStreamFilter filter)
    {
        PdfDocumentWriterSettings settings = _settings;
        XmpIdentification? identification = settings.Xmp?.Identification;
        int part = PdfAPart;
        bool isAccessible = identification is { PdfUaPart: > 0 } or { Declarations.Count: > 0 };
        PdfTextSettings text = settings.Text with
        {
            PdfAPart = part,
            ActualTextForRtl = settings.Text.ActualTextForRtl || settings.Tagged,
            RequiresText = isAccessible || identification?.PdfAConformance is "A" or "U" || part == 4,
            RequiresEmbedding = isAccessible || part > 0,
            OutlinesNotdef = part >= 2 || identification is { PdfUaPart: > 0 },
            Diagnostics = settings.Diagnostics,
        };
        var trueType = new TrueTypeEmbedder(settings.Diagnostics, filter, settings.CompressionLevel) { PdfAPart = part };
        var cff = new CffEmbedder(
            new CffEmbedderSettings
            {
                MajorVersion = settings.MajorVersion,
                MinorVersion = settings.MinorVersion,
                PdfAPart = part,
                Compress = filter == PdfStreamFilter.Flate,
                CompressionLevel = settings.CompressionLevel,
            },
            settings.Diagnostics);
        var embedders = new PdfFontBodyRouter(trueType, cff);
        _fonts = new PdfFontRegistry(_objects!) { BodyWriter = embedders, MaxWidthElements = part == 1 ? WidthArrayBuilder.MaxPdfA1ArrayElements : null };
        _text = new PdfTextWriter(_objects!, _fonts, embedders, text);
        _text.Rasterizer = new RestrictedRunRasterizer(_islands!, _text, text.IslandDpi);
        trueType.ToUnicodeSource = _text.Unicode.Build;
        cff.ToUnicodeSource = _text.Unicode.Build;
        _layers!.Text = _text;
        _islands!.TextWriter = _text.TryWriteIslandText;
    }

    // Every page has a key in the parent tree, whether or not it has tags.
    private MarkedContentWriter? BeginStructure(PdfContentWriter content, int pageIndex, double pageHeight)
    {
        if (_structure is not { } structure)
        {
            return null;
        }

        int key = structure.BeginPage(_pages!.GetPageObjectNumber(pageIndex), pageIndex, pageHeight);
        XmpIdentification? identification = _settings.Xmp?.Identification;
        bool reports = identification is { PdfUaPart: > 0 } or { Declarations.Count: > 0 };
        return new MarkedContentWriter(content, structure, key, untagged: reports ? _settings.Diagnostics : null)
        {
            Links = NextPageLinks.Count == 0 ? null : new AnnotationStructureWriter(structure, _objects!, NextPageLinks, pageHeight),
        };
    }

    // The state of the writer is not open while a page is written, so the annotations go to the packer.
    private int[] WriteLinks(MarkedContentWriter? tags)
    {
        if (tags is not null)
        {
            return tags.Links?.Finish(_packer!, HasQuadPoints) ?? [];
        }

        int[] numbers = new int[NextPageLinks.Count];
        for (int i = 0; i < numbers.Length; i++)
        {
            PdfPageLink link = NextPageLinks[i];
            numbers[i] = _objects!.AllocateObjectNumber();
            LinkAnnotationWriter.Write(_packer!.BeginObject(numbers[i]), link.Quad, link.Action, HasQuadPoints);
            _packer.EndObject();
        }

        return numbers;
    }

    // The annotations of comments and paperclips, each with its appearance and, in a tagged file, in an Annot element of the page.
    private int[] WriteMarkups(MarkedContentWriter? tags, int pageIndex)
    {
        if (NextPageMarkups.Count == 0)
        {
            return [];
        }

        PdfStructureElement? section = tags is null ? null : _structure!.PageElement;
        if (section is not null)
        {
            _structure!.Reopen(section);
        }

        int[] numbers = new int[NextPageMarkups.Count];
        for (int i = 0; i < numbers.Length; i++)
        {
            PdfPageAnnotation annotation = NextPageMarkups[i];
            numbers[i] = _objects!.AllocateObjectNumber();
            int appearance = _objects.AllocateObjectNumber();
            _ = _streams!.Write(appearance, annotation.Appearance.Span, _settings.CompressContentStreams ? PdfStreamFilter.Flate : PdfStreamFilter.None, annotation, WriteAppearanceEntries);
            int key = 0;
            if (tags is not null)
            {
                _structure!.Open(new StructureTag(StructureRole.Annot, alternateText: annotation.Contents));
                key = _structure.AddAnnotation(numbers[i]);
                _structure.Close();
            }

            PdfValueWriter values = _packer!.BeginObject(numbers[i]);
            values.BeginDictionary();
            values.WriteName("Type"u8);
            values.WriteName("Annot"u8);
            values.WriteName("Rect"u8);
            values.BeginArray();
            values.WriteReal(annotation.X);
            values.WriteReal(annotation.Y);
            values.WriteReal(annotation.X + annotation.Width);
            values.WriteReal(annotation.Y + annotation.Height);
            values.EndArray();
            values.WriteName("F"u8);
            values.WriteInteger(4);
            values.WriteName("Contents"u8);
            values.WriteTextString(annotation.Contents);
            values.WriteName("AP"u8);
            values.BeginDictionary();
            values.WriteName("N"u8);
            values.WriteReference(appearance);
            values.EndDictionary();
            annotation.WriteEntries(values);
            if (tags is not null)
            {
                values.WriteName("StructParent"u8);
                values.WriteInteger(key);
            }

            values.EndDictionary();
            _packer.EndObject();
        }

        if (section is not null)
        {
            _structure!.Close();
        }

        return numbers;
    }

    // FR-PDF-461: the widgets of the signature are on the first page.
    private int[] WriteSignatureFields(int pageIndex)
    {
        if (pageIndex != 0 || SignatureFields is not { } fields)
        {
            return [];
        }

        int appearance = 0;
        if (PdfAPart == 1)
        {
            // ISO 19005-1 section 6.9: every field has an appearance, even one that shows nothing. The later parts leave out annotations without an area.
            appearance = _objects!.AllocateObjectNumber();
            _ = _streams!.Write(appearance, default, PdfStreamFilter.None, new PdfPageAnnotation(0, 0, 0, 0, "", default, static _ => { }), WriteAppearanceEntries);
        }

        PdfStructureBuilder? structure = Mode.IsPdf20 ? null : _structure;
        PdfStructureElement? section = structure?.PageElement;
        if (section is not null)
        {
            structure!.Reopen(section);
        }

        int[] numbers = fields.WriteFields(_packer!, _pages!.GetPageObjectNumber(0), structure, appearance);
        if (section is not null)
        {
            structure!.Close();
        }

        return numbers;
    }

    private static void WriteAppearanceEntries(PdfValueWriter values, PdfPageAnnotation annotation)
    {
        values.WriteName("Type"u8);
        values.WriteName("XObject"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Form"u8);
        values.WriteName("BBox"u8);
        values.BeginArray();
        values.WriteInteger(0);
        values.WriteInteger(0);
        values.WriteReal(annotation.Width);
        values.WriteReal(annotation.Height);
        values.EndArray();
        values.WriteName("Resources"u8);
        values.BeginDictionary();
        values.EndDictionary();
    }

    private void RequireOpen()
    {
        if (_state != State.Open)
        {
            throw new InvalidOperationException(_state switch
            {
                State.NotStarted => "No document is open; call BeginDocument first.",
                State.Finished => "The document is finished.",
                _ => "The document was abandoned after a failed or canceled call.",
            });
        }
    }

    private static readonly CustomPropertyOutput s_noCustomProperties = new([], [], []);

    private PdfInformationKeys ResolveInformationKeys()
    {
        return _settings.InformationKeys ?? Mode.InformationKeys;
    }

    // FR-PDF-043: the longest text string of the profile. The information dictionary is cut before the XMP packet is built from it, so that
    // both agree (FR-PDF-274).
    private int MaxTextStringBytes => PdfAPart is 2 or 3 ? PdfAConstraintChecker.GetMaxStringBytes(PdfAPart)
        : LimitsSaveDepth ? PdfAConstraintChecker.GetMaxStringBytes(1) : int.MaxValue;

    private PdfInformation? Shorten(PdfInformation? information)
    {
        return information is null ? null : information with
        {
            Title = Shorten(information.Title),
            Author = Shorten(information.Author),
            Subject = Shorten(information.Subject),
            Keywords = Shorten(information.Keywords),
            Creator = Shorten(information.Creator),
            Producer = Shorten(information.Producer),
        };
    }

    private string? Shorten(string? text)
    {
        int kept = PdfValueWriter.CountWithin(text, MaxTextStringBytes);
        if (text is null || kept == text.Length)
        {
            return text;
        }

        _clampedTexts++;
        return text[..kept];
    }

    // T27.14.03: the custom document properties become additional keys of the information dictionary (PDF 1.x only).
    private PdfInformation? WithCustomEntries(PdfInformation? information, out CustomPropertyOutput custom)
    {
        if (_settings.CustomProperties.Count == 0)
        {
            custom = s_noCustomProperties;
            return information;
        }

        int part = _settings.Xmp?.Identification?.PdfAPart ?? 0;
        custom = CustomPropertyWriter.Build(_settings.CustomProperties, ResolveInformationKeys() == PdfInformationKeys.All, part is >= 1 and <= 3);
        return custom.InformationEntries.Count == 0 ? information : (information ?? new PdfInformation()) with { CustomEntries = custom.InformationEntries };
    }

    // T27.14.05: calls the export extension once, with the digest of the bytes written so far, and keeps what it added.
    private IReadOnlyList<XmpProperty> RunExtension(XmpMetadata? xmp)
    {
        IPdfExportExtension? extension = _settings.Extension;
        if (extension is null)
        {
            return [];
        }

        _output!.Flush();
        Span<byte> digest = stackalloc byte[RunningSha256Stream.DigestLength];
        _extensionDigest!.GetDigest(digest);
        PdfExtensionContext context = new(PdfExtensionPolicy.For(xmp?.Identification, xmp is not null), digest, _settings.Diagnostics);
        try
        {
            extension.OnFinishDocument(context);
        }
        finally
        {
            context.Close();
        }

        foreach (PdfAssociatedFileRequest file in context.AssociatedFiles)
        {
            _ = _files!.Add(new AssociatedFilePayload(file.FileName, file.MediaType, file.Data, file.Relationship, file.Description) { ReservedRelationship = file.ReservedRelationship });
        }

        _extensionFiles.AddRange(context.AssociatedFiles);
        return context.XmpProperties;
    }

    // Adds what the writer knows to the XMP of the caller: custom properties and extension properties with their extension schemas
    // (PDF/A-1, 2 and 3), the document language, and the derived identifiers (T27.14.03 to T27.14.05).
    private XmpMetadata ComposeXmp(XmpMetadata xmp, CustomPropertyOutput custom, IReadOnlyList<XmpProperty> additions)
    {
        XmpMetadata result = xmp;
        if (custom.XmpProperties.Count > 0 || additions.Count > 0)
        {
            int part = xmp.Identification?.PdfAPart ?? 0;
            List<XmpProperty> properties = [.. xmp.ExtraProperties, .. custom.XmpProperties, .. additions];
            List<XmpExtensionSchema> schemas = [.. xmp.ExtensionSchemas, .. custom.ExtensionSchemas];
            if (part is >= 1 and <= 3)
            {
                schemas.AddRange(CustomPropertyWriter.DeclareTextSchemas(additions));
            }

            result = result with { ExtraProperties = properties, ExtensionSchemas = schemas };
        }

        if (xmp.Identification is { PdfAPart: >= 1 and <= 3, PdfUaPart: > 0 })
        {
            result = result with { ExtensionSchemas = [.. result.ExtensionSchemas, PdfUaProfile.IdentificationSchema] };
        }

        if (string.IsNullOrEmpty(result.Language) && _language is not null)
        {
            result = result with { Language = _language };
        }

        if (_settings.DeriveXmpIdentifiers)
        {
            Guid? documentId = result.DocumentId;
            if (documentId is null)
            {
                Span<byte> contentDigest = stackalloc byte[XmpIdentifiers.ContentDigestLength];
                _contentDigest?.GetDigest(contentDigest);
                documentId = XmpIdentifiers.ResolveDocumentId(null, _settings.DocumentIdentifier, contentDigest);
            }

            Guid? instanceId = result.InstanceId;
            if (instanceId is null)
            {
                // The identifier of the bytes before the packet: the trailer identifier covers the packet itself and so cannot be known yet.
                Span<byte> fileId = stackalloc byte[XmpIdentifiers.FileIdentifierLength];
                FillFileIdentifier(fileId);
                instanceId = XmpIdentifiers.InstanceId(fileId);
            }

            result = result with { DocumentId = documentId, InstanceId = instanceId };
        }

        return result;
    }

    // The managed rasterizer as the default island renderer, created when the first island is drawn, so documents without islands do not pay for it.
    private sealed class LazyIslandRenderer(IImageMaterializer? images) : IRasterIslandRenderer
    {
        private ManagedRasterBackend? _renderer;

        public RasterIsland Render(IslandRequest request, CancellationToken ct)
        {
            return (_renderer ??= new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = images })).Render(request, ct);
        }
    }

    // FR-PDF-043: values beyond the implementation limits of the profile were clamped on this page.
    private void ReportClampedValues(int? pageIndex, int count)
    {
        DiagnosticsReporter? reporter = _settings.Diagnostics;
        if (count == 0 || reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ValueClampedToImplementationLimit;
        if (reporter.IsEnabled(descriptor))
        {
            string page = pageIndex?.ToString(CultureInfo.InvariantCulture) ?? "";
            KeyValuePair<string, string>[] arguments =
            [
                new KeyValuePair<string, string>("page", page),
                new KeyValuePair<string, string>("count", count.ToString(CultureInfo.InvariantCulture)),
            ];
            reporter.Report(descriptor, new DiagnosticLocation(PageIndex: pageIndex), pageIndex is null ? arguments.AsSpan(1) : arguments, "PS2706|" + page);
        }

        reporter.ThrowIfAborted();
    }
}
