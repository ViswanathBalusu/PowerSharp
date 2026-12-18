// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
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
/// <param name="PartKind"><see cref="Pptx.PartKind.Slide"/> or <see cref="Pptx.PartKind.NotesSlide"/>: the kind of the part that holds the item.</param>
/// <param name="PartName">The name of the part that holds the item.</param>
/// <param name="SlideIndex">The zero-based position of the slide in <c>p:sldIdLst</c>; for a notes slide the position of the slide it belongs to.</param>
/// <param name="SlideId">The <c>id</c> of the slide's <c>p:sldId</c>, or <see langword="null"/> when it has none or it is not a number.</param>
/// <param name="ShapeId">The <c>id</c> of the <c>p:cNvPr</c> of the shape that holds the text (the graphic frame for the cell of a table), or <see langword="null"/> when the shape has none.</param>
/// <param name="TextBodyIndex">The zero-based position of the text body among the text bodies of the shape: 0 for a shape, the cell's position in document order for a table.</param>
/// <param name="ParagraphIndex">The zero-based position of the paragraph in its text body.</param>
/// <param name="Placeholder">The type of the shape's placeholder (<see cref="PlaceholderType.Object"/> when <c>p:ph</c> has no <c>type</c>), or <see langword="null"/> when the shape is not a placeholder.</param>
/// <param name="PlaceholderToken">The <c>type</c> token as written, or <see langword="null"/> when the shape is not a placeholder or <c>p:ph</c> has no <c>type</c>.</param>
/// <param name="FieldType">The <c>type</c> of the field for <see cref="ScannedTextKind.Field"/> when it has one; <see langword="null"/> otherwise.</param>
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
    string? FieldType);

/// <summary>What <see cref="PptxTextScanner.Scan"/> enumerates.</summary>
/// <param name="IncludeNotes">Whether the body of each slide's notes slide follows the text of the slide. The default is <see langword="true"/>.</param>
internal sealed record PptxTextScanOptions(bool IncludeNotes = true)
{
    /// <summary>Gets the default options.</summary>
    public static PptxTextScanOptions Default { get; } = new();
}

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
    private static readonly SearchValues<char> s_lineBreakCharacters = SearchValues.Create("\r\n\u2028\u2029");

    private readonly OpcPackage _package;
    private readonly PptxReadContext _context;
    private readonly ScanNames _names;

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
        return ScanCore(options ?? PptxTextScanOptions.Default);
    }

    private IEnumerable<ScannedText> ScanCore(PptxTextScanOptions options)
    {
        DiagnosticsReporter diagnostics = _context.Scope.Diagnostics;
        CancellationCheckpoint checkpoint = _context.Scope.CreateCheckpoint(1);
        OpcPart? presentation = FindPresentationPart(diagnostics);
        if (presentation is null)
        {
            yield break;
        }

        List<SlideEntry> slides = ReadSlideList(presentation, diagnostics);
        var state = new PartScan(_names);
        for (int index = 0; index < slides.Count; index++)
        {
            checkpoint.Check();
            SlideEntry slide = slides[index];
            state.Begin(PartKind.Slide, slide.Part.Name.Value, index, slide.Id, bodyOnly: false);
            ScanPart(slide.Part, _names.Sld, state);
            foreach (ScannedText item in state.Items)
            {
                yield return item;
            }

            if (!options.IncludeNotes)
            {
                continue;
            }

            OpcPart? notes = FindNotesPart(slide.Part, diagnostics);
            if (notes is null)
            {
                continue;
            }

            state.Begin(PartKind.NotesSlide, notes.Name.Value, index, slide.Id, bodyOnly: true);
            ScanPart(notes, _names.Notes, state);
            foreach (ScannedText item in state.Items)
            {
                yield return item;
            }
        }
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

    private static bool IsKind(Relationship relationship, PartKind kind)
    {
        return PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row) && row.Kind == kind;
    }

    // Streams the presentation part as far as the end of p:sldIdLst and resolves the slides it names, in list order.
    private List<SlideEntry> ReadSlideList(OpcPart presentation, DiagnosticsReporter diagnostics)
    {
        var slides = new List<SlideEntry>();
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
                        return slides;
                    }

                    continue;
                }

                // Everything before the list (p:sldMasterIdLst, p:notesMasterIdLst) is passed over; the part is not read beyond the end of the list.
                if (IsElement(reader, _names.PresentationMl, _names.SldIdLst))
                {
                    ReadSlideIds(reader, presentation, diagnostics, seen, slides);
                    break;
                }
            }
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            // The presentation part is the main part, which the model reader cannot do without; here a part that cannot be read has no slides.
            slides.Clear();
            ReportUnreadable(presentation.Name.Value, diagnostics);
        }

        return slides;
    }

    private void ReadSlideIds(PptxPartReader reader, OpcPart presentation, DiagnosticsReporter diagnostics, HashSet<PartName> seen, List<SlideEntry> slides)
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

            if (reader.NodeType != XmlNodeType.Element || !IsElement(reader, _names.PresentationMl, _names.SldId))
            {
                continue;
            }

            string? relationshipId = reader.GetAttribute(_names.IdAttribute, _names.Relationships);
            if (relationshipId is null || presentation.Relationships.GetById(relationshipId) is not { } relationship || !IsKind(relationship, PartKind.Slide))
            {
                continue;
            }

            ResolvedRelationship resolved = RelationshipResolver.Resolve(_package, presentation.Name, relationship, diagnostics);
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

            slides.Add(new SlideEntry(part, id));
        }
    }

    // ---- one part -------------------------------------------------------------------------------------------------------------------------

    private void ScanPart(OpcPart part, string rootName, PartScan state)
    {
        state.Items.Clear();
        try
        {
            using PptxPartReader reader = _context.OpenPart(part);
            ScanElements(reader, rootName, state);
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            // A part that cannot be read has no text, as it has no model content when the model reader keeps it as raw bytes (PS2103).
            state.Items.Clear();
            ReportUnreadable(part.Name.Value, _context.Scope.Diagnostics);
        }
    }

    private void ScanElements(PptxPartReader reader, string rootName, PartScan state)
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
                        if (!IsElement(reader, names.PresentationMl, rootName))
                        {
                            ReportUnexpectedRoot(reader, _context.Scope.Diagnostics);
                            state.Items.Clear();
                            return;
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

        if (ReferenceEquals(ns, names.PresentationMl))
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
        else if (ReferenceEquals(ns, names.DrawingMl))
        {
            if (ReferenceEquals(local, names.TxBody) && state.InShape && parent != Role.TextBody)
            {
                role = Role.TextBody;
                state.BeginTextBody();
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
                    if (empty)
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
                return;
            }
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

    private readonly record struct SlideEntry(OpcPart Part, uint? Id);

    // A shape that is open; frames are reused, so a deck of any size makes as many as its deepest nesting of groups.
    private sealed class ShapeFrame
    {
        public uint? Id;
        public PlaceholderType? Placeholder;
        public string? PlaceholderToken;
        public int TextBodies;

        public void Reset()
        {
            Id = null;
            Placeholder = null;
            PlaceholderToken = null;
            TextBodies = 0;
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
        private int _textBodyIndex;
        private int _paragraphIndex;
        private string? _fieldType;
        private string _fieldText = string.Empty;

        public PartScan(ScanNames names)
        {
            _names = names;
        }

        public List<ScannedText> Items { get; } = [];

        public Role CurrentRole => _roles.Count == 0 ? Role.Other : _roles[^1];

        public bool InShape => _frameCount > 0;

        public void Begin(PartKind partKind, string partName, int slideIndex, uint? slideId, bool bodyOnly)
        {
            _partKind = partKind;
            _partName = partName;
            _slideIndex = slideIndex;
            _slideId = slideId;
            _bodyOnly = bodyOnly;
        }

        public void Reset()
        {
            _roles.Clear();
            _frameCount = 0;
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

            _frames[_frameCount++].Reset();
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
            _paragraphIndex = -1;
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
            if (_frameCount == 0)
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
                fieldType));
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
            NvPr = table.Atomize("nvPr");
            Ph = table.Atomize("ph");
            TxBody = table.Atomize("txBody");
            P = table.Atomize("p");
            R = table.Atomize("r");
            Fld = table.Atomize("fld");
            Br = table.Atomize("br");
            T = table.Atomize("t");
        }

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
