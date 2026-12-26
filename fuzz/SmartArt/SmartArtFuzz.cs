// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Fuzz.Diagrams;

/// <summary>What the four SmartArt targets share: a deck of one diagram whose parts an input replaces, and the seeds (T18.27.05, TR-SMA-012).</summary>
internal static class SmartArtFuzz
{
    public const string DataPart = "ppt/diagrams/data1.xml";
    public const string LayoutPart = "ppt/diagrams/layout1.xml";
    public const string DrawingPart = "ppt/diagrams/drawing1.xml";

    /// <summary>The label of a run whose diagram the loader kept as an opaque frame.</summary>
    public const string Opaque = "opaque";

    private const string Dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private const string Dsp = "http://schemas.microsoft.com/office/drawing/2008/diagram";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Namespaces = " xmlns:dgm=\"" + Dgm + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"" + R + "\"";
    private const string ContentType = "application/vnd.openxmlformats-officedocument.drawingml.";
    private const string SlidePart = "ppt/slides/slide1.xml";
    private const string RelationshipsPart = "ppt/slides/_rels/slide1.xml.rels";
    private const string ContentTypesPart = "[Content_Types].xml";

    private static readonly byte[] s_deck = BuildDeck();

    /// <summary>Gets the tokens of the diagram parts that more than one target inserts.</summary>
    public static IReadOnlyList<string> Tokens { get; } =
        ["4294967295", "2147483648", "-1", "1E400", "NaN", "INF", "<dgm:extLst>", "<a:ext uri=\"", "type=\"\"", "modelId=\"{00000000-0000-0000-0000-000000000000}\""];

    /// <summary>Opens the deck with one part replaced by the input.</summary>
    public static Presentation Open(string part, ReadOnlySpan<byte> input, OperationScope scope)
    {
        return PptxPresentationLoader.Load(new MemoryStream(Replace(s_deck, [(part, input.ToArray())]), writable: false), DocumentFormat.Pptx, PptxReaderTarget.OptionsOf(scope), cancellationToken: scope.Cancellation);
    }

    /// <summary>Gets the frame of the diagram, or <see langword="null"/> when the loader could not read it.</summary>
    public static SmartArtFrame? FrameOf(Presentation presentation)
    {
        return presentation.Slides.Count == 0 ? null : presentation.Slides[0].Shapes.Descendants().OfType<SmartArtFrame>().SingleOrDefault();
    }

    /// <summary>
    /// Compares a part with what is written after it was read. The declarations of namespaces do not count: the first write declares those of the markup compatibility blocks that it then
    /// resolves, and the second one has no such blocks.
    /// </summary>
    /// <returns><see langword="null"/> when both say the same, and otherwise where they differ, short enough for the message of a finding.</returns>
    public static string? FindDifference(string first, string? second)
    {
        if (first == second)
        {
            return null;
        }

        if (second is null)
        {
            return ": it cannot be read";
        }

        (string one, string other) = (WithoutDeclarations(first), WithoutDeclarations(second));
        if (one == other)
        {
            return null;
        }

        int start = Math.Max(0, one.AsSpan().CommonPrefixLength(other) - 30);
        return $" at {start}: {Part(one)} | {Part(other)}";

        string Part(string text)
        {
            return text.Substring(Math.Min(start, text.Length), Math.Min(70, Math.Max(0, text.Length - start)));
        }

        static string WithoutDeclarations(string part)
        {
            var text = new StringBuilder();
            foreach (XNode node in XDocument.Parse(part, System.Xml.Linq.LoadOptions.PreserveWhitespace).DescendantNodes())
            {
                _ = node is XElement element
                    ? text.Append('<').Append(element.Ancestors().Count()).Append(' ').Append(element.Name).AppendJoin(string.Empty, element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).Select(static attribute => $" {attribute.Name}={attribute.Value}")).Append('>')
                    : text.Append(node);
            }

            return text.ToString();
        }
    }

    /// <summary>Writes a part of a diagram.</summary>
    public static string Write(OperationScope scope, Action<PptxXmlWriter> write)
    {
        using var output = new MemoryStream();
        using (var writer = new PptxXmlWriter(output, scope, "/ppt/diagrams/part1.xml"))
        {
            write(writer);
            writer.Complete();
        }

        return Encoding.UTF8.GetString(output.GetBuffer(), 0, (int)output.Length);
    }

    /// <summary>Makes a data part of points and connections.</summary>
    public static byte[] Data(string points, string connections, string more = "")
    {
        return Seed("<dgm:dataModel" + Namespaces + " xmlns:dsp=\"" + Dsp + "\"><dgm:ptLst>" + points + "</dgm:ptLst><dgm:cxnLst>" + connections + "</dgm:cxnLst>" + more
            + "<dgm:extLst><a:ext uri=\"" + Dsp + "\"><dsp:dataModelExt relId=\"rIdDrawing\" minVer=\"" + Dgm + "\"/></a:ext></dgm:extLst></dgm:dataModel>");
    }

    /// <summary>Makes a node with its two transition points.</summary>
    public static string Point(int id, string text, string type = "node", string more = "")
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"<dgm:pt modelId=\"{id}\" type=\"{type}\">{more}<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>{text}</a:t></a:r></a:p></dgm:t></dgm:pt><dgm:pt modelId=\"{id + 100}\" type=\"parTrans\" cxnId=\"{id + 300}\"/><dgm:pt modelId=\"{id + 200}\" type=\"sibTrans\" cxnId=\"{id + 300}\"/>");
    }

    /// <summary>Makes the connection of a node to its parent.</summary>
    public static string Connection(int parent, int id, int order)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<dgm:cxn modelId=\"{id + 300}\" srcId=\"{parent}\" destId=\"{id}\" srcOrd=\"{order}\" destOrd=\"0\" parTransId=\"{id + 100}\" sibTransId=\"{id + 200}\"/>");
    }

    /// <summary>Makes a definition part.</summary>
    public static byte[] Definition(string kind, string content, string attributes = "uniqueId=\"urn:test:fuzz\"")
    {
        return Seed("<dgm:" + kind + Namespaces + " " + attributes + ">" + content + "</dgm:" + kind + ">");
    }

    /// <summary>Makes a drawing part.</summary>
    public static byte[] Drawing(string shapes)
    {
        return Seed("<dsp:drawing" + Namespaces + " xmlns:dsp=\"" + Dsp + "\"><dsp:spTree><dsp:nvGrpSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvGrpSpPr/></dsp:nvGrpSpPr><dsp:grpSpPr/>" + shapes + "</dsp:spTree></dsp:drawing>");
    }

    /// <summary>Checks the length of a seed: the engine cuts longer inputs, which are no XML then.</summary>
    public static byte[] Seed(string text)
    {
        byte[] seed = Encoding.UTF8.GetBytes(text);
        return seed.Length <= ZipFuzz.SeedLimit ? seed : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A SmartArt seed has {seed.Length} bytes, more than the {ZipFuzz.SeedLimit} that the engine keeps."));
    }

    // Two nodes with children and an assistant, a row of texts, and the shape of the first node.
    private static byte[] BuildDeck()
    {
        byte[] deck = PptxSeedPackages.Templates[0].ToArray();
        const string Frame = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"900\" name=\"Diagram\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"6096000\" cy=\"4064000\"/></p:xfrm>"
            + "<a:graphic xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:graphicData uri=\"" + Dgm + "\"><dgm:relIds xmlns:dgm=\"" + Dgm + "\" xmlns:r=\"" + R
            + "\" r:dm=\"rIdData\" r:lo=\"rIdLayout\" r:qs=\"rIdStyle\" r:cs=\"rIdColors\"/></a:graphicData></a:graphic></p:graphicFrame>";
        const string Links = "<Relationship Id=\"rIdData\" Type=\"" + R + "/diagramData\" Target=\"../diagrams/data1.xml\"/><Relationship Id=\"rIdLayout\" Type=\"" + R + "/diagramLayout\" Target=\"../diagrams/layout1.xml\"/>"
            + "<Relationship Id=\"rIdStyle\" Type=\"" + R + "/diagramQuickStyle\" Target=\"../diagrams/quickStyle1.xml\"/><Relationship Id=\"rIdColors\" Type=\"" + R + "/diagramColors\" Target=\"../diagrams/colors1.xml\"/>"
            + "<Relationship Id=\"rIdDrawing\" Type=\"http://schemas.microsoft.com/office/2007/relationships/diagramDrawing\" Target=\"../diagrams/drawing1.xml\"/>";
        const string Types = "<Override PartName=\"/ppt/diagrams/data1.xml\" ContentType=\"" + ContentType + "diagramData+xml\"/><Override PartName=\"/ppt/diagrams/layout1.xml\" ContentType=\"" + ContentType + "diagramLayout+xml\"/>"
            + "<Override PartName=\"/ppt/diagrams/quickStyle1.xml\" ContentType=\"" + ContentType + "diagramStyle+xml\"/><Override PartName=\"/ppt/diagrams/colors1.xml\" ContentType=\"" + ContentType + "diagramColors+xml\"/>"
            + "<Override PartName=\"/ppt/diagrams/drawing1.xml\" ContentType=\"application/vnd.ms-office.drawingml.diagramDrawing+xml\"/>";
        return Replace(
            deck,
            [
                (SlidePart, Insert(SlidePart, "</p:spTree>", Frame)),
                (RelationshipsPart, Insert(RelationshipsPart, "</Relationships>", Links)),
                (ContentTypesPart, Insert(ContentTypesPart, "</Types>", Types)),
                (DataPart, DataModelFuzzTarget.Tree),
                (LayoutPart, Definition("layoutDef", "<dgm:layoutNode name=\"row\"><dgm:alg type=\"lin\"/><dgm:forEach axis=\"ch\" ptType=\"node\"><dgm:layoutNode name=\"item\" styleLbl=\"node1\"><dgm:alg type=\"tx\"/><dgm:shape type=\"rect\"/><dgm:presOf axis=\"desOrSelf\" ptType=\"node\"/></dgm:layoutNode></dgm:forEach></dgm:layoutNode>")),
                ("ppt/diagrams/quickStyle1.xml", Definition("styleDef", "<dgm:styleLbl name=\"node1\"><dgm:style><a:lnRef idx=\"2\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:lnRef><a:fillRef idx=\"1\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:fillRef><a:effectRef idx=\"0\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:effectRef><a:fontRef idx=\"minor\"/></dgm:style></dgm:styleLbl>")),
                ("ppt/diagrams/colors1.xml", Definition("colorsDef", "<dgm:styleLbl name=\"node1\"><dgm:fillClrLst meth=\"span\"><a:schemeClr val=\"accent1\"/><a:schemeClr val=\"accent2\"/></dgm:fillClrLst></dgm:styleLbl>")),
                (DrawingPart, DrawingFuzzTarget.Shape),
            ]);

        byte[] Insert(string part, string before, string text)
        {
            using var archive = new ZipArchive(new MemoryStream(deck, writable: false), ZipArchiveMode.Read);
            using var reader = new StreamReader(archive.GetEntry(part)!.Open(), Encoding.UTF8);
            return Encoding.UTF8.GetBytes(reader.ReadToEnd().Replace(before, text + before, StringComparison.Ordinal));
        }
    }

    private static byte[] Replace(byte[] deck, (string Name, byte[] Content)[] parts)
    {
        var result = new MemoryStream();
        result.Write(deck);
        using (var archive = new ZipArchive(result, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in parts)
            {
                archive.GetEntry(name)?.Delete();
                ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using Stream part = entry.Open();
                part.Write(content);
            }
        }

        return result.ToArray();
    }
}
