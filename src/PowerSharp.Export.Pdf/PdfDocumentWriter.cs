// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Primitives.Diagnostics;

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
/// <see cref="NotSupportedException"/>. <see cref="Capabilities"/> declares <see cref="BackendCapabilities.Links"/> and
/// <see cref="BackendCapabilities.StructureTags"/>, so that links, tags and artifacts reach the emitter, which ignores them until their
/// stories land, and <see cref="BackendCapabilities.PatternPaint"/>, so that pattern paints become tiling patterns (T27.07.02); every other construct is rewritten by the shared planner (glyph runs become outlines, effects become raster islands).
/// A value clamped to the implementation limits of the profile is reported as <c>PS2706</c> once per page.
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
    /// <summary>The constructs the writer declares to the planner today; the profile-dependent set comes with T27.05.05.</summary>
    public const BackendCapabilities SupportedCapabilities = BackendCapabilities.Links | BackendCapabilities.StructureTags | BackendCapabilities.PatternPaint;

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
    private bool _prePassDone;
    private PooledBufferWriter? _content;
    private byte[]? _fileId;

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

        _destination = output;
        _settings = settings;
        UsesObjectStreams = ObjectStreamPacker.Decide(settings.MajorVersion, settings.MinorVersion, settings.ObjectStreams, pdfA1: false) == ObjectStreamDecision.Enabled;

        // FR-PDF-043 and FR-PDF-066: PDF 1.4 keeps reals within ±32,767 and the q nesting within 28.
        bool pdf14 = settings.MajorVersion == 1 && settings.MinorVersion == 4;
        _contentSettings = new PdfContentWriterSettings
        {
            OneOperatorPerLine = !settings.CompressContentStreams,
            MaxSaveDepth = pdf14 ? PdfContentWriterSettings.Pdf14MaxSaveDepth : int.MaxValue,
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

    /// <inheritdoc/>
    public BackendCapabilities Capabilities => SupportedCapabilities;

    /// <summary>Gets a value that tells whether the file uses object streams and a cross-reference stream.</summary>
    public bool UsesObjectStreams { get; }

    /// <summary>Gets the number of pages written so far.</summary>
    public int PageCount => _pages?.PageCount ?? 0;

    /// <summary>Gets the number of bytes written so far, buffered ones included.</summary>
    public long BytesWritten => _output?.Position ?? 0;

    /// <summary>Gets the number of sub-lists written as Form XObjects so far (T27.07.01).</summary>
    public int FormXObjectCount => _forms?.FormCount ?? 0;

    /// <summary>Gets the number of tiling patterns written so far (T27.07.02).</summary>
    public int TilingPatternCount => _patterns?.PatternCount ?? 0;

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

        _state = State.Abandoned;
        _identifier = new FileIdentifier();
        _hashing = _identifier.CreateStream(_destination);
        _output = new CountingOutput(_hashing);
        _objects = new PdfObjectWriter(_output);
        _streams = new PdfStreamWriter(_objects, _settings.CompressionLevel);
        _packer = new ObjectStreamPacker(_objects, _streams, _settings.MaxObjectsPerObjectStream, UsesObjectStreams);
        _pages = new PageTreeBuilder(_objects, _packer);
        _forms = new FormXObjectRegistry(_objects, _streams, _contentSettings, _settings.CompressContentStreams ? PdfStreamFilter.Flate : PdfStreamFilter.None);
        _patterns = new TilingPatternWriter(_objects, _streams, _contentSettings, _settings.CompressContentStreams ? PdfStreamFilter.Flate : PdfStreamFilter.None, _forms);
        _forms.Patterns = _patterns;
        PdfFileStructure.WriteHeader(_output, _settings.MajorVersion, _settings.MinorVersion);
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
        PdfContentWriter content = new(buffer, _contentSettings);
        if (!_prePassDone)
        {
            _forms!.CountPage(page, ct);
        }

        PdfPageEmitter emitter = new(content, new PdfResourceScope(), _forms, _patterns);
        emitter.EmitPage(page, ct);

        PdfStreamFilter filter = _settings.CompressContentStreams ? PdfStreamFilter.Flate : PdfStreamFilter.None;
        _ = _streams!.Write(contentsNumber, buffer.WrittenSpan, filter);
        _ = _pages.AddPage(new PdfPageEntry(page.PageSize.Width, page.PageSize.Height, contentsNumber, emitter.Resources));

        ReportClampedValues(pageIndex, content.ClampedValueCount + _forms!.TakeClampedValueCount() + _patterns!.TakeClampedValueCount());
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
        int infoNumber = 0;
        PdfInformation? information = _settings.Information;
        int xmpNumber = 0;
        if (_settings.Xmp is { } xmp)
        {
            // T27.14.02: the XMP stream is written before the information dictionary, which then takes the values that agree with it (FR-PDF-274).
            deferred.Add(
                PdfDeferredPhase.Metadata,
                () =>
                {
                    XmpPacket packet = XmpWriter.Build(information, xmp, _pages.PageCount, _settings.Diagnostics);
                    information = packet.Information;
                    xmpNumber = objects.AllocateObjectNumber();
                    _ = XmpWriter.WriteStream(objects, _streams!, xmpNumber, packet.Content.Span);
                });
        }

        if (information is not null)
        {
            // T27.14.01: the information dictionary is numbered when it is written, after the objects that precede it (FR-PDF-040).
            PdfDateForm dateForm = _settings.MajorVersion >= 2 ? PdfDateForm.Pdf2 : PdfDateForm.Pdf1;
            deferred.Add(
                PdfDeferredPhase.Information,
                () =>
                {
                    if (information is not { IsEmpty: false } resolved)
                    {
                        return;
                    }

                    infoNumber = objects.AllocateObjectNumber();
                    InfoDictionaryWriter.Write(objects, infoNumber, resolved, dateForm, packer);
                });
        }

        deferred.Add(PdfDeferredPhase.Catalog, () => CatalogWriter.Write(objects, new PdfCatalogEntries { Metadata = xmpNumber }, packer));
        deferred.WriteAll();

        // FR-PDF-028 and FR-PDF-029: the last object stream belongs to the bytes that the identifier covers.
        byte[] fileId = new byte[PdfFileStructure.FileIdentifierLength];
        if (packer.Enabled)
        {
            packer.Flush();
            _identifier!.GetIdentifier(output, fileId);
            _ = CrossReferenceStream.Write(objects, _streams!, packer, fileId, infoNumber);
        }
        else
        {
            _identifier!.GetIdentifier(output, fileId);
            _ = PdfFileStructure.WriteTrailer(objects, fileId, infoNumber);
        }

        output.Flush();
        _fileId = fileId;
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
        _identifier?.Dispose();
        if (_state == State.Open)
        {
            _state = State.Abandoned;
        }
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

    // FR-PDF-043: values beyond the implementation limits of the profile were clamped on this page.
    private void ReportClampedValues(int pageIndex, int count)
    {
        DiagnosticsReporter? reporter = _settings.Diagnostics;
        if (count == 0 || reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ValueClampedToImplementationLimit;
        if (reporter.IsEnabled(descriptor))
        {
            string page = pageIndex.ToString(CultureInfo.InvariantCulture);
            ReadOnlySpan<KeyValuePair<string, string>> arguments =
            [
                new KeyValuePair<string, string>("page", page),
                new KeyValuePair<string, string>("count", count.ToString(CultureInfo.InvariantCulture)),
            ];
            reporter.Report(descriptor, new DiagnosticLocation(PageIndex: pageIndex), arguments, "PS2706|" + page);
        }

        reporter.ThrowIfAborted();
    }
}
