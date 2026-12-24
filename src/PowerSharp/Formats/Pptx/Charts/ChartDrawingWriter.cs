// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Media;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Writes the changes of the user shapes of a chart into the XML of the chart drawing part (SR-CHM-111, table 5.12.1), the counterpart of <see cref="ChartDrawingReader"/>. The writers of the shapes of a
/// page write each changed shape, whose elements then get the names of <c>cdr:</c>. An anchor without a change keeps its XML, and so does everything that is not an anchor.
/// </summary>
internal static class ChartDrawingWriter
{
    private const string Cdr = "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing";
    private static readonly XNamespace s_cdr = Cdr;
    private static readonly XNamespace s_p = PptxNames.PresentationMl;
    private static readonly XNamespace s_a = PptxNames.DrawingMl;
    private static readonly XNamespace s_r = PptxNames.Relationships;
    private static readonly XNamespace s_mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private static readonly XmlReaderSettings s_readerSettings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false };

    /// <summary>Makes the root of a drawing without shapes, with the prefixes that PowerPoint writes.</summary>
    /// <returns>The element <c>c:userShapes</c>.</returns>
    public static XElement CreateRoot()
    {
        return new XElement(
            XNamespace.Get(ChartExNamespaces.C) + "userShapes",
            new XAttribute(XNamespace.Xmlns + "c", ChartExNamespaces.C),
            new XAttribute(XNamespace.Xmlns + "a", PptxNames.DrawingMl),
            new XAttribute(XNamespace.Xmlns + "cdr", Cdr));
    }

    /// <summary>Gets a hash of everything that the writer writes of each top-level shape, without its anchor. What a shape refers to counts, and not the identifiers of the part.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="readers">What the readers kept of them.</param>
    /// <param name="scope">The operation, whose limits apply; it gets no diagnostics.</param>
    /// <param name="partName">The name of the part.</param>
    /// <returns>The hashes, in the order of the shapes.</returns>
    public static IReadOnlyList<ImmutableArray<byte>> GetContents(ChartUserShapes shapes, PageShapeReaders readers, OperationScope scope, string partName)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(scope);
        if (shapes.Shapes.Count == 0)
        {
            return [];
        }

        using var silent = new OperationScope(scope.Limits, new DiagnosticsReporter(DiagnosticsSinks.Null));
        List<XElement> elements = WriteShapes(shapes, shapes.Shapes, readers, silent, partName, ContentImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance, isCanonical: true);
        return [.. elements.Select(static element => ImmutableArray.Create(SHA256.HashData(Encoding.UTF8.GetBytes(element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)))))];
    }

    /// <summary>Writes the drawing.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="shapes">The shapes.</param>
    /// <param name="changes">What changed in them.</param>
    /// <param name="isResized">Whether the frame of the chart has another size than in the file.</param>
    /// <param name="scope">The save.</param>
    /// <param name="partName">The name of the part that is written.</param>
    /// <param name="images">Makes the image relationships of the part.</param>
    /// <param name="hyperlinks">Makes its hyperlink relationships.</param>
    public static void Write(
        Stream output,
        ChartUserShapes shapes,
        ChartDrawingChanges changes,
        bool isResized,
        OperationScope scope,
        PartName partName,
        IBlipWriteHost images,
        IHyperlinkWriteHost hyperlinks)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ChartDrawingSource source = shapes.Source!;
        XElement root = source.LoadRoot();
        Update(root, shapes, changes, source.Readers, scope, partName.Value, images, hyperlinks, shapes.FrameSize, isResized);
        using var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CheckCharacters = false });
        writer.WriteStartDocument(standalone: true);
        root.WriteTo(writer);
    }

    /// <summary>Puts the changes into the XML that was read.</summary>
    /// <param name="root">The root of the drawing as it was read.</param>
    /// <param name="shapes">The shapes.</param>
    /// <param name="changes">What changed in them.</param>
    /// <param name="readers">What the readers kept of them.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="images">Makes the image relationships.</param>
    /// <param name="hyperlinks">Makes the hyperlink relationships.</param>
    /// <param name="size">The size of the chart frame, from which the transforms of the shapes follow, or <see langword="null"/> to leave them as they are.</param>
    /// <param name="isResized">Whether the frame has another size than in the file, so that the transform of every shape follows its anchor again.</param>
    public static void Update(
        XElement root,
        ChartUserShapes shapes,
        ChartDrawingChanges changes,
        PageShapeReaders readers,
        OperationScope scope,
        string partName,
        IBlipWriteHost images,
        IHyperlinkWriteHost hyperlinks,
        Size2D? size,
        bool isResized)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(readers);
        Shape[] changed = [.. shapes.Shapes.Where((_, i) => changes.Shapes[i].HasNewContent)];
        foreach (Shape shape in changed)
        {
            ThrowIfNotAllowed(shape);
        }

        var written = new Queue<XElement>(changed.Length == 0 ? [] : WriteShapes(shapes, changed, readers, scope, partName, images, hyperlinks, isCanonical: false));
        XElement[] anchors = PlaceAnchors(root, changes);
        for (int i = 0; i < anchors.Length; i++)
        {
            ChartDrawingShapeState state = changes.Shapes[i];
            XElement anchor = anchors[i];
            ChartShapeAnchor place = shapes.GetAnchor(shapes.Shapes[i]);
            if (state.HasNewAnchor)
            {
                WritePlace(anchor, place);
            }

            if (state.HasNewContent)
            {
                XElement element = written.Dequeue();
                XElement shape = ToDrawing(element);
                if (ChartDrawingReader.FindShape(anchor) is { } old)
                {
                    old.ReplaceWith(shape);
                }
                else
                {
                    anchor.Add(shape);
                }

                CopyDeclarations(element.Parent!, shape);
                if (readers.Blips is ChartDrawingCopyHost copied && images is not ChartDrawingCopyHost)
                {
                    CarryRelationships(shape, copied, images);
                }
            }

            if (size is { } chart && (state.HasNewContent || state.HasNewAnchor || isResized))
            {
                WriteTransform(ChartDrawingReader.FindShape(anchor)!, place.GetBounds(chart));
            }
        }
    }

    // Gives the anchor of each shape, in the order of the shapes. An anchor whose order did not change stays where it is between the other content of the root; the others follow the shape behind them.
    private static XElement[] PlaceAnchors(XElement root, ChartDrawingChanges changes)
    {
        XElement[] slots = [.. root.Nodes().Where(static node => ChartDrawingReader.FindShape(node) is not null).Cast<XElement>()];
        var anchors = new XElement[changes.Shapes.Length];
        var staying = new HashSet<XElement>();
        int last = -1;
        int lastStaying = -1;
        for (int i = 0; i < anchors.Length; i++)
        {
            int slot = changes.Shapes[i].Slot;
            anchors[i] = slot >= 0 ? slots[slot] : new XElement(s_cdr + "relSizeAnchor");
            if (slot > last)
            {
                _ = staying.Add(anchors[i]);
                last = slot;
                lastStaying = i;
            }
        }

        foreach (XElement slot in slots)
        {
            if (!staying.Contains(slot))
            {
                slot.Remove();
            }
        }

        bool declaresPrefix = root.GetPrefixOfNamespace(s_cdr) is not null;
        XElement? behind = null;
        for (int i = 0; i < anchors.Length; i++)
        {
            XElement anchor = anchors[i];
            if (!staying.Contains(anchor))
            {
                if (changes.Shapes[i].Slot < 0 && !declaresPrefix)
                {
                    anchor.Add(new XAttribute(XNamespace.Xmlns + "cdr", Cdr));
                }

                if (i > lastStaying)
                {
                    root.Add(anchor);
                }
                else if (behind is null)
                {
                    anchors[lastStaying == -1 ? 0 : Array.FindIndex(anchors, staying.Contains)].AddBeforeSelf(anchor);
                }
                else
                {
                    behind.AddAfterSelf(anchor);
                }
            }

            behind = anchor;
        }

        return anchors;
    }

    private static void WritePlace(XElement anchor, ChartShapeAnchor place)
    {
        bool isRelative = place.Kind == ChartShapeAnchorKind.RelativeSize;
        anchor.Name = s_cdr + (isRelative ? "relSizeAnchor" : "absSizeAnchor");
        anchor.Elements().Where(static child => child.Name == s_cdr + "from" || child.Name == s_cdr + "to" || child.Name == s_cdr + "ext").Remove();
        anchor.AddFirst(
            Marker("from", place.FromX, place.FromY),
            isRelative
                ? Marker("to", place.ToX ?? place.FromX, place.ToY ?? place.FromY)
                : new XElement(s_cdr + "ext", Emu("cx", place.Width.GetValueOrDefault().Emu), Emu("cy", place.Height.GetValueOrDefault().Emu)));

        static XElement Marker(string name, double x, double y)
        {
            return new XElement(s_cdr + name, new XElement(s_cdr + "x", XmlConvert.ToString(x)), new XElement(s_cdr + "y", XmlConvert.ToString(y)));
        }
    }

    // The transform of a shape has no say in its place, and other programs expect it to agree with the anchor. The child space of a group stays, so its children scale with it.
    private static void WriteTransform(XElement shape, Rect2D bounds)
    {
        XElement? transform;
        if (shape.Name.LocalName == "graphicFrame")
        {
            transform = shape.Element(s_cdr + "xfrm");
            if (transform is null)
            {
                transform = new XElement(s_cdr + "xfrm");
                shape.Element(s_cdr + "nvGraphicFramePr")!.AddAfterSelf(transform);
            }
        }
        else
        {
            XElement? properties = shape.Element(s_cdr + (shape.Name.LocalName == "grpSp" ? "grpSpPr" : "spPr"));
            if (properties is null)
            {
                return;
            }

            transform = properties.Element(s_a + "xfrm");
            if (transform is null)
            {
                transform = new XElement(s_a + "xfrm");
                properties.AddFirst(transform);
                if (shape.Name.LocalName == "grpSp")
                {
                    transform.Add(Corner("chOff", bounds), Extent("chExt", bounds));
                }
            }
        }

        transform.Elements().Where(static child => child.Name == s_a + "off" || child.Name == s_a + "ext").Remove();
        transform.AddFirst(Corner("off", bounds), Extent("ext", bounds));

        static XElement Corner(string name, Rect2D bounds)
        {
            return new XElement(s_a + name, Emu("x", bounds.X.Emu), Emu("y", bounds.Y.Emu));
        }

        static XElement Extent(string name, Rect2D bounds)
        {
            return new XElement(s_a + name, Emu("cx", bounds.Width.Emu), Emu("cy", bounds.Height.Emu));
        }
    }

    private static XAttribute Emu(string name, long value)
    {
        return new XAttribute(name, value.ToString(CultureInfo.InvariantCulture));
    }

    // A shape of cdr: has no nvPr, no extension list and no slide background.
    private static XElement ToDrawing(XElement element)
    {
        bool isShape = element.Name.Namespace == s_p;
        var copy = new XElement(isShape ? s_cdr + element.Name.LocalName : element.Name);
        foreach (XAttribute attribute in element.Attributes())
        {
            if (!(attribute.IsNamespaceDeclaration && attribute.Value == PptxNames.PresentationMl) && !(isShape && attribute.Name == "useBgFill"))
            {
                copy.Add(attribute);
            }
        }

        foreach (XNode node in element.Nodes())
        {
            if (node is not XElement child)
            {
                copy.Add(node);
            }
            else if (child.Name != s_p + "nvPr" && child.Name != s_p + PptxNames.ExtLst)
            {
                copy.Add(ToDrawing(child));
            }
        }

        return copy;
    }

    // The writers of a page declare the namespaces on the root of the part, which is another one here.
    private static void CopyDeclarations(XElement from, XElement shape)
    {
        string[] ignorable = ((string?)from.Attribute(s_mc + "Ignorable"))?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var used = new List<string>();
        foreach (XAttribute declaration in from.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration && attribute.Value != PptxNames.PresentationMl).ToArray())
        {
            string prefix = declaration.Name.LocalName;
            if (Uses(shape, prefix, declaration.Value))
            {
                used.Add(prefix);
                Declare(shape, prefix, declaration.Value);
            }
        }

        string[] tokens = [.. ignorable.Where(used.Contains)];
        if (tokens.Length > 0)
        {
            Declare(shape, "mc", s_mc.NamespaceName);
            shape.SetAttributeValue(s_mc + "Ignorable", string.Join(' ', tokens));
        }
    }

    private static void Declare(XElement shape, string prefix, string namespaceUri)
    {
        if (shape.GetNamespaceOfPrefix(prefix)?.NamespaceName != namespaceUri)
        {
            shape.SetAttributeValue(XNamespace.Xmlns + prefix, namespaceUri);
        }
    }

    private static bool Uses(XElement shape, string prefix, string namespaceUri)
    {
        foreach (XElement element in shape.DescendantsAndSelf())
        {
            if (element.Name.NamespaceName == namespaceUri)
            {
                return true;
            }

            foreach (XAttribute attribute in element.Attributes())
            {
                if (!attribute.IsNamespaceDeclaration
                    && (attribute.Name.NamespaceName == namespaceUri || (attribute.Name.LocalName is "Requires" or "Ignorable" or "ProcessContent" or "MustUnderstand" && attribute.Value.Split(' ').Contains(prefix))))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Kept content of a copy names what the copy holds in memory.
    private static void CarryRelationships(XElement shape, ChartDrawingCopyHost copied, IBlipWriteHost images)
    {
        foreach (XAttribute attribute in shape.DescendantsAndSelf().Attributes().Where(static attribute => attribute.Name.Namespace == s_r && ChartDrawingCopyHost.IsCopy(attribute.Value)).ToArray())
        {
            attribute.Value = RawXmlRelationships.Carry(attribute.Value, copied, images);
        }
    }

    private static List<XElement> WriteShapes(
        ChartUserShapes shapes,
        IEnumerable<Shape> chosen,
        PageShapeReaders readers,
        OperationScope scope,
        string partName,
        IBlipWriteHost images,
        IHyperlinkWriteHost hyperlinks,
        bool isCanonical)
    {
        var writers = new PageShapeWriters(images, hyperlinks, readers, isCanonical: isCanonical);
        if (isCanonical)
        {
            writers.Seams.CustomData = CanonicalNodeWriter.WriteCustomData;
        }

        PageShapeTreeWriter tree = writers.ShapeTree;
        using var output = new MemoryStream();
        using var writer = new PptxXmlWriter(output, scope, partName);
        var emitter = new PreservedXmlEmitter(scope, readContext: null, partName);
        var session = new PageWriteSession(
            writer,
            emitter,
            AlternateContentLayout.Empty.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, partName),
            ExtensionListHandler.Default,
            PagePartLayout.Empty,
            tree);
        tree.Plan(session, shapes.Tree);
        var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
        _ = namespaces.UseKnown("a");
        _ = namespaces.UseKnown("r");
        tree.RegisterNamespaces(namespaces, shapes.Tree);
        emitter.StartRoot(writer, PptxNames.SpTree, namespaces);
        foreach (Shape shape in chosen)
        {
            session.WriteNode(writer.Writer, shape);
        }

        writer.EndElement();
        writer.Complete();
        output.Position = 0;
        using var reader = XmlReader.Create(output, s_readerSettings);
        return [.. XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace).Elements()];
    }

    private static void ThrowIfNotAllowed(Shape shape)
    {
        foreach (Shape each in shape is GroupShape group ? group.Shapes.Prepend(shape) : [shape])
        {
            if (!ReferenceEquals(each, shape))
            {
                ThrowIfNotAllowed(each);
            }
            else if (each is not (AutoShape or Connector or GroupShape or PictureFrame or Table or UnknownGraphicFrame or UnknownShape) || each is MediaFrame)
            {
                throw new InvalidOperationException("A chart drawing cannot hold " + each.DiagnosticName + ": user shapes of a chart are shapes, lines, pictures, tables and groups of them.");
            }
        }
    }

    // Names an image by its part, so that comparing shapes does not read the images of the file.
    private sealed class ContentImageHost : IBlipWriteHost
    {
        public static ContentImageHost Instance { get; } = new();

        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            return image is { Deferred: not null, PartName: { } part } ? "p:" + part : CanonicalNodeWriter.ImageHost.Instance.AddImageRelationship(image, role);
        }

        public string AddLinkRelationship(Uri link)
        {
            return CanonicalNodeWriter.ImageHost.Instance.AddLinkRelationship(link);
        }

        public string? KeepUnresolvedRelationship(string id)
        {
            return null;
        }

        public string? KeepOtherRelationship(Relationship relationship)
        {
            return CanonicalNodeWriter.ImageHost.Instance.KeepOtherRelationship(relationship);
        }
    }
}
