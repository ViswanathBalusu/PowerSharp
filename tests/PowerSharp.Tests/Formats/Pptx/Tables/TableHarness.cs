// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>Reads and writes the tables of a slide the way the mappers of a page do, for the tests of the table writer and of the grid repair.</summary>
internal static class TableHarness
{
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    public const string TableUri = "http://schemas.openxmlformats.org/drawingml/2006/table";
    public const string Body = "<a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>text</a:t></a:r></a:p></a:txBody>";
    public const string EmptyBody = "<a:txBody><a:bodyPr/><a:lstStyle/><a:p/></a:txBody>";
    public const string Cell = "<a:tc>" + Body + "<a:tcPr/></a:tc>";

    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";

    private const string OtherNamespaces =
        " xmlns:p=\"" + P + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\""
        + " xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\""
        + " xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" xmlns:x=\"urn:x\"";

    // What a preserved payload reports when it is read, which says nothing about the table.
    private static readonly string[] s_preservation = ["PS0653", "PS2110"];

    public static ImageReference Png { get; } = new(BlobId.Compute(Encoding.UTF8.GetBytes("png bytes")), "image/png", "/ppt/media/image1.png");

    public static string Grid(params int[] widths)
    {
        return "<a:tblGrid>" + string.Concat(widths.Select(static width => "<a:gridCol w=\"" + width.ToString(CultureInfo.InvariantCulture) + "\"/>")) + "</a:tblGrid>";
    }

    public static string Row(params string[] cells)
    {
        return "<a:tr h=\"500\">" + string.Concat(cells) + "</a:tr>";
    }

    /// <summary>A table frame whose extent is 300 by 400.</summary>
    public static string Frame(string graphicData, string xfrm = "<p:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"300\" cy=\"400\"/></p:xfrm>")
    {
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"4\" name=\"Table 3\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
            + xfrm + "<a:graphic><a:graphicData uri=\"" + TableUri + "\">" + graphicData + "</a:graphicData></a:graphic></p:graphicFrame>";
    }

    public static string Tbl(string content)
    {
        return Frame("<a:tbl>" + content + "</a:tbl>");
    }

    /// <summary>Reads the content of a shape tree; its first shape is the table.</summary>
    public static Reading Read(string treeContent, ConformanceClass conformance = ConformanceClass.Transitional, CellTextBodyReader? textBodies = null)
    {
        string xml = "<p:sld xmlns:a=\"" + (conformance == ConformanceClass.Strict ? AStrict : A) + "\"" + OtherNamespaces + "><p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        return ReadPart(xml, conformance, textBodies);
    }

    /// <summary>Reads the shape tree of a whole slide part.</summary>
    public static Reading ReadPart(string xml, ConformanceClass conformance = ConformanceClass.Transitional, CellTextBodyReader? textBodies = null)
    {
        var host = new RelationshipBlipHost(Relationships(), static part => string.Equals(part.Value, Png.PartName, StringComparison.Ordinal) ? Png : null);
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope, conformance: conformance);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var nonVisual = new NonVisualPropertiesReader();
        var transforms = new ShapeTransformTable();
        var tables = new TableReader(host, nonVisual, transforms) { TextBodyReader = textBodies };
        var seams = new ShapeTreeSeams();
        nonVisual.Register(seams);
        _ = seams.RegisterChild(ShapeElementKind.GraphicFrame, "xfrm", transforms.CreateGraphicFrameReader());
        tables.Register(seams);
        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
        tables.CompleteFrames();
        return new Reading
        {
            Tree = tree,
            Layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill),
            State = new ShapeReadState { NonVisual = nonVisual, Transforms = transforms },
            Transforms = transforms,
            Diagnostics = [.. sink.Diagnostics.Where(static diagnostic => !s_preservation.Contains(diagnostic.Code.Value))],
            Summary = scope.Diagnostics.Complete(),
        };
    }

    /// <summary>Puts a table made in memory on a tree of its own.</summary>
    public static Reading Attach(Table table)
    {
        var tree = new ShapeTree();
        tree.Shapes.Add(table);
        table.Id = 4;
        table.Name = "Table 3";
        var transforms = new ShapeTransformTable();
        return new Reading { Tree = tree, Layout = PagePartLayout.Empty, State = new ShapeReadState { Transforms = transforms }, Transforms = transforms, Diagnostics = [] };
    }

    /// <summary>Writes the tree as a slide part and returns its text.</summary>
    public static string WritePart(Reading reading, out string[] codes, ICellTextBodyWriter? textBodies = null)
    {
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var tables = new TableWriter(new RelationshipBlipWriteHost(Relationships(), static image => image.PartName is { } name ? PartName.Parse(name) : null)) { TextBodies = textBodies };
        var seams = new ShapeTreeWriteSeams();
        tables.Register(seams);
        var shapes = new ShapeTreeWriter(seams, reading.State);
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, reading.Layout.MceContext, SlidePart);
            AlternateContentSave save = reading.Layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, reading.Layout, shapes);
            shapes.Plan(session, reading.Tree);
            tables.Plan(emitter, reading.Tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            shapes.RegisterNamespaces(namespaces, reading.Tree);
            tables.RegisterNamespaces(namespaces, reading.Tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(reading.Tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Writes the tree and returns the graphic frame of its first table.</summary>
    public static XElement Write(Reading reading, ICellTextBodyWriter? textBodies = null)
    {
        XElement frame = FrameOf(WritePart(reading, out string[] codes, textBodies));
        Assert.AreEqual(0, codes.Length, "Diagnostics of the write: " + string.Join(", ", codes));
        return frame;
    }

    public static XElement FrameOf(string part)
    {
        return XElement.Parse(part, System.Xml.Linq.LoadOptions.PreserveWhitespace).Descendants(XName.Get("graphicFrame", P)).First();
    }

    public static XElement Element(string xml)
    {
        return XElement.Parse("<root xmlns:a=\"" + A + "\"" + OtherNamespaces + ">" + xml + "</root>").Elements().Single();
    }

    /// <summary>The only element below an element that has a DrawingML name.</summary>
    public static XElement Child(XElement element, string name)
    {
        return element.Descendants(XName.Get(name, A)).First();
    }

    /// <summary>Compares markup including the order of the attributes; namespace declarations are left out.</summary>
    public static void AssertXml(XElement expected, XElement actual, string message)
    {
        string left = WithoutDeclarations(expected).ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        string right = WithoutDeclarations(actual).ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        Assert.AreEqual(left, right, message);
    }

    public static void AssertCodes(Reading reading, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, reading.Codes, "Diagnostics: " + string.Join(", ", reading.Codes));
    }

    /// <summary>Everything that the model holds of a table, as text.</summary>
    public static string Describe(Table table)
    {
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{table.Id}|{table.Name}|{table.Locks}|{table.Options}|{table.Background}|{table.Effects}\n");
        foreach (TableColumn column in table.Columns)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"column {column.Width} {column.ColumnId} {column.PreservedOrNull?.Count ?? 0}\n");
        }

        foreach (TableRow row in table.Rows)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"row {row.Height} {row.RowId} {row.PreservedOrNull?.Count ?? 0}\n");
            foreach (TableCell cell in row.Cells)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"cell {cell.CellId} {cell.MergeState} {cell.PreservedTextBody?.Text} {cell.PreservedOrNull?.Count ?? 0}")
                    .Append(CultureInfo.InvariantCulture, $" {cell.FormatOrNull?.Fill} {cell.FormatOrNull?.Anchor} {cell.FormatOrNull?.MarginLeft} {cell.FormatOrNull?.BorderBottom?.Width}\n");
            }
        }

        return text.ToString();
    }

    private static XElement WithoutDeclarations(XElement element)
    {
        return new XElement(
            element.Name,
            element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration),
            element.Nodes().Select(static node => node is XElement child ? WithoutDeclarations(child) : node));
    }

    private static RelationshipCollection Relationships()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId2");
        return relationships;
    }

    /// <summary>What was read of a part.</summary>
    internal sealed class Reading
    {
        public required ShapeTree Tree { get; init; }

        public required PagePartLayout Layout { get; init; }

        public required ShapeReadState State { get; init; }

        public required ShapeTransformTable Transforms { get; init; }

        public required Diagnostic[] Diagnostics { get; init; }

        public DiagnosticSummary Summary { get; init; } = DiagnosticSummary.Empty;

        public string[] Codes => [.. Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];

        public Table Table => Tree.Descendants().OfType<Table>().First();

        // How often a code was raised, including the repeats that the reporter delivered only once.
        public int CountOf(string code)
        {
            return Summary.Entries.SingleOrDefault(entry => entry.Code.Value == code)?.Count ?? 0;
        }
    }
}
