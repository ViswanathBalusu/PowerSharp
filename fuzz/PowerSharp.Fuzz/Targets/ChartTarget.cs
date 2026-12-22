// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The chart part reader and writer (spec 16 sections 5.3 to 5.8, FR-CHM-900): the input is the whole chart part of a deck with one chart. A chart that cannot be read has no model, which the oracle accepts. One that can is
/// written, and what is read from that writes the same part again.
/// </summary>
internal sealed class ChartTarget : IFuzzTarget
{
    private const string ChartPart = "ppt/charts/chart1.xml";
    private const string SlidePart = "ppt/slides/slide1.xml";
    private const string RelationshipsPart = "ppt/slides/_rels/slide1.xml.rels";
    private const string ContentTypesPart = "[Content_Types].xml";

    private const string Start =
        "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">";

    private const string Format = "<c:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:ln w=\"9525\"><a:noFill/></a:ln></c:spPr>";
    private const string Text = "<c:txPr><a:bodyPr rot=\"-60000000\"/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"1000\"/></a:pPr><a:endParaRPr lang=\"en-US\"/></a:p></c:txPr>";
    private const string Categories = "<c:cat><c:strRef><c:f>Sheet1!$A$2:$A$3</c:f><c:strCache><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>a</c:v></c:pt><c:pt idx=\"1\"><c:v>b</c:v></c:pt></c:strCache></c:strRef></c:cat>";
    private const string Numbers = "<c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>1.5</c:v></c:pt><c:pt idx=\"1\" formatCode=\"0%\"><c:v>#N/A</c:v></c:pt></c:numCache>";
    private const string Values = "<c:val><c:numRef><c:f>Sheet1!$B$2:$B$3</c:f>" + Numbers + "</c:numRef></c:val>";
    private const string Flags = "<c:showLegendKey val=\"0\"/><c:showVal val=\"1\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/>";

    private const string Axes =
        "<c:catAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:numFmt formatCode=\"General\" sourceLinked=\"1\"/><c:crossAx val=\"2\"/><c:crosses val=\"autoZero\"/><c:auto val=\"1\"/><c:lblOffset val=\"100\"/></c:catAx>"
        + "<c:valAx><c:axId val=\"2\"/><c:scaling><c:logBase val=\"10\"/><c:orientation val=\"minMax\"/><c:max val=\"10\"/><c:min val=\"1\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:majorGridlines>" + Format
        + "</c:majorGridlines><c:crossAx val=\"1\"/><c:crossesAt val=\"1\"/><c:majorUnit val=\"2\"/><c:dispUnits><c:builtInUnit val=\"thousands\"/><c:dispUnitsLbl/></c:dispUnits></c:valAx>";

    private static readonly string[] s_parts =
    [
        "<c:dPt>", "<c:dLbls>", "<c:dLbl>", "<c:trendline>", "<c:errBars>", "<c:marker>", "<c:pictureOptions>", "<c:legendEntry>", "<c:manualLayout>", "<c:numRef>", "<c:strRef>", "<c:multiLvlStrRef>", "<c:upDownBars>", "<c:title>", "<c:dTable>", "<c:view3D>",
    ];

    private static readonly byte[] s_deck = BuildDeck();

    public string Name => "charts";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed("<c:style val=\"3\"/><c:chart><c:title><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:t>Title</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title><c:autoTitleDeleted val=\"0\"/><c:view3D><c:rotX val=\"15\"/><c:rAngAx val=\"1\"/></c:view3D>"
            + "<c:floor><c:thickness val=\"0\"/></c:floor><c:plotArea><c:layout><c:manualLayout><c:xMode val=\"edge\"/><c:x val=\"0.1\"/><c:w val=\"0.5\"/></c:manualLayout></c:layout><c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>"
            + "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:v>S</c:v></c:tx>" + Format + "<c:invertIfNegative val=\"0\"/><c:pictureOptions><c:pictureFormat val=\"stack\"/><c:pictureStackUnit val=\"2\"/></c:pictureOptions><c:dPt><c:idx val=\"1\"/><c:bubble3D val=\"0\"/>" + Format + "</c:dPt>"
            + "<c:dLbls><c:dLbl><c:idx val=\"0\"/><c:layout/><c:tx><c:rich><a:bodyPr/><a:p><a:fld id=\"{3F2504E0-4F89-11D3-9A0C-0305E82C3301}\" type=\"VALUE\"><a:t>[VALUE]</a:t></a:fld></a:p></c:rich></c:tx><c:dLblPos val=\"outEnd\"/>" + Flags + "</c:dLbl><c:dLbl><c:idx val=\"1\"/><c:delete val=\"1\"/></c:dLbl>"
            + "<c:numFmt formatCode=\"0.0\" sourceLinked=\"0\"/>" + Text + Flags + "<c:separator>, </c:separator></c:dLbls></c:ser><c:gapWidth val=\"150\"/></c:barChart></c:plotArea></c:chart></c:chartSpace>"),
        Seed("<c:chart><c:plotArea><c:barChart><c:varyColors val=\"0\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:trendline><c:name>T</c:name><c:trendlineType val=\"poly\"/><c:order val=\"3\"/><c:dispRSqr val=\"1\"/><c:dispEq val=\"0\"/><c:trendlineLbl><c:layout/></c:trendlineLbl></c:trendline>"
            + "<c:errBars><c:errBarType val=\"both\"/><c:errValType val=\"cust\"/><c:plus><c:numRef><c:f>A1</c:f>" + Numbers + "</c:numRef></c:plus><c:minus><c:numLit><c:ptCount val=\"1\"/></c:numLit></c:minus></c:errBars>"
            + "<c:extLst><c:ext uri=\"{C3380CC4-5D6E-409C-BE32-E72D297353CC}\"/></c:extLst></c:ser><c:gapWidth val=\"150\"/><c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart>" + Axes
            + "<c:dTable><c:showHorzBorder val=\"1\"/></c:dTable></c:plotArea><c:legend><c:legendPos val=\"r\"/><c:legendEntry><c:idx val=\"1\"/><c:delete val=\"1\"/></c:legendEntry></c:legend><c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/></c:chart>" + Text + "</c:chartSpace>"),
        Seed("<c:chart><c:plotArea><c:lineChart><c:grouping val=\"standard\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:marker><c:symbol val=\"star\"/><c:size val=\"7\"/></c:marker><c:cat><c:multiLvlStrRef><c:f>A1:B2</c:f><c:multiLvlStrCache><c:ptCount val=\"2\"/><c:lvl><c:pt idx=\"0\"><c:v>x</c:v></c:pt></c:lvl><c:lvl/></c:multiLvlStrCache></c:multiLvlStrRef></c:cat>"
            + Values + "<c:smooth val=\"0\"/></c:ser><c:upDownBars><c:gapWidth val=\"100\"/><c:upBars/></c:upDownBars><c:marker val=\"1\"/><c:axId val=\"1\"/><c:axId val=\"2\"/></c:lineChart>" + Axes + "</c:plotArea></c:chart></c:chartSpace>"),
        Seed("<c:chart><c:plotArea><c:pieChart><c:varyColors val=\"1\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:explosion val=\"5\"/><c:dLbls>" + Flags + "<c:showLeaderLines val=\"1\"/><c:leaderLines>" + Format + "</c:leaderLines></c:dLbls>" + Categories + Values
            + "</c:ser><c:firstSliceAng val=\"90\"/></c:pieChart><c:bubbleChart><c:ser><c:idx val=\"1\"/><c:order val=\"1\"/><c:errBars><c:errDir val=\"x\"/><c:errBarType val=\"plus\"/><c:errValType val=\"stdErr\"/></c:errBars><c:xVal><c:numLit><c:pt idx=\"0\"><c:v>1</c:v></c:pt></c:numLit></c:xVal><c:yVal><c:numLit/></c:yVal>"
            + "<c:bubbleSize><c:numLit/></c:bubbleSize></c:ser><c:axId val=\"3\"/><c:axId val=\"4\"/></c:bubbleChart></c:plotArea></c:chart></c:chartSpace>"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<c:ser>", "<c:idx val=\"", "<c:order val=\"", "<c:dPt>", "<c:dLbls>", "<c:dLbl>", "<c:trendline>", "<c:errBars>", "<c:pt idx=\"", "<c:ptCount val=\"4294967295\"/>", "<c:lvl>", "<c:delete val=\"1\"/>", "<c:axId val=\"", "<c:crossAx val=\"",
        "<c:legendEntry>", "<c:layout>", "<c:manualLayout>", "<c:extLst>", "<c:numFmt formatCode=\"", "<c:v>", "NaN", "INF", "-1", "1E400", "150%", "<c:surfaceChart>", "<c:scatterChart>",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (ReadAndWrite(input, scope) is not { } first)
        {
            return new FuzzRunResult(0, "unreadable");
        }

        string? second = ReadAndWrite(Encoding.UTF8.GetBytes(first), scope);
        if (first != second && (second is null || !XNode.DeepEquals(Plain(first), Plain(second))))
        {
            throw new InvalidOperationException("The written chart reads as another one: " + first + " then " + (second ?? "none"));
        }

        // The parts that the chart still has tell the engine which mutations are worth to go on with.
        int parts = 0;
        for (int index = 0; index < s_parts.Length; index++)
        {
            parts |= first.Contains(s_parts[index], StringComparison.Ordinal) ? 1 << index : 0;
        }

        return new FuzzRunResult(first.Count(static character => character == '<'), string.Concat(TextInput.Ok, "-", parts.ToString("x4", CultureInfo.InvariantCulture)), ZipFuzz.HashOf(first));
    }

    // A block of markup compatibility can repeat the declarations of its namespaces, which does not change what the names mean.
    private static XElement Plain(string part)
    {
        var root = XElement.Parse(part, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        root.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        return root;
    }

    private static string? ReadAndWrite(ReadOnlySpan<byte> part, OperationScope scope)
    {
        var options = new LoadOptions { Limits = scope.Limits, TimeProvider = scope.TimeProvider };
        using var presentation = Presentation.Load(new MemoryStream(Replace(s_deck, [(ChartPart, part.ToArray())]), writable: false), options);
        Chart chart = presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Single().Chart;
        if (!chart.IsReadable)
        {
            return null;
        }

        _ = chart.Legend?.GetEntries();
        using var output = new MemoryStream();
        ChartPartWriter.Write(scope, PartName.Parse("/" + ChartPart), output, chart, CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance, null, static id => id);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    // The engine cuts longer inputs, which are no XML then.
    private static byte[] Seed(string text)
    {
        byte[] seed = Encoding.UTF8.GetBytes(Start + text);
        return seed.Length <= ZipFuzz.SeedLimit ? seed : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A chart seed has {seed.Length} bytes, more than the {ZipFuzz.SeedLimit} that the engine keeps."));
    }

    private static byte[] BuildDeck()
    {
        byte[] deck = PptxSeedPackages.Templates[0].ToArray();
        return Replace(
            deck,
            [
                (SlidePart, Insert(SlidePart, "</p:spTree>", "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"900\" name=\"Chart\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"3000000\" cy=\"2000000\"/></p:xfrm><a:graphic xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">"
                    + "<a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" r:id=\"rIdChart\"/></a:graphicData></a:graphic></p:graphicFrame>")),
                (RelationshipsPart, Insert(RelationshipsPart, "</Relationships>", "<Relationship Id=\"rIdChart\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/chart\" Target=\"../charts/chart1.xml\"/>")),
                (ContentTypesPart, Insert(ContentTypesPart, "</Types>", "<Override PartName=\"/ppt/charts/chart1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawingml.chart+xml\"/>")),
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
                ZipArchiveEntry entry = archive.CreateEntry(name);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using Stream part = entry.Open();
                part.Write(content);
            }
        }

        return result.ToArray();
    }
}
