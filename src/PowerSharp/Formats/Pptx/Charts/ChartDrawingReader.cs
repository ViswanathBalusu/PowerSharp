// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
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
    /// <returns>The shapes, or <see langword="null"/> when the part is not a chart drawing; it is then only kept.</returns>
    public static ChartUserShapes? Read(PptxReadContext context, OpcPart part, IBlipReadHost images, IHyperlinkReadHost hyperlinks)
    {
        string name = part.Name.Value;
        XElement? root;
        try
        {
            using Stream source = part.OpenRead();
            using XmlReader reader = context.OpenUninterpreted(source, name);
            root = XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }
        catch (XmlException)
        {
            root = null;
        }

        if (root?.Name != s_chart + "userShapes")
        {
            Report(context, name, "/");
            return null;
        }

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
            XElement? shape = null;
            foreach (XElement child in anchor.Elements())
            {
                if (child.Name.Namespace == s_cdr && child.Name.LocalName is "sp" or "grpSp" or "graphicFrame" or "cxnSp" or "pic")
                {
                    shape = child;
                    break;
                }
            }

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
        _ = new ShapeTreeReader(context, partReader, recorder, preserver: null, readers.Seams).Read(shapes.Tree);
        recorder.Complete();
        for (int i = 0; i < shapes.Shapes.Count && i < anchors.Count; i++)
        {
            shapes.Load(shapes.Shapes[i], anchors[i]);
        }

        return shapes;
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