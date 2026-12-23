// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The layout and the drawing of charts (T17.26.03, FR-CHR-186): the input is the whole chart part of a deck with one chart, whose numbers, counts, levels, places and views the engine changes. A chart that
/// is read is laid out and drawn as a small picture with small limits. The layout has to stay within the limits, and both have to be the same when they are made again.
/// </summary>
internal sealed class ChartRenderTarget : IFuzzTarget
{
    private const string Start =
        "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><c:chart>";

    private const string ExtendedStart =
        "<cx:chartSpace xmlns:cx=\"http://schemas.microsoft.com/office/drawing/2014/chartex\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">";

    private const string End = "</c:plotArea><c:legend><c:legendPos val=\"r\"/></c:legend><c:dispBlanksAs val=\"span\"/></c:chart></c:chartSpace>";
    private const string AxisIds = "<c:axId val=\"1\"/><c:axId val=\"2\"/>";
    private const string Labels = "<c:dLbls><c:dLblPos val=\"outEnd\"/><c:showLegendKey val=\"1\"/><c:showVal val=\"1\"/><c:showCatName val=\"1\"/></c:dLbls>";

    private const string Axes =
        "<c:catAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/><c:tickLblSkip val=\"1\"/></c:catAx>" + ValueAxis;

    private const string ValueAxis =
        "<c:valAx><c:axId val=\"2\"/><c:scaling><c:orientation val=\"maxMin\"/><c:max val=\"50\"/><c:min val=\"-5\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:majorGridlines/><c:crossAx val=\"1\"/><c:crossesAt val=\"1\"/><c:majorUnit val=\"5\"/><c:minorUnit val=\"1\"/></c:valAx>";

    private static readonly ChartRenderLimits s_limits = new()
    {
        MaxPlottedPointsPerChart = 5_000,
        MaxSeriesPerChart = 64,
        MaxSurfaceCells = 2_500,
        MaxHierarchyNodes = 1_000,
        MaxHierarchyDepth = 8,
        MaxHistogramBins = 500,
        MaxDataLabels = 500,
        MaxLegendEntries = 100,
        MaxLabelTextLength = 200,
        MaxTrendlineSamples = 200,
    };

    public string Name => "chart-render";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed("<c:title><c:tx><c:rich><a:bodyPr rot=\"0\"/><a:p><a:r><a:t>Title</a:t></a:r></a:p></c:rich></c:tx></c:title><c:plotArea><c:layout><c:manualLayout><c:layoutTarget val=\"inner\"/><c:xMode val=\"edge\"/><c:yMode val=\"edge\"/><c:x val=\"0.1\"/><c:y val=\"0.2\"/><c:w val=\"0.6\"/><c:h val=\"0.6\"/></c:manualLayout></c:layout>"
            + "<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/>" + Series(0, Categories() + Values("val", "10", "-4", "30"), Labels) + Series(1, Values("val", "1E5", "#N/A", "7")) + "<c:gapWidth val=\"150\"/><c:overlap val=\"-20\"/>" + AxisIds + "</c:barChart>" + Axes + End),
        Seed("<c:plotArea><c:lineChart><c:grouping val=\"standard\"/>" + Series(0, Values("val", "1", "2", "4"), "<c:trendline><c:trendlineType val=\"poly\"/><c:order val=\"2\"/><c:forward val=\"0.5\"/><c:dispRSqr val=\"1\"/><c:dispEq val=\"1\"/></c:trendline><c:errBars><c:errDir val=\"y\"/><c:errBarType val=\"both\"/><c:errValType val=\"stdDev\"/><c:val val=\"1\"/></c:errBars>")
            + "<c:hiLowLines/><c:marker val=\"1\"/>" + AxisIds + "</c:lineChart>" + Axes + "<c:dTable><c:showKeys val=\"1\"/></c:dTable>" + End),
        Seed("<c:view3D><c:rotX val=\"15\"/><c:hPercent val=\"100\"/><c:rotY val=\"20\"/><c:depthPercent val=\"100\"/><c:rAngAx val=\"0\"/><c:perspective val=\"30\"/></c:view3D><c:plotArea><c:surface3DChart>" + Series(0, Values("val", "1", "2", "3")) + Series(1, Values("val", "3", "9", "1"))
            + AxisIds + "<c:axId val=\"3\"/></c:surface3DChart>" + Axes + "<c:serAx><c:axId val=\"3\"/><c:scaling/><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"1\"/></c:serAx>" + End),
        Seed("<c:view3D><c:rotX val=\"30\"/><c:rotY val=\"0\"/></c:view3D><c:plotArea><c:pie3DChart><c:varyColors val=\"1\"/>" + Series(0, Categories() + Values("val", "5", "3", "2"), "<c:explosion val=\"10\"/><c:dLbls><c:dLblPos val=\"bestFit\"/><c:showPercent val=\"1\"/><c:showLeaderLines val=\"1\"/></c:dLbls>") + "</c:pie3DChart>"
            + "<c:ofPieChart><c:ofPieType val=\"bar\"/>" + Series(1, Values("val", "5", "3", "2")) + "<c:splitType val=\"pos\"/><c:splitPos val=\"2\"/><c:secondPieSize val=\"75\"/></c:ofPieChart>" + End),
        Seed("<c:plotArea><c:bubbleChart>" + Series(0, Values("xVal", "1", "20", "300") + Values("yVal", "1", "2", "3") + Values("bubbleSize", "1", "4", "9"), "<c:trendline><c:trendlineType val=\"power\"/><c:backward val=\"1\"/></c:trendline>") + "<c:bubbleScale val=\"100\"/>" + AxisIds + "</c:bubbleChart>"
            + "<c:valAx><c:axId val=\"1\"/><c:scaling><c:logBase val=\"10\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:valAx>" + ValueAxis + End),
        Seed("<c:plotArea><c:radarChart><c:radarStyle val=\"filled\"/>" + Series(0, Categories() + Values("val", "5", "3", "2")) + AxisIds + "</c:radarChart>" + Axes + End),
        Extended("treemap", "size", "<cx:parentLabelLayout val=\"banner\"/>"),
        Extended("sunburst", "size", string.Empty),
        Extended("clusteredColumn", "val", "<cx:binning intervalClosed=\"r\" underflow=\"1\" overflow=\"9\"><cx:binSize>2</cx:binSize></cx:binning>"),
        Extended("boxWhisker", "val", "<cx:visibility meanLine=\"1\" meanMarker=\"1\" nonoutliers=\"1\" outliers=\"1\"/><cx:statistics quartileMethod=\"exclusive\"/>"),
        Extended("waterfall", "val", "<cx:subtotals><cx:idx val=\"1\"/></cx:subtotals>"),
        Extended("funnel", "val", string.Empty),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<c:ptCount val=\"100000\"/>", "<c:pt idx=\"99999\"><c:v>1</c:v></c:pt>", "1E308", "-1E308", "5E-324", "NaN", "INF", "0", "-1", "2147483647", "1E-300", "<c:lvl>", "<cx:lvl ptCount=\"100000\">", "<c:logBase val=\"1.0001\"/>", "<c:majorUnit val=\"1E-9\"/>",
        "<c:x val=\"-5\"/>", "<c:w val=\"1E9\"/>", "<c:h val=\"0\"/>", "<c:rotX val=\"90\"/>", "<c:rotY val=\"360\"/>", "<c:perspective val=\"240\"/>", "<c:depthPercent val=\"2000\"/>", "<c:hPercent val=\"5\"/>", "<c:gapWidth val=\"500\"/>", "<c:tickLblSkip val=\"0\"/>", "<c:barDir val=\"bar\"/>",
        "<c:grouping val=\"percentStacked\"/>", "<c:scatterChart>", "<c:stockChart>", "<c:doughnutChart>", "<c:areaChart>", "<c:dateAx>", "<c:baseTimeUnit val=\"days\"/>", "<c:order val=\"6\"/>", "<c:forward val=\"1E12\"/>",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using Presentation presentation = ChartTarget.Open(input, scope);
        ChartFrame frame = presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Single();
        if (!frame.Chart.IsReadable)
        {
            return new FuzzRunResult(0, "unreadable");
        }

        ChartLayout layout = frame.GetActualLayout(new ChartLayoutOptions { Limits = s_limits });
        int points = layout.Series.Sum(static series => series.Points.Count);
        int labels = layout.Series.Sum(static series => series.Points.Count(static point => point.Label is not null));
        if (points > s_limits.MaxPlottedPointsPerChart + s_limits.MaxSeriesPerChart || labels > s_limits.MaxDataLabels || layout.Series.Count > s_limits.MaxSeriesPerChart || layout.Legend?.Entries.Count > s_limits.MaxLegendEntries)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The layout is over its limits: {layout.Series.Count} series, {points} points, {labels} labels."));
        }

        ChartSnapshot picture = new ChartSnapshotService().Render(frame, new ChartSnapshotRequest(ChartSnapshotFormat.Png) { Dpi = 48, Limits = s_limits });

        // The kinds and the notes tell the engine which mutations are worth to go on with; both come from small sets.
        string kinds = string.Join('-', layout.Series.Select(static series => (int)series.GroupKind).Distinct().Order().Select(static kind => kind.ToString(CultureInfo.InvariantCulture)));
        string notes = string.Join('-', layout.Notes.Select(static note => (int)note.Kind).Distinct().Order().Select(static kind => kind.ToString(CultureInfo.InvariantCulture)));
        return new FuzzRunResult(points, kinds + "/" + notes, Convert.ToHexString(SHA256.HashData(picture.Bytes.Span)));
    }

    private static string Categories()
    {
        return "<c:cat><c:multiLvlStrRef><c:multiLvlStrCache><c:ptCount val=\"3\"/><c:lvl><c:pt idx=\"0\"><c:v>a</c:v></c:pt><c:pt idx=\"1\"><c:v>b</c:v></c:pt><c:pt idx=\"2\"><c:v>c</c:v></c:pt></c:lvl><c:lvl><c:pt idx=\"0\"><c:v>A</c:v></c:pt></c:lvl></c:multiLvlStrCache></c:multiLvlStrRef></c:cat>";
    }

    private static string Values(string element, params string[] values)
    {
        string points = string.Concat(values.Select(static (value, index) => string.Create(CultureInfo.InvariantCulture, $"<c:pt idx=\"{index}\"><c:v>{value}</c:v></c:pt>")));
        return string.Create(CultureInfo.InvariantCulture, $"<c:{element}><c:numLit><c:ptCount val=\"{values.Length}\"/>{points}</c:numLit></c:{element}>");
    }

    private static string Series(int index, string data, string before = "")
    {
        return string.Create(CultureInfo.InvariantCulture, $"<c:ser><c:idx val=\"{index}\"/><c:order val=\"{index}\"/>{before}{data}</c:ser>");
    }

    private static ReadOnlyMemory<byte> Seed(string text)
    {
        return Check(Start + text);
    }

    private static ReadOnlyMemory<byte> Extended(string layout, string dimension, string settings)
    {
        return Check(ExtendedStart + "<cx:chartData><cx:data id=\"0\"><cx:strDim type=\"cat\"><cx:lvl ptCount=\"4\"><cx:pt idx=\"0\">a</cx:pt><cx:pt idx=\"1\">b</cx:pt><cx:pt idx=\"2\">c</cx:pt><cx:pt idx=\"3\">d</cx:pt></cx:lvl><cx:lvl ptCount=\"4\"><cx:pt idx=\"0\">A</cx:pt><cx:pt idx=\"2\">B</cx:pt></cx:lvl></cx:strDim>"
            + "<cx:numDim type=\"" + dimension + "\"><cx:lvl ptCount=\"4\"><cx:pt idx=\"0\">1</cx:pt><cx:pt idx=\"1\">2.5</cx:pt><cx:pt idx=\"2\">7</cx:pt><cx:pt idx=\"3\">-3</cx:pt></cx:lvl></cx:numDim></cx:data></cx:chartData>"
            + "<cx:chart><cx:title pos=\"t\"/><cx:plotArea><cx:plotAreaRegion><cx:series layoutId=\"" + layout + "\"><cx:dataLabels><cx:visibility value=\"1\" categoryName=\"1\"/></cx:dataLabels><cx:dataId val=\"0\"/><cx:layoutPr>" + settings + "</cx:layoutPr></cx:series></cx:plotAreaRegion>"
            + "<cx:axis id=\"0\"><cx:catScaling gapWidth=\"0.5\"/><cx:tickLabels/></cx:axis><cx:axis id=\"1\"><cx:valScaling max=\"auto\"/><cx:majorGridlines/><cx:tickLabels/></cx:axis></cx:plotArea><cx:legend pos=\"r\"/></cx:chart></cx:chartSpace>");
    }

    // The engine cuts longer inputs, which are no XML then.
    private static byte[] Check(string text)
    {
        byte[] seed = Encoding.UTF8.GetBytes(text);
        return seed.Length <= ZipFuzz.SeedLimit ? seed : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A chart seed has {seed.Length} bytes, more than the {ZipFuzz.SeedLimit} that the engine keeps."));
    }
}
