// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Fuzz.Targets;

/// <summary>What one read of a slide part left: the tree and the tables of the readers that the shape-tree read registers.</summary>
internal sealed class FuzzShapeTreeReading
{
    /// <summary>Gets the shape tree.</summary>
    public required ShapeTree Tree { get; init; }

    /// <summary>Gets what the part kept around the shapes (alternate-content blocks, extension lists).</summary>
    public required PagePartLayout Layout { get; init; }

    /// <summary>Gets the state that the writer needs from the read.</summary>
    public required ShapeReadState State { get; init; }

    /// <summary>Gets the geometry of the shapes.</summary>
    public required ShapeGeometryTable Geometries { get; init; }

    /// <summary>Gets the number of shapes the reader counted, at any depth, unknown ones included.</summary>
    public required int ShapeCount { get; init; }
}

/// <summary>One shape of a tree, flattened in paint order, for the comparison of two reads.</summary>
/// <param name="Depth">The number of groups the shape is in.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Id">The shape ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Geometry">The geometry of the shape, or <see langword="null"/>.</param>
internal readonly record struct FuzzShapeEntry(int Depth, ShapeKind Kind, uint Id, string Name, ShapeGeometry? Geometry);

/// <summary>
/// The shape-tree harness of the two shape targets (T09.17.04, T09.17.05): a slide part is read through <see cref="ShapeTreeReader"/> with the readers that exist for the parts of a shape
/// (the non-visual properties and the shape properties with their geometry; what no reader takes is kept verbatim), and a tree is written back through <see cref="ShapeTreeWriter"/>. It
/// is the wiring of the tests of the geometry mapping, without the test framework.
/// </summary>
internal static class ShapeTreeFuzz
{
    /// <summary>The name of the part.</summary>
    public const string SlidePart = "/ppt/slides/slide1.xml";

    /// <summary>The PresentationML namespace.</summary>
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    /// <summary>The DrawingML namespace.</summary>
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";

    // The part around the tree: the prefixes of a slide part and one for unknown content.
    private const string RootStart =
        "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:p14=\"" + P14 + "\" xmlns:a14=\"" + A14 + "\" xmlns:x=\"urn:fuzz:x\"><p:cSld>";

    private const string RootEnd = "</p:cSld></p:sld>";

    /// <summary>The non-visual properties and group properties that every tree starts with.</summary>
    public const string TreeHeader =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    /// <summary>The start of the <c>p:sp</c> that holds the shape properties that the custom geometry target fills.</summary>
    public const string ShapeStart =
        "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Shape\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"457200\"/></a:xfrm>";

    /// <summary>The end of the <c>p:sp</c> that <see cref="ShapeStart"/> began.</summary>
    public const string ShapeEnd = "</p:spPr></p:sp>";

    /// <summary>Wraps the markup of a tree, which is the <c>p:spTree</c> and what is in it, in a slide part.</summary>
    /// <param name="tree">The markup.</param>
    /// <returns>The part.</returns>
    public static byte[] WrapTree(ReadOnlySpan<byte> tree)
    {
        return Concatenate(Encoding.UTF8.GetBytes(RootStart), tree, Encoding.UTF8.GetBytes(RootEnd));
    }

    /// <summary>Wraps shape content, which goes in the shape properties of one shape of a tree, in a slide part.</summary>
    /// <param name="shapeProperties">The content of <c>p:spPr</c> after the transform.</param>
    /// <returns>The part.</returns>
    public static byte[] WrapShapeProperties(ReadOnlySpan<byte> shapeProperties)
    {
        byte[] start = Encoding.UTF8.GetBytes(RootStart + "<p:spTree>" + TreeHeader + ShapeStart);
        byte[] end = Encoding.UTF8.GetBytes(ShapeEnd + "</p:spTree>" + RootEnd);
        return Concatenate(start, shapeProperties, end);
    }

    /// <summary>Reads the shape tree of a slide part.</summary>
    /// <param name="scope">The scope of the run.</param>
    /// <param name="part">The part.</param>
    /// <returns>The reading, or <see langword="null"/> when the part has no <c>p:spTree</c>.</returns>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    public static FuzzShapeTreeReading? Read(OperationScope scope, byte[] part)
    {
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(part, writable: false), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && string.Equals(reader.LocalName, "spTree", StringComparison.Ordinal) && string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal)))
        {
        }

        if (reader.EOF)
        {
            return null;
        }

        var seams = new ShapeTreeSeams();
        var transforms = new ShapeTransformTable();
        var geometries = new ShapeGeometryTable();
        var nonVisual = new NonVisualPropertiesReader(null);
        nonVisual.Register(seams);
        GeometryMapping.Register(seams, transforms, geometries, null, reportMissingTransform: false);

        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
        _ = AlternateContentShapeReader.Apply(blocks, scope, SlidePart);
        var layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill);
        return new FuzzShapeTreeReading
        {
            Tree = tree,
            Layout = layout,
            State = new ShapeReadState { NonVisual = nonVisual, Transforms = transforms, Geometries = geometries },
            Geometries = geometries,
            ShapeCount = result.ShapeCount,
        };
    }

    /// <summary>Writes a tree that was read, as the part of a slide.</summary>
    /// <param name="scope">The scope of the run.</param>
    /// <param name="reading">The reading.</param>
    /// <returns>The part.</returns>
    public static byte[] Write(OperationScope scope, FuzzShapeTreeReading reading)
    {
        ShapeTree tree = reading.Tree;
        PagePartLayout layout = reading.Layout;
        var seams = new ShapeTreeWriteSeams { ShapePropertiesContent = GeometryMapping.CreateContentWriter(null) };
        var shapeTreeWriter = new ShapeTreeWriter(seams, reading.State);
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
            AlternateContentSave save = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        return stream.ToArray();
    }

    /// <summary>Lists the shapes of a tree in paint order, groups before their children.</summary>
    /// <param name="reading">The reading.</param>
    /// <returns>The shapes.</returns>
    public static List<FuzzShapeEntry> Describe(FuzzShapeTreeReading reading)
    {
        var entries = new List<FuzzShapeEntry>();
        Collect(reading, reading.Tree.Shapes, 0, entries);
        return entries;
    }

    /// <summary>Renders the shapes as text, one line each: the digest of a read.</summary>
    /// <param name="entries">The shapes.</param>
    /// <returns>The text.</returns>
    public static string Render(List<FuzzShapeEntry> entries)
    {
        var text = new StringBuilder();
        foreach (FuzzShapeEntry entry in entries)
        {
            _ = text.Append(' ', entry.Depth).Append(entry.Kind).Append('#').Append(entry.Kind == ShapeKind.UnknownShape ? "-" : entry.Id.ToString(CultureInfo.InvariantCulture)).Append('[').Append(Escape(entry.Name)).Append(']');
            if (entry.Geometry is not null)
            {
                _ = text.Append(' ').Append(entry.Geometry.GetType().Name);
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Shows control characters and everything outside ASCII as escapes, so that a message and a digest are stable text.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The escaped text.</returns>
    public static string Escape(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            _ = c is >= ' ' and <= '~' ? text.Append(c) : text.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
        }

        return text.ToString();
    }

    /// <summary>Shows a part as escaped text, cut to a length that fits a message.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The text.</returns>
    public static string Show(byte[] part)
    {
        string text = Encoding.UTF8.GetString(part);
        return Escape(text.Length > 2048 ? text[..2048] : text);
    }

    /// <summary>Makes the infoset of a written part comparable: its elements by namespace name and local name with their attributes in order of name, and its text.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The canonical text.</returns>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    public static string Canonical(byte[] part)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = new MemoryStream(part, writable: false);
        using var reader = XmlReader.Create(stream, settings);
        var text = new StringBuilder();
        var attributes = new List<string>();
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    bool isEmpty = reader.IsEmptyElement;
                    _ = text.Append('<').Append('{').Append(reader.NamespaceURI).Append('}').Append(reader.LocalName);
                    attributes.Clear();
                    if (reader.MoveToFirstAttribute())
                    {
                        do
                        {
                            if (!string.Equals(reader.NamespaceURI, "http://www.w3.org/2000/xmlns/", StringComparison.Ordinal))
                            {
                                attributes.Add(string.Concat("{", reader.NamespaceURI, "}", reader.LocalName, "=", Escape(reader.Value)));
                            }
                        }
                        while (reader.MoveToNextAttribute());
                        _ = reader.MoveToElement();
                    }

                    attributes.Sort(StringComparer.Ordinal);
                    foreach (string attribute in attributes)
                    {
                        _ = text.Append(' ').Append(attribute);
                    }

                    _ = text.Append(isEmpty ? "></>" : ">");
                    break;
                case XmlNodeType.EndElement:
                    _ = text.Append("</>");
                    break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    _ = text.Append('[').Append(Escape(reader.Value)).Append(']');
                    break;
                default:
                    break;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Tells whether a part has an <c>mc:AlternateContent</c> block that the readers do not track: one whose nearest ancestor outside the markup-compatibility namespace is not one of the given elements of
    /// PresentationML, or that is in a branch of another block. The readers track the blocks among the shapes of a tree or a group; a block anywhere else is recorded with the element that holds it while the
    /// reader maps the elements of its selected branch as well, so every write adds the branch once more.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="trackedParents">The local names of the elements of PresentationML that hold tracked blocks; none to find every block.</param>
    /// <returns>
    /// <see langword="true"/> when there is such a block. <see langword="true"/> also when the framework reader cannot read the part (it is stricter than the reader of the library) and the part
    /// mentions a block, so that the answer errs on the side of not judging.
    /// </returns>
    public static bool HasUntrackedBlock(byte[] part, params string[] trackedParents)
    {
        try
        {
            // The safe reader of the library recovers a character that XML 1.0 forbids as U+FFFD (PS0692); the framework reader is told to let it pass, so that the part can be looked at.
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false };
            using var stream = new MemoryStream(part, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            var open = new List<(string Namespace, string Name)>();
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement)
                {
                    open.RemoveAt(open.Count - 1);
                    continue;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (IsBlock(reader.NamespaceURI, reader.LocalName))
                {
                    int parent = open.Count - 1;
                    while (parent >= 0 && string.Equals(open[parent].Namespace, Mc, StringComparison.Ordinal))
                    {
                        parent--;
                    }

                    if (parent < 0
                        || !string.Equals(open[parent].Namespace, P, StringComparison.Ordinal)
                        || Array.IndexOf(trackedParents, open[parent].Name) < 0
                        || open.Exists(static element => IsBlock(element.Namespace, element.Name)))
                    {
                        return true;
                    }
                }

                if (!reader.IsEmptyElement)
                {
                    open.Add((reader.NamespaceURI, reader.LocalName));
                }
            }
        }
        catch (XmlException)
        {
            return Encoding.UTF8.GetString(part).Contains("AlternateContent", StringComparison.Ordinal);
        }

        return false;
    }

    private static bool IsBlock(string namespaceUri, string localName)
    {
        return string.Equals(namespaceUri, Mc, StringComparison.Ordinal) && string.Equals(localName, "AlternateContent", StringComparison.Ordinal);
    }

    private static void Collect(FuzzShapeTreeReading reading, ShapeCollection shapes, int depth, List<FuzzShapeEntry> entries)
    {
        foreach (Shape shape in shapes)
        {
            entries.Add(new FuzzShapeEntry(depth, shape.Kind, shape.Id, shape.Name, reading.Geometries.Get(shape)));
            if (shape is GroupShape group)
            {
                Collect(reading, group.Shapes, depth + 1, entries);
            }
        }
    }

    private static byte[] Concatenate(byte[] start, ReadOnlySpan<byte> middle, byte[] end)
    {
        byte[] part = new byte[start.Length + middle.Length + end.Length];
        start.CopyTo(part, 0);
        middle.CopyTo(part.AsSpan(start.Length));
        end.CopyTo(part, start.Length + middle.Length);
        return part;
    }
}
