// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Reads the element that holds the list style of a text body (<c>a:lstStyle</c>) into <paramref name="target"/>: the seam through which the mapper of list styles (T11.04.01)
/// serves <see cref="TextBodyReader"/>.
/// </summary>
/// <param name="context">The read context of the load.</param>
/// <param name="reader">The reader, on the start tag of <c>a:lstStyle</c>. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
/// <param name="recorder">The recorder of the part, or <see langword="null"/>.</param>
/// <param name="target">The list style of the body, which declares nothing yet.</param>
internal delegate void ListStyleElementReader(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder, ListStyle target);

/// <summary>
/// What <see cref="TextBodyReader.Read"/> read that the text model cannot hold, for <see cref="TextBodyWriter.Write"/>: the caller that owns the body keeps it with the body
/// (AP2), as it keeps the result of the shape-tree read.
/// </summary>
internal sealed class TextBodyReadResult
{
    private readonly HashSet<ModelNode> _present;
    private readonly Dictionary<RunProperties, RunPropertiesReadResult> _hyperlinkExtensions;

    internal TextBodyReadResult(
        HashSet<ModelNode> present,
        Dictionary<RunProperties, RunPropertiesReadResult> hyperlinkExtensions)
    {
        _present = present;
        _hyperlinkExtensions = hyperlinkExtensions;
    }

    /// <summary>Gets the result of a body that was not read: no element present in a source, no hyperlink extensions.</summary>
    public static TextBodyReadResult None { get; } = new(new HashSet<ModelNode>(ReferenceEqualityComparer.Instance), new Dictionary<RunProperties, RunPropertiesReadResult>(ReferenceEqualityComparer.Instance));

    /// <summary>Creates the result of a body that is cloned, which <see cref="CopyNode"/> fills.</summary>
    /// <returns>An empty result.</returns>
    internal static TextBodyReadResult Create()
    {
        return new TextBodyReadResult(new HashSet<ModelNode>(ReferenceEqualityComparer.Instance), new Dictionary<RunProperties, RunPropertiesReadResult>(ReferenceEqualityComparer.Instance));
    }

    /// <summary>Takes over what another result holds for a node, for the clone of the node.</summary>
    /// <param name="read">The result of the body that was cloned.</param>
    /// <param name="source">The node of that body.</param>
    /// <param name="clone">The node of the body of this result.</param>
    internal void CopyNode(TextBodyReadResult read, ModelNode source, ModelNode clone)
    {
        if (read._present.Contains(source))
        {
            _ = _present.Add(clone);
        }

        if (source is RunProperties from && clone is RunProperties to && read._hyperlinkExtensions.TryGetValue(from, out RunPropertiesReadResult extensions))
        {
            _hyperlinkExtensions[to] = extensions;
        }
    }

    /// <summary>
    /// Tells whether the optional element of a node was in the source, so that the writer writes it back even when it declares nothing (SR-TXT-122): the
    /// <see cref="ParagraphProperties"/> of an <c>a:pPr</c>, the <see cref="RunProperties"/> of an <c>a:rPr</c> or <c>a:endParaRPr</c>, and a <see cref="TextField"/> whose
    /// <c>a:t</c> was there. Nodes are compared by reference.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when the element was present.</returns>
    public bool WasPresent(ModelNode node)
    {
        return _present.Contains(node);
    }

    /// <summary>Gets the extensions of the hyperlinks of run properties that <see cref="RunPropertiesReader.Read"/> returned (compared by reference), or none.</summary>
    /// <param name="properties">The run properties of a run, line break, field or paragraph end.</param>
    /// <returns>The extensions, or <see langword="default"/>.</returns>
    public RunPropertiesReadResult HyperlinkExtensionsOf(RunProperties properties)
    {
        return _hyperlinkExtensions.TryGetValue(properties, out RunPropertiesReadResult result) ? result : default;
    }
}

/// <summary>
/// Reads <c>p:txBody</c> and <c>a:txBody</c> (<c>CT_TextBody</c>) with their paragraphs and inline items into a <see cref="TextBody"/> (spec 11 section 5.4, SR-TXT-001,
/// SR-TXT-120 to SR-TXT-131).
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> <see cref="Read"/> is called with the reader on the start tag of the text body, whatever its name and namespace, and returns with the reader on its end
/// tag, or on its start tag when the element is empty. The body is new and detached, with <see cref="TextBody.IsLayoutDirty"/> cleared; the caller stores it in its owner.
/// </para>
/// <para>
/// <b>Body.</b> <c>a:bodyPr</c> is read with <see cref="BodyPropertiesReader"/>, and a body without it is repaired with empty properties and PS1101 (SR-TXT-001). <c>a:lstStyle</c> is
/// read by the <see cref="ListStyleElementReader"/> that the caller passes (T11.04.01); without one, its attributes and children are kept as raw XML on
/// <see cref="TextBody.ListStyle"/>, all in front of its first child, and are written back as they were. A body without <c>a:p</c> keeps one empty paragraph and reports PS1101
/// (SR-TXT-121). A second <c>a:bodyPr</c> or <c>a:lstStyle</c> is dropped with PS1103.
/// </para>
/// <para>
/// <b>Paragraphs.</b> <c>a:pPr</c> is read with <see cref="ParagraphPropertiesReader"/> (its <c>a:defRPr</c> through <see cref="RunPropertiesReader.CreateElementReader"/>),
/// <c>a:endParaRPr</c> with <see cref="RunPropertiesReader"/> into <see cref="Paragraph.EndProperties"/> (SR-TXT-129); a second one of either is dropped with PS1103. Whether each was
/// present is kept in <see cref="TextBodyReadResult.WasPresent"/>, so that it is written back even when it declares nothing (SR-TXT-122). The inline items are read in document order
/// (SR-TXT-131): <c>a:r</c> a <see cref="Run"/> (SR-TXT-123; a missing <c>a:t</c> reads as empty text with PS1103), <c>a:br</c> a <see cref="LineBreak"/> (SR-TXT-126), <c>a:fld</c> a
/// <see cref="TextField"/> (SR-TXT-127), <c>a14:m</c> a <see cref="MathItem"/> that holds the math and the element as read (SR-TXT-130, <see cref="MathReader"/>), and any other element a <see cref="PreservedInline"/> that
/// holds it verbatim at its position (FR-TXT-013), which needs a recorder and is dropped without one.
/// </para>
/// <para>
/// <b>Text.</b> The content of <c>a:t</c> is read with every white-space character kept, whatever <c>xml:space</c> says (SR-TXT-124). CR, LF, CRLF, U+2028 and U+2029 inside it (and
/// U+000B, which only a damaged part can hold) end the text there: what follows becomes a <see cref="LineBreak"/> and a further run with copies of the run properties, and PS1105 is
/// reported (SR-TXT-125). An empty segment adds no run, except the first, which keeps the run element and what was preserved on it. In a field, the first segment is the cached text
/// and the rest follows the field as breaks and runs. A character that the text model refuses and the XML reader let through becomes U+FFFD with PS1103. The text of runs and
/// fields counts against <c>MaxTextLength</c> per body, and a body above it fails the load with the limit failure of chapter 05.
/// </para>
/// <para>
/// <b>Fields.</b> <c>@id</c> is read as an <c>ST_Guid</c> in braces, in either case. A missing or malformed id is reported with PS1107 and the field is created without one, so that it
/// takes the next GUID of the deterministic generator of the presentation it comes into (FR-TXT-011, SR-TXT-128). A missing <c>@type</c> is a type with an empty token
/// (SR-TXT-128). <c>a:fld/a:pPr</c> becomes <see cref="TextField.ParagraphProperties"/>.
/// </para>
/// <para>
/// <b>Preservation.</b> Unknown attributes and children of <c>txBody</c>, <c>a:p</c>, <c>a:r</c>, <c>a:br</c> and <c>a:fld</c> are kept on their nodes at the position among the
/// mapped children where they stood (SR-TXT-163, SR-TXT-164): the known children of a body are its paragraphs, those of a paragraph are its inline items (an unknown child of
/// <c>a:p</c> is itself an item), those of a run, break or field are its property and text elements. Content that markup compatibility leaves out is anchored the same way. An
/// <c>mc:AlternateContent</c> block among the items of <c>a:p</c> is kept with all its branches, and the items of its selected branch are bound to it so that it is written once
/// (SR-TXT-165, <see cref="TextPreservation"/>). All of this needs a recorder and is dropped without one.
/// </para>
/// </remarks>
internal static class TextBodyReader
{
    private const string BodyPr = "bodyPr";
    private const string LstStyle = "lstStyle";
    private const string ParagraphName = "p";
    private const string TextName = "t";

    /// <summary>Reads the text body that the reader is on.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>p:txBody</c> or <c>a:txBody</c>. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="host">The part that holds the body, for the hyperlinks of its run properties.</param>
    /// <param name="details">What the model cannot hold, for the writer.</param>
    /// <param name="recorder">The recorder of the part, which keeps what no mapper reads, or <see langword="null"/> to drop it.</param>
    /// <param name="listStyle">The reader of <c>a:lstStyle</c>, or <see langword="null"/> to keep its content as raw XML.</param>
    /// <param name="imageHost">The part that holds the body, for the images of its picture bullets (<c>a:buBlip</c>), or <see langword="null"/> to keep <c>a:buBlip</c> as raw XML (see <see cref="ParagraphPropertiesReader"/>).</param>
    /// <returns>The body, detached and not layout-dirty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="host"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The text of the body is longer than <c>MaxTextLength</c>, or a limit of the readers of the properties is exceeded.</exception>
    public static TextBody Read(
        PptxReadContext context,
        PptxPartReader reader,
        IHyperlinkReadHost host,
        out TextBodyReadResult details,
        PreservedXmlRecorder? recorder = null,
        ListStyleElementReader? listStyle = null,
        IBlipReadHost? imageHost = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(host);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of a text body.", nameof(reader));
        }

        var state = new ReadState(context, reader, host, recorder, imageHost);
        var body = new TextBody();
        var paragraphs = new List<Paragraph>();

        // The payloads of the body are kept on a holder until the paragraphs are in place: attaching a paragraph would move the anchors of payloads recorded behind it.
        var holder = new PayloadHolder();
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        var parent = new TextReadSupport.ParentElement(reader.NamespaceURI, reader.LocalName);
        var tracker = new TextReadSupport.ChildTracker();
        bool hasBodyPr = false;
        bool hasListStyle = false;
        using (PreservedXmlRecorder.FrameScope frame = recorder is null ? default : recorder.Enter(holder, tracker.Map))
        {
            _ = recorder?.RecordUnknownAttributes(static (_, _) => false);
            int index = 0;
            while (!isEmpty && reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                int childDepth = reader.Depth;
                if (TextReadSupport.IsDrawingMl(reader, BodyPr))
                {
                    if (state.Claim(ref hasBodyPr))
                    {
                        BodyPropertiesReader.Read(context, reader, body.Properties, recorder);
                    }
                }
                else if (TextReadSupport.IsDrawingMl(reader, LstStyle))
                {
                    if (state.Claim(ref hasListStyle))
                    {
                        ReadListStyle(context, reader, body.ListStyle, recorder, listStyle);
                    }
                }
                else if (TextReadSupport.IsDrawingMl(reader, ParagraphName))
                {
                    state.Settings.RequireParagraphs(context, reader, paragraphs.Count + 1);
                    paragraphs.Add(ReadParagraph(state));
                    tracker.Add(index);
                }
                else
                {
                    TextReadSupport.Preserve(recorder, reader, parent, index);
                }

                TextReadSupport.FinishChild(reader, childDepth);
                index++;
            }
        }

        if (!hasBodyPr)
        {
            BodyPropertiesReader.ReportMissing(context, reader);
        }

        if (paragraphs.Count == 0)
        {
            context.Scope.Diagnostics.Report(
                DiagnosticDescriptors.TextBodyWithoutBodyPrOrWithout,
                reader.CurrentLocation(),
                default,
                string.Concat(reader.LocalName, ":", ParagraphName));
        }
        else
        {
            // The body was created with one empty paragraph; the paragraphs read take its place.
            // The first paragraph read takes the place of the empty one before the others come in, so that a body at the limit never holds one paragraph more.
            _ = body.AddParagraph(paragraphs[0]);
            body.RemoveParagraphAt(0);
            for (int i = 1; i < paragraphs.Count; i++)
            {
                _ = body.AddParagraph(paragraphs[i]);
            }
        }

        MovePayloads(holder, body);
        body.MarkLayoutClean();
        details = new TextBodyReadResult(state.Present, state.HyperlinkExtensions);
        return body;
    }

    // Reads a:lstStyle through the seam, or keeps its attributes and children as raw XML on the list style, all in front of its first child.
    private static void ReadListStyle(PptxReadContext context, PptxPartReader reader, ListStyle target, PreservedXmlRecorder? recorder, ListStyleElementReader? listStyle)
    {
        if (listStyle is not null)
        {
            listStyle(context, reader, recorder, target);
            return;
        }

        if (recorder is null)
        {
            return;
        }

        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        var parent = new TextReadSupport.ParentElement(reader.NamespaceURI, reader.LocalName);
        using PreservedXmlRecorder.FrameScope frame = recorder.Enter(target, static _ => 0);
        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
        int index = 0;
        while (!isEmpty && reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            int childDepth = reader.Depth;
            TextReadSupport.Preserve(recorder, reader, parent, index);
            TextReadSupport.FinishChild(reader, childDepth);
            index++;
        }
    }

    private static Paragraph ReadParagraph(ReadState state)
    {
        PptxReadContext context = state.Context;
        PptxPartReader reader = state.Reader;
        PreservedXmlRecorder? recorder = state.Recorder;
        var paragraph = new Paragraph();
        var items = new List<InlineItem>();

        // As for the body: the payloads of the paragraph wait on a holder until the items are attached.
        var holder = new PayloadHolder();
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        var parent = new TextReadSupport.ParentElement(reader.NamespaceURI, reader.LocalName);
        var tracker = new TextReadSupport.ChildTracker();
        bool hasProperties = false;
        bool hasEndProperties = false;
        TextPreservation.ParagraphAlternates? alternates = null;
        using (PreservedXmlRecorder.FrameScope frame = recorder is null ? default : recorder.Enter(holder, tracker.Map))
        {
            _ = recorder?.RecordUnknownAttributes(static (_, _) => false);

            // The items that the selected branch of an mc:AlternateContent block produces are bound to the block (SR-TXT-165).
            alternates = recorder is null ? null : new TextPreservation.ParagraphAlternates(holder);
            int index = 0;
            while (!isEmpty && reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                int childDepth = reader.Depth;
                int before = items.Count;
                alternates?.BeforeElement();
                if (TextReadSupport.IsDrawingMl(reader))
                {
                    switch (reader.LocalName)
                    {
                        case "pPr":
                            if (state.Claim(ref hasProperties))
                            {
                                ParagraphPropertiesReader.Read(context, reader, paragraph.Properties, recorder, state.DefaultRunProperties, state.ImageHost);
                                _ = state.Present.Add(paragraph.Properties);
                            }

                            break;
                        case "endParaRPr":
                            if (state.Claim(ref hasEndProperties))
                            {
                                state.ReadRunProperties(paragraph.EndProperties);
                            }

                            break;
                        case "r":
                            ReadRun(state, items);
                            break;
                        case "br":
                            items.Add(ReadLineBreak(state));
                            break;
                        case "fld":
                            ReadField(state, items);
                            break;
                        default:
                            ReadUnknownItem(state, holder, items);
                            break;
                    }
                }
                else if (string.Equals(reader.NamespaceURI, MathItem.ElementNamespace, StringComparison.Ordinal)
                    && string.Equals(reader.LocalName, MathItem.ElementName, StringComparison.Ordinal))
                {
                    items.Add(state.ReadMath(RecordElement(state, holder, keepWithoutRecorder: true)!));
                }
                else
                {
                    ReadUnknownItem(state, holder, items);
                }

                state.Settings.RequireItems(context, reader, items.Count);

                // Each item counts as one known child of the paragraph, also when one a:r became several items.
                for (int i = before; i < items.Count; i++)
                {
                    tracker.Add(index);
                }

                alternates?.AfterElement(items, before);
                TextReadSupport.FinishChild(reader, childDepth);
                index++;
            }
        }

        foreach (InlineItem item in items)
        {
            paragraph.InsertItem(paragraph.Items.Count, item);
        }

        alternates?.Complete();
        MovePayloads(holder, paragraph);
        return paragraph;
    }

    // An element of a:p that is not mapped: a preserved inline item at its position (FR-TXT-013), which needs a recorder.
    private static void ReadUnknownItem(ReadState state, PayloadHolder holder, List<InlineItem> items)
    {
        if (RecordElement(state, holder, keepWithoutRecorder: false) is { } payload)
        {
            items.Add(new PreservedInline(payload));
        }
    }

    // Reads the element that the reader is on as a payload that an item holds: through the recorder, which counts it against the limit of the part and takes it off the
    // holder again, or, when there is none and the element is mapped content, as the raw XML of the input.
    private static PreservedPayload? RecordElement(ReadState state, PayloadHolder holder, bool keepWithoutRecorder)
    {
        PptxPartReader reader = state.Reader;
        if (state.Recorder is { } recorder)
        {
            PreservedPayload payload = recorder.RecordElement(PreservedAnchor.BeforeChild(0));
            _ = holder.Preserved.Remove(payload);
            return payload;
        }

        if (!keepWithoutRecorder)
        {
            return null;
        }

        string namespaceUri = reader.NamespaceURI;
        string localName = reader.LocalName;
        string prefix = reader.Prefix;
        string raw = reader.ReadRawElement(out _);
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), namespaceUri, localName, raw, prefix);
    }

    private static void ReadRun(ReadState state, List<InlineItem> items)
    {
        PptxPartReader reader = state.Reader;
        var run = new Run(string.Empty);
        string? text = state.ReadRunChildren(run);
        if (text is null)
        {
            // CT_RegularTextRun requires a:t: a run without it is empty text (SR-TXT-123).
            TextReadSupport.ReportInvalidElement(state.Context, reader, TextName);
            text = string.Empty;
        }

        if (!text.AsSpan().ContainsAnyExceptInRange(' ', '\u2027'))
        {
            // Nearly every text: no line break, no character that the model refuses.
            run.SetTextKeepingMarks(text);
            items.Add(run);
            return;
        }

        List<string> segments = state.Split(text);
        run.SetTextKeepingMarks(segments[0]);
        items.Add(run);
        AddBreaks(state, items, segments, run.Properties);
    }

    private static LineBreak ReadLineBreak(ReadState state)
    {
        var lineBreak = new LineBreak();
        bool hasRunProperties = false;
        state.ReadChildren(lineBreak, static (_, _) => false, (child, index, tracker) =>
        {
            if (child == "rPr")
            {
                if (state.Claim(ref hasRunProperties))
                {
                    state.ReadRunProperties(lineBreak.Properties);
                    tracker.Add(index);
                }

                return true;
            }

            return false;
        });

        return lineBreak;
    }

    private static void ReadField(ReadState state, List<InlineItem> items)
    {
        PptxReadContext context = state.Context;
        PptxPartReader reader = state.Reader;
        TextField field = CreateField(context, reader);
        string? text = null;
        bool hasRunProperties = false;
        bool hasParagraphProperties = false;
        bool hasText = false;
        state.ReadChildren(field, static (ns, local) => ns.Length == 0 && local is "id" or "type", (child, index, tracker) =>
        {
            switch (child)
            {
                case "rPr":
                    if (state.Claim(ref hasRunProperties))
                    {
                        state.ReadRunProperties(field.Properties);
                        tracker.Add(index);
                    }

                    return true;
                case "pPr":
                    if (state.Claim(ref hasParagraphProperties))
                    {
                        var properties = new ParagraphProperties();
                        ParagraphPropertiesReader.Read(context, reader, properties, state.Recorder, state.DefaultRunProperties, state.ImageHost);
                        field.SetParagraphProperties(properties);
                        tracker.Add(index);
                    }

                    return true;
                case TextName:
                    if (state.Claim(ref hasText))
                    {
                        text = state.ReadText();
                        _ = state.Present.Add(field);
                        tracker.Add(index);
                    }

                    return true;
                default:
                    return false;
            }
        });

        List<string> segments = state.Split(text ?? string.Empty);
        field.CachedText = segments[0];
        items.Add(field);
        AddBreaks(state, items, segments, field.Properties);
    }

    // a:fld@id is an ST_Guid in braces; a missing or malformed one is regenerated (PS1107): the field takes the next GUID of the presentation it comes into. A missing
    // type is the empty token (SR-TXT-128).
    private static TextField CreateField(PptxReadContext context, PptxPartReader reader)
    {
        string? typeText = reader.GetAttribute("type");
        if (typeText is not null && TextValueChecks.FindInvalidXmlCharacter(typeText) >= 0)
        {
            TextReadSupport.ReportInvalidValue(context, reader, "type");
            typeText = null;
        }

        FieldType type = typeText is null ? default : new FieldType(typeText);
        string? idText = reader.GetAttribute("id");
        ValueParseResult<Guid> id = idText is null ? default : OoxmlValues.ParseGuid(idText);
        if (idText is not null && id.Status == ValueParseStatus.Ok)
        {
            return new TextField(id.Value, type);
        }

        context.Scope.Diagnostics.Report(
            DiagnosticDescriptors.MissingOrMalformedFieldId,
            reader.CurrentLocation("id"),
            default,
            string.Concat(reader.LocalName, "@id"));
        return new TextField(type);
    }

    // The segments after the first of a text with line-break characters: each becomes a line break and, when it is not empty, a run, with copies of the properties.
    private static void AddBreaks(ReadState state, List<InlineItem> items, List<string> segments, RunProperties properties)
    {
        RunPropertiesReadResult extensions = state.HyperlinkExtensions.TryGetValue(properties, out RunPropertiesReadResult found) ? found : default;
        for (int i = 1; i < segments.Count; i++)
        {
            var lineBreak = new LineBreak(properties);
            state.CopyHyperlinkExtensions(lineBreak.Properties, extensions);
            items.Add(lineBreak);
            if (segments[i].Length > 0)
            {
                var run = new Run(segments[i], properties);
                state.CopyHyperlinkExtensions(run.Properties, extensions);
                items.Add(run);
            }
        }
    }

    private static void MovePayloads(ModelNode holder, ModelNode target)
    {
        if (holder.PreservedOrNull is not { Count: > 0 } payloads)
        {
            return;
        }

        foreach (PreservedPayload payload in payloads.SnapshotPayloads())
        {
            target.Preserved.Add(payload);
        }
    }

    // Holds the payloads of a body or a paragraph while its children are read.
    private sealed class PayloadHolder : ModelNode;

    // The state of the read of one body: the services, what the result keeps and the length of the text so far.
    private sealed class ReadState
    {
        private readonly IHyperlinkReadHost _host;
        private long _textLength;
        private Func<string, int, TextReadSupport.ChildTracker, bool>? _runChildReader;
        private Run? _run;
        private string? _runText;
        private bool _hasRunProperties;
        private bool _hasRunText;

        public ReadState(PptxReadContext context, PptxPartReader reader, IHyperlinkReadHost host, PreservedXmlRecorder? recorder, IBlipReadHost? imageHost)
        {
            ImageHost = imageHost;
            Context = context;
            Reader = reader;
            _host = host;
            Recorder = recorder;
            DefaultRunProperties = RunPropertiesReader.CreateElementReader(host, imageHost);
            Settings = TextReaderSettings.For(context);
        }

        public PptxReadContext Context { get; }

        public TextReaderSettings Settings { get; }

        public PptxPartReader Reader { get; }

        public PreservedXmlRecorder? Recorder { get; }

        public IBlipReadHost? ImageHost { get; }

        public RunPropertiesElementReader DefaultRunProperties { get; }

        // The equation of an a14:m element (SR-MTH-001): the item with its math, or the element as a preserved item when it holds none.
        public InlineItem ReadMath(PreservedPayload element)
        {
            return MathReader.Read(Context, element, _host, Reader.PartName ?? string.Empty, ImageHost, CopyHyperlinkExtensions);
        }

        public HashSet<ModelNode> Present { get; } = new(ReferenceEqualityComparer.Instance);

        public Dictionary<RunProperties, RunPropertiesReadResult> HyperlinkExtensions { get; } = new(ReferenceEqualityComparer.Instance);

        // Claims a single child for the element that the reader is on. A second element is a duplicate: it is dropped with PS1103.
        public bool Claim(ref bool taken)
        {
            if (taken)
            {
                TextReadSupport.ReportInvalidElement(Context, Reader, "duplicate");
                return false;
            }

            taken = true;
            return true;
        }

        // Reads a:rPr or a:endParaRPr into the properties, which were present in the source.
        public void ReadRunProperties(RunProperties target)
        {
            RunPropertiesReadResult result = RunPropertiesReader.Read(Context, Reader, target, _host, Recorder, ImageHost);
            _ = Present.Add(target);
            CopyHyperlinkExtensions(target, result);
        }

        public void CopyHyperlinkExtensions(RunProperties target, RunPropertiesReadResult result)
        {
            if (!result.ClickExtensions.IsDefaultOrEmpty || !result.HoverExtensions.IsDefaultOrEmpty)
            {
                HyperlinkExtensions[target] = result;
            }
        }

        // Reads the children of a:r, which holds no other a:r, into the run and gives its text, or null without an a:t. Runs are the bulk of a text, so all of them share one handler.
        public string? ReadRunChildren(Run run)
        {
            _run = run;
            _runText = null;
            _hasRunProperties = false;
            _hasRunText = false;
            ReadChildren(run, static (_, _) => false, _runChildReader ??= ReadRunChild);
            return _runText;
        }

        // Walks the children of a:r, a:br or a:fld: the handler reads the children it knows and records them in the tracker; the others are preserved at their anchors.
        public void ReadChildren(ModelNode node, Func<string, string, bool> isKnownAttribute, Func<string, int, TextReadSupport.ChildTracker, bool> handler)
        {
            PptxPartReader reader = Reader;
            int depth = reader.Depth;
            bool isEmpty = reader.IsEmptyElement;
            var parent = new TextReadSupport.ParentElement(reader.NamespaceURI, reader.LocalName);
            var tracker = new TextReadSupport.ChildTracker();
            using PreservedXmlRecorder.FrameScope frame = Recorder is null ? default : Recorder.Enter(node, tracker.Map);
            _ = Recorder?.RecordUnknownAttributes(isKnownAttribute);
            int index = 0;
            while (!isEmpty && reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                int childDepth = reader.Depth;
                if (!(TextReadSupport.IsDrawingMl(reader) && handler(reader.LocalName, index, tracker)))
                {
                    TextReadSupport.Preserve(Recorder, reader, parent, index);
                }

                TextReadSupport.FinishChild(reader, childDepth);
                index++;
            }
        }

        // Reads the content of a:t with every white-space character (SR-TXT-124), counting it against MaxTextLength. An element inside is not text: it is skipped with PS1103. Of an
        // mc:AlternateContent block the text of the selected branch is taken, and the block itself is dropped, also with PS1103.
        public string ReadText()
        {
            if (Recorder is not { } recorder)
            {
                return ReadTextContent();
            }

            recorder.IsInText = true;
            recorder.HasLeftOutBlock = false;
            string text;
            try
            {
                text = ReadTextContent();
            }
            finally
            {
                recorder.IsInText = false;
            }

            if (recorder.HasLeftOutBlock)
            {
                TextReadSupport.ReportInvalidElement(Context, Reader, "blockInText");
            }

            return text;
        }

        private string ReadTextContent()
        {
            PptxPartReader reader = Reader;
            if (reader.IsEmptyElement)
            {
                return string.Empty;
            }

            int depth = reader.Depth;
            long limit = Context.Scope.Limits.MaxTextLength;
            long elementLength = 0;
            StringBuilder? builder = null;
            string? single = null;
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.EndElement when reader.Depth == depth:
                        return builder?.ToString() ?? single ?? string.Empty;
                    case XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA:
                        string value = reader.Value;
                        _textLength += value.Length;
                        if (_textLength > limit)
                        {
                            Context.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxTextLength, limit, _textLength, reader.CurrentLocation());
                        }

                        elementLength += value.Length;
                        Settings.CountText(Context, reader, elementLength, value.Length);

                        if (single is null && builder is null)
                        {
                            single = value;
                        }
                        else
                        {
                            builder ??= new StringBuilder(single);
                            builder.Append(value);
                        }

                        break;
                    case XmlNodeType.Element:
                        TextReadSupport.ReportInvalidElement(Context, reader, "inText");
                        TextReadSupport.FinishChild(reader, reader.Depth);
                        break;
                    default:
                        break;
                }
            }

            return builder?.ToString() ?? single ?? string.Empty;
        }

        // Splits a:t text at CR, LF, CRLF, U+000B, U+2028 and U+2029 (PS1105, SR-TXT-125) and replaces what the text model refuses otherwise by U+FFFD (PS1103).
        // The result has at least one segment.
        public List<string> Split(string text)
        {
            var segments = new List<string>(1);
            StringBuilder? current = null;
            int start = 0;
            bool hasBreak = false;
            bool hasInvalid = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c is >= ' ' and < '\uD800' and not TextValidation.LineSeparator and not TextValidation.ParagraphSeparator)
                {
                    continue;
                }

                switch (c)
                {
                    case '\t':
                        continue;
                    case '\r' or '\n' or TextValidation.LineTabulation or TextValidation.LineSeparator or TextValidation.ParagraphSeparator:
                        hasBreak = true;
                        Settings.RequireItems(Context, Reader, segments.Count + 1);
                        segments.Add(Take(text, start, i, ref current));
                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                        {
                            i++;
                        }

                        start = i + 1;
                        continue;
                    case >= '\uD800' and <= '\uDBFF' when i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]):
                        i++;
                        continue;
                    case < ' ' or '\uFFFE' or '\uFFFF' or (>= '\uD800' and <= '\uDFFF'):
                        hasInvalid = true;
                        current ??= new StringBuilder();
                        current.Append(text, start, i - start).Append('\uFFFD');
                        start = i + 1;
                        continue;
                    default:
                        continue;
                }
            }

            segments.Add(Take(text, start, text.Length, ref current));
            if (hasBreak)
            {
                Context.Scope.Diagnostics.Report(DiagnosticDescriptors.LineBreakCharactersInsideT, Reader.CurrentLocation(), default, TextName);
            }

            if (hasInvalid)
            {
                TextReadSupport.ReportInvalidElement(Context, Reader, "character");
            }

            return segments;
        }

        private bool ReadRunChild(string child, int index, TextReadSupport.ChildTracker tracker)
        {
            switch (child)
            {
                case "rPr":
                    if (Claim(ref _hasRunProperties))
                    {
                        ReadRunProperties(_run!.Properties);
                        tracker.Add(index);
                    }

                    return true;
                case TextName:
                    if (Claim(ref _hasRunText))
                    {
                        _runText = ReadText();
                        tracker.Add(index);
                    }

                    return true;
                default:
                    return false;
            }
        }

        private static string Take(string text, int start, int end, ref StringBuilder? current)
        {
            if (current is null)
            {
                return start == 0 && end == text.Length ? text : text[start..end];
            }

            string segment = current.Append(text, start, end - start).ToString();
            current = null;
            return segment;
        }
    }
}
