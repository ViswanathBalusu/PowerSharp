// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>The anchor that a comment moniker maps to, and whether the element it names is missing from the slide.</summary>
/// <param name="Anchor">The anchor; a <see cref="SlideAnchor"/> when <paramref name="Retargeted"/> is <see langword="true"/>.</param>
/// <param name="Retargeted"><see langword="true"/> when the moniker named a shape that the slide does not have, so that the comment now anchors to the slide (PS0709).</param>
internal readonly record struct CommentMonikerRead(CommentAnchor Anchor, bool Retargeted);

/// <summary>
/// Maps the anchor monikers of a modern comment (<c>pc:sldMkLst</c>, <c>ac:deMkLst</c>, <c>ac:txMkLst</c> and <c>p188:unknownAnchor</c>, [MS-PPTX] 2.1.5 and 5.14) to the
/// <see cref="CommentAnchor"/> types of the model and back (spec 07 section 3.4 and 5.5, SR-DOM-054, FR-DOM-167, FR-DOM-168; T07.16.05).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Read"/> maps <c>pc:sldMkLst</c> (<c>pc:docMk</c>, <c>pc:sldMk@cId@sldId</c>) to <see cref="SlideAnchor"/>; <c>ac:deMkLst</c> (the two slide monikers,
/// then one or more drawing monikers) to <see cref="ShapeAnchor"/> of the last drawing moniker; <c>ac:txMkLst</c> (the same, then <c>ac:txMk@cp@len</c> with an optional
/// <c>ac:context@len@hash</c>) to <see cref="TextRangeAnchor"/>; and <c>p188:unknownAnchor</c> to <see cref="UnknownAnchor"/> with the XML of the file. A drawing moniker is
/// <c>ac:spMk</c> (shapes and text boxes), <c>ac:grpSpMk</c> (groups), <c>ac:cxnSpMk</c> (connectors), <c>ac:picMk</c> (pictures), <c>ac:inkMk</c> (ink) or <c>ac:graphicFrameMk</c>
/// (graphic frames), each with <c>id</c> and an optional <c>creationId</c>; the <c>id</c> is the ID of the shape and the creation ID the <c>a16:creationId</c> that the
/// shape has. Any other element of the two moniker namespaces in the anchor place, and a list whose content is not as described (an unknown drawing moniker, a missing
/// slide moniker, a negative or overflowing range), is an <see cref="UnknownAnchor"/> too, so it is written back as it was and never retargeted.
/// </para>
/// <para>
/// <b>Missing targets.</b> A shape or text range anchor is looked up on the slide by ID, and when the ID names no shape or a shape with another creation ID, by creation ID
/// (an editor keeps the creation ID across a renumbering). A shape that is not found retargets the comment to <see cref="SlideAnchor"/> and <see cref="Read"/> says so, for
/// the caller to report PS0709 (FR-DOM-168). The slide's shape tree has to be read before the comments part, or every shape anchor retargets.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes the XML of the file again while <see cref="Comment.AnchorXml"/> still maps to <see cref="Comment.Anchor"/>, so that the kind of
/// the drawing moniker, the monikers of the groups around a shape, <c>ac:context</c>, the slide monikers and every attribute stay as they were. Otherwise it writes the moniker
/// of the anchor: <c>pc:sldMkLst</c> with the creation ID (0 when the slide has none) and ID of the slide for a <see cref="SlideAnchor"/>, which is also what a comment without
/// an anchor element gets; <c>ac:deMkLst</c> or <c>ac:txMkLst</c> with the monikers of the groups that hold the shape, outermost first, then the moniker of the shape itself, whose
/// element follows its <see cref="ShapeKind"/>; the unknown anchor as its XML. A text range without the XML of a file has no <c>ac:context</c>. Every moniker is written as a
/// self-contained element that declares the prefixes it uses, as PowerPoint writes it, and with the serialization of the framework writer (<c>&lt;x /&gt;</c> for an empty element),
/// the same as the XML of a file that was read.
/// </para>
/// </remarks>
internal static class CommentMonikerMapper
{
    /// <summary>The namespace of the PresentationML command monikers (<c>pc</c>, [MS-PPTX] 2.6).</summary>
    internal const string Pc = "http://schemas.microsoft.com/office/powerpoint/2013/main/command";

    /// <summary>The namespace of the DrawingML command monikers (<c>ac</c>, [MS-ODRAWXML]).</summary>
    internal const string Ac = "http://schemas.microsoft.com/office/drawing/2013/main/command";

    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string UnknownAnchorName = "unknownAnchor";

    private static readonly XNamespace s_pc = Pc;
    private static readonly XNamespace s_ac = Ac;

    // The XML of an anchor was read under the limits of the part; it is well-formed and has no document type declaration.
    private static readonly XmlReaderSettings s_settings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    /// <summary>
    /// Tells whether a child of <c>p188:cm</c> in front of <c>p188:pos</c> is an anchor that this mapper reads: any element of the moniker namespaces (<c>pc</c>, <c>ac</c>), and
    /// <c>p188:unknownAnchor</c>.
    /// </summary>
    /// <param name="namespaceUri">The namespace of the element.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <returns><see langword="true"/> when <see cref="Read"/> maps the element.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static bool IsAnchorElement(string namespaceUri, string localName)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        ArgumentNullException.ThrowIfNull(localName);
        return string.Equals(namespaceUri, Pc, StringComparison.Ordinal)
            || string.Equals(namespaceUri, Ac, StringComparison.Ordinal)
            || (string.Equals(namespaceUri, P188, StringComparison.Ordinal) && string.Equals(localName, UnknownAnchorName, StringComparison.Ordinal));
    }

    /// <summary>Maps the XML of an anchor element to an anchor of the model and resolves it against the shapes of the slide (SR-DOM-054, FR-DOM-168).</summary>
    /// <param name="xml">The element as raw XML, with the namespace declarations that its names need.</param>
    /// <param name="slide">The slide of the comment, whose shape tree is read.</param>
    /// <returns>The anchor, and whether it was retargeted to the slide because its shape is missing.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static CommentMonikerRead Read(string xml, Slide slide)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(slide);
        CommentAnchor anchor = Parse(xml);
        switch (anchor)
        {
            case ShapeAnchor shape:
                return TryResolve(slide, shape.ShapeId, shape.CreationId, out uint shapeId)
                    ? new CommentMonikerRead(shape with { ShapeId = shapeId }, false)
                    : new CommentMonikerRead(new SlideAnchor(), true);
            case TextRangeAnchor range:
                return TryResolve(slide, range.ShapeId, range.CreationId, out uint textShapeId)
                    ? new CommentMonikerRead(range with { ShapeId = textShapeId }, false)
                    : new CommentMonikerRead(new SlideAnchor(), true);
            default:
                return new CommentMonikerRead(anchor, false);
        }
    }

    /// <summary>Maps the XML of an anchor element to an anchor of the model without looking at the slide: the shape and text range anchors name the IDs of the file.</summary>
    /// <param name="xml">The element as raw XML.</param>
    /// <returns>The anchor; an <see cref="UnknownAnchor"/> of <paramref name="xml"/> when the element is not a moniker that the model maps.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    public static CommentAnchor Parse(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        XElement? root = TryLoad(xml);
        if (root is null)
        {
            return new UnknownAnchor(xml);
        }

        XName name = root.Name;
        if (name == s_pc + "sldMkLst")
        {
            return TryScan(root, allowDrawing: false, allowText: false, out _, out _) ? new SlideAnchor() : new UnknownAnchor(xml);
        }

        if (name == s_ac + "deMkLst")
        {
            return TryScan(root, allowDrawing: true, allowText: false, out DrawingMoniker target, out _)
                ? new ShapeAnchor(target.Id, target.CreationId)
                : new UnknownAnchor(xml);
        }

        if (name == s_ac + "txMkLst")
        {
            return TryScan(root, allowDrawing: true, allowText: true, out DrawingMoniker target, out (int Start, int Length) range)
                ? new TextRangeAnchor(target.Id, target.CreationId, range.Start, range.Length)
                : new UnknownAnchor(xml);
        }

        return new UnknownAnchor(xml);
    }

    /// <summary>
    /// Writes the anchor element of a modern comment (SR-DOM-054): the XML of the file while it still maps to the anchor of the comment, otherwise the moniker of the anchor.
    /// </summary>
    /// <param name="writer">The writer of the part, positioned in the start tag or the content of <c>p188:cm</c> before its first child.</param>
    /// <param name="slide">The slide of the comment, which the monikers name and whose shapes give the kinds and the creation IDs.</param>
    /// <param name="comment">The modern top-level comment.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, Slide slide, Comment comment)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(comment);
        CommentAnchor anchor = comment.Anchor;
        string xml = comment.AnchorXml is { } kept && Parse(kept).Equals(anchor) ? kept : Generate(slide, anchor);
        writer.Writer.WriteRaw(xml);
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    private static XElement? TryLoad(string xml)
    {
        try
        {
            using var input = new StringReader(xml);
            using var reader = XmlReader.Create(input, s_settings);
            return XElement.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    // Reads the children of a moniker list in the order of the schema: docMk, sldMk, one or more drawing monikers, txMk. The target is the last drawing moniker.
    private static bool TryScan(XElement root, bool allowDrawing, bool allowText, out DrawingMoniker target, out (int Start, int Length) range)
    {
        target = default;
        range = default;
        int stage = 0;
        foreach (XElement child in root.Elements())
        {
            XName name = child.Name;
            if (name == s_pc + "docMk" && stage == 0)
            {
                stage = 1;
            }
            else if (name == s_pc + "sldMk" && stage <= 1)
            {
                stage = 2;
            }
            else if (allowDrawing && stage is 2 or 3 && TryReadDrawing(child, out DrawingMoniker moniker))
            {
                target = moniker;
                stage = 3;
            }
            else if (allowText && stage == 3 && name == s_ac + "txMk" && TryReadRange(child, out range))
            {
                stage = 4;
            }
            else
            {
                return false;
            }
        }

        return allowText ? stage == 4 : allowDrawing ? stage == 3 : stage == 2;
    }

    private static bool TryReadDrawing(XElement element, out DrawingMoniker moniker)
    {
        moniker = default;
        if (element.Name.Namespace != s_ac || element.Name.LocalName is not ("spMk" or "grpSpMk" or "graphicFrameMk" or "cxnSpMk" or "picMk" or "inkMk"))
        {
            return false;
        }

        if (!uint.TryParse(element.Attribute("id")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint id))
        {
            return false;
        }

        // A creation ID that is not a GUID names nothing: the shape is found by its ID alone.
        Guid? creationId = Guid.TryParse(element.Attribute("creationId")?.Value, CultureInfo.InvariantCulture, out Guid parsed) ? parsed : null;
        moniker = new DrawingMoniker(id, creationId);
        return true;
    }

    private static bool TryReadRange(XElement element, out (int Start, int Length) range)
    {
        range = default;
        if (!int.TryParse(element.Attribute("cp")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int start)
            || !int.TryParse(element.Attribute("len")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int length)
            || length > int.MaxValue - start)
        {
            return false;
        }

        range = (start, length);
        return true;
    }

    // The shape of the ID, or when the ID names none or another shape, the shape of the creation ID.
    private static bool TryResolve(Slide slide, uint shapeId, Guid? creationId, out uint resolvedId)
    {
        ShapeTree tree = slide.Shapes;
        Shape? shape = tree.FindById(shapeId);
        if (shape is not null && (creationId is null || shape.CreationId is null || creationId == shape.CreationId))
        {
            resolvedId = shape.Id;
            return true;
        }

        if (creationId is { } wanted)
        {
            foreach (Shape candidate in tree.Descendants())
            {
                if (candidate.CreationId == wanted)
                {
                    resolvedId = candidate.Id;
                    return true;
                }
            }
        }

        resolvedId = 0;
        return false;
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    private static string Generate(Slide slide, CommentAnchor anchor)
    {
        switch (anchor)
        {
            case ShapeAnchor shape:
                return GenerateDrawingList(slide, "deMkLst", shape.ShapeId, shape.CreationId, range: null);
            case TextRangeAnchor range:
                return GenerateDrawingList(slide, "txMkLst", range.ShapeId, range.CreationId, (range.Start, range.Length));
            case UnknownAnchor unknown when TryLoad(unknown.RawXml) is not null:
                return unknown.RawXml;
            default:
                // A slide anchor, and an unknown anchor whose XML is not well-formed, which would corrupt the part.
                return "<pc:sldMkLst xmlns:pc=\"" + Pc + "\">" + SlideMonikers(slide) + "</pc:sldMkLst>";
        }
    }

    private static string GenerateDrawingList(Slide slide, string listName, uint shapeId, Guid? creationId, (int Start, int Length)? range)
    {
        var text = new StringBuilder(384);
        _ = text.Append("<ac:").Append(listName).Append(" xmlns:pc=\"").Append(Pc).Append("\" xmlns:ac=\"").Append(Ac).Append("\">").Append(SlideMonikers(slide));
        Shape? shape = slide.Shapes.FindById(shapeId);
        if (shape is null)
        {
            AppendDrawing(text, "spMk", shapeId, creationId);
        }
        else
        {
            // The groups around the shape, outermost first, then the shape.
            var groups = new List<GroupShape>();
            for (ModelNode? node = shape.Parent; node is GroupShape group; node = group.Parent)
            {
                groups.Add(group);
            }

            for (int i = groups.Count - 1; i >= 0; i--)
            {
                AppendDrawing(text, "grpSpMk", groups[i].Id, groups[i].CreationId);
            }

            AppendDrawing(text, MonikerName(shape.Kind), shape.Id, creationId ?? shape.CreationId);
        }

        if (range is { } span)
        {
            _ = text.Append("<ac:txMk cp=\"").Append(span.Start.ToString(CultureInfo.InvariantCulture))
                .Append("\" len=\"").Append(span.Length.ToString(CultureInfo.InvariantCulture)).Append("\" />");
        }

        return text.Append("</ac:").Append(listName).Append('>').ToString();
    }

    private static string SlideMonikers(Slide slide)
    {
        return "<pc:docMk /><pc:sldMk cId=\"" + (slide.CreationId ?? 0).ToString(CultureInfo.InvariantCulture)
            + "\" sldId=\"" + slide.Id.ToString(CultureInfo.InvariantCulture) + "\" />";
    }

    private static void AppendDrawing(StringBuilder text, string name, uint id, Guid? creationId)
    {
        _ = text.Append("<ac:").Append(name).Append(" id=\"").Append(id.ToString(CultureInfo.InvariantCulture)).Append('"');
        if (creationId is { } guid)
        {
            _ = text.Append(" creationId=\"").Append(guid.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant()).Append('"');
        }

        _ = text.Append(" />");
    }

    // The drawing moniker of a kind of shape; kinds without a moniker of their own are shapes.
    private static string MonikerName(ShapeKind kind)
    {
        return kind switch
        {
            ShapeKind.Group => "grpSpMk",
            ShapeKind.Connector => "cxnSpMk",
            ShapeKind.Picture or ShapeKind.Audio or ShapeKind.Video or ShapeKind.CameraFeed => "picMk",
            ShapeKind.Ink or ShapeKind.InkActions => "inkMk",
            ShapeKind.Table or ShapeKind.Chart or ShapeKind.SmartArt or ShapeKind.OleObject or ShapeKind.LegacyDiagram or ShapeKind.SlideZoom
                or ShapeKind.SectionZoom or ShapeKind.SummaryZoom or ShapeKind.Model3D or ShapeKind.UnknownGraphicFrame => "graphicFrameMk",
            _ => "spMk",
        };
    }

    private readonly record struct DrawingMoniker(uint Id, Guid? CreationId);
}
