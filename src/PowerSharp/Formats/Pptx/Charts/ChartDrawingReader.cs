// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads the chart drawing part, <c>c:userShapes</c> (SR-CHM-110, table 5.12.1). The shapes of <c>cdr:</c> have the content of those of a slide, so they are renamed into a shape tree of
/// PresentationML and read by the readers of the shapes of a page. The part itself stays as it is in the package.
/// </summary>
internal static class ChartDrawingReader
{
    private const string Cdr = "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing";
    private static readonly XNamespace s_cdr = Cdr;
    private static readonly XNamespace s_chart = ChartExNamespaces.C;
    private static readonly XNamespace s_p = PptxNames.PresentationMl;

    /// <summary>Reads the drawing part.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="part">The drawing part.</param>
    /// <param name="images">What resolves the image relationships of the drawing part.</param>
    /// <param name="hyperlinks">What resolves its hyperlink relationships.</param>
    /// <param name="late">What reads the part again after the load.</param>
    /// <param name="checkCount">Gets the number of shapes, those in groups included, before they are read, and tells whether they may be.</param>
    /// <returns>The shapes, or <see langword="null"/> when the part is not a chart drawing or has too many shapes; it is then only kept.</returns>
    public static ChartUserShapes? Read(PptxReadContext context, OpcPart part, IBlipReadHost images, IHyperlinkReadHost hyperlinks, LatePartReads late, Func<int, bool> checkCount)
    {
        if (LoadRoot(context, part) is not { } root)
        {
            Report(context, part.Name.Value, "/");
            return null;
        }

        if (!checkCount(root.Descendants().Count(static element => element.Name.Namespace == s_cdr && IsShape(element.Name.LocalName))))
        {
            return null;
        }

        ChartUserShapes shapes = Read(context, root, part.Name.Value, images, hyperlinks, out PageShapeReaders readers);
        shapes.Source = new ChartDrawingSource(part.Name.Value, late, own => LoadRoot(own, part)!, images, hyperlinks, readers, shapes);
        return shapes;
    }

    /// <summary>Reads the XML of the drawing part.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="part">The part.</param>
    /// <returns>The root with Transitional names, or <see langword="null"/> when the part is not a chart drawing.</returns>
    public static XElement? LoadRoot(PptxReadContext context, OpcPart part)
    {
        try
        {
            using Stream source = part.OpenRead();
            using XmlReader reader = context.OpenUninterpreted(source, part.Name.Value);
            var root = XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
            return root.Name == s_chart + "userShapes" ? root : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>Finds the shape of an anchor.</summary>
    /// <param name="node">A node of the root.</param>
    /// <returns>The shape, or <see langword="null"/> for anything that is not an anchor with a shape.</returns>
    public static XElement? FindShape(XNode node)
    {
        return node is XElement anchor && (anchor.Name == s_cdr + "relSizeAnchor" || anchor.Name == s_cdr + "absSizeAnchor")
            ? anchor.Elements().FirstOrDefault(static child => child.Name.Namespace == s_cdr && IsShape(child.Name.LocalName))
            : null;
    }

    private static bool IsShape(string localName)
    {
        return localName is "sp" or "grpSp" or "graphicFrame" or "cxnSp" or "pic";
    }

    /// <summary>Reads the shapes and anchors of a drawing.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="root">The root of the drawing.</param>
    /// <param name="name">The name of the part.</param>
    /// <param name="images">What resolves the image relationships.</param>
    /// <param name="hyperlinks">What resolves the hyperlink relationships.</param>
    /// <param name="kept">What the readers kept of the shapes, for their writer.</param>
    /// <returns>The shapes.</returns>
    public static ChartUserShapes Read(PptxReadContext context, XElement root, string name, IBlipReadHost images, IHyperlinkReadHost hyperlinks, out PageShapeReaders kept)
    {
        var tree = new XElement(
            s_p + "spTree",
            new XAttribute(XNamespace.Xmlns + "p", s_p.NamespaceName),
            new XElement(s_p + "nvGrpSpPr", new XElement(s_p + "cNvPr", new XAttribute("id", "0"), new XAttribute("name", string.Empty)), new XElement(s_p + "cNvGrpSpPr"), new XElement(s_p + "nvPr")),
            new XElement(s_p + "grpSpPr"));
        var anchors = new List<ChartShapeAnchor>();
        int index = 0;
        foreach (XElement anchor in root.Elements())
        {
            bool isRelative = anchor.Name == s_cdr + "relSizeAnchor";
            if (!isRelative && anchor.Name != s_cdr + "absSizeAnchor")
            {
                continue;
            }

            index++;
            string path = string.Create(CultureInfo.InvariantCulture, $"/c:userShapes/{anchor.Name.LocalName}[{index}]");
            XElement? shape = FindShape(anchor);
            if (shape is null)
            {
                Report(context, name, path);
                continue;
            }

            (double X, double Y) from = ReadMarker(context, anchor.Element(s_cdr + "from"), name, path);
            if (isRelative)
            {
                (double X, double Y) to = ReadMarker(context, anchor.Element(s_cdr + "to"), name, path);
                anchors.Add(new ChartShapeAnchor(ChartShapeAnchorKind.RelativeSize, from.X, from.Y, to.X, to.Y, null, null));
            }
            else
            {
                XElement? extent = anchor.Element(s_cdr + "ext");
                anchors.Add(new ChartShapeAnchor(ChartShapeAnchorKind.AbsoluteSize, from.X, from.Y, null, null, ReadExtent(context, extent, "cx", name, path), ReadExtent(context, extent, "cy", name, path)));
            }

            tree.Add(Rename(shape));
        }

        var shapes = new ChartUserShapes();
        using var buffer = new MemoryStream(Encoding.UTF8.GetBytes(tree.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)), writable: false);
        using PptxPartReader partReader = context.OpenStream(buffer, name);
        while (partReader.NodeType != XmlNodeType.Element && partReader.Read())
        {
        }

        var readers = new PageShapeReaders(images, hyperlinks);
        var recorder = new PreservedXmlRecorder(partReader, shapes.Tree, context.Scope);
        ShapeTreeReadResult read = new ShapeTreeReader(context, partReader, recorder, preserver: null, readers.Seams).Read(shapes.Tree);
        recorder.Complete();
        kept = Keep(readers, read, shapes.Tree, images, hyperlinks);
        for (int i = 0; i < shapes.Shapes.Count && i < anchors.Count; i++)
        {
            shapes.Load(shapes.Shapes[i], anchors[i]);
        }

        return shapes;
    }

    // The readers know the shapes of a page only, so the shapes go into the tables of clones, whose state the writers take over in the same way.
    private static PageShapeReaders Keep(PageShapeReaders readers, ShapeTreeReadResult read, ShapeTree tree, IBlipReadHost images, IHyperlinkReadHost hyperlinks)
    {
        readers.Tables.CompleteFrames();
        readers.Zooms.CompleteFrames();
        readers.SummaryZooms.CompleteFrames();
        readers.LegacyDiagrams.CompleteFrames();
        readers.Ole.CompleteFrames();
        readers.Models.CompleteFrames();
        readers.SmartArt.CompleteFrames();
        readers.Charts.CompleteFrames();
        var layout = new PagePartLayout(null, AlternateContentLayout.Empty, [], null, null, read.ExtensionLists, read.DeclaredBackgroundFill);
        var kept = new PageShapeReaders(images, hyperlinks);
        foreach (Shape shape in tree.Descendants())
        {
            readers.CopyToClone(shape, shape, layout, kept);
            if (readers.GetTextDetails(shape) is { } text)
            {
                kept.SetTextDetails(shape, text);
            }
        }

        return kept;
    }

    private static XElement Rename(XElement element)
    {
        var copy = new XElement(element.Name.Namespace == s_cdr ? s_p + element.Name.LocalName : element.Name);
        foreach (XAttribute attribute in element.Attributes())
        {
            if (!attribute.IsNamespaceDeclaration || attribute.Value != Cdr)
            {
                copy.Add(attribute);
            }
        }

        foreach (XNode node in element.Nodes())
        {
            copy.Add(node is XElement child ? Rename(child) : node);
        }

        return copy;
    }

    private static (double X, double Y) ReadMarker(PptxReadContext context, XElement? marker, string part, string path)
    {
        return (ReadFraction(context, marker?.Element(s_cdr + "x"), part, path), ReadFraction(context, marker?.Element(s_cdr + "y"), part, path));
    }

    private static double ReadFraction(PptxReadContext context, XElement? element, string part, string path)
    {
        bool isNumber = double.TryParse(element?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value);
        if (isNumber && value is >= 0 and <= 1)
        {
            return value;
        }

        Report(context, part, path);
        return isNumber ? System.Math.Clamp(value, 0, 1) : 0;
    }

    private static Length ReadExtent(PptxReadContext context, XElement? extent, string attribute, string part, string path)
    {
        // ST_PositiveCoordinate.
        if (long.TryParse(extent?.Attribute(attribute)?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long emu) && emu is >= 0 and <= 27_273_042_316_900)
        {
            return new Length(emu);
        }

        Report(context, part, path);
        return default;
    }

    private static void Report(PptxReadContext context, string part, string path)
    {
        ChartDiagnostics.Report(context.Scope.Diagnostics, DiagnosticDescriptors.InvalidChartValue, part, path);
    }
}
