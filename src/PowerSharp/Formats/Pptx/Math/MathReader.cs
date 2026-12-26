// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;

// The folder is Formats/Pptx/Math, as the backlog names it; the namespace is Omml, because a namespace PowerSharp.Formats.Pptx.Math would hide System.Math
// from every file of PowerSharp.Formats.Pptx and the namespaces below it.
namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>What <see cref="MathReader.ReadContent"/> found in an <c>a14:m</c> element.</summary>
internal enum MathReadOutcome
{
    /// <summary>The element holds a single <c>m:oMathPara</c> or <c>m:oMath</c>, which was read into the model.</summary>
    Math,

    /// <summary>The element holds no math child, more than one child, or content other than math: it is kept as a <see cref="PreservedInline"/> with PS1901.</summary>
    OtherContent,

    /// <summary>The math exceeds <c>MathMaxNestingDepth</c> or <c>MathMaxNodesPerItem</c>: it is kept as a <see cref="PreservedInline"/> with PS1904 (FR-MTH-230).</summary>
    LimitExceeded,
}

/// <summary>
/// Reads the Office Math of an <c>a14:m</c> element (ECMA-376-1 section 22.1; spec 19 section 5.1, SR-MTH-001 to SR-MTH-003, SR-MTH-009, SR-MTH-037): the containers
/// <c>m:oMathPara</c> and <c>m:oMath</c> and the arguments of the structures.
/// </summary>
/// <remarks>
/// <para>
/// <b>Item.</b> <see cref="Read(PptxReadContext, PreservedPayload, IHyperlinkReadHost, string, IBlipReadHost, Action{RunProperties, RunPropertiesReadResult})"/> takes the <c>a14:m</c> element exactly as the text body reader kept it
/// and returns a <see cref="MathItem"/> when its content is a single <c>m:oMathPara</c> (display math, a <see cref="MathParagraph"/>) or <c>m:oMath</c> (inline math, a
/// <see cref="MathZone"/>); white space around the child does not count. The item keeps the element as read for the writer, which writes it back until the OMML
/// writer of S19.03 writes the model. Any other content (no child, two children, another element or text) makes the whole element a <see cref="PreservedInline"/> with
/// PS1901 (SR-MTH-001), and math beyond the limits of spec 19 section 8.2 a <see cref="PreservedInline"/> with PS1904 (FR-MTH-230); the load goes on in both cases.
/// </para>
/// <para>
/// <b>Reader.</b> The element is read again from its text with a part reader of its own: the namespace declarations it relies on from outside are declared on a
/// wrapper element, the prefixes of <c>mc:Ignorable</c> in effect where it was read are ignorable there as well, and the math namespaces and <c>a14</c> are understood,
/// so the markup-compatibility reader does not report them again. Strict names arrive Transitional through that stack (SR-MTH-057). <see cref="ReadContent"/> reads
/// from any part reader that is on an <c>a14:m</c> start tag.
/// </para>
/// <para>
/// <b>Containers.</b> <c>m:oMathParaPr/m:jc@m:val</c> becomes <see cref="MathParagraph.Justification"/>, a token outside the schema kept as
/// <see cref="MathJustification.Unknown"/> with PS1907; each <c>m:oMath</c> becomes a zone, and a paragraph without one keeps one empty zone with PS1907
/// (SR-MTH-002). Another child of <c>m:oMathPara</c> is kept on the paragraph at its position among the zones with PS1901. The children of <c>m:oMath</c> become nodes
/// in document order (SR-MTH-003).
/// </para>
/// <para>
/// <b>Nodes.</b> <see cref="ReadNode"/> reads one child of a zone or argument: <c>m:r</c> with <see cref="MathRunReader"/> (SR-MTH-050 to SR-MTH-054), the structures
/// of section 22.1.2 with <see cref="StructureReadersA"/> (SR-MTH-020 to SR-MTH-028) and <see cref="StructureReadersB"/> (SR-MTH-029 to SR-MTH-036). Any other element
/// is kept as a <see cref="PreservedMathNode"/> at its position (FR-MTH-012) and reported with PS1901.
/// </para>
/// <para>
/// <b>Arguments.</b> <see cref="ReadArgument"/> reads <c>m:e</c>, <c>m:num</c>, <c>m:den</c>, <c>m:fName</c>, <c>m:lim</c>, <c>m:sub</c>, <c>m:sup</c> and <c>m:deg</c>
/// (<c>CT_OMathArg</c>, SR-MTH-037): <c>m:argPr/m:argSz@m:val</c> into <see cref="MathArgument.ArgumentSize"/>, clamped into -2 to 2 with PS1907; the nodes in document
/// order; and <c>m:ctrlPr</c> into <see cref="MathArgument.ControlProperties"/> (<see cref="ReadControlProperties"/>). A second <c>m:argPr</c>, <c>m:argSz</c> or
/// <c>m:ctrlPr</c> is dropped with PS1907. A <c>m:argSz</c> outside -2 to 2 is clamped and keeps its token for an unedited write (SR-MTH-056).
/// </para>
/// <para>
/// <b>Unknown content (SR-MTH-011, FR-MTH-012).</b> <see cref="MathPreservation"/> keeps the elements and attributes that the readers do not read on the node of their
/// element, with PS1901, at the anchor that describes where they were; the attributes and elements of namespaces that markup compatibility ignores are not in the view that the
/// readers see, and are only in the element that the item keeps for the writer.
/// </para>
/// <para>
/// <b>Control properties.</b> <see cref="ReadControlProperties"/> reads the <c>a:rPr</c> of <c>m:ctrlPr</c> through the run property reader of chapter 11; a second one
/// is dropped with PS1907. The WordprocessingML <c>w:rPr</c>, <c>w:ins</c> and <c>w:del</c> of pasted Word math (<c>EG_RPrMath</c>) are kept verbatim, in document order,
/// on the same <see cref="RunProperties"/> at <see cref="PreservedAnchor.PartLevel"/>: outside the <c>a:rPr</c> element that the properties stand for, inside
/// <c>m:ctrlPr</c> (SR-MTH-054). WordprocessingML is understood by the reader of the element for this reason, so the markup-compatibility reader does not report it.
/// </para>
/// <para>
/// <b>Limits.</b> A preserved node and a structure count one level of nesting each, and a run none, as in the model (FR-MTH-008); the reader stops at
/// <c>MathMaxNestingDepth</c> levels, at <c>MathMaxNodesPerItem</c> nodes and at a matrix grid beyond <c>MathMaxMatrixCells</c>, so the model never refuses what it
/// reads and the recursion of the structure readers is bounded by the nesting limit.
/// </para>
/// </remarks>
internal static class MathReader
{
    /// <summary>The Transitional math namespace (<c>m</c>).</summary>
    internal const string MathNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/math";

    /// <summary>The Strict math namespace, which the part reader presents as <see cref="MathNamespace"/>.</summary>
    internal const string StrictMathNamespace = "http://purl.oclc.org/ooxml/officeDocument/math";

    private const string MceNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string ParagraphName = "oMathPara";
    private const string ParagraphPropertiesName = "oMathParaPr";
    private const string ZoneName = "oMath";
    private const string JustificationName = "jc";
    private const string ArgumentPropertiesName = "argPr";
    private const string ArgumentSizeName = "argSz";
    private const string ControlPropertiesName = "ctrlPr";
    private const string RunName = "r";
    private const string ValueName = "val";

    private static readonly MceOptions s_defaultOptions = WithMathNamespaces(PptxUnderstoodNamespaces.MceOptions);

    /// <summary>
    /// Reads an <c>a14:m</c> element that a reader kept as XML into the inline item of the paragraph: a <see cref="MathItem"/> that holds the math and the element, or
    /// a <see cref="PreservedInline"/> that holds the element (see the remarks of the class).
    /// </summary>
    /// <param name="context">The read context of the load; its operation receives the diagnostics.</param>
    /// <param name="element">The <c>a14:m</c> element as read, with the declarations it needs from outside.</param>
    /// <param name="host">The part that holds the element, for the hyperlinks of the run properties in it.</param>
    /// <param name="partName">The part name that diagnostics name.</param>
    /// <param name="images">The part that holds the element, for the pictures in its run properties, or <see langword="null"/>.</param>
    /// <param name="keepLinks">Receives what the hyperlinks of run properties in the math hold beyond the model, or <see langword="null"/>.</param>
    /// <returns>The detached item.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="element"/> is not the XML of an <c>a14:m</c> element.</exception>
    internal static InlineItem Read(
        PptxReadContext context,
        PreservedPayload element,
        IHyperlinkReadHost host,
        string partName,
        IBlipReadHost? images = null,
        Action<RunProperties, RunPropertiesReadResult>? keepLinks = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(partName);
        if (element.IsBinary
            || element.Kind != PreservedKind.Element
            || element.Text is null
            || !string.Equals(element.LocalName, MathItem.ElementName, StringComparison.Ordinal)
            || !string.Equals(element.NamespaceUri, MathItem.ElementNamespace, StringComparison.Ordinal))
        {
            throw new ArgumentException("The payload must hold the XML of an a14:m element, not " + element + ".", nameof(element));
        }

        MceOptions options = ReferenceEquals(context.Mce, PptxUnderstoodNamespaces.MceOptions) ? s_defaultOptions : WithMathNamespaces(context.Mce);
        PptxReadContext payloadContext = context.WithMce(options);
        MathContent? content = null;
        MathReadOutcome outcome = MathReadOutcome.OtherContent;
        byte[] bytes = Encode(element, out int length);
        try
        {
            using PptxPartReader reader = OpenPayload(payloadContext, bytes, length, partName);
            if (reader.NodeType == XmlNodeType.Element)
            {
                content = ReadContent(payloadContext, reader, host, out outcome, images, keepLinks);
            }

            // A deck can have thousands of equations, each with a reader of its own.
            reader.ReturnPath();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }

        return outcome == MathReadOutcome.Math && content is not null ? new MathItem(element, content) : new PreservedInline(element);
    }

    /// <summary>
    /// Reads the content of the <c>a14:m</c> element that the reader is on: the <see cref="MathParagraph"/> or <see cref="MathZone"/> of its single math child, or
    /// <see langword="null"/> with the reason in <paramref name="outcome"/>, which was reported (PS1901 or PS1904).
    /// </summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the start tag of <c>a14:m</c>. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="host">The part that holds the element, for the hyperlinks of its run properties.</param>
    /// <param name="outcome">What the element holds.</param>
    /// <param name="images">The part that holds the element, for the pictures in its run properties, or <see langword="null"/>.</param>
    /// <param name="keepLinks">Receives what the hyperlinks of run properties in the math hold beyond the model, or <see langword="null"/>.</param>
    /// <returns>The detached content when <paramref name="outcome"/> is <see cref="MathReadOutcome.Math"/>, otherwise <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    internal static MathContent? ReadContent(
        PptxReadContext context,
        PptxPartReader reader,
        IHyperlinkReadHost host,
        out MathReadOutcome outcome,
        IBlipReadHost? images = null,
        Action<RunProperties, RunPropertiesReadResult>? keepLinks = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(host);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of an a14:m element.", nameof(reader));
        }

        var state = new MathReadState(context, reader, host) { Images = images, KeepLinks = keepLinks };
        DiagnosticLocation location = reader.CurrentLocation();
        MathContent? content = null;
        bool other = false;
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        while (!isEmpty && reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                other = true;
                continue;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            int childDepth = reader.Depth;
            if (content is not null || other || state.Exceeded)
            {
                other = true;
            }
            else if (IsMathElement(reader, ParagraphName))
            {
                content = ReadParagraph(state);
            }
            else if (IsMathElement(reader, ZoneName))
            {
                content = ReadZone(state);
            }
            else
            {
                other = true;
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }

        state.Complete();
        if (state.HasIgnoredContent)
        {
            // Written back only while the equation is not edited (SR-MTH-011).
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.UnknownOMMLElementOrAttributePreserved, location, default, "a14:m ignorable");
        }

        if (state.Exceeded)
        {
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.MathNestingOrSizeLimitExceeded, location, default, "a14:m");
            outcome = MathReadOutcome.LimitExceeded;
            return null;
        }

        if (other || content is null)
        {
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.UnknownOMMLElementOrAttributePreserved, location, default, "a14:m");
            outcome = MathReadOutcome.OtherContent;
            return null;
        }

        outcome = MathReadOutcome.Math;
        return content;
    }

    /// <summary>
    /// Reads the argument element that the reader is on (<c>CT_OMathArg</c>, SR-MTH-037) into <paramref name="target"/>: its size, its nodes and its control properties.
    /// For the readers of the structures, which call it between <see cref="MathReadState.TryEnterStructure"/> and <see cref="MathReadState.ExitStructure"/>.
    /// </summary>
    /// <param name="state">The state of the read; <see cref="MathReadState.Depth"/> counts the structures that enclose the argument, its own included.</param>
    /// <param name="target">The argument, empty; usually one that a structure owns.</param>
    /// <remarks>On return the reader is on the end tag of the element, or on its start tag when the element is empty. When a limit is reached the rest of the element is skipped and <see cref="MathReadState.Exceeded"/> is set.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void ReadArgument(MathReadState state, MathArgument target)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(target);
        bool hasProperties = false;
        bool hasControlProperties = false;
        _ = MathPreservation.KeepAttributes(state, target);
        ReadChildren(state, current =>
        {
            PptxPartReader reader = current.Reader;
            if (IsMathElement(reader, ArgumentPropertiesName))
            {
                if (current.Claim(ref hasProperties))
                {
                    ReadArgumentProperties(current, target);
                }
            }
            else if (IsMathElement(reader, ControlPropertiesName))
            {
                if (current.Claim(ref hasControlProperties))
                {
                    ReadControlProperties(current, target.ControlProperties);
                }
            }
            else if (ReadNode(current) is { } node)
            {
                target.AddForRead(node);
            }
        });
    }

    /// <summary>
    /// Reads the <c>m:ctrlPr</c> element that the reader is on (<c>CT_CtrlPr</c>): its <c>a:rPr</c> into <paramref name="target"/> with the run property reader of chapter 11
    /// (SR-MTH-037, SR-MTH-054), and its WordprocessingML <c>w:rPr</c>, <c>w:ins</c> and <c>w:del</c> verbatim onto <paramref name="target"/> at
    /// <see cref="PreservedAnchor.PartLevel"/>, in document order. A second <c>a:rPr</c> is dropped with PS1907.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <param name="target">The control properties of an argument or structure.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void ReadControlProperties(MathReadState state, RunProperties target)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(target);
        bool hasRunProperties = false;
        MathPreservation.ReportUnknownAttributes(state, allowValue: false);
        ReadChildren(state, current =>
        {
            PptxPartReader reader = current.Reader;
            if (TextReadSupport.IsDrawingMl(reader, "rPr"))
            {
                if (current.Claim(ref hasRunProperties))
                {
                    current.ReadRunProperties(target);
                }
            }
            else if (MathRunReader.IsWordprocessingMl(reader.NamespaceURI) && reader.LocalName is "rPr" or "ins" or "del")
            {
                target.Preserved.Add(current.ReadPayload().WithAnchor(PreservedAnchor.PartLevel));
            }
            else
            {
                // Any other child (SR-MTH-011): kept at the same place, after the content that it follows.
                _ = MathPreservation.KeepChild(current, target, PreservedAnchor.PartLevel);
            }
        });
    }

    /// <summary>
    /// Reads the child of a zone or argument that the reader is on into a node, or returns <see langword="null"/> when a limit is reached (then
    /// <see cref="MathReadState.Exceeded"/> is set). See the remarks of the class.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <returns>The detached node, or <see langword="null"/>.</returns>
    /// <remarks>On return the reader is on the end tag of the element, or on its start tag when the element is empty or was not read.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    internal static MathNode? ReadNode(MathReadState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!state.TryCountNode())
        {
            return null;
        }

        PptxPartReader reader = state.Reader;
        bool isMath = IsMathNamespace(reader.NamespaceURI);

        // A run adds no level of nesting, as in the model (FR-MTH-008).
        if (isMath && string.Equals(reader.LocalName, RunName, StringComparison.Ordinal))
        {
            return MathRunReader.Read(state);
        }

        // A structure and a preserved node count one level each.
        if (!state.TryEnterStructure())
        {
            return null;
        }

        try
        {
            if (isMath && (StructureReadersA.TryRead(state, out MathNode? structure) || StructureReadersB.TryRead(state, out structure)))
            {
                // A structure whose read reached a limit is incomplete; the item is preserved whole (PS1904).
                return state.Exceeded ? null : structure;
            }

            state.ReportUnknown();
            return new PreservedMathNode(state.ReadPayload());
        }
        finally
        {
            state.ExitStructure();
        }
    }

    /// <summary>
    /// Calls <paramref name="handler"/> on each child element of the element that the reader is on, while no limit is reached, and moves the reader to the end of the
    /// child after each call, whatever the handler read. Text and other nodes are skipped.
    /// </summary>
    /// <param name="state">The state of the read, whose reader is on the start tag of the parent.</param>
    /// <param name="handler">Reads the child that the reader is on.</param>
    /// <remarks>On return the reader is on the end tag of the parent, or on its start tag when it is empty.</remarks>
    internal static void ReadChildren(MathReadState state, Action<MathReadState> handler)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(handler);
        PptxPartReader reader = state.Reader;
        _ = reader.MoveToElement();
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

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            int childDepth = reader.Depth;
            if (!state.Exceeded)
            {
                handler(state);
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }
    }

    /// <summary>Tells whether the reader is on an element of the math namespace with a local name.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> when the current node is the element.</returns>
    internal static bool IsMathElement(PptxPartReader reader, string localName)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element
            && IsMathNamespace(reader.NamespaceURI)
            && string.Equals(reader.LocalName, localName, StringComparison.Ordinal);
    }

    /// <summary>
    /// Gets markup-compatibility options that understand the namespaces of <paramref name="options"/>, the math namespaces, <c>a14</c> and WordprocessingML, whose run
    /// and control properties pasted Word math holds (SR-MTH-053, SR-MTH-054).
    /// </summary>
    /// <param name="options">The options of the load.</param>
    /// <returns>The options for a reader of math.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    internal static MceOptions WithMathNamespaces(MceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options with
        {
            Understood = options.Understood.With(
                MathNamespace,
                StrictMathNamespace,
                MathItem.ElementNamespace,
                MathRunReader.WordprocessingMlNamespace,
                MathRunReader.StrictWordprocessingMlNamespace),
        };
    }

    /// <summary>Tells whether a namespace is the math namespace, Transitional or Strict.</summary>
    /// <param name="namespaceUri">The namespace.</param>
    /// <returns><see langword="true"/> for the <c>m</c> namespace.</returns>
    internal static bool IsMathNamespace(string namespaceUri)
    {
        return string.Equals(namespaceUri, MathNamespace, StringComparison.Ordinal) || string.Equals(namespaceUri, StrictMathNamespace, StringComparison.Ordinal);
    }

    // m:oMathPara (CT_OMathPara): m:oMathParaPr?, m:oMath+ (SR-MTH-002).
    private static MathParagraph ReadParagraph(MathReadState state)
    {
        var paragraph = new MathParagraph();
        var zones = new List<MathZone>();
        List<(int Position, PreservedPayload Payload)>? kept = null;
        bool hasProperties = false;
        _ = MathPreservation.KeepAttributes(state, paragraph);
        ReadChildren(state, current =>
        {
            PptxPartReader reader = current.Reader;
            if (IsMathElement(reader, ParagraphPropertiesName))
            {
                if (current.Claim(ref hasProperties))
                {
                    ReadParagraphProperties(current, paragraph);
                }
            }
            else if (IsMathElement(reader, ZoneName))
            {
                zones.Add(ReadZone(current));
            }
            else if (MathPreservation.ReadUnknownChild(current) is { } payload)
            {
                (kept ??= []).Add((zones.Count, payload));
            }
        });

        if (zones.Count == 0)
        {
            // CT_OMathPara needs one m:oMath: the paragraph keeps the empty zone it was created with.
            state.ReportRepaired(ZoneName);
        }
        else
        {
            foreach (MathZone zone in zones)
            {
                paragraph.AddZone(zone);
            }

            paragraph.RemoveZoneAt(0);
        }

        // The zones are the only children of the paragraph, so the anchor of content kept among them is the number of zones in front of it.
        if (kept is not null)
        {
            foreach ((int position, PreservedPayload payload) in kept)
            {
                paragraph.Preserved.Add(payload.WithAnchor(PreservedAnchor.BeforeChild(position)));
            }
        }

        return paragraph;
    }

    // m:oMathParaPr (CT_OMathParaPr): m:jc? with m:val of ST_Jc.
    private static void ReadParagraphProperties(MathReadState state, MathParagraph paragraph)
    {
        bool hasJustification = false;
        MathPreservation.ReportUnknownAttributes(state, allowValue: false);
        ReadChildren(state, current =>
        {
            PptxPartReader reader = current.Reader;
            if (!IsMathElement(reader, JustificationName))
            {
                _ = MathPreservation.KeepChild(current, paragraph, PreservedAnchor.PartLevel);
                return;
            }

            if (!current.Claim(ref hasJustification))
            {
                return;
            }

            MathPreservation.ReportUnknownAttributes(current, allowValue: true);

            string? token = reader.GetAttribute(ValueName, MathNamespace);
            if (token is null || token.Length == 0 || TextValueChecks.FindInvalidXmlCharacter(token) >= 0)
            {
                current.ReportRepaired(ValueName, isAttribute: true);
                return;
            }

            paragraph.SetJustificationFromToken(token);
            if (paragraph.Justification == MathJustification.Unknown)
            {
                // Kept as read for the writer; the effective justification is the default (spec 19 section 6.1).
                current.ReportRepaired(ValueName, isAttribute: true);
            }
        });
    }

    // m:oMath (CT_OMath): its children are the nodes of the zone, in document order (SR-MTH-003).
    private static MathZone ReadZone(MathReadState state)
    {
        // The state holds the limits of nesting and nodes while it reads, so the nodes are not walked again as they are added.
        var zone = new MathZone();
        int before = state.NodeCount;
        _ = MathPreservation.KeepAttributes(state, zone);
        ReadChildren(state, current =>
        {
            if (ReadNode(current) is { } node)
            {
                zone.AddForRead(node);
            }
        });

        zone.NodeBound = state.NodeCount - before;
        return zone;
    }

    // m:argPr (CT_OMathArgPr): m:argSz? with m:val of ST_Integer2, -2 to 2 (SR-MTH-037). A value outside the range is clamped with PS1907 (SR-MTH-056).
    private static void ReadArgumentProperties(MathReadState state, MathArgument target)
    {
        bool hasSize = false;
        MathPreservation.ReportUnknownAttributes(state, allowValue: false);
        ReadChildren(state, current =>
        {
            PptxPartReader reader = current.Reader;
            if (!IsMathElement(reader, ArgumentSizeName))
            {
                _ = MathPreservation.KeepChild(current, target, PreservedAnchor.PartLevel);
                return;
            }

            if (!current.Claim(ref hasSize))
            {
                return;
            }

            MathPreservation.ReportUnknownAttributes(current, allowValue: true);
            string? text = reader.GetAttribute(ValueName, MathNamespace);
            if (text is null)
            {
                // m:val is required: an m:argSz without it declares no size.
                current.ReportRepaired(ValueName, isAttribute: true);
                return;
            }

            ValueParseResult<long> result = OoxmlValues.ParseInteger(text, MathArgument.MinimumArgumentSize, MathArgument.MaximumArgumentSize, ParseStrictness.Strict);
            switch (result.Status)
            {
                case ValueParseStatus.Ok:
                    target.SetArgumentSizeFromFile((int)result.Value, originalToken: null);
                    break;
                case ValueParseStatus.Clamped:
                    // The token as the file held it stays for an unedited write (SR-MTH-056).
                    target.SetArgumentSizeFromFile((int)result.Value, text);
                    current.ReportRepaired(ValueName, isAttribute: true);
                    break;
                default:
                    // A malformed value declares no size.
                    current.ReportRepaired(ValueName, isAttribute: true);
                    break;
            }
        });
    }

    // Writes the text of the element inside a wrapper that declares what the text needs from outside. The array comes from the shared pool.
    private static byte[] Encode(PreservedPayload element, out int length)
    {
        string text = element.Text!;
        string wrapper = UnusedPrefix(element.Namespaces, "psw", null);
        var builder = new StringBuilder(256);
        builder.Append('<').Append(wrapper).Append(":p");
        AppendDeclaration(builder, wrapper, PptxNames.DrawingMl);
        foreach (PreservedNamespace declaration in element.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns") && declaration.NamespaceUri.Length > 0)
            {
                AppendDeclaration(builder, declaration.Prefix, declaration.NamespaceUri);
            }
        }

        // The prefixes that were ignorable where the element was read, and that resolve through its declarations, stay ignorable.
        List<string>? ignorable = null;
        if (element.Mce is { } mce)
        {
            foreach (string prefix in mce.Ignorable)
            {
                if (prefix.Length > 0 && IsDeclared(element.Namespaces, prefix) && !string.Equals(prefix, wrapper, StringComparison.Ordinal))
                {
                    (ignorable ??= []).Add(prefix);
                }
            }
        }

        if (ignorable is not null)
        {
            string mcPrefix = UnusedPrefix(element.Namespaces, "psmc", wrapper);
            AppendDeclaration(builder, mcPrefix, MceNamespace);
            builder.Append(' ').Append(mcPrefix).Append(":Ignorable=\"").Append(string.Join(' ', ignorable)).Append('"');
        }

        // The text of the element goes from its string to the bytes that the reader takes, without a longer string in between.
        string start = builder.Append('>').ToString();
        string end = string.Concat("</", wrapper, ":p>");
        byte[] bytes = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetByteCount(start) + Encoding.UTF8.GetByteCount(text) + Encoding.UTF8.GetByteCount(end));
        length = Encoding.UTF8.GetBytes(start, bytes);
        length += Encoding.UTF8.GetBytes(text, bytes.AsSpan(length));
        length += Encoding.UTF8.GetBytes(end, bytes.AsSpan(length));
        return bytes;
    }

    // Opens a part reader over the wrapper, positioned on the element inside it.
    private static PptxPartReader OpenPayload(PptxReadContext context, byte[] bytes, int length, string partName)
    {
        PptxPartReader reader = context.OpenStream(new MemoryStream(bytes, 0, length, writable: false), partName, ownsStream: true, length: length);
        try
        {
            // The wrapper, then the element.
            int elements = 0;
            while (elements < 2 && reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    elements++;
                }
            }

            return reader;
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    private static void AppendDeclaration(StringBuilder builder, string prefix, string namespaceUri)
    {
        builder.Append(" xmlns");
        if (prefix.Length != 0)
        {
            builder.Append(':').Append(prefix);
        }

        builder.Append("=\"");
        foreach (char c in namespaceUri)
        {
            _ = c switch
            {
                '&' => builder.Append("&amp;"),
                '<' => builder.Append("&lt;"),
                '"' => builder.Append("&quot;"),
                _ => builder.Append(c),
            };
        }

        builder.Append('"');
    }

    private static bool IsDeclared(IReadOnlyList<PreservedNamespace> declarations, string prefix)
    {
        for (int i = 0; i < declarations.Count; i++)
        {
            if (string.Equals(declarations[i].Prefix, prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string UnusedPrefix(IReadOnlyList<PreservedNamespace> declarations, string stem, string? other)
    {
        string prefix = stem;
        for (int i = 1; IsDeclared(declarations, prefix) || string.Equals(prefix, other, StringComparison.Ordinal); i++)
        {
            prefix = stem + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return prefix;
    }
}

/// <summary>
/// The state of the read of one <c>a14:m</c> element by <see cref="MathReader"/> and the readers of the structures: the services, the nesting depth and node count
/// against the limits of spec 19 section 8.2, and the reports of the reader.
/// </summary>
internal sealed class MathReadState
{
    private readonly PreservedXmlRecorder _recorder;
    private readonly MathZone _outside = new();

    /// <summary>Initializes the state of a read.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="host">The part that holds the math, for the hyperlinks of its run properties.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public MathReadState(PptxReadContext context, PptxPartReader reader, IHyperlinkReadHost host)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(host);
        Context = context;
        Reader = reader;
        Host = host;

        // For what the run properties hold beyond the model (FR-MTH-012); content in ignored namespaces that stands between the nodes has no node of its own and goes to the holder.
        _recorder = new PreservedXmlRecorder(reader, _outside, context.Scope);
    }

    /// <summary>Gets the part that holds the math, for the pictures in its run properties, or <see langword="null"/>.</summary>
    public IBlipReadHost? Images { get; init; }

    /// <summary>Gets what receives the content of hyperlinks in run properties that the model does not hold, or <see langword="null"/>.</summary>
    public Action<RunProperties, RunPropertiesReadResult>? KeepLinks { get; init; }

    /// <summary>Gets a value indicating whether the math held content in ignored namespaces outside run properties, which only the element as read keeps.</summary>
    public bool HasIgnoredContent => _outside.HasPreserved;
    /// <summary>Gets the read context.</summary>
    public PptxReadContext Context { get; }

    /// <summary>Gets the reader.</summary>
    public PptxPartReader Reader { get; }

    /// <summary>Gets the part that holds the math, for the hyperlinks of its run properties.</summary>
    public IHyperlinkReadHost Host { get; }

    /// <summary>Gets the number of structures, preserved nodes included, that enclose the position being read.</summary>
    public int Depth { get; private set; }

    /// <summary>Gets the number of nodes read so far.</summary>
    public int NodeCount { get; private set; }

    /// <summary>Gets a value indicating whether a limit was reached; the readers then skip what is left, and the element is preserved with PS1904.</summary>
    public bool Exceeded { get; private set; }

    /// <summary>Enters one level of nesting for a structure or preserved node, unless that exceeds <c>MathMaxNestingDepth</c> (then <see cref="Exceeded"/> is set).</summary>
    /// <returns><see langword="true"/> when the level was entered; pair it with <see cref="ExitStructure"/>.</returns>
    public bool TryEnterStructure()
    {
        if (Depth >= MathLimits.ForReading(Context.Scope.Limits.MathMaxNestingDepth, MathLimits.MaxNestingDepth))
        {
            Exceeded = true;
            return false;
        }

        Depth++;
        return true;
    }

    /// <summary>Records that a limit other than the nesting depth and the node count was reached, such as <c>MathMaxMatrixCells</c>; the readers then skip what is left.</summary>
    public void MarkExceeded()
    {
        Exceeded = true;
    }

    /// <summary>Leaves the level that <see cref="TryEnterStructure"/> entered.</summary>
    public void ExitStructure()
    {
        Depth--;
    }

    /// <summary>Counts one more node, unless that exceeds <c>MathMaxNodesPerItem</c> (then <see cref="Exceeded"/> is set).</summary>
    /// <returns><see langword="true"/> when the node was counted.</returns>
    public bool TryCountNode()
    {
        if (NodeCount >= MathLimits.ForReading(Context.Scope.Limits.MathMaxNodesPerItem, MathLimits.MaxNodesPerItem))
        {
            Exceeded = true;
            return false;
        }

        NodeCount++;
        return true;
    }

    /// <summary>Claims a single child for the element that the reader is on. A second one is a duplicate: it is dropped with PS1907.</summary>
    /// <param name="taken">Whether the child was seen before; set by the call.</param>
    /// <returns><see langword="true"/> when the child is the first.</returns>
    public bool Claim(ref bool taken)
    {
        if (taken)
        {
            ReportRepaired("duplicate");
            return false;
        }

        taken = true;
        return true;
    }

    /// <summary>
    /// Reports PS1907 for the element that the reader is on, or for one of its attributes: a value or structure that was repaired (clamped, padded, defaulted or
    /// dropped). Reported once for a part, an element name and the reason.
    /// </summary>
    /// <param name="reason">The attribute name, or a short text that, with the element name, de-duplicates the diagnostic.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="reason"/> names an attribute of the element, which the location then names.</param>
    public void ReportRepaired(string reason, bool isAttribute = false)
    {
        Context.Scope.Diagnostics.Report(
            DiagnosticDescriptors.InvalidOMMLValueOrStructureRepaired,
            Reader.CurrentLocation(isAttribute ? reason : null),
            default,
            string.Concat(Reader.LocalName, isAttribute ? "@" : ":", reason));
    }

    /// <summary>Reports PS1901 for the element that the reader is on, which is kept as it is: once for a part and an element name.</summary>
    public void ReportUnknown()
    {
        Context.Scope.Diagnostics.Report(
            DiagnosticDescriptors.UnknownOMMLElementOrAttributePreserved,
            Reader.CurrentLocation(),
            default,
            string.Concat("{", Reader.NamespaceURI, "}", Reader.LocalName));
    }

    /// <summary>Reads the element that the reader is on, with its content, as the raw XML of the input, and leaves the reader on its end.</summary>
    /// <returns>The payload, which the caller places.</returns>
    public PreservedPayload ReadPayload()
    {
        return MathPreservation.ReadElement(this);
    }

    /// <summary>Reports PS1901 for the attribute that the reader is on, which no reader reads: once for a part and an attribute name.</summary>
    public void ReportUnknownAttribute()
    {
        Context.Scope.Diagnostics.Report(
            DiagnosticDescriptors.UnknownOMMLElementOrAttributePreserved,
            Reader.CurrentLocation(Reader.LocalName),
            default,
            string.Concat("@{", Reader.NamespaceURI, "}", Reader.LocalName));
    }

    /// <summary>Reads the <c>a:rPr</c> that the reader is on, with what the model does not hold kept on the properties.</summary>
    /// <param name="target">The properties, without any value.</param>
    public void ReadRunProperties(RunProperties target)
    {
        RunPropertiesReadResult result = RunPropertiesReader.Read(Context, Reader, target, Host, _recorder, Images);
        KeepLinks?.Invoke(target, result);
    }

    /// <summary>Ends the read: what is held for the last element goes to its node.</summary>
    public void Complete()
    {
        _recorder.Complete();
    }

    /// <summary>Gets or sets what <see cref="MathPreservation"/> keeps for the read: its adapter, created the first time something is preserved.</summary>
    internal MathPreservation.PreservationSink? Preservation { get; set; }
}
