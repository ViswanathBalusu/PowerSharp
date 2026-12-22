// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Maps the legacy comments part of one slide (<c>/ppt/comments/commentN.xml</c>, <c>p:cmLst</c>, ECMA-376 Part 1 section 19.4.1) to the
/// <see cref="Slide.Comments"/> of the slide and back (spec 07 section 5.4, SR-DOM-042 to SR-DOM-044, FR-DOM-175; spec 21 section 4.4).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> Each <c>p:cm</c> becomes a <see cref="Comment"/> of <see cref="CommentStorage.Legacy"/>: <c>authorId</c> selects the author by its
/// <see cref="CommentAuthor.LegacyId"/>, <c>idx</c> is kept as the legacy index of the comment (FR-DOM-169), <c>p:pos</c> is the position and <c>p:text</c> the text.
/// The position is stored in eighth points (1/576 inch, one master unit) from the top-left corner of the slide and is converted exactly to a length (spec 07
/// section 3.3; <see cref="MasterUnits"/>); a comment without <c>p:pos</c> has no position, and one that is written without a position gets <c>x="0" y="0"</c>
/// because the schema requires the element. Text is an <c>ST_Xstring</c>: <c>_xHHHH_</c> escapes are resolved on read and written for characters that XML forbids.
/// </para>
/// <para>
/// <b>Threads (SR-DOM-043).</b> A reply is a <c>p:cm</c> of the same list whose extension <c>{C676402C-5697-4E1C-873F-D02D1690AC5C}</c> holds a
/// <c>p15:threadingInfo</c> with a <c>p15:parentCm</c> that gives the <c>authorId</c> and <c>idx</c> of the comment it answers. A reply becomes a reply of the
/// top-level comment (FR-DOM-165): when the parent is itself a reply, the reply is attached to the top-level comment of that reply. Replies are created in
/// file order; a reply whose parent comes later in the file is attached once the parent exists, which can change its ref number from document order (FR-DOM-174).
/// A reply whose parent is not found (or that names itself or a cycle) becomes a top-level comment and is reported with PS0410, the closest code of the catalogue
/// (spec 07 names none for a dangling parent). The writer lists each top-level comment followed by its replies, which carry the <c>parentCm</c> of the top-level
/// comment.
/// </para>
/// <para>
/// <b>Time (SR-DOM-044).</b> <c>dt</c> is read as an <c>xsd:dateTime</c> (a W3CDTF value with the precision and the offset that it was written with, PS0416 for
/// a value that is none). A value with an offset gives that offset. A value without one takes the offset of <c>timeZoneBias</c> of the comment's
/// threading information, which is minutes west of UTC, so that the offset is the negated bias; a value without an offset and without a bias is read with the
/// offset zero and is unspecified local time. The model has no flag for unspecified local time (<c>IsLocalTimeUnspecified</c> of spec 07 section 3.3 is not a member of
/// <see cref="Comment"/>), so the mapper remembers the lexical form of <c>dt</c> and the bias of every comment that it read, and writes them back while
/// <see cref="Comment.Created"/> is unchanged; a changed or new time is written in UTC with a <c>Z</c> suffix and millisecond precision
/// (<c>2026-12-11T09:30:15.250Z</c>), as spec 07 section 6.8 asks of the conversion to legacy storage. The bias is bounded to 14 hours, the largest offset of a
/// <see cref="DateTimeOffset"/>, and is clamped with PS0411 beyond it.
/// </para>
/// <para>
/// <b>Repairs.</b> An <c>authorId</c> that no author of the presentation has (or a missing one) creates a placeholder author named <c>Unknown</c> with empty initials
/// and the ID that the comment named, so that the comment keeps its author when the part is written again; PS0707 is reported once for each placeholder. A repeated
/// index of an author (the first comment keeps it) is replaced by the next free index of that author with PS0708. A missing <c>idx</c>, <c>authorId</c>, <c>x</c> or
/// <c>y</c> reads as 0 with PS0410 (a missing <c>idx</c> and <c>authorId</c> then get a free index and the placeholder author instead).
/// </para>
/// <para>
/// <b>Preservation.</b> Attributes of <c>p:cmLst</c> and <c>p:cm</c> that the schema does not have, children other than <c>p:cm</c>, <c>p:pos</c>, <c>p:text</c> and the
/// first <c>p:extLst</c>, a repeated <c>p:pos</c>, <c>p:text</c> or <c>p:extLst</c>, and extensions other than the threading information are kept as preserved
/// payloads (FR-PPTX-100 to FR-PPTX-104). Those of a comment are on the comment, the unknown children of a comment all as <c>BeforeChild(0)</c> (they are written in front of
/// <c>p:pos</c>) and its extensions at <see cref="PreservedAnchor.ExtensionList"/> in their file order; those of the list are on the node that the recorder was created
/// for (the part-level node of the caller), with the gap of an unknown child counted in <c>p:cm</c> elements, replies included. The extra content of the threading
/// extension (the schema allows one element) and the attributes of <c>p15:threadingInfo</c> and <c>p15:parentCm</c> that the schema does not have are dropped.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes the top-level comments of the slide that are stored as <see cref="CommentStorage.Legacy"/>, each followed by its
/// replies, in slide order, and gives every legacy comment that has no legacy index, and its author no legacy ID, one first (<see cref="EnsureLegacyKeys"/>), as the
/// storage conversion does. The authors part should be written after the comments parts so that its <c>lastIdx</c> counts what was given.
/// </para>
/// </remarks>
internal static class LegacyCommentsMapper
{
    /// <summary>The URI of the extension that holds the threading information of a legacy comment, upper case with braces ([MS-PPTX] 2.2.10).</summary>
    internal const string ThreadingInfoUri = "{C676402C-5697-4E1C-873F-D02D1690AC5C}";

    /// <summary>The name placeholder authors are given when a comment refers to an author that the presentation does not have (PS0707).</summary>
    internal const string PlaceholderAuthorName = "Unknown";

    private const string P = PptxNames.PresentationMl;
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string PrefixP = "p";
    private const string PrefixP15 = "p15";
    private const string CmLst = "cmLst";
    private const string Cm = "cm";
    private const string Pos = "pos";
    private const string TextName = "text";
    private const string ThreadingInfo = "threadingInfo";
    private const string ParentCm = "parentCm";
    private const string AuthorIdAttribute = "authorId";
    private const string DtAttribute = "dt";
    private const string IdxAttribute = "idx";
    private const string BiasAttribute = "timeZoneBias";

    // The coordinates of p:pos are ST_Coordinate values (ECMA-376 Part 1, 20.1.10.16); one eighth point is 1,587.5 EMU, so the largest still fits 64 bits of EMU.
    private const long MinCoordinate = -27_273_042_329_600;
    private const long MaxCoordinate = 27_273_042_316_900;

    // The largest offset of a DateTimeOffset, in minutes (14 hours).
    private const int MaxBiasMinutes = 14 * 60;

    private static readonly PptxAttributeOrder s_cmOrder = new(AuthorIdAttribute, DtAttribute, IdxAttribute);
    private static readonly PptxAttributeOrder s_posOrder = new("x", "y");
    private static readonly PptxAttributeOrder s_threadingOrder = new(BiasAttribute);
    private static readonly PptxAttributeOrder s_parentOrder = new(AuthorIdAttribute, IdxAttribute);

    // The extension table of the part: the one row that this mapper owns, with its delegates. The shipped table of PptxExtensions lists the row as a placeholder
    // until the loader wires the mappers in; this table keeps the mapper complete and testable on its own.
    private static readonly PptxExtensionTable s_extensions = new(
    [
        new PptxExtensionRow(
            [new PptxExtensionParent(P, Cm)],
            ThreadingInfoUri,
            "p15:threadingInfo",
            P15,
            PptxExtensionStatus.Confirmed,
            "[MS-PPTX] 2.2.10",
            [7],
            ReadThreadingInfo,
            WriteThreadingInfo,
            HasThreadingInfo),
    ]);

    private static readonly ExtensionListHandler s_extensionList = new(s_extensions);

    // The element hand-off table without rows: the children of the list and of a comment are dispatched by the callbacks of the read state.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares its PS04xx codes the same way.
    private static readonly DiagnosticDescriptor s_invalidValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    // The order of the extensions of each comment as read, for the write (FR-PPTX-104).
    private static readonly ConditionalWeakTable<Comment, ExtensionListLayout> s_layouts = new();

    // How the time of each comment was written in the file, for the write (SR-DOM-044).
    private static readonly ConditionalWeakTable<Comment, TimeOrigin> s_origins = new();

    /// <summary>Tells whether a slide has a comment that the legacy comments part would hold: a top-level comment stored as <see cref="CommentStorage.Legacy"/>.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns><see langword="true"/> when at least one top-level comment of the slide is stored as legacy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    public static bool HasComments(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.CommentsOrNull is not { } comments)
        {
            return false;
        }

        foreach (Comment comment in comments)
        {
            if (comment.Storage == CommentStorage.Legacy)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives every legacy comment of the presentation that has no legacy index one (<c>lastIdx + 1</c> of its author, in document order, FR-DOM-169), and the
    /// authors of those comments a legacy ID, so that the legacy parts can be written. Comments that have both are not touched; a presentation that needs nothing
    /// is not changed.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The number of comments that were given an index.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static int EnsureLegacyKeys(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        List<Comment>? pending = null;
        foreach (Slide slide in presentation.Slides)
        {
            if (slide.CommentsOrNull is not { } comments)
            {
                continue;
            }

            foreach (Comment top in comments)
            {
                if (top.Storage != CommentStorage.Legacy)
                {
                    continue;
                }

                if (top.LegacyIdx is null || top.Author.LegacyId is null)
                {
                    (pending ??= []).Add(top);
                }

                foreach (Comment reply in top.Replies)
                {
                    if (reply.LegacyIdx is null || reply.Author.LegacyId is null)
                    {
                        (pending ??= []).Add(reply);
                    }
                }
            }
        }

        if (pending is null)
        {
            return 0;
        }

        using var mutation = MutationScope.Begin(presentation.VersionStamp);
        foreach (Comment comment in pending)
        {
            _ = presentation.CommentAuthors.EnsureLegacyId(comment.Author);
            if (comment.LegacyIdx is null)
            {
                comment.LegacyIdx = comment.Author.LegacyIndexes.Allocate();
            }
        }

        return pending.Count;
    }

    /// <summary>Reads the comments part of <paramref name="slide"/> into its <see cref="Slide.Comments"/> (SR-DOM-042 to SR-DOM-044, FR-DOM-175).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element. On return it is on the end tag of the root, or on the root when it is empty.</param>
    /// <param name="slide">The slide whose comments are read, in the presentation whose authors the comments name; the comments are appended in file order.</param>
    /// <param name="recorder">The recorder of the part, whose current target receives what belongs to the list itself; the comments get frames of their own.</param>
    /// <returns>The number of comments and replies added.</returns>
    /// <remarks>A root element that is not <c>p:cmLst</c> is reported with PS2108 and nothing is read; the caller keeps the part as an unknown part.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static int Read(PptxReadContext context, PptxPartReader reader, Slide slide, PreservedXmlRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(recorder);

        while (reader.NodeType != XmlNodeType.Element)
        {
            if (!reader.Read())
            {
                return 0;
            }
        }

        if (!string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) || !string.Equals(reader.LocalName, CmLst, StringComparison.Ordinal))
        {
            reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
            return 0;
        }

        // The list has no attribute in the schema: whatever is there is kept.
        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
        var state = new ReadState(context, reader, slide, recorder);
        _ = s_noRows.ReadChildren(context, reader, PartKind.LegacyComments, slide, state.OnListChild);
        state.Complete();
        return state.Count;
    }

    /// <summary>
    /// Writes the comments part of <paramref name="slide"/> (SR-DOM-042 to SR-DOM-044, FR-DOM-175): the root element and a <c>p:cm</c> for each top-level comment stored as
    /// legacy, each followed by its replies.
    /// </summary>
    /// <param name="writer">The writer of the part, whose root has not been started. It is completed.</param>
    /// <param name="emitter">The emitter of the part, which writes the preserved payloads and starts the root.</param>
    /// <param name="slide">The slide whose legacy comments are written.</param>
    /// <param name="partNode">The node that holds what was preserved on the list itself (the target of the recorder of the read), or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="emitter"/> or <paramref name="slide"/> is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, PreservedXmlEmitter emitter, Slide slide, ModelNode? partNode = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(slide);

        _ = EnsureLegacyKeys(slide.HomePresentation);
        ImmutableArray<WriteItem>.Builder items = ImmutableArray.CreateBuilder<WriteItem>();
        bool threading = false;
        if (slide.CommentsOrNull is { } comments)
        {
            foreach (Comment top in comments)
            {
                if (top.Storage != CommentStorage.Legacy)
                {
                    continue;
                }

                items.Add(CreateItem(top, parent: null));
                foreach (Comment reply in top.Replies)
                {
                    items.Add(CreateItem(reply, top));
                }
            }
        }

        foreach (WriteItem item in items)
        {
            _ = emitter.Plan(item.Comment);
            threading |= HasThreadingInfo(item);
        }

        if (partNode is not null)
        {
            _ = emitter.Plan(partNode);
        }

        var namespaces = new NamespaceOrder(PrefixP, P);
        if (threading)
        {
            _ = namespaces.UseKnown(PrefixP15);
        }

        emitter.StartRoot(writer, CmLst, namespaces);
        if (partNode is not null)
        {
            _ = emitter.WriteAttributes(writer.Writer, partNode);
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (partNode is not null)
            {
                _ = emitter.WriteGap(writer.Writer, partNode, i);
            }

            WriteComment(writer, emitter, items[i]);
        }

        if (partNode is not null)
        {
            _ = emitter.WriteGap(writer.Writer, partNode, items.Count);
        }

        writer.EndElement();
        writer.Complete();
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    // What one p:cm is written with: the comment, the keys of the comment and of its parent, and the time as the file writes it.
    private static WriteItem CreateItem(Comment comment, Comment? parent)
    {
        string? dtText = null;
        int? bias = null;
        DateTimeOffset? created = comment.Created;
        if (s_origins.TryGetValue(comment, out TimeOrigin? origin) && origin.Created == created)
        {
            dtText = origin.DtText;
            bias = origin.Bias;
        }

        if (dtText is null && created is { } value)
        {
            dtText = FormatUtc(value);
        }

        return new WriteItem(
            comment,
            comment.Author.LegacyId!.Value,
            comment.LegacyIdx!.Value,
            parent?.Author.LegacyId,
            parent?.LegacyIdx,
            dtText,
            bias);
    }

    private static string FormatUtc(DateTimeOffset value)
    {
        return value.ToUniversalTime().ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fff'Z'", CultureInfo.InvariantCulture);
    }

    private static void WriteComment(PptxXmlWriter writer, PreservedXmlEmitter emitter, WriteItem item)
    {
        Comment comment = item.Comment;
        writer.StartElement(PrefixP, Cm, s_cmOrder);
        writer.WriteInt64(AuthorIdAttribute, item.AuthorId);
        if (item.DtText is { } dt)
        {
            writer.WriteAttribute(DtAttribute, dt);
        }

        writer.WriteInt64(IdxAttribute, item.Idx);
        _ = emitter.WriteAttributes(writer.Writer, comment);

        // Unknown children are written in front of p:pos. Their anchors count the replies of the comment, which are children of it in the model and shift the anchors when they
        // are added, so the gaps up to the count of replies and one beyond it are all in front of the element.
        for (int gap = 0; gap <= comment.Replies.Count + 1; gap++)
        {
            _ = emitter.WriteGap(writer.Writer, comment, gap);
        }

        (long x, long y) = comment.Position is { } position ? MasterUnits.FromPoint(position) : (0L, 0L);
        writer.StartElement(PrefixP, Pos, s_posOrder);
        writer.WriteInt64("x", x);
        writer.WriteInt64("y", y);
        writer.EndElement();

        writer.StartElement(PrefixP, TextName);
        if (comment.Text.Length > 0)
        {
            writer.WriteText(OoxmlValues.EncodeXstring(comment.Text));
        }

        writer.EndElement();

        _ = s_layouts.TryGetValue(comment, out ExtensionListLayout? layout);
        _ = s_extensionList.Write(writer, PrefixP, P, Cm, item, comment.Preserved, layout, emitter.WritePreserved);
        writer.EndElement();
    }

    // The threading information is there for a reply and for a comment whose time came with a bias.
    private static bool HasThreadingInfo(object owner)
    {
        var item = (WriteItem)owner;
        return item.ParentAuthorId is not null || item.Bias is not null;
    }

    private static void WriteThreadingInfo(PptxXmlWriter writer, object owner)
    {
        var item = (WriteItem)owner;
        writer.StartElement(PrefixP15, ThreadingInfo, s_threadingOrder);
        if (item.Bias is { } bias)
        {
            writer.WriteInt32(BiasAttribute, bias);
        }

        if (item.ParentAuthorId is { } parentAuthor && item.ParentIdx is { } parentIdx)
        {
            writer.StartElement(PrefixP15, ParentCm, s_parentOrder);
            writer.WriteInt64(AuthorIdAttribute, parentAuthor);
            writer.WriteInt64(IdxAttribute, parentIdx);
            writer.EndElement();
        }

        writer.EndElement();
    }

    // ---- reading the threading information ----------------------------------------------------------------------------------------------

    // The reader is on the start tag of the p:ext. Its first p15:threadingInfo gives the bias and the parent; anything else in the extension is not schema content and is dropped.
    private static void ReadThreadingInfo(PptxReadContext partContext, PptxPartReader part, object owner)
    {
        var staged = (StagedComment)owner;
        using PptxPartReader reader = OfficeExtensionXml.Open(partContext, part, P15, out PptxReadContext context);
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        var values = new PptxValueReader(context, reader);
        bool taken = false;
        bool onNextNode = false;
        while (onNextNode || reader.Read())
        {
            onNextNode = false;
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (!taken
                && string.Equals(reader.NamespaceURI, P15, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, ThreadingInfo, StringComparison.Ordinal))
            {
                taken = true;
                ReadThreadingElement(values, reader, staged);
            }

            // The element is consumed with its content; the reader is then on the node after it, which the walk handles next.
            reader.Skip();
            onNextNode = true;
        }
    }

    // The reader is on p15:threadingInfo. On return it is on the end tag of the element, or on the element when it is empty.
    private static void ReadThreadingElement(PptxValueReader values, PptxPartReader reader, StagedComment staged)
    {
        if (values.TryReadInteger(BiasAttribute, -MaxBiasMinutes, MaxBiasMinutes, out long bias))
        {
            staged.Bias = (int)bias;
        }

        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        bool taken = false;
        bool onNextNode = false;
        while (onNextNode || reader.Read())
        {
            onNextNode = false;
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (!taken
                && string.Equals(reader.NamespaceURI, P15, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, ParentCm, StringComparison.Ordinal))
            {
                taken = true;
                bool hasAuthor = values.TryReadInteger(AuthorIdAttribute, 0, uint.MaxValue, out long authorId, required: true);
                bool hasIdx = values.TryReadInteger(IdxAttribute, 0, uint.MaxValue, out long idx, required: true);
                if (hasAuthor && hasIdx)
                {
                    staged.ParentKey = ((uint)authorId, (uint)idx);
                }
            }

            reader.Skip();
            onNextNode = true;
        }
    }

    // The text of the element that the reader is on, with the characters of text and CDATA nodes and nothing of child elements; the reader ends on its end tag.
    private static string ReadText(PptxPartReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        int depth = reader.Depth;
        var builder = new StringBuilder();
        bool onNextNode = false;
        while (onNextNode || reader.Read())
        {
            onNextNode = false;
            switch (reader.NodeType)
            {
                case XmlNodeType.EndElement when reader.Depth == depth:
                    return builder.ToString();
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    _ = builder.Append(reader.Value);
                    break;
                case XmlNodeType.Element:
                    reader.Skip();
                    onNextNode = true;
                    break;
                default:
                    break;
            }
        }

        return builder.ToString();
    }

    // ---- state ------------------------------------------------------------------------------------------------------------------------

    // What one p:cm is written with.
    private sealed record WriteItem(
        Comment Comment,
        uint AuthorId,
        uint Idx,
        uint? ParentAuthorId,
        uint? ParentIdx,
        string? DtText,
        int? Bias);

    // The time of a comment as the file wrote it: the instant it resolved to, the lexical form of dt (null when there was none) and the bias of its threading information.
    private sealed record TimeOrigin(DateTimeOffset? Created, string? DtText, int? Bias);

    // A p:cm that was read, before the comment exists: the comment cannot be made until the extension at the end of the element has said whether it is a reply and
    // which bias its time has. The holder is a comment of its own that only receives what is preserved while the element is read.
    private sealed class StagedComment
    {
        public StagedComment(Comment holder, CommentAuthor author, uint? authorKey, uint idx, uint? originalIdx)
        {
            Holder = holder;
            Author = author;
            AuthorKey = authorKey;
            Idx = idx;
            OriginalIdx = originalIdx;
        }

        public Comment Holder { get; }

        public CommentAuthor Author { get; }

        // The authorId attribute as the file has it, or null when it had none: the key under which the comment is found as the parent of a reply.
        public uint? AuthorKey { get; }

        // The index the comment has in the model, and the one the file had (null when it had none), under which it is found as a parent.
        public uint Idx { get; }

        public uint? OriginalIdx { get; }

        public Point2D? Position { get; set; }

        public string Text { get; set; } = string.Empty;

        public bool HasDt { get; init; }

        public W3cDateTime Dt { get; init; }

        public int? Bias { get; set; }

        public (uint AuthorId, uint Idx)? ParentKey { get; set; }

        public ExtensionListLayout? Layout { get; set; }
    }

    // The state of one read of the part.
    private sealed class ReadState
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly Slide _slide;
        private readonly Presentation _presentation;
        private readonly PreservedXmlRecorder _recorder;
        private readonly PptxValueReader _values;
        private readonly Dictionary<(uint AuthorId, uint Idx), Comment> _created = [];
        private readonly List<(StagedComment Staged, DateTimeOffset? Created)> _pending = [];
        private StagedComment? _current;
        private CommentAuthor? _missingAuthor;
        private bool _sawPosition;
        private bool _sawText;
        private bool _sawExtensionList;

        public ReadState(PptxReadContext context, PptxPartReader reader, Slide slide, PreservedXmlRecorder recorder)
        {
            _context = context;
            _reader = reader;
            _slide = slide;
            _presentation = slide.HomePresentation;
            _recorder = recorder;
            _values = new PptxValueReader(context, reader);
        }

        public int Count { get; private set; }

        // A child of p:cmLst: a comment is read, anything else is kept where it stands among the comments.
        public void OnListChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (string.Equals(child.Namespace, P, StringComparison.Ordinal) && string.Equals(child.LocalName, Cm, StringComparison.Ordinal))
            {
                ReadComment();
                return;
            }

            _recorder.OnUnhandledChild(in child, reader);
        }

        // After the last comment: replies whose parent came later in the file are attached, and those without a parent become top-level comments.
        public void Complete()
        {
            bool progress = true;
            while (progress && _pending.Count > 0)
            {
                progress = false;
                for (int i = 0; i < _pending.Count; i++)
                {
                    (StagedComment staged, DateTimeOffset? created) = _pending[i];
                    if (_created.TryGetValue(staged.ParentKey!.Value, out Comment? parent))
                    {
                        _pending.RemoveAt(i);
                        Create(staged, created, parent.Parent ?? parent);
                        progress = true;
                        i--;
                    }
                }
            }

            foreach ((StagedComment staged, DateTimeOffset? created) in _pending)
            {
                // The reports come after the last element, so they share one location; the key tells the comments apart.
                _reader.Report(s_invalidValue, deduplicationKey: "commentParentMissing:" + staged.Author.LegacyId?.ToString(CultureInfo.InvariantCulture) + ":" + staged.Idx.ToString(CultureInfo.InvariantCulture));
                Create(staged, created, parent: null);
            }

            _pending.Clear();
        }

        private void ReadComment()
        {
            bool hasAuthor = _values.TryReadInteger(AuthorIdAttribute, 0, uint.MaxValue, out long authorId, required: true);
            bool hasDt = _values.TryReadDateTime(DtAttribute, out W3cDateTime dt);
            bool hasIdx = _values.TryReadInteger(IdxAttribute, 0, uint.MaxValue, out long idx, required: true);

            CommentAuthor author = ResolveAuthor(hasAuthor ? (uint)authorId : null);
            uint finalIdx;
            if (hasIdx && author.LegacyIndexes.TryReserve((uint)idx))
            {
                finalIdx = (uint)idx;
            }
            else
            {
                finalIdx = author.LegacyIndexes.Allocate();
                if (hasIdx)
                {
                    _reader.Report(
                        DiagnosticDescriptors.CommentIndexRepaired,
                        deduplicationKey: "commentIndexRepaired:" + ((uint)authorId).ToString(CultureInfo.InvariantCulture) + ":" + ((uint)idx).ToString(CultureInfo.InvariantCulture));
                }
            }

            var holder = new Comment(0, author, string.Empty, CommentStorage.Legacy, null, null);
            var staged = new StagedComment(holder, author, hasAuthor ? (uint)authorId : null, finalIdx, hasIdx ? (uint)idx : null)
            {
                HasDt = hasDt,
                Dt = dt,
            };

            // The comment owns what is preserved inside its element; its unknown children all stand in front of its position, so they share one gap.
            using (PreservedXmlRecorder.FrameScope frame = _recorder.Enter(holder, static _ => 0))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is AuthorIdAttribute or DtAttribute or IdxAttribute);
                _sawPosition = false;
                _sawText = false;
                _sawExtensionList = false;
                _current = staged;
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.LegacyComments, staged, OnCommentChild);
                _current = null;
            }

            Finish(staged);
        }

        // A child of p:cm that is on its start tag: the first position, text and extension list go to their readers, every other child to the recorder.
        private void OnCommentChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            StagedComment staged = _current!;
            if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
            {
                if (!_sawPosition && string.Equals(child.LocalName, Pos, StringComparison.Ordinal))
                {
                    _sawPosition = true;
                    ReadPosition(staged);
                    return;
                }

                if (!_sawText && string.Equals(child.LocalName, TextName, StringComparison.Ordinal))
                {
                    _sawText = true;
                    staged.Text = OoxmlValues.DecodeXstring(ReadText(reader)).Value;
                    return;
                }

                if (!_sawExtensionList && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                {
                    _sawExtensionList = true;
                    staged.Layout = s_extensionList.Read(_context, reader, _recorder, P, Cm, staged);
                    return;
                }
            }

            _recorder.OnUnhandledChild(in child, reader);
        }

        // The reader is on p:pos; x and y are in eighth points.
        private void ReadPosition(StagedComment staged)
        {
            _ = _values.TryReadInteger("x", MinCoordinate, MaxCoordinate, out long x, required: true);
            _ = _values.TryReadInteger("y", MinCoordinate, MaxCoordinate, out long y, required: true);
            staged.Position = MasterUnits.ToPoint(x, y);
        }

        // The author with the legacy ID that the comment names; a placeholder when there is none (PS0707).
        private CommentAuthor ResolveAuthor(uint? id)
        {
            CommentAuthorCollection authors = _presentation.CommentAuthors;
            if (id is { } known && authors.FindByLegacyId(known) is { } found)
            {
                return found;
            }

            if (id is null && _missingAuthor is not null)
            {
                return _missingAuthor;
            }

            string key = id is { } value ? value.ToString(CultureInfo.InvariantCulture) : "missing";
            _reader.Report(DiagnosticDescriptors.CommentAuthorMissing, deduplicationKey: "commentAuthorMissing:" + key);
            uint? legacyId = id is { } declared && !authors.IsLegacyIdUsed(declared) ? declared : null;
            CommentAuthor author = authors.AddLoaded(PlaceholderAuthorName, string.Empty, legacyId, modernId: null, userId: null, providerId: null, authors.Count);
            if (legacyId is null)
            {
                _ = authors.EnsureLegacyId(author);
            }

            if (id is null)
            {
                _missingAuthor = author;
            }

            return author;
        }

        // The element is read: the time is resolved, and the comment is made now or, for a reply whose parent is not known yet, once the parent exists.
        private void Finish(StagedComment staged)
        {
            DateTimeOffset? created = ResolveCreated(staged);
            if (staged.ParentKey is { } key)
            {
                if (_created.TryGetValue(key, out Comment? parent))
                {
                    Create(staged, created, parent.Parent ?? parent);
                }
                else
                {
                    _pending.Add((staged, created));
                }

                return;
            }

            Create(staged, created, parent: null);
        }

        // SR-DOM-044: the offset of the value, else the negated bias, else none (offset zero, local time unspecified).
        private static DateTimeOffset? ResolveCreated(StagedComment staged)
        {
            if (!staged.HasDt)
            {
                return null;
            }

            W3cDateTime dt = staged.Dt;
            if (dt.HasOffset || staged.Bias is not { } bias)
            {
                return dt.Value;
            }

            // The instant is the local time plus the bias; it has to stay inside the range of a DateTimeOffset.
            long local = dt.Value.DateTime.Ticks;
            long utc = local + (bias * TimeSpan.TicksPerMinute);
            if (utc < DateTime.MinValue.Ticks || utc > DateTime.MaxValue.Ticks)
            {
                return dt.Value;
            }

            return new DateTimeOffset(dt.Value.DateTime, TimeSpan.FromMinutes(-bias));
        }

        private void Create(StagedComment staged, DateTimeOffset? created, Comment? parent)
        {
            Comment comment = parent is null
                ? _slide.Comments.AddLoaded(staged.Author, staged.Text, CommentStorage.Legacy, created, staged.Position)
                : parent.AddReplyCore(staged.Author, staged.Text, created, staged.Position);
            comment.LegacyIdx = staged.Idx;
            Count++;

            if (staged.AuthorKey is { } authorKey && staged.OriginalIdx is { } originalIdx)
            {
                _ = _created.TryAdd((authorKey, originalIdx), comment);
            }

            if (staged.HasDt || staged.Bias is not null)
            {
                s_origins.AddOrUpdate(comment, new TimeOrigin(created, staged.HasDt ? staged.Dt.ToString() : null, staged.Bias));
            }

            if (staged.Layout is { } layout)
            {
                s_layouts.AddOrUpdate(comment, layout);
            }

            // What the element preserved moves from the holder to the comment, anchors unchanged.
            if (staged.Holder.HasPreserved)
            {
                foreach (PreservedPayload payload in staged.Holder.Preserved)
                {
                    comment.Preserved.Add(payload);
                }

                _presentation.RegisterPreservedHolder(comment);
            }
        }
    }
}
