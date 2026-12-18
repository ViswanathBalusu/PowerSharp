// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx;

/// <summary>What a <see cref="ScannedText"/> item is: a piece of text, a field or a line break (spec 21 section 6.12).</summary>
internal enum ScannedTextKind
{
    /// <summary>The text of an <c>a:r</c> run, or a piece of it: a run is cut at the line-break characters of its <c>a:t</c> (SR-TXT-125).</summary>
    Run = 0,

    /// <summary>An <c>a:fld</c> field: <see cref="ScannedText.Text"/> is the cached text of the field and <see cref="ScannedText.FieldType"/> its <c>type</c>.</summary>
    Field,

    /// <summary>A line break: an <c>a:br</c>, or a CR, LF, CRLF, U+2028 or U+2029 inside an <c>a:t</c> (SR-TXT-125). <see cref="ScannedText.Text"/> is a line feed.</summary>
    LineBreak,
}

/// <summary>
/// One item of the text that <see cref="PptxTextScanner"/> enumerates: a run, a field or a line break, with the context that tells where it is
/// (spec 21 section 6.12, FR-PPTX-262).
/// </summary>
/// <param name="Kind">What the item is.</param>
/// <param name="Text">The text of the item: exactly as the XML holds it for a run (no trimming, whatever <c>xml:space</c> says; SR-TXT-124), the cached text of a field, or a line feed for a line break.</param>
/// <param name="PartKind"><see cref="Pptx.PartKind.Slide"/>, <see cref="Pptx.PartKind.NotesSlide"/>, <see cref="Pptx.PartKind.SlideLayout"/>, <see cref="Pptx.PartKind.SlideMaster"/>, <see cref="Pptx.PartKind.LegacyComments"/> or <see cref="Pptx.PartKind.ModernComments"/>: the kind of the part that holds the item.</param>
/// <param name="PartName">The name of the part that holds the item.</param>
/// <param name="SlideIndex">The zero-based position of the slide in <c>p:sldIdLst</c>; for a notes slide or a comments part the position of the slide it belongs to; -1 for a layout or a master.</param>
/// <param name="SlideId">The <c>id</c> of the slide's <c>p:sldId</c>, or <see langword="null"/> when it has none or it is not a number (always <see langword="null"/> for a layout or a master).</param>
/// <param name="ShapeId">The <c>id</c> of the <c>p:cNvPr</c> of the shape that holds the text (the graphic frame for the cell of a table), or <see langword="null"/> when the shape has none; always <see langword="null"/> for a comment.</param>
/// <param name="TextBodyIndex">The zero-based position of the text body among the text bodies of the shape: 0 for a shape, the cell's position in document order for a table; 0 for a comment.</param>
/// <param name="ParagraphIndex">The zero-based position of the paragraph in its text body. A legacy comment has one paragraph per line of its <c>p:text</c>.</param>
/// <param name="Placeholder">The type of the shape's placeholder (<see cref="PlaceholderType.Object"/> when <c>p:ph</c> has no <c>type</c>), or <see langword="null"/> when the shape is not a placeholder.</param>
/// <param name="PlaceholderToken">The <c>type</c> token as written, or <see langword="null"/> when the shape is not a placeholder or <c>p:ph</c> has no <c>type</c>.</param>
/// <param name="FieldType">The <c>type</c> of the field for <see cref="ScannedTextKind.Field"/> when it has one; <see langword="null"/> otherwise.</param>
/// <param name="MasterIndex">The zero-based position of the slide master in <c>p:sldMasterIdLst</c> for a master and for each of its layouts; -1 otherwise.</param>
/// <param name="LayoutIndex">The zero-based position of the layout in the <c>p:sldLayoutIdLst</c> of its master; -1 otherwise.</param>
/// <param name="CommentIndex">The zero-based position of the comment in its comments part, replies not counted (a reply has the position of its comment); -1 for text that is not a comment.</param>
/// <param name="ReplyIndex">The zero-based position of the reply in the <c>p188:replyLst</c> of its comment; -1 for a comment and for text that is not a comment.</param>
/// <param name="AuthorId">The <c>authorId</c> of the comment or reply as written (a number for a legacy comment, a GUID for a modern one), or <see langword="null"/> when it has none or the text is not a comment.</param>
/// <param name="ShapeOrdinal">The zero-based position, in document order, of the shape that holds the text among the shapes of its part (every <c>p:sp</c>, <c>p:graphicFrame</c>, <c>p:grpSp</c>, <c>p:pic</c> and <c>p:cxnSp</c>, groups included, and every comment and reply of a comments part). Two items have the same ordinal exactly when one shape holds them, whatever their <see cref="ShapeId"/> says (it may be missing or repeated); -1 for an item that was not built by the scanner.</param>
/// <param name="InTable">Whether the shape that holds the text is a table: it contains an <c>a:tbl</c>, and the text is the text of a cell. A table of one cell is told from a shape this way, which <see cref="TextBodyIndex"/> cannot do.</param>
/// <param name="ParagraphCount">The number of paragraphs of the text body that holds the item, those without text included (the paragraphs that follow the last item of the body are not otherwise visible); 0 for an item that was not built by the scanner.</param>
internal readonly record struct ScannedText(
    ScannedTextKind Kind,
    string Text,
    PartKind PartKind,
    string PartName,
    int SlideIndex,
    uint? SlideId,
    uint? ShapeId,
    int TextBodyIndex,
    int ParagraphIndex,
    PlaceholderType? Placeholder,
    string? PlaceholderToken,
    string? FieldType,
    int MasterIndex = -1,
    int LayoutIndex = -1,
    int CommentIndex = -1,
    int ReplyIndex = -1,
    string? AuthorId = null,
    int ShapeOrdinal = -1,
    bool InTable = false,
    int ParagraphCount = 0);

/// <summary>What <see cref="PptxTextScanner.Scan"/> enumerates.</summary>
/// <param name="IncludeNotes">Whether the body of each slide's notes slide follows the text of the slide. The default is <see langword="true"/>.</param>
/// <param name="IncludeLayouts">Whether the text of the slide layouts follows the slides, each layout after the master that lists it. The default is <see langword="false"/>.</param>
/// <param name="IncludeMasters">Whether the text of the slide masters follows the slides. The default is <see langword="false"/>.</param>
/// <param name="IncludeComments">Whether the text of the legacy and then the modern comments of each slide follows its notes. The default is <see langword="false"/>.</param>
internal sealed record PptxTextScanOptions(bool IncludeNotes = true, bool IncludeLayouts = false, bool IncludeMasters = false, bool IncludeComments = false)
{
    /// <summary>Gets the default options.</summary>
    public static PptxTextScanOptions Default { get; } = new();
}

/// <summary>What the scanner reports about one slide of <c>p:sldIdLst</c>, whether or not the slide holds text (spec 21 section 6.12, FR-PPTX-262).</summary>
/// <param name="Index">The zero-based position of the slide in <c>p:sldIdLst</c>; the <see cref="ScannedText.SlideIndex"/> of its items.</param>
/// <param name="Number">The number of the slide: <see cref="PptxTextScan.FirstSlideNumber"/> plus <paramref name="Index"/>, held at <see cref="int.MaxValue"/> when the sum would overflow.</param>
/// <param name="SlideId">The <c>id</c> of the slide's <c>p:sldId</c>, or <see langword="null"/> when it has none or it is not a number.</param>
/// <param name="Hidden">Whether the slide is hidden: its <c>p:sld</c> has <c>show</c> set to false. A slide part that cannot be read is not hidden.</param>
internal readonly record struct ScannedSlide(int Index, int Number, uint? SlideId, bool Hidden);

/// <summary>
/// The text of a package that <see cref="PptxTextScanner.ScanStream"/> read: the items of <see cref="PptxTextScanner.Scan"/> and the facts of the
/// presentation that the text needs (spec 21 section 6.12, FR-PPTX-262; spec 34 FR-LOW-127).
/// </summary>
/// <param name="FirstSlideNumber"><c>firstSlideNum</c> of <c>p:presentation</c>, as read (1 when it is missing or not a number).</param>
/// <param name="Title">The <c>dc:title</c> of the core properties, or <see langword="null"/> when the package has none or it is empty or unreadable.</param>
/// <param name="Slides">One entry per slide of <c>p:sldIdLst</c>, in list order, whether or not the slide has items.</param>
/// <param name="Items">The items, slide by slide, in the order of <see cref="PptxTextScanner.Scan"/>.</param>
internal sealed record PptxTextScan(int FirstSlideNumber, string? Title, IReadOnlyList<ScannedSlide> Slides, IReadOnlyList<ScannedText> Items);

/// <summary>
/// Enumerates the text of the slides of a PPTX-family package, and of their notes, directly from the parts with the streaming reader and without
/// building the model, for the fast extraction of chapter 34 (spec 21 section 6.12, FR-PPTX-262, FR-LOW-127).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The presentation part is streamed as far as the end of <c>p:sldIdLst</c> only. Each <c>p:sldId</c> in list order names a slide through
/// its <c>r:id</c>; the slide part is then streamed and, when <see cref="PptxTextScanOptions.IncludeNotes"/> is set, the notes slide that the slide
/// relates to. The items of a part are delivered in document order after the part has been read to its end, so the scanner holds the items of one part
/// and never more.
/// </para>
/// <para>
/// <b>What is text.</b> The <c>a:t</c> of every <c>a:r</c> and <c>a:fld</c> of every <c>a:p</c> of a text body (<c>p:txBody</c> of a shape, <c>a:txBody</c>
/// of a table cell), the <c>a:br</c> between them, with the <c>p:cNvPr</c> id of the shape, the position of the paragraph and the placeholder type of
/// the shape. Group shapes are entered; the shape that holds the text is the nearest enclosing one. Alternate content is read as the markup-compatibility
/// reader presents it, so a block is read once, as one branch. Extension lists are skipped. Text that other parts hold (chart, SmartArt, math) is not text
/// of the slide. The body of a notes slide is the text of its <c>body</c> placeholder (FR-LOW-125); the slide image, header, date, footer and slide
/// number placeholders of a notes slide are not part of it.
/// </para>
/// <para>
/// <b>Structure.</b> Items carry what a consumer needs to rebuild the paragraphs of a shape without the model: the ordinal of the shape that holds
/// them (<see cref="ScannedText.ShapeOrdinal"/>, which tells two shapes apart even when their ids are missing or repeated), whether that shape is a
/// table (<see cref="ScannedText.InTable"/>) and the number of paragraphs of the text body, empty ones included (<see cref="ScannedText.ParagraphCount"/>).
/// </para>
/// <para>
/// <b>Layouts, masters and comments</b> are read on request (<see cref="PptxTextScanOptions"/>). After the last slide, the slide masters of
/// <c>p:sldMasterIdLst</c> follow in list order, each followed by its layouts in the order of its <c>p:sldLayoutIdLst</c>; every shape of a layout or
/// a master is text of it, whatever its placeholder type (the placeholder type is on the item, so a consumer filters). The notes master and the
/// handout master are not slide masters and are not scanned. The comments of a slide follow its notes: first the legacy comments part
/// (<c>p:cmLst</c>: the <c>p:text</c> of each <c>p:cm</c>, one paragraph per line, which includes the replies of threaded legacy comments, as they are
/// comments), then the modern comments part (<c>p188:cmLst</c>: the <c>p188:txBody</c> of each <c>p188:cm</c> and of each <c>p188:reply</c>, in document
/// order, so the replies precede the text of their comment, as the schema orders them). The author of a comment is reported by its id only; the
/// authors parts are not read.
/// </para>
/// <para>
/// <b>Line breaks.</b> An <c>a:t</c> is cut at CR, LF, CRLF, U+2028 and U+2029, as the model reader does (SR-TXT-125): the pieces are runs and the breaks
/// are <see cref="ScannedTextKind.LineBreak"/> items. Nothing is reported for it.
/// </para>
/// <para>
/// <b>Damaged input.</b> A relationship that cannot be followed is reported as the part graph reports it (PS2104, PS2105, PS2107). A part that is not
/// well-formed XML (or has characters that XML 1.0 forbids) is reported with PS2103 and yields no text, as the model reader keeps it as raw bytes; a
/// root element other than the expected one is reported with PS2108 and yields no text; a slide that the list names twice is read once with PS2109. A
/// <c>p:sldId</c> without an <c>r:id</c>, or one whose relationship does not exist or is not a slide relationship, is skipped without a diagnostic.
/// A part that exceeds a limit fails the scan with the exception of the limit, as everywhere else. Cancellation is looked at for every slide and every
/// 4,096 nodes.
/// </para>
/// <para>
/// A scanner belongs to one load and one thread. <see cref="Scan"/> may be called again, and its sequences may be enumerated one at a time.
/// </para>
/// </remarks>
internal sealed class PptxTextScanner
{
    // The namespace of the modern comments, [MS-PPTX] 2.1.5 (the "p188" of the known namespaces).
    private const string PowerPoint2018Main = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";

    // The first slide number of a presentation that declares none (p:presentation@firstSlideNum, ECMA-376 default).
    private const int DefaultFirstSlideNumber = 1;

    private static readonly SearchValues<char> s_lineBreakCharacters = SearchValues.Create("\r\n\u2028\u2029");

    private readonly OpcPackage _package;
    private readonly PptxReadContext _context;
    private readonly ScanNames _names;
    private int _firstSlideNumber = DefaultFirstSlideNumber;

    /// <summary>Initializes a scanner over a package.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The read context of the load, which opens the parts and holds the operation (limits, diagnostics, cancellation).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public PptxTextScanner(OpcPackage package, PptxReadContext context)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(context);
        _package = package;
        _context = context;
        _names = new ScanNames(context.Names);
    }

    /// <summary>Enumerates the text of the package in the order of the slide list.</summary>
    /// <param name="options">What to enumerate, or <see langword="null"/> for <see cref="PptxTextScanOptions.Default"/>.</param>
    /// <returns>The items, slide by slide; the sequence is evaluated lazily.</returns>
    /// <exception cref="OperationCanceledException">The operation was cancelled (raised while the sequence is enumerated).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A part exceeds a limit (raised while the sequence is enumerated).</exception>
    public IEnumerable<ScannedText> Scan(PptxTextScanOptions? options = null)
    {
        return ScanCore(options ?? PptxTextScanOptions.Default, null);
    }

    /// <summary>
    /// Scans the whole package and returns the items with the facts of the presentation that its text needs: the first slide number, one entry per
    /// slide with its number, id and hidden flag, and the title of the core properties (FR-PPTX-262, FR-LOW-127).
    /// </summary>
    /// <param name="options">What to enumerate, or <see langword="null"/> for <see cref="PptxTextScanOptions.Default"/>.</param>
    /// <returns>The items and the facts.</returns>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A part exceeds a limit.</exception>
    public PptxTextScan ScanAll(PptxTextScanOptions? options = null)
    {
        var items = new List<ScannedText>();
        var slides = new List<ScannedSlide>();
        foreach (ScannedText item in ScanCore(options ?? PptxTextScanOptions.Default, slides))
        {
            items.Add(item);
        }

        return new PptxTextScan(_firstSlideNumber, ReadTitle(), slides, items);
    }

    /// <summary>
    /// Opens a PPTX-family package from a stream and scans it in an operation of its own: the limits, diagnostics, clock and cancellation of the
    /// load options bound it, and the operation ends before the method returns (FR-PPTX-262, spec 34 FR-LOW-127).
    /// </summary>
    /// <param name="stream">
    /// The document, readable. A seekable stream that is at its start is read in place and is left at its start; any other stream (not seekable, or
    /// not at its start) is copied from its position to memory first, within <c>MaxInputBytes</c>. It is never disposed.
    /// </param>
    /// <param name="options">The load options (limits, diagnostics, clock, format), or <see langword="null"/> for the defaults. The password is not used: an encrypted package is not read here.</param>
    /// <param name="scanOptions">What to enumerate, or <see langword="null"/> for <see cref="PptxTextScanOptions.Default"/>.</param>
    /// <param name="cancellationToken">A token that cancels the scan.</param>
    /// <returns>
    /// The scan, or <see langword="null"/> when the content is not a PPTX-family package that the scanner reads without a password: not an OOXML
    /// presentation, a flat OPC document, an encrypted package, or a <see cref="LoadOptions.Format"/> of another family. The stream has not been read
    /// past what detection needs then, and nothing is reported about it.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be read, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The input, a part or the package exceeds a limit (PS0511).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The package is damaged beyond what the repair of the package layer recovers.</exception>
    public static PptxTextScan? ScanStream(Stream stream, LoadOptions? options = null, PptxTextScanOptions? scanOptions = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(stream));
        }

        LoadOptions load = options ?? new LoadOptions();
        load.Validate();
        if (load.Format is { } format && !IsPptxFamily(format))
        {
            return null;
        }

        using var scope = new OperationScope(load.Limits, load.Diagnostics.CreateReporter(), timeProvider: load.TimeProvider, cancellation: cancellationToken);
        var source = InspectionSource.ForStream(stream);
        return scope.Run(running => source.Use(running, readable => ScanPackage(readable, scanOptions, running)));
    }

    // The native formats that are OOXML packages of the PPTX family; a flat OPC document and an encrypted package are not read here.
    private static bool IsPptxFamily(DocumentFormat format)
    {
        return format is DocumentFormat.Pptx or DocumentFormat.Pptm or DocumentFormat.Ppsx or DocumentFormat.Ppsm or DocumentFormat.Potx or DocumentFormat.Potm;
    }

    private static PptxTextScan? ScanPackage(Stream stream, PptxTextScanOptions? scanOptions, OperationScope scope)
    {
        DetectionResult detection = FormatDetector.Detect(stream, fileName: null, scope);
        if (detection.Format is not (DetectedFormat.Pptx or DetectedFormat.Pptm or DetectedFormat.Ppsx or DetectedFormat.Ppsm or DetectedFormat.Potx or DetectedFormat.Potm))
        {
            return null;
        }

        stream.Position = 0;
        using var package = OpcPackage.Open(stream, PackageReadOptions.Default, scope);
        var scanner = new PptxTextScanner(package, new PptxReadContext(scope, conformance: package.Conformance));
        return scanner.ScanAll(scanOptions);
    }

    // The dc:title of the core properties part, or null: no part, no title, or a part that cannot be read (PS2103, as for any other part).
    private string? ReadTitle()
    {
        if (CorePropertiesCodec.FindPart(_package.Relationships) is not { } name || _package.GetPart(name) is not { } part)
        {
            return null;
        }

        try
        {
            using Stream content = part.OpenRead();
            string? title = CorePropertiesCodec.Read(content, _context.Scope, name).Title;
            return string.IsNullOrEmpty(title) ? null : title;
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            ReportUnreadable(name.Value, _context.Scope.Diagnostics);
            return null;
        }
    }

    private IEnumerable<ScannedText> ScanCore(PptxTextScanOptions options, List<ScannedSlide>? slideFacts)
    {
        DiagnosticsReporter diagnostics = _context.Scope.Diagnostics;
        CancellationCheckpoint checkpoint = _context.Scope.CreateCheckpoint(1);
        OpcPart? presentation = FindPresentationPart(diagnostics);
        if (presentation is null)
        {
            yield break;
        }

        bool wantMasters = options.IncludeMasters || options.IncludeLayouts;
        (List<ListEntry> slides, List<ListEntry> masters) = ReadPresentation(presentation, diagnostics, wantMasters);
        var state = new PartScan(_names);
        var commentParts = new List<OpcPart>();
        for (int index = 0; index < slides.Count; index++)
        {
            checkpoint.Check();
            ListEntry slide = slides[index];
            state.Begin(PartKind.Slide, slide.Part.Name.Value, index, slide.Id, bodyOnly: false);
            ScanPart(slide.Part, _names.PresentationMl, _names.Sld, state);
            slideFacts?.Add(new ScannedSlide(index, NumberOf(index), slide.Id, state.Hidden));
            foreach (ScannedText item in state.Items)
            {
                yield return item;
            }

            if (options.IncludeNotes && FindNotesPart(slide.Part, diagnostics) is { } notes)
            {
                state.Begin(PartKind.NotesSlide, notes.Name.Value, index, slide.Id, bodyOnly: true);
                ScanPart(notes, _names.PresentationMl, _names.Notes, state);
                foreach (ScannedText item in state.Items)
                {
                    yield return item;
                }
            }

            if (!options.IncludeComments)
            {
                continue;
            }

            commentParts.Clear();
            CollectRelated(slide.Part, PartKind.LegacyComments, diagnostics, commentParts);
            int legacyCount = commentParts.Count;
            CollectRelated(slide.Part, PartKind.ModernComments, diagnostics, commentParts);
            for (int c = 0; c < commentParts.Count; c++)
            {
                checkpoint.Check();
                OpcPart comments = commentParts[c];
                bool legacy = c < legacyCount;
                state.Begin(legacy ? PartKind.LegacyComments : PartKind.ModernComments, comments.Name.Value, index, slide.Id, bodyOnly: false);
                ScanPart(comments, legacy ? _names.PresentationMl : _names.P188, _names.CmLst, state);
                foreach (ScannedText item in state.Items)
                {
                    yield return item;
                }
            }
        }

        if (!wantMasters)
        {
            yield break;
        }

        var seenLayouts = new HashSet<PartName>();
        for (int m = 0; m < masters.Count; m++)
        {
            checkpoint.Check();
            ListEntry master = masters[m];
            state.Begin(PartKind.SlideMaster, master.Part.Name.Value, -1, null, bodyOnly: false, masterIndex: m, textEnabled: options.IncludeMasters);
            state.CollectLayouts(options.IncludeLayouts ? seenLayouts : null);
            ScanPart(master.Part, _names.PresentationMl, _names.SldMaster, state);
            foreach (ScannedText item in state.Items)
            {
                yield return item;
            }

            if (!options.IncludeLayouts)
            {
                continue;
            }

            // The layouts are read after the master part, while the state is reused for them.
            ListEntry[] layouts = [.. state.Layouts];
            for (int l = 0; l < layouts.Length; l++)
            {
                checkpoint.Check();
                state.Begin(PartKind.SlideLayout, layouts[l].Part.Name.Value, -1, null, bodyOnly: false, masterIndex: m, layoutIndex: l);
                ScanPart(layouts[l].Part, _names.PresentationMl, _names.SldLayout, state);
                foreach (ScannedText item in state.Items)
                {
                    yield return item;
                }
            }
        }
    }

    // The number of the slide at a position of the slide list: the first slide number plus the position (held at the largest int on overflow).
    private int NumberOf(int index)
    {
        return (int)Math.Min((long)_firstSlideNumber + index, int.MaxValue);
    }

    // ---- the package ----------------------------------------------------------------------------------------------------------------------

    private OpcPart? FindPresentationPart(DiagnosticsReporter diagnostics)
    {
        foreach (Relationship relationship in _package.Relationships)
        {
            if (!IsKind(relationship, PartKind.Presentation))
            {
                continue;
            }

            ResolvedRelationship resolved = RelationshipResolver.Resolve(_package, null, relationship, diagnostics);
            if (resolved.IsEdge)
            {
                return resolved.Part;
            }
        }

        return null;
    }

    private OpcPart? FindNotesPart(OpcPart slide, DiagnosticsReporter diagnostics)
    {
        foreach (Relationship relationship in slide.Relationships)
        {
            if (!IsKind(relationship, PartKind.NotesSlide))
            {
                continue;
            }

            ResolvedRelationship resolved = RelationshipResolver.Resolve(_package, slide.Name, relationship, diagnostics);
            if (resolved.IsEdge)
            {
                return resolved.Part;
            }
        }

        return null;
    }

    // Adds the parts that the owner relates to with a relationship of the kind, in relationship order, each part once.
    private void CollectRelated(OpcPart owner, PartKind kind, DiagnosticsReporter diagnostics, List<OpcPart> parts)
    {
        foreach (Relationship relationship in owner.Relationships)
        {
            if (!IsKind(relationship, kind))
            {
                continue;
            }

            ResolvedRelationship resolved = RelationshipResolver.Resolve(_package, owner.Name, relationship, diagnostics);
            if (resolved.IsEdge && !parts.Contains(resolved.Part!))
            {
                parts.Add(resolved.Part!);
            }
        }
    }

    private static bool IsKind(Relationship relationship, PartKind kind)
    {
        return PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row) && row.Kind == kind;
    }

    // Streams the presentation part as far as the end of p:sldIdLst and resolves the slides it names, in list order; with wantMasters also the
    // slide masters that p:sldMasterIdLst (which precedes the slide list) names.
    private (List<ListEntry> Slides, List<ListEntry> Masters) ReadPresentation(OpcPart presentation, DiagnosticsReporter diagnostics, bool wantMasters)
    {
        var slides = new List<ListEntry>();
        var masters = new List<ListEntry>();
        var seen = new HashSet<PartName>();
        try
        {
            using PptxPartReader reader = _context.OpenPart(presentation);
            bool atRoot = true;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (atRoot)
                {
                    atRoot = false;
                    if (!IsElement(reader, _names.PresentationMl, _names.Presentation))
                    {
                        ReportUnexpectedRoot(reader, diagnostics);
                        return (slides, masters);
                    }

                    if (reader.GetAttribute(_names.FirstSlideNumAttribute) is not null
                        && new PptxValueReader(_context, reader).TryReadInteger(_names.FirstSlideNumAttribute, int.MinValue, int.MaxValue, out long first))
                    {
                        _firstSlideNumber = (int)first;
                    }

                    continue;
                }

                // Everything before the lists (p:notesMasterIdLst, and p:sldMasterIdLst unless it is wanted) is passed over; the part is not read
                // beyond the end of the slide list.
                if (wantMasters && IsElement(reader, _names.PresentationMl, _names.SldMasterIdLst))
                {
                    ReadIdList(reader, presentation, _names.SldMasterId, PartKind.SlideMaster, diagnostics, seen, masters);
                }
                else if (IsElement(reader, _names.PresentationMl, _names.SldIdLst))
                {
                    ReadIdList(reader, presentation, _names.SldId, PartKind.Slide, diagnostics, seen, slides);
                    break;
                }
            }
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            // The presentation part is the main part, which the model reader cannot do without; here a part that cannot be read has no slides.
            slides.Clear();
            masters.Clear();
            ReportUnreadable(presentation.Name.Value, diagnostics);
        }

        return (slides, masters);
    }

    // Reads the entries of an id list (p:sldIdLst, p:sldMasterIdLst, p:sldLayoutIdLst) that the reader is on, up to its end tag: each entry names a
    // part of the kind through its r:id, and the part is added once. The reader ends on the end tag of the list, or stays on an empty list.
    private void ReadIdList(PptxPartReader reader, OpcPart owner, string entryName, PartKind kind, DiagnosticsReporter diagnostics, HashSet<PartName> seen, List<ListEntry> entries)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType != XmlNodeType.Element || !IsElement(reader, _names.PresentationMl, entryName))
            {
                continue;
            }

            string? relationshipId = reader.GetAttribute(_names.IdAttribute, _names.Relationships);
            if (relationshipId is null || owner.Relationships.GetById(relationshipId) is not { } relationship || !IsKind(relationship, kind))
            {
                continue;
            }

            ResolvedRelationship resolved = RelationshipResolver.Resolve(_package, owner.Name, relationship, diagnostics);
            if (!resolved.IsEdge)
            {
                continue;
            }

            OpcPart part = resolved.Part!;
            if (!seen.Add(part.Name))
            {
                diagnostics.Report(DiagnosticDescriptors.IdListDuplicate, reader.CurrentLocation(), deduplicationKey: part.Name.Value);
                continue;
            }

            uint? id = null;
            string? idText = reader.GetAttribute(_names.IdAttribute);
            if (idText is not null && uint.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out uint parsed))
            {
                id = parsed;
            }

            entries.Add(new ListEntry(part, id));
        }
    }

    // ---- one part -------------------------------------------------------------------------------------------------------------------------

    private void ScanPart(OpcPart part, string rootNamespace, string rootName, PartScan state)
    {
        state.Items.Clear();
        state.Layouts.Clear();
        try
        {
            using PptxPartReader reader = _context.OpenPart(part);
            ScanElements(reader, part, rootNamespace, rootName, state);
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            // A part that cannot be read has no text, as it has no model content when the model reader keeps it as raw bytes (PS2103).
            state.Items.Clear();
            state.Layouts.Clear();
            state.Hidden = false;
            ReportUnreadable(part.Name.Value, _context.Scope.Diagnostics);
        }
    }

    private void ScanElements(PptxPartReader reader, OpcPart part, string rootNamespace, string rootName, PartScan state)
    {
        ScanNames names = _names;
        state.Reset();
        int skipping = 0;
        bool atRoot = true;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    if (skipping > 0)
                    {
                        if (!reader.IsEmptyElement)
                        {
                            skipping++;
                        }

                        break;
                    }

                    if (atRoot)
                    {
                        atRoot = false;
                        if (!IsElement(reader, rootNamespace, rootName))
                        {
                            ReportUnexpectedRoot(reader, _context.Scope.Diagnostics);
                            state.Items.Clear();
                            return;
                        }

                        if (state.PartKind == PartKind.Slide && reader.GetAttribute(names.ShowAttribute) is not null
                            && new PptxValueReader(_context, reader).TryReadBoolean(names.ShowAttribute, out bool show))
                        {
                            state.Hidden = !show;
                        }
                    }

                    if (ReferenceEquals(reader.LocalName, names.ExtLst))
                    {
                        // Extension lists hold no text of the slide, whatever their namespace.
                        if (!reader.IsEmptyElement)
                        {
                            skipping = 1;
                        }

                        break;
                    }

                    if (state.LayoutsWanted && reader.Depth == 1 && IsElement(reader, names.PresentationMl, names.SldLayoutIdLst))
                    {
                        // The layouts of a master, in list order; the list is consumed here and holds no text.
                        ReadIdList(reader, part, names.SldLayoutId, PartKind.SlideLayout, _context.Scope.Diagnostics, state.SeenLayouts!, state.Layouts);
                        break;
                    }

                    ScanElement(reader, state);
                    break;
                case XmlNodeType.EndElement:
                    if (skipping > 0)
                    {
                        skipping--;
                        break;
                    }

                    state.EndElement();
                    break;
                default:
                    break;
            }
        }
    }

    // One element start (not in a skipped subtree): classifies it by its place in the shape, text body and paragraph structure, handles the ones
    // that carry text or identify a shape, and pushes the role of the open element.
    private void ScanElement(PptxPartReader reader, PartScan state)
    {
        ScanNames names = _names;
        string ns = reader.NamespaceURI;
        string local = reader.LocalName;
        bool empty = reader.IsEmptyElement;
        Role parent = state.CurrentRole;
        Role role = Role.Other;

        if (state.PartKind == PartKind.LegacyComments)
        {
            // p:cmLst/p:cm/p:text: the comments are shapes of their own kind; the text is a plain string, one paragraph per line.
            if (ReferenceEquals(ns, names.PresentationMl) && parent == Role.Other && ReferenceEquals(local, names.Cm))
            {
                role = Role.Shape;
                state.PushComment(reader.GetAttribute(names.AuthorIdAttribute), reply: false);
            }
            else if (ReferenceEquals(ns, names.PresentationMl) && parent == Role.Shape && ReferenceEquals(local, names.Text))
            {
                AddLegacyCommentText(state, ReadElementText(reader));
                return;
            }
        }
        else if (state.PartKind == PartKind.ModernComments)
        {
            // p188:cmLst/p188:cm, with p188:replyLst/p188:reply inside it, and the p188:txBody of each.
            if (ReferenceEquals(ns, names.P188))
            {
                if (parent == Role.Other && ReferenceEquals(local, names.Cm) && !state.InShape)
                {
                    role = Role.Shape;
                    state.PushComment(reader.GetAttribute(names.AuthorIdAttribute), reply: false);
                }
                else if (parent == Role.Other && ReferenceEquals(local, names.Reply) && state.InShape)
                {
                    role = Role.Shape;
                    state.PushComment(reader.GetAttribute(names.AuthorIdAttribute), reply: true);
                }
                else if (parent == Role.Shape && ReferenceEquals(local, names.TxBody))
                {
                    role = Role.TextBody;
                    state.BeginTextBody();
                }
            }
            else if (ReferenceEquals(ns, names.DrawingMl))
            {
                if (ScanDrawingElement(reader, state, parent, ref role))
                {
                    return;
                }
            }
        }
        else if (ReferenceEquals(ns, names.PresentationMl))
        {
            if (parent is Role.Other or Role.Shape && IsShape(local, names))
            {
                role = Role.Shape;
                state.PushShape();
            }
            else if (parent == Role.Shape && IsShapeNv(local, names))
            {
                role = Role.ShapeNv;
            }
            else if (parent == Role.ShapeNv && ReferenceEquals(local, names.CNvPr))
            {
                state.SetShapeId(reader.GetAttribute(names.IdAttribute));
            }
            else if (parent == Role.ShapeNv && ReferenceEquals(local, names.NvPr))
            {
                role = Role.NvPr;
            }
            else if (parent == Role.NvPr && ReferenceEquals(local, names.Ph))
            {
                state.SetPlaceholder(reader.GetAttribute(names.TypeAttribute));
            }
            else if (ReferenceEquals(local, names.TxBody) && state.InShape && parent != Role.TextBody)
            {
                role = Role.TextBody;
                state.BeginTextBody();
            }
        }
        else if (ReferenceEquals(ns, names.DrawingMl) && ScanDrawingElement(reader, state, parent, ref role))
        {
            return;
        }

        if (!empty)
        {
            state.PushRole(role);
        }
        else if (role == Role.Shape)
        {
            // An empty shape element holds nothing; it was pushed as a frame so that its ids were stored, and ends here.
            state.PopShape();
        }
    }

    // A DrawingML element of a text body: the text body of a table cell, a paragraph, a run, a field, a break or the text of a run or field. Returns
    // true when the element was read to its end (the text of a run or a field), which its own role does not cover.
    private bool ScanDrawingElement(PptxPartReader reader, PartScan state, Role parent, ref Role role)
    {
        ScanNames names = _names;
        string local = reader.LocalName;
        if (ReferenceEquals(local, names.TxBody) && state.InShape && parent != Role.TextBody)
        {
            role = Role.TextBody;
            state.BeginTextBody();
        }
        else if (ReferenceEquals(local, names.Tbl) && state.InShape)
        {
            // The table that the frame holds: the text of its cells is not the text of a shape.
            state.MarkTable();
        }
        else if (parent == Role.TextBody && ReferenceEquals(local, names.P))
        {
            role = Role.Paragraph;
            state.BeginParagraph();
        }
        else if (parent == Role.Paragraph)
        {
            if (ReferenceEquals(local, names.R))
            {
                role = Role.Run;
            }
            else if (ReferenceEquals(local, names.Fld))
            {
                role = Role.Field;
                state.BeginField(reader.GetAttribute(names.TypeAttribute));
                if (reader.IsEmptyElement)
                {
                    // A field without content has no end tag to close it with: it is a field without text.
                    state.EndField();
                }
            }
            else if (ReferenceEquals(local, names.Br))
            {
                state.Add(ScannedTextKind.LineBreak, "\n", null);
            }
        }
        else if (ReferenceEquals(local, names.T) && parent is Role.Run or Role.Field)
        {
            string text = ReadElementText(reader);
            if (parent == Role.Run)
            {
                AddRunText(state, text);
            }
            else
            {
                state.SetFieldText(text);
            }

            // The reader is on the end tag of a:t (or on the empty element itself), which this element's own role does not cover.
            return true;
        }

        return false;
    }

    private static bool IsShape(string local, ScanNames names)
    {
        return ReferenceEquals(local, names.Sp) || ReferenceEquals(local, names.GraphicFrame) || ReferenceEquals(local, names.GrpSp)
            || ReferenceEquals(local, names.Pic) || ReferenceEquals(local, names.CxnSp);
    }

    private static bool IsShapeNv(string local, ScanNames names)
    {
        return ReferenceEquals(local, names.NvSpPr) || ReferenceEquals(local, names.NvGraphicFramePr) || ReferenceEquals(local, names.NvGrpSpPr)
            || ReferenceEquals(local, names.NvPicPr) || ReferenceEquals(local, names.NvCxnSpPr);
    }

    private static bool IsElement(PptxPartReader reader, string ns, string local)
    {
        return ReferenceEquals(reader.NamespaceURI, ns) && ReferenceEquals(reader.LocalName, local);
    }

    // The text content of the a:t that the reader is on: every whitespace character is kept (SR-TXT-124); child elements, which the schema
    // does not allow, add nothing. The reader ends on the end tag, or stays on an empty element.
    private static string ReadElementText(PptxPartReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        string? single = null;
        StringBuilder? builder = null;
        int nested = 0;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    if (nested != 0)
                    {
                        break;
                    }

                    string value = reader.Value;
                    if (builder is not null)
                    {
                        builder.Append(value);
                    }
                    else if (single is null)
                    {
                        single = value;
                    }
                    else
                    {
                        builder = new StringBuilder(single, single.Length + value.Length);
                        builder.Append(value);
                        single = null;
                    }

                    break;
                case XmlNodeType.Element:
                    if (!reader.IsEmptyElement)
                    {
                        nested++;
                    }

                    break;
                case XmlNodeType.EndElement:
                    if (nested == 0)
                    {
                        return builder?.ToString() ?? single ?? string.Empty;
                    }

                    nested--;
                    break;
                default:
                    break;
            }
        }

        return builder?.ToString() ?? single ?? string.Empty;
    }

    // Cuts the text of a run at CR, LF, CRLF, U+2028 and U+2029 (SR-TXT-125): the pieces are runs, the breaks are line breaks.
    private static void AddRunText(PartScan state, string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        int first = text.AsSpan().IndexOfAny(s_lineBreakCharacters);
        if (first < 0)
        {
            state.Add(ScannedTextKind.Run, text, null);
            return;
        }

        int start = 0;
        int index = first;
        while (index >= 0)
        {
            int at = start + index;
            if (at > start)
            {
                state.Add(ScannedTextKind.Run, text.Substring(start, at - start), null);
            }

            state.Add(ScannedTextKind.LineBreak, "\n", null);
            start = at + 1;
            if (text[at] == '\r' && start < text.Length && text[start] == '\n')
            {
                start++;
            }

            if (start >= text.Length)
            {
                return;
            }

            index = text.AsSpan(start).IndexOfAny(s_lineBreakCharacters);
        }

        state.Add(ScannedTextKind.Run, text.Substring(start), null);
    }

    // The text of a legacy comment: one text body, one paragraph per line (CR, LF, CRLF, U+2028 and U+2029 end a line), as the model holds it when a
    // legacy comment becomes a modern one (spec 07). An empty line is a paragraph without an item.
    private static void AddLegacyCommentText(PartScan state, string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        state.BeginTextBody();
        AddLegacyCommentLines(state, text);
        state.EndTextBody();
    }

    private static void AddLegacyCommentLines(PartScan state, string text)
    {
        int start = 0;
        while (true)
        {
            state.BeginParagraph();
            int index = text.AsSpan(start).IndexOfAny(s_lineBreakCharacters);
            if (index < 0)
            {
                if (start < text.Length)
                {
                    state.Add(ScannedTextKind.Run, start == 0 ? text : text.Substring(start), null);
                }

                return;
            }

            int at = start + index;
            if (at > start)
            {
                state.Add(ScannedTextKind.Run, text.Substring(start, at - start), null);
            }

            start = at + 1;
            if (text[at] == '\r' && start < text.Length && text[start] == '\n')
            {
                start++;
            }
        }
    }

    private static void ReportUnreadable(string partName, DiagnosticsReporter diagnostics)
    {
        diagnostics.Report(DiagnosticDescriptors.PartUnreadable, new DiagnosticLocation(PartName: partName));
    }

    private static void ReportUnexpectedRoot(PptxPartReader reader, DiagnosticsReporter diagnostics)
    {
        diagnostics.Report(DiagnosticDescriptors.UnexpectedRootElement, reader.CurrentLocation());
    }

    // ---- state ----------------------------------------------------------------------------------------------------------------------------

    private enum Role : byte
    {
        Other = 0,
        Shape,
        ShapeNv,
        NvPr,
        TextBody,
        Paragraph,
        Run,
        Field,
    }

    // One entry of an id list (a slide, a master or a layout): the part and the id of the entry.
    private readonly record struct ListEntry(OpcPart Part, uint? Id);

    // A shape that is open (or a comment or a reply, which have a frame of the same kind); frames are reused, so a deck of any size makes as many as
    // its deepest nesting of groups.
    private sealed class ShapeFrame
    {
        public uint? Id;
        public int Ordinal;
        public bool InTable;
        public PlaceholderType? Placeholder;
        public string? PlaceholderToken;
        public int TextBodies;
        public int CommentIndex;
        public int ReplyIndex;
        public int Replies;
        public string? AuthorId;

        public void Reset()
        {
            Id = null;
            Ordinal = -1;
            InTable = false;
            Placeholder = null;
            PlaceholderToken = null;
            TextBodies = 0;
            CommentIndex = -1;
            ReplyIndex = -1;
            Replies = 0;
            AuthorId = null;
        }
    }

    // What the scan of one part keeps: the stack of open roles, the stack of open shapes and the items found. Reused for every part of a scan.
    private sealed class PartScan
    {
        private readonly ScanNames _names;
        private readonly List<Role> _roles = [];
        private readonly List<ShapeFrame> _frames = [];
        private int _frameCount;
        private PartKind _partKind;
        private string _partName = string.Empty;
        private int _slideIndex;
        private uint? _slideId;
        private bool _bodyOnly;
        private bool _textEnabled = true;
        private int _masterIndex = -1;
        private int _layoutIndex = -1;
        private int _commentCount;
        private int _shapeCount;
        private int _textBodyIndex;
        private int _bodyFirstItem;
        private int _paragraphIndex;
        private string? _fieldType;
        private string _fieldText = string.Empty;

        public PartScan(ScanNames names)
        {
            _names = names;
        }

        public List<ScannedText> Items { get; } = [];

        // The layouts that the master being scanned lists, when LayoutsWanted.
        public List<ListEntry> Layouts { get; } = [];

        public HashSet<PartName>? SeenLayouts { get; private set; }

        public bool LayoutsWanted => SeenLayouts is not null;

        public PartKind PartKind => _partKind;

        // Whether the slide part scanned last is hidden (p:sld@show is false); false for every other part and for a part that could not be read.
        public bool Hidden { get; set; }

        public Role CurrentRole => _roles.Count == 0 ? Role.Other : _roles[^1];

        public bool InShape => _frameCount > 0;

        public void Begin(PartKind partKind, string partName, int slideIndex, uint? slideId, bool bodyOnly, int masterIndex = -1, int layoutIndex = -1, bool textEnabled = true)
        {
            _partKind = partKind;
            _partName = partName;
            _slideIndex = slideIndex;
            _slideId = slideId;
            _bodyOnly = bodyOnly;
            _masterIndex = masterIndex;
            _layoutIndex = layoutIndex;
            _textEnabled = textEnabled;
            SeenLayouts = null;
            Hidden = false;
        }

        // The master being scanned lists layouts that are wanted: the set holds those that earlier masters listed.
        public void CollectLayouts(HashSet<PartName>? seen)
        {
            SeenLayouts = seen;
        }

        public void Reset()
        {
            _roles.Clear();
            _frameCount = 0;
            _commentCount = 0;
            _shapeCount = 0;
        }

        // A comment (or, inside one, a reply) is a frame of its own, so that the text inside it knows whose it is.
        public void PushComment(string? authorId, bool reply)
        {
            int commentIndex;
            int replyIndex = -1;
            if (reply)
            {
                ShapeFrame parent = _frames[_frameCount - 1];
                commentIndex = parent.CommentIndex;
                replyIndex = parent.Replies++;
            }
            else
            {
                commentIndex = _commentCount++;
            }

            PushShape();
            ShapeFrame frame = _frames[_frameCount - 1];
            frame.CommentIndex = commentIndex;
            frame.ReplyIndex = replyIndex;
            frame.AuthorId = authorId;
        }

        public void PushRole(Role role)
        {
            _roles.Add(role);
        }

        public void PushShape()
        {
            if (_frameCount == _frames.Count)
            {
                _frames.Add(new ShapeFrame());
            }

            ShapeFrame frame = _frames[_frameCount++];
            frame.Reset();
            frame.Ordinal = _shapeCount++;
        }

        // The innermost open shape holds a table.
        public void MarkTable()
        {
            _frames[_frameCount - 1].InTable = true;
        }

        public void PopShape()
        {
            if (_frameCount > 0)
            {
                _frameCount--;
            }
        }

        public void EndElement()
        {
            if (_roles.Count == 0)
            {
                return;
            }

            Role role = _roles[^1];
            _roles.RemoveAt(_roles.Count - 1);
            switch (role)
            {
                case Role.Shape:
                    PopShape();
                    break;
                case Role.Field:
                    EndField();
                    break;
                case Role.TextBody:
                    EndTextBody();
                    break;
                default:
                    break;
            }
        }

        public void EndField()
        {
            Add(ScannedTextKind.Field, _fieldText, _fieldType);
        }

        public void SetShapeId(string? text)
        {
            if (_frameCount > 0 && text is not null && uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint id))
            {
                _frames[_frameCount - 1].Id = id;
            }
        }

        public void SetPlaceholder(string? token)
        {
            if (_frameCount == 0)
            {
                return;
            }

            ShapeFrame frame = _frames[_frameCount - 1];
            frame.PlaceholderToken = token;
            frame.Placeholder = token is null ? PlaceholderType.Object : PlaceholderTokens.ParseType(token);
        }

        public void BeginTextBody()
        {
            _frames[_frameCount - 1].TextBodies++;
            _textBodyIndex = _frames[_frameCount - 1].TextBodies - 1;
            _bodyFirstItem = Items.Count;
            _paragraphIndex = -1;
        }

        // The text body ends: its items learn how many paragraphs it has, which no item shows when the last paragraphs are empty.
        public void EndTextBody()
        {
            int count = _paragraphIndex + 1;
            for (int i = _bodyFirstItem; i < Items.Count; i++)
            {
                Items[i] = Items[i] with { ParagraphCount = count };
            }
        }

        public void BeginParagraph()
        {
            _paragraphIndex++;
        }

        public void BeginField(string? type)
        {
            _fieldType = type;
            _fieldText = string.Empty;
        }

        public void SetFieldText(string text)
        {
            _fieldText = text;
        }

        public void Add(ScannedTextKind kind, string text, string? fieldType)
        {
            if (_frameCount == 0 || !_textEnabled)
            {
                return;
            }

            ShapeFrame frame = _frames[_frameCount - 1];
            if (_bodyOnly && frame.Placeholder != PlaceholderType.Body)
            {
                return;
            }

            Items.Add(new ScannedText(
                kind,
                text,
                _partKind,
                _partName,
                _slideIndex,
                _slideId,
                frame.Id,
                _textBodyIndex,
                _paragraphIndex,
                frame.Placeholder,
                frame.PlaceholderToken,
                fieldType,
                _masterIndex,
                _layoutIndex,
                frame.CommentIndex,
                frame.ReplyIndex,
                frame.AuthorId,
                frame.Ordinal,
                frame.InTable));
        }
    }

    // The names the scan compares, atomized in the table of the load so that they compare by reference with what the readers return (FR-PPTX-024).
    private sealed class ScanNames
    {
        public ScanNames(PptxNameTable table)
        {
            PresentationMl = table.Atomize(PptxNames.PresentationMl);
            DrawingMl = table.Atomize(PptxNames.DrawingMl);
            Relationships = table.Atomize(PptxNames.Relationships);
            Presentation = table.Atomize(PptxNames.Presentation);
            Sld = table.Atomize(PptxNames.Sld);
            Notes = table.Atomize(PptxNames.Notes);
            ExtLst = table.Atomize(PptxNames.ExtLst);
            Sp = table.Atomize(PptxNames.Sp);
            GrpSp = table.Atomize(PptxNames.GrpSp);
            Pic = table.Atomize(PptxNames.Pic);
            GraphicFrame = table.Atomize(PptxNames.GraphicFrame);
            CxnSp = table.Atomize(PptxNames.CxnSp);
            SldIdLst = table.Atomize("sldIdLst");
            SldId = table.Atomize("sldId");
            IdAttribute = table.Atomize("id");
            TypeAttribute = table.Atomize("type");
            NvSpPr = table.Atomize("nvSpPr");
            NvGraphicFramePr = table.Atomize("nvGraphicFramePr");
            NvGrpSpPr = table.Atomize("nvGrpSpPr");
            NvPicPr = table.Atomize("nvPicPr");
            NvCxnSpPr = table.Atomize("nvCxnSpPr");
            CNvPr = table.Atomize("cNvPr");
            Tbl = table.Atomize("tbl");
            NvPr = table.Atomize("nvPr");
            Ph = table.Atomize("ph");
            TxBody = table.Atomize("txBody");
            P = table.Atomize("p");
            R = table.Atomize("r");
            Fld = table.Atomize("fld");
            Br = table.Atomize("br");
            T = table.Atomize("t");
            P188 = table.Atomize(PowerPoint2018Main);
            SldMaster = table.Atomize(PptxNames.SldMaster);
            SldLayout = table.Atomize(PptxNames.SldLayout);
            SldMasterIdLst = table.Atomize("sldMasterIdLst");
            SldMasterId = table.Atomize("sldMasterId");
            SldLayoutIdLst = table.Atomize("sldLayoutIdLst");
            SldLayoutId = table.Atomize("sldLayoutId");
            CmLst = table.Atomize("cmLst");
            Cm = table.Atomize("cm");
            Reply = table.Atomize("reply");
            Text = table.Atomize("text");
            AuthorIdAttribute = table.Atomize("authorId");
            FirstSlideNumAttribute = table.Atomize("firstSlideNum");
            ShowAttribute = table.Atomize("show");
        }

        public string FirstSlideNumAttribute { get; }

        public string ShowAttribute { get; }

        public string P188 { get; }

        public string SldMaster { get; }

        public string SldLayout { get; }

        public string SldMasterIdLst { get; }

        public string SldMasterId { get; }

        public string SldLayoutIdLst { get; }

        public string SldLayoutId { get; }

        public string CmLst { get; }

        public string Cm { get; }

        public string Reply { get; }

        public string Text { get; }

        public string AuthorIdAttribute { get; }

        public string PresentationMl { get; }

        public string DrawingMl { get; }

        public string Relationships { get; }

        public string Presentation { get; }

        public string Sld { get; }

        public string Notes { get; }

        public string ExtLst { get; }

        public string Sp { get; }

        public string GrpSp { get; }

        public string Pic { get; }

        public string GraphicFrame { get; }

        public string CxnSp { get; }

        public string SldIdLst { get; }

        public string SldId { get; }

        public string IdAttribute { get; }

        public string TypeAttribute { get; }

        public string NvSpPr { get; }

        public string NvGraphicFramePr { get; }

        public string NvGrpSpPr { get; }

        public string NvPicPr { get; }

        public string NvCxnSpPr { get; }

        public string CNvPr { get; }

        public string Tbl { get; }

        public string NvPr { get; }

        public string Ph { get; }

        public string TxBody { get; }

        public string P { get; }

        public string R { get; }

        public string Fld { get; }

        public string Br { get; }

        public string T { get; }
    }
}
