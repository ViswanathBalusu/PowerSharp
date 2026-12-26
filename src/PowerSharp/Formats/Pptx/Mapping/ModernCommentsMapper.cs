// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Maps the modern comments part of one slide (<c>/ppt/comments/modernComment_{sldId}_{n:X8}.xml</c>, <c>p188:cmLst</c>, [MS-PPTX] 2.1.5 and 5.14) to the modern
/// <see cref="Comment"/>s of the slide and back (spec 07 section 5.5, SR-DOM-051 to SR-DOM-053, SR-DOM-057; spec 21 section 4.4).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> Each <c>p188:cm</c> becomes a top-level <see cref="Comment"/> of <see cref="Slide.Comments"/> with <see cref="CommentStorage.Modern"/>: <c>id</c> is its
/// GUID, <c>authorId</c> names its <see cref="Comment.Author"/> by <see cref="CommentAuthor.ModernId"/>, <c>created</c> is <see cref="Comment.Created"/>, <c>status</c> is
/// <see cref="Comment.Status"/> (<c>active</c>, the default, <c>resolved</c> or <c>closed</c>) and <c>startDate</c>, <c>dueDate</c>, <c>assignedTo</c>, <c>complete</c> and
/// <c>title</c> are the optional attributes of the same names. <c>p188:pos@x@y</c> is <see cref="Comment.Position"/> in EMU (SR-DOM-056). <c>p188:replyLst</c> holds the
/// replies, each <c>p188:reply</c> a <see cref="Comment"/> of <see cref="Comment.Replies"/> with <c>id</c>, <c>authorId</c>, <c>status</c> and <c>created</c>. The text of
/// <c>p188:txBody</c> is <see cref="Comment.Text"/>: the text of the runs of each paragraph, the paragraphs joined by a line feed, a line break (<c>a:br</c>) read as a
/// vertical tab.
/// </para>
/// <para>
/// <b>Rich bodies (FR-DOM-171).</b> A body that plain paragraphs of the text would reproduce (an empty <c>a:bodyPr</c> and <c>a:lstStyle</c>, paragraphs of runs without
/// properties other than <c>lang="en-US"</c>, <c>dirty</c> and <c>err</c>, and no line breaks, fields, paragraph properties or extensions) is the plain form: the model keeps
/// no XML for it and the writer writes the text again as paragraphs, one <c>a:p</c> for each line, each with one run of the text of the line (an empty line has an
/// <c>a:endParaRPr</c>). Any other body, one with a language other than <c>en-US</c> included, is kept as the XML of the file in the comment's rich body and written back
/// as it was while <see cref="Comment.Text"/> is not set; setting the text replaces it with plain paragraphs. The XML of the rich bodies of a part counts against
/// <see cref="ResourceLimits.MaxPreservedBytesPerPart"/>.
/// </para>
/// <para>
/// <b>Anchors.</b> The anchor element in front of <c>p188:pos</c> (<c>pc:sldMkLst</c>, <c>ac:deMkLst</c>, <c>ac:txMkLst</c> or <c>p188:unknownAnchor</c>) is
/// <see cref="Comment.Anchor"/>, mapped by <see cref="CommentMonikerMapper"/> (SR-DOM-054, T07.16.05); its XML is kept at <see cref="Comment.AnchorXml"/> and counts against
/// <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> with the rich bodies. A shape that the slide does not have retargets the comment to the slide and reports PS0709. The
/// shapes of the slide have to be read before the part. Every modern comment is written with an anchor element: its own XML while it still maps to the anchor, otherwise
/// the moniker of the anchor, and a comment that has none gets the one of the slide.
/// </para>
/// <para>
/// <b>Repairs.</b> A missing or invalid <c>id</c> (PS0410, PS0415) and an <c>id</c> that an earlier GUID of the presentation already has (PS2109) is replaced by the next
/// deterministic GUID. An <c>authorId</c> that no author of the presentation has, or that is missing, gives the comment an author named "Unknown" with that GUID and PS0707;
/// the author is the one of every later comment with the same GUID. An unknown status token is read as <c>active</c> (PS2308). A missing or invalid <c>created</c> is
/// reported (PS0410, PS0416) and reads as <see langword="null"/>; a <c>created</c> without an offset is UTC. The part is limited to <see cref="ResourceLimits.MaxCommentsPerSlide"/>
/// comments and replies together with those the slide has already, and exceeding it fails the load (PS0511).
/// </para>
/// <para>
/// <b>Preservation.</b> Attributes that the schema does not have and children other than the ones above, in the list, a comment and a reply, are kept as preserved
/// payloads at the place they stood (FR-PPTX-100, FR-PPTX-101); the place of a child is the slot of the schema order (<c>p188:pos</c>, <c>p188:replyLst</c>, <c>p188:txBody</c>, <c>p188:extLst</c>) that follows the last mapped child in front of it, so it does not depend on which of them are written. Children of <c>p188:replyLst</c> other
/// than <c>p188:reply</c> and children of <c>p188:pos</c> are dropped. The extension list of a comment and of a reply, <c>p188:extLst</c> (its <c>ext</c> elements in the
/// PresentationML namespace, as in files of Microsoft 365, or in the namespace of the list), is kept raw at <see cref="PreservedAnchor.ExtensionList"/>; the second one
/// and the one of the list itself are kept as unknown children.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes the modern top-level comments of the slide in the order of the collection, each with its children in the order of the
/// schema (anchor, then what was preserved in front of <c>p188:pos</c>, <c>p188:pos</c>, <c>p188:replyLst</c>, <c>p188:txBody</c>, <c>p188:extLst</c>). GUIDs are written in braces and in upper case; <c>created</c>,
/// <c>startDate</c> and <c>dueDate</c> in UTC with millisecond precision and <c>Z</c> (SR-DOM-057), where <c>created</c>, which is required, falls back to the comment that a
/// reply answers, then to the modified and the created time of the presentation, then to 1980-01-01, and never to a clock; <c>status</c> is left out when it is <c>active</c>, and so are the
/// optional attributes that are <see langword="null"/>. A comment or reply without a GUID, and an author without a modern ID, get the next deterministic one; call
/// <see cref="EnsureIds(Slide)"/> before the authors part is written so that it holds every author a comment names. Strings are written as <c>ST_Xstring</c> so that a character that
/// XML forbids does not fail the save.
/// </para>
/// </remarks>
internal static class ModernCommentsMapper
{
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string PrefixP188 = "p188";
    private const string PrefixA = "a";
    private const string CommentList = "cmLst";
    private const string CommentElement = "cm";
    private const string Pos = "pos";
    private const string ReplyList = "replyLst";
    private const string ReplyElement = "reply";
    private const string TextBody = "txBody";
    private const string ActiveToken = "active";
    private const string ResolvedToken = "resolved";
    private const string ClosedToken = "closed";
    private const string UnknownAuthorName = "Unknown";

    private static readonly DateTimeOffset s_noDate = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly XNamespace s_drawingMl = PptxNames.DrawingMl;

    private static readonly PptxAttributeOrder s_commentOrder = new("id", "authorId", "status", "created", "startDate", "dueDate", "assignedTo", "complete", "title");
    private static readonly PptxAttributeOrder s_replyOrder = new("id", "authorId", "status", "created");
    private static readonly PptxAttributeOrder s_posOrder = new("x", "y");

    // The children of the list, of a comment and of a reply are dispatched by the callbacks of the read state.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // The XML of a body is well-formed, was read under the limits of the part and has no document type declaration; it is read again to take its text.
    private static readonly XmlReaderSettings s_bodySettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    /// <summary>Tells whether a slide has a comment that the modern comments part would hold: a top-level comment stored as <see cref="CommentStorage.Modern"/>.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns><see langword="true"/> when at least one comment of the slide is modern.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    public static bool HasComments(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        foreach (Comment comment in slide.Comments)
        {
            if (comment.Storage == CommentStorage.Modern)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives the modern comments of a slide and their replies a GUID where they have none, and their authors a modern ID (spec 07 section 6.8, SR-DOM-057), so that the
    /// authors part, which is written from the authors, holds every author that the comments part names. <see cref="Write"/> does it too; the call is idempotent.
    /// </summary>
    /// <param name="slide">The slide.</param>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    public static void EnsureIds(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        Presentation presentation = slide.HomePresentation;
        foreach (Comment comment in slide.Comments)
        {
            if (comment.Storage != CommentStorage.Modern)
            {
                continue;
            }

            EnsureIds(presentation, comment);
            foreach (Comment reply in comment.Replies)
            {
                EnsureIds(presentation, reply);
            }
        }
    }

    /// <summary>Reads the modern comments part of a slide into <see cref="Slide.Comments"/> (SR-DOM-051 to SR-DOM-053).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element. On return it is on the end tag of the root, or on the root when it is empty.</param>
    /// <param name="slide">The slide whose <see cref="Slide.Comments"/> receive the comments, after those it has; the authors of the presentation resolve the author IDs.</param>
    /// <param name="recorder">The recorder of the part, whose current target receives what belongs to the list itself; the comments and replies get frames of their own.</param>
    /// <returns>The number of top-level comments added.</returns>
    /// <remarks>A root element that is not <c>p188:cmLst</c> is reported with PS2108 and nothing is read; the caller keeps the part as an unknown part.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="Primitives.Diagnostics.ResourceLimitExceededException">The slide would have more comments than <see cref="ResourceLimits.MaxCommentsPerSlide"/>, or the rich bodies of the part are larger than <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> (PS0511).</exception>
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

        if (!string.Equals(reader.NamespaceURI, P188, StringComparison.Ordinal) || !string.Equals(reader.LocalName, CommentList, StringComparison.Ordinal))
        {
            reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
            return 0;
        }

        // The list has no attribute in the schema: whatever is there is kept.
        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
        var state = new ReadState(context, reader, slide, recorder);
        _ = s_noRows.ReadChildren(context, reader, PartKind.ModernComments, slide, state.OnListChild);
        return state.TopLevelCount;
    }

    /// <summary>Writes the modern comments part of a slide (SR-DOM-051 to SR-DOM-053, SR-DOM-057): the root element and an element for each modern top-level comment.</summary>
    /// <param name="writer">The writer of the part, whose root has not been started. It is completed.</param>
    /// <param name="emitter">The emitter of the part, which writes the preserved payloads and starts the root.</param>
    /// <param name="slide">The slide whose modern comments are written.</param>
    /// <param name="partNode">The node that holds what was preserved on the list itself (the target of the recorder of the read), or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="emitter"/> or <paramref name="slide"/> is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, PreservedXmlEmitter emitter, Slide slide, ModelNode? partNode = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(slide);

        EnsureIds(slide);
        var written = new List<Comment>();
        bool needsDrawingMl = false;
        foreach (Comment comment in slide.Comments)
        {
            if (comment.Storage != CommentStorage.Modern)
            {
                continue;
            }

            written.Add(comment);
            _ = emitter.Plan(comment);
            needsDrawingMl |= comment.RichBodyXml is null;
            foreach (Comment reply in comment.Replies)
            {
                _ = emitter.Plan(reply);
                needsDrawingMl |= reply.RichBodyXml is null;
            }
        }

        if (partNode is not null)
        {
            _ = emitter.Plan(partNode);
        }

        var namespaces = new NamespaceOrder(PrefixP188, P188);
        if (needsDrawingMl)
        {
            _ = namespaces.UseKnown(PrefixA);
        }

        emitter.StartRoot(writer, CommentList, namespaces);
        if (partNode is not null)
        {
            _ = emitter.WriteAttributes(writer.Writer, partNode);
        }

        for (int i = 0; i < written.Count; i++)
        {
            if (partNode is not null)
            {
                _ = emitter.WriteGap(writer.Writer, partNode, i);
            }

            WriteComment(writer, emitter, slide, written[i]);
        }

        if (partNode is not null)
        {
            _ = emitter.WriteGap(writer.Writer, partNode, written.Count);
        }

        writer.EndElement();
        writer.Complete();
    }

    private static void EnsureIds(Presentation presentation, Comment comment)
    {
        comment.ModernId ??= presentation.Ids.NewCommentId();
        _ = presentation.CommentAuthors.EnsureModernId(comment.Author);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    private static void WriteComment(PptxXmlWriter writer, PreservedXmlEmitter emitter, Slide slide, Comment comment)
    {
        writer.StartElement(PrefixP188, CommentElement, s_commentOrder);
        writer.WriteGuid("id", comment.ModernId!.Value);
        writer.WriteGuid("authorId", comment.Author.ModernId!.Value);
        writer.WriteAttribute("status", StatusToken(comment.Status ?? CommentStatus.Active), omitWhen: ActiveToken);
        WriteDate(writer, "created", CreatedOf(slide.Presentation, comment));
        WriteDate(writer, "startDate", comment.StartDate);
        WriteDate(writer, "dueDate", comment.DueDate);
        if (comment.AssignedTo is { } assignedTo)
        {
            writer.WriteAttribute("assignedTo", OoxmlValues.EncodeXstring(assignedTo));
        }

        if (comment.Complete is { } complete)
        {
            // s:ST_PositiveFixedPercentage, a percent string in both conformance classes ([MS-PPTX] 2.16.3.3).
            writer.WriteAttribute("complete", string.Create(CultureInfo.InvariantCulture, $"{complete}%"));
        }

        if (comment.Title is { } title)
        {
            writer.WriteAttribute("title", OoxmlValues.EncodeXstring(title));
        }

        _ = emitter.WriteAttributes(writer.Writer, comment);

        // The anchor is the first child of the schema; it has no slot, and what was preserved in front of the position follows it.
        CommentMonikerMapper.Write(writer, slide, comment);

        // The slots of the known children in schema order: pos 0, replyLst 1, txBody 2, extLst 3. The preserved children go in the gap in front of the slot
        // they stood in front of when they were read (FR-PPTX-100), whether the child of the slot is written or not; gap 4 is behind the extension list.
        _ = emitter.WriteGap(writer.Writer, comment, 0);
        if (comment.Position is { } position)
        {
            writer.StartElement(PrefixP188, Pos, s_posOrder);
            writer.WriteCoordinate("x", position.X, CoordinateType.Coordinate);
            writer.WriteCoordinate("y", position.Y, CoordinateType.Coordinate);
            writer.EndElement();
        }

        _ = emitter.WriteGap(writer.Writer, comment, 1);
        if (comment.Replies.Count > 0)
        {
            writer.StartElement(PrefixP188, ReplyList);
            foreach (Comment reply in comment.Replies)
            {
                WriteReply(writer, emitter, slide.Presentation, reply);
            }

            writer.EndElement();
        }

        _ = emitter.WriteGap(writer.Writer, comment, 2);
        WriteBody(writer, comment);
        _ = emitter.WriteGap(writer.Writer, comment, 3);
        if (HasWrittenExtensions(comment))
        {
            WriteExtensions(writer, emitter, comment);
        }

        _ = emitter.WriteGap(writer.Writer, comment, 4);

        writer.EndElement();
    }

    private static void WriteReply(PptxXmlWriter writer, PreservedXmlEmitter emitter, Presentation? presentation, Comment reply)
    {
        writer.StartElement(PrefixP188, ReplyElement, s_replyOrder);
        writer.WriteGuid("id", reply.ModernId!.Value);
        writer.WriteGuid("authorId", reply.Author.ModernId!.Value);
        writer.WriteAttribute("status", StatusToken(reply.Status ?? CommentStatus.Active), omitWhen: ActiveToken);
        WriteDate(writer, "created", CreatedOf(presentation, reply));
        _ = emitter.WriteAttributes(writer.Writer, reply);

        // The slots: txBody 0, extLst 1; gap 2 is behind the extension list.
        _ = emitter.WriteGap(writer.Writer, reply, 0);
        WriteBody(writer, reply);
        _ = emitter.WriteGap(writer.Writer, reply, 1);
        if (HasWrittenExtensions(reply))
        {
            WriteExtensions(writer, emitter, reply);
        }

        _ = emitter.WriteGap(writer.Writer, reply, 2);

        writer.EndElement();
    }

    private static void WriteExtensions(PptxXmlWriter writer, PreservedXmlEmitter emitter, Comment comment)
    {
        writer.StartElement(PrefixP188, PptxNames.ExtLst);
        _ = emitter.WriteExtensions(writer.Writer, comment);
        writer.EndElement();
    }

    // The body of the file while the text is unchanged, otherwise plain paragraphs of the text (FR-DOM-171).
    private static void WriteBody(PptxXmlWriter writer, Comment comment)
    {
        if (comment.RichBodyXml is { } rich)
        {
            writer.Writer.WriteRaw(rich);
            return;
        }

        writer.StartElement(PrefixP188, TextBody);
        writer.StartElement(PrefixA, "bodyPr");
        writer.EndElement();
        writer.StartElement(PrefixA, "lstStyle");
        writer.EndElement();
        string text = comment.Text;
        int start = 0;
        while (true)
        {
            int end = text.IndexOf('\n', start);
            string line = end < 0 ? text[start..] : text[start..end];
            if (line.Length > 0 && line[^1] == '\r')
            {
                line = line[..^1];
            }

            WriteParagraph(writer, line);
            if (end < 0)
            {
                break;
            }

            start = end + 1;
        }

        writer.EndElement();
    }

    private static void WriteParagraph(PptxXmlWriter writer, string line)
    {
        writer.StartElement(PrefixA, "p");
        if (line.Length == 0)
        {
            writer.StartElement(PrefixA, "endParaRPr");
            writer.WriteAttribute("lang", "en-US");
            writer.EndElement();
        }
        else
        {
            writer.StartElement(PrefixA, "r");
            writer.StartElement(PrefixA, "rPr");
            writer.WriteAttribute("lang", "en-US");
            writer.EndElement();
            writer.StartElement(PrefixA, "t");
            writer.WriteText(OoxmlValues.EncodeXstring(line));
            writer.EndElement();
            writer.EndElement();
        }

        writer.EndElement();
    }

    // The attribute is required ([MS-PPTX] CT_Comment and CT_CommentReply), and ODF and PPT have comments without a date. A save invents no time and does not ask a clock (IR-ARC-009),
    // so that the date is the nearest one that the document knows: of the comment that a reply answers, else of the document, else the fixed one of the entries of a package.
    private static DateTimeOffset CreatedOf(Presentation? presentation, Comment comment)
    {
        CoreProperties? core = presentation?.Properties.Core;
        return comment.Created ?? comment.Parent?.Created ?? core?.Modified ?? core?.Created ?? s_noDate;
    }

    private static void WriteDate(PptxXmlWriter writer, string name, DateTimeOffset? value)
    {
        if (value is { } date)
        {
            writer.WriteAttribute(name, date.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        }
    }

    private static string StatusToken(CommentStatus status)
    {
        return status switch
        {
            CommentStatus.Resolved => ResolvedToken,
            CommentStatus.Closed => ClosedToken,
            _ => ActiveToken,
        };
    }

    // Whether the node keeps an extension that the emitter writes (OOXML text).
    private static bool HasWrittenExtensions(Comment comment)
    {
        if (!comment.HasPreserved)
        {
            return false;
        }

        foreach (PreservedPayload payload in comment.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList))
        {
            if (payload.Format == PreservedFormat.Ooxml && payload.Text is not null)
            {
                return true;
            }
        }

        return false;
    }

    // ---- bodies -----------------------------------------------------------------------------------------------------------------------

    // The text of a p188:txBody, and whether plain paragraphs of that text reproduce the body (see the remarks of the class).
    private static (string Text, bool IsPlain) AnalyzeBody(string xml)
    {
        using var input = new StringReader(xml);
        using var xmlReader = XmlReader.Create(input, s_bodySettings);
        var root = XElement.Load(xmlReader);
        var text = new StringBuilder();
        bool plain = true;
        bool first = true;
        foreach (XNode node in root.Nodes())
        {
            if (node is XText characters)
            {
                plain &= string.IsNullOrWhiteSpace(characters.Value);
            }
            else if (node is XElement element)
            {
                if (element.Name == s_drawingMl + "p")
                {
                    if (!first)
                    {
                        _ = text.Append('\n');
                    }

                    first = false;
                    plain &= AppendParagraph(element, text);
                }
                else if (element.Name == s_drawingMl + "bodyPr" || element.Name == s_drawingMl + "lstStyle")
                {
                    plain &= !HasAttributes(element) && element.FirstNode is null;
                }
                else
                {
                    plain = false;
                }
            }
        }

        return (text.ToString(), plain);
    }

    // Appends the text of the runs of a paragraph and tells whether the paragraph is plain.
    private static bool AppendParagraph(XElement paragraph, StringBuilder text)
    {
        bool plain = true;
        foreach (XNode node in paragraph.Nodes())
        {
            if (node is XText characters)
            {
                plain &= string.IsNullOrWhiteSpace(characters.Value);
            }
            else if (node is XElement element)
            {
                if (element.Name == s_drawingMl + "r")
                {
                    plain &= AppendRun(element, text);
                }
                else if (element.Name == s_drawingMl + "endParaRPr")
                {
                    plain &= IsPlainRunProperties(element);
                }
                else if (element.Name == s_drawingMl + "br")
                {
                    _ = text.Append('\v');
                    plain = false;
                }
                else
                {
                    // A field has text of its own; paragraph properties and anything else have none.
                    if (element.Name == s_drawingMl + "fld")
                    {
                        AppendRunText(element, text);
                    }

                    plain = false;
                }
            }
        }

        return plain;
    }

    private static bool AppendRun(XElement run, StringBuilder text)
    {
        bool plain = true;
        foreach (XNode node in run.Nodes())
        {
            if (node is XText characters)
            {
                plain &= string.IsNullOrWhiteSpace(characters.Value);
            }
            else if (node is XElement element)
            {
                if (element.Name == s_drawingMl + "rPr")
                {
                    plain &= IsPlainRunProperties(element);
                }
                else if (element.Name == s_drawingMl + "t")
                {
                    string value = OoxmlValues.DecodeXstring(element.Value).Value;
                    _ = text.Append(value);

                    // A line feed inside a run would be a paragraph break of the plain form.
                    plain &= value.AsSpan().IndexOfAny('\n', '\r') < 0;
                }
                else
                {
                    plain = false;
                }
            }
        }

        return plain;
    }

    private static void AppendRunText(XElement container, StringBuilder text)
    {
        foreach (XElement element in container.Elements(s_drawingMl + "t"))
        {
            _ = text.Append(OoxmlValues.DecodeXstring(element.Value).Value);
        }
    }

    // Run properties that the plain form reproduces: the language of the writer and the spelling state, nothing else.
    private static bool IsPlainRunProperties(XElement properties)
    {
        if (properties.FirstNode is not null)
        {
            return false;
        }

        foreach (XAttribute attribute in properties.Attributes())
        {
            if (attribute.IsNamespaceDeclaration)
            {
                continue;
            }

            string name = attribute.Name.LocalName;
            bool known = attribute.Name.NamespaceName.Length == 0
                && (name is "dirty" or "err" || (name == "lang" && string.Equals(attribute.Value, "en-US", StringComparison.Ordinal)));
            if (!known)
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasAttributes(XElement element)
    {
        foreach (XAttribute attribute in element.Attributes())
        {
            if (!attribute.IsNamespaceDeclaration)
            {
                return true;
            }
        }

        return false;
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    // The state of one read of the part.
    private sealed class ReadState
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly Slide _slide;
        private readonly Presentation _presentation;
        private readonly PreservedXmlRecorder _recorder;
        private readonly PptxValueReader _values;
        private long _count;
        private long _richBytes;
        private CommentAuthor? _unnamedAuthor;

        public ReadState(PptxReadContext context, PptxPartReader reader, Slide slide, PreservedXmlRecorder recorder)
        {
            _context = context;
            _reader = reader;
            _slide = slide;
            _presentation = slide.HomePresentation;
            _recorder = recorder;
            _values = new PptxValueReader(context, reader);
            foreach (Comment unused in slide.Comments.EnumerateDepthFirst())
            {
                _count++;
            }
        }

        public int TopLevelCount { get; private set; }

        // A child of p188:cmLst: a comment is read, anything else is kept where it stands among the comments.
        public void OnListChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (string.Equals(child.Namespace, P188, StringComparison.Ordinal) && string.Equals(child.LocalName, CommentElement, StringComparison.Ordinal))
            {
                ReadComment();
                return;
            }

            _recorder.OnUnhandledChild(in child, reader);
        }

        // A percent string, of which the model keeps the whole percent. Earlier versions of PowerSharp wrote the number without the sign.
        private int? ReadComplete()
        {
            if (_values.TryReadString("complete", out string? text) && text.AsSpan().TrimEnd().EndsWith("%", StringComparison.Ordinal))
            {
                return _values.TryReadPercentage("complete", PercentageType.PositiveFixedPercentage, out Ratio ratio) ? (int)Math.Round(ratio.Units / 1000m, MidpointRounding.AwayFromZero) : null;
            }

            return _values.TryReadInteger("complete", 0, 100, out long number) ? (int)number : null;
        }

        private void ReadComment()
        {
            Count();
            CommonValues values = ReadCommonValues();
            Comment comment = _slide.Comments.AddLoaded(values.Author, string.Empty, CommentStorage.Modern, values.Created, position: null);
            comment.ModernId = values.Id;
            ApplyStatus(comment, values.Status);
            TopLevelCount++;

            DateTimeOffset? startDate = ReadOptionalDate("startDate");
            DateTimeOffset? dueDate = ReadOptionalDate("dueDate");
            string? assignedTo = _values.TryReadString("assignedTo", out string? readAssignedTo) ? readAssignedTo : null;
            int? complete = ReadComplete();
            string? title = _values.TryReadString("title", out string? readTitle) ? readTitle : null;
            comment.StartDate = startDate;
            comment.DueDate = dueDate;
            comment.AssignedTo = assignedTo;
            comment.Complete = complete;
            comment.Title = title;

            // The comment owns what is preserved inside its element.
            var element = new ElementState(this, comment);
            using (PreservedXmlRecorder.FrameScope frame = _recorder.Enter(comment, element.GapOf))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is "id" or "authorId" or "status" or "created" or "startDate" or "dueDate" or "assignedTo" or "complete" or "title");
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.ModernComments, comment, element.OnCommentChild);
            }

            if (comment.HasPreserved)
            {
                _presentation.RegisterPreservedHolder(comment);
            }
        }

        private void ReadReply(Comment parent)
        {
            Count();
            CommonValues values = ReadCommonValues();
            Comment reply = parent.AddReplyCore(values.Author, string.Empty, values.Created, position: null);
            reply.ModernId = values.Id;
            ApplyStatus(reply, values.Status);

            var element = new ElementState(this, reply);
            using (PreservedXmlRecorder.FrameScope frame = _recorder.Enter(reply, element.GapOf))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is "id" or "authorId" or "status" or "created");
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.ModernComments, reply, element.OnReplyChild);
            }

            if (reply.HasPreserved)
            {
                _presentation.RegisterPreservedHolder(reply);
            }
        }

        // The attributes that a comment and a reply share, read from the element the reader is on.
        private CommonValues ReadCommonValues()
        {
            bool hasId = _values.TryReadGuid("id", out Guid id, required: true);
            Guid commentId = hasId && _presentation.Ids.TryReserveGuid(id) ? id : NewCommentId(hasId);
            bool hasAuthor = _values.TryReadGuid("authorId", out Guid authorId, required: true);
            CommentAuthor author = ResolveAuthor(hasAuthor, authorId);
            CommentStatus status = ReadStatus();
            DateTimeOffset? created = ReadOptionalDate("created", required: true);
            return new CommonValues(commentId, author, status, created);
        }

        // A GUID that was missing is replaced silently after PS0410; one that an earlier GUID of the presentation had is reported.
        private Guid NewCommentId(bool wasDeclared)
        {
            if (wasDeclared)
            {
                _reader.Report(DiagnosticDescriptors.IdListDuplicate);
            }

            Guid id = _presentation.Ids.NewCommentId();
            _ = _presentation.Ids.TryReserveGuid(id);
            return id;
        }

        private CommentAuthor ResolveAuthor(bool hasId, Guid id)
        {
            CommentAuthorCollection authors = _presentation.CommentAuthors;
            if (hasId && authors.FindByModernId(id) is { } known)
            {
                return known;
            }

            _reader.Report(DiagnosticDescriptors.CommentAuthorMissing, default, hasId ? "author:" + id.ToString("D", CultureInfo.InvariantCulture) : "author:none");
            if (hasId && !authors.IsModernIdUsed(id))
            {
                return authors.AddLoaded(UnknownAuthorName, string.Empty, legacyId: null, id, userId: null, providerId: null, authors.Count);
            }

            if (_unnamedAuthor is null || !authors.Contains(_unnamedAuthor))
            {
                _unnamedAuthor = authors.AddLoaded(UnknownAuthorName, string.Empty, legacyId: null, modernId: null, userId: null, providerId: null, authors.Count);
                _ = authors.EnsureModernId(_unnamedAuthor);
            }

            return _unnamedAuthor;
        }

        private CommentStatus ReadStatus()
        {
            if (!_values.TryReadString("status", out string? token) || token.Length == 0)
            {
                return CommentStatus.Active;
            }

            switch (token)
            {
                case ActiveToken:
                    return CommentStatus.Active;
                case ResolvedToken:
                    return CommentStatus.Resolved;
                case ClosedToken:
                    return CommentStatus.Closed;
                default:
                    _reader.Report(DiagnosticDescriptors.InvalidAttributeValueIgnored, default, "status:" + token);
                    return CommentStatus.Active;
            }
        }

        // A date attribute: a time without an offset is UTC, as the offset of a parsed value is zero then.
        private DateTimeOffset? ReadOptionalDate(string attribute, bool required = false)
        {
            return _values.TryReadDateTime(attribute, out W3cDateTime value, required) ? value.Value : null;
        }

        private static void ApplyStatus(Comment comment, CommentStatus status)
        {
            if (status != CommentStatus.Active)
            {
                comment.Status = status;
            }
        }

        // Counts a comment or a reply against the limit of the slide.
        private void Count()
        {
            _count++;
            long limit = _context.Scope.Limits.MaxCommentsPerSlide;
            if (_count > limit)
            {
                _context.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxCommentsPerSlide, limit, _count, _reader.CurrentLocation());
            }
        }

        // Keeps the XML of a rich body and counts it against the limit of the part.
        private void KeepRichBody(Comment comment, string xml)
        {
            CountKeptXml(xml);
            comment.RichBodyXml = xml;
        }

        // Reads the anchor element the reader is on: the XML is kept, the anchor is mapped, and a shape that the slide lacks retargets the comment to the slide (PS0709).
        private void ReadAnchor(Comment comment, PptxPartReader reader)
        {
            string xml = reader.ReadRawElement(out _);
            CountKeptXml(xml);
            CommentMonikerRead anchor = CommentMonikerMapper.Read(xml, _slide);
            comment.AnchorXml = xml;
            comment.ReplaceAnchor(anchor.Anchor);
            if (anchor.Retargeted)
            {
                reader.Report(DiagnosticDescriptors.CommentAnchorRetargeted, default, "commentAnchorRetargeted:" + comment.RefNumber.ToString(CultureInfo.InvariantCulture));
            }
        }

        // Counts kept XML (the rich bodies and the anchors) against the limit of the part.
        private void CountKeptXml(string xml)
        {
            long limit = _context.Scope.Limits.MaxPreservedBytesPerPart;
            _richBytes += Encoding.UTF8.GetByteCount(xml);
            if (_richBytes > limit)
            {
                _context.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxPreservedBytesPerPart, limit, _richBytes, _reader.CurrentLocation());
            }
        }

        private readonly record struct CommonValues(Guid Id, CommentAuthor Author, CommentStatus Status, DateTimeOffset? Created);

        // The children of one comment or reply that is being read, and which of them were seen.
        private sealed class ElementState
        {
            private readonly ReadState _owner;
            private readonly Comment _node;
            private readonly bool _isReply;
            private bool _sawAnchor;
            private bool _sawPosition;
            private bool _sawReplies;
            private bool _sawBody;
            private bool _sawExtensions;
            private int _gap;

            public ElementState(ReadState owner, Comment node)
            {
                _owner = owner;
                _node = node;
                _isReply = node.Parent is not null;
            }

            // The gap of a child that is not mapped: in front of the slot after the last mapped child that was read (see the write).
            public int GapOf(int childIndex)
            {
                return _gap;
            }

            // A child of p188:cm: the anchor and the first pos, replyLst, txBody and extLst are read; everything else goes to the recorder.
            public void OnCommentChild(in PptxUnhandledChild child, PptxPartReader reader)
            {
                // The first anchor element in front of the other children is the anchor of the comment; a later one is not content of the schema and is kept.
                if (!_sawAnchor && !_sawPosition && !_sawReplies && !_sawBody && !_sawExtensions && CommentMonikerMapper.IsAnchorElement(child.Namespace, child.LocalName))
                {
                    _sawAnchor = true;
                    _owner.ReadAnchor(_node, reader);
                    return;
                }

                if (string.Equals(child.Namespace, P188, StringComparison.Ordinal))
                {
                    if (!_sawPosition && string.Equals(child.LocalName, Pos, StringComparison.Ordinal))
                    {
                        _sawPosition = true;
                        _gap = Math.Max(_gap, 1);
                        if (_owner._values.TryReadPoint2D("x", "y", out Point2D position, required: true))
                        {
                            _node.Position = position;
                        }

                        return;
                    }

                    if (!_sawReplies && string.Equals(child.LocalName, ReplyList, StringComparison.Ordinal))
                    {
                        _sawReplies = true;
                        _gap = Math.Max(_gap, 2);
                        _ = s_noRows.ReadChildren(_owner._context, reader, PartKind.ModernComments, _node, OnReplyListChild);
                        return;
                    }
                }

                OnSharedChild(in child, reader);
            }

            // A child of p188:reply: the first txBody and extLst are read; everything else goes to the recorder.
            public void OnReplyChild(in PptxUnhandledChild child, PptxPartReader reader)
            {
                OnSharedChild(in child, reader);
            }

            // A child of p188:replyLst: a reply is read, anything else is not content of the schema and is dropped.
            private void OnReplyListChild(in PptxUnhandledChild child, PptxPartReader reader)
            {
                if (string.Equals(child.Namespace, P188, StringComparison.Ordinal) && string.Equals(child.LocalName, ReplyElement, StringComparison.Ordinal))
                {
                    _owner.ReadReply(_node);
                }
            }

            private void OnSharedChild(in PptxUnhandledChild child, PptxPartReader reader)
            {
                if (string.Equals(child.Namespace, P188, StringComparison.Ordinal))
                {
                    if (!_sawBody && string.Equals(child.LocalName, TextBody, StringComparison.Ordinal))
                    {
                        _sawBody = true;
                        _gap = Math.Max(_gap, _isReply ? 1 : 3);
                        ReadBody(reader);
                        return;
                    }

                    if (!_sawExtensions && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                    {
                        _sawExtensions = true;
                        _gap = Math.Max(_gap, _isReply ? 2 : 4);
                        _ = s_noRows.ReadChildren(_owner._context, reader, PartKind.ModernComments, _node, OnExtensionListChild);
                        return;
                    }
                }

                _owner._recorder.OnUnhandledChild(in child, reader);
            }

            private void ReadBody(PptxPartReader reader)
            {
                string xml = reader.ReadRawElement(out _);
                (string text, bool plain) = AnalyzeBody(xml);
                _node.Text = text;
                if (!plain)
                {
                    _owner.KeepRichBody(_node, xml);
                }
            }

            // A child of the extension list: an ext, in either namespace, is kept raw; anything else is not content of the schema and is dropped.
            private void OnExtensionListChild(in PptxUnhandledChild child, PptxPartReader reader)
            {
                if (string.Equals(child.LocalName, PptxNames.Ext, StringComparison.Ordinal)
                    && (string.Equals(child.Namespace, PptxNames.PresentationMl, StringComparison.Ordinal) || string.Equals(child.Namespace, P188, StringComparison.Ordinal)))
                {
                    _ = _owner._recorder.RecordExtension();
                }
            }
        }
    }
}
