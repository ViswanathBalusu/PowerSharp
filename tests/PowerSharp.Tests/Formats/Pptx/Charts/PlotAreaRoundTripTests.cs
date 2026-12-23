// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The writers of the plot area and the chart groups (T16.06.03).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-030")]
[Requirement("SR-CHM-031")]
[Requirement("SR-CHM-032")]
[Requirement("SR-CHM-033")]
[Requirement("SR-CHM-131")]
public sealed class PlotAreaRoundTripTests
{
    private const string Vary = "<c:varyColors val=\"0\"/>";
    private const string S = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/></c:ser>";
    private const string Bar = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:invertIfNegative val=\"0\"/></c:ser>";
    private const string Line = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:smooth val=\"0\"/></c:ser>";
    private const string Bubble = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:invertIfNegative val=\"0\"/><c:bubble3D val=\"0\"/></c:ser>";
    private const string Ids = ChartDeck.AxisIds;
    private const string Third = "<c:axId val=\"3\"/>";
    private const string Scaling = "<c:scaling><c:orientation val=\"minMax\"/></c:scaling>";
    private const string Crosses = "<c:crosses val=\"autoZero\"/>";
    private const string Axes = "<c:catAx><c:axId val=\"1\"/>" + Scaling + "<c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/>" + Crosses + "<c:auto val=\"1\"/><c:noMultiLvlLbl val=\"1\"/></c:catAx><c:valAx><c:axId val=\"2\"/>" + Scaling + "<c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/>" + Crosses + "</c:valAx>";
    private const string SeriesAxis = "<c:serAx><c:axId val=\"3\"/>" + Scaling + "<c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"1\"/>" + Crosses + "</c:serAx>";
    private const string TwoValueAxes = "<c:valAx><c:axId val=\"1\"/>" + Scaling + "<c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/>" + Crosses + "</c:valAx><c:valAx><c:axId val=\"2\"/>" + Scaling + "<c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/>" + Crosses + "</c:valAx>";
    private const string Lines = "<c:spPr><a:ln w=\"9525\"/></c:spPr>";

    private static string RoundTrip(string plotArea)
    {
        return ChartWriting.Element(ChartWriting.Write(new ChartDeck { PlotArea = plotArea }.LoadChart()), "plotArea");
    }

    [TestMethod]
    [DataRow("<c:barChart><c:barDir val=\"bar\"/><c:grouping val=\"stacked\"/>" + Vary + Bar + ChartDetails.Labels + "<c:gapWidth val=\"70\"/><c:overlap val=\"100\"/><c:serLines>" + Lines + "</c:serLines><c:serLines/>" + Ids + "</c:barChart>" + Axes)]
    [DataRow("<c:bar3DChart><c:barDir val=\"col\"/><c:grouping val=\"standard\"/>" + Vary + Bar + "<c:gapWidth val=\"150\"/><c:gapDepth val=\"30\"/><c:shape val=\"cone\"/>" + Ids + Third + "</c:bar3DChart>" + Axes + SeriesAxis)]
    [DataRow("<c:lineChart><c:grouping val=\"percentStacked\"/>" + Vary + Line + "<c:dropLines/><c:hiLowLines>" + Lines + "</c:hiLowLines><c:upDownBars><c:gapWidth val=\"60\"/><c:upBars>" + Lines + "</c:upBars><c:downBars/></c:upDownBars><c:marker val=\"1\"/><c:smooth val=\"0\"/>" + Ids + "</c:lineChart>" + Axes)]
    [DataRow("<c:line3DChart><c:grouping val=\"standard\"/>" + Vary + S + "<c:dropLines/><c:gapDepth val=\"20\"/>" + Ids + Third + "</c:line3DChart>" + Axes + SeriesAxis)]
    [DataRow("<c:areaChart><c:grouping val=\"stacked\"/>" + Vary + S + "<c:dropLines/>" + Ids + "</c:areaChart>" + Axes)]
    [DataRow("<c:area3DChart><c:grouping val=\"standard\"/>" + Vary + S + "<c:gapDepth val=\"0\"/>" + Ids + Third + "</c:area3DChart>" + Axes + SeriesAxis)]
    [DataRow("<c:pieChart><c:varyColors val=\"1\"/>" + S + "<c:firstSliceAng val=\"90\"/></c:pieChart>")]
    [DataRow("<c:pie3DChart><c:varyColors val=\"1\"/>" + S + "</c:pie3DChart>")]
    [DataRow("<c:doughnutChart><c:varyColors val=\"1\"/>" + S + "<c:firstSliceAng val=\"0\"/><c:holeSize val=\"50\"/></c:doughnutChart>")]
    [DataRow("<c:ofPieChart><c:ofPieType val=\"bar\"/><c:varyColors val=\"1\"/>" + S + "<c:gapWidth val=\"100\"/><c:splitType val=\"cust\"/><c:splitPos val=\"2.5\"/><c:custSplit><c:secondPiePt val=\"2\"/><c:secondPiePt val=\"4\"/></c:custSplit><c:secondPieSize val=\"60\"/><c:serLines/></c:ofPieChart>")]
    [DataRow("<c:radarChart><c:radarStyle val=\"filled\"/>" + Vary + S + Ids + "</c:radarChart>" + Axes)]
    [DataRow("<c:scatterChart><c:scatterStyle val=\"smoothMarker\"/>" + Vary + Line + Ids + "</c:scatterChart>" + TwoValueAxes)]
    [DataRow("<c:surfaceChart><c:wireframe val=\"1\"/>" + S + "<c:bandFmts><c:bandFmt><c:idx val=\"1\"/><c:spPr><a:noFill/></c:spPr></c:bandFmt><c:bandFmt><c:idx val=\"3\"/></c:bandFmt></c:bandFmts>" + Ids + Third + "</c:surfaceChart>" + Axes + SeriesAxis)]
    [DataRow("<c:surface3DChart>" + S + "<c:bandFmts/>" + Ids + Third + "</c:surface3DChart>" + Axes + SeriesAxis)]
    [DataRow("<c:bubbleChart>" + Vary + Bubble + "<c:bubble3D val=\"1\"/><c:bubbleScale val=\"40\"/><c:showNegBubbles val=\"1\"/><c:sizeRepresents val=\"w\"/>" + Ids + "</c:bubbleChart>" + TwoValueAxes)]
    [DataRow("<c:pieChart><c:varyColors val=\"1\"/>" + S + "</c:pieChart><c:dTable><c:showHorzBorder val=\"1\"/><c:showVertBorder val=\"0\"/><c:showOutline val=\"0\"/><c:showKeys val=\"1\"/>" + Lines + "</c:dTable><c:spPr><a:noFill/></c:spPr>")]
    public void EachGroup_IsWrittenAsItWasRead(string plotArea)
    {
        Assert.AreEqual("<c:plotArea>" + plotArea + "</c:plotArea>", RoundTrip(plotArea));
    }

    [TestMethod]
    public void StockChart_IsWrittenAsItWasRead()
    {
        string series = string.Concat(Enumerable.Range(0, 3).Select(static index => "<c:ser><c:idx val=\"" + index + "\"/><c:order val=\"" + index + "\"/><c:smooth val=\"0\"/></c:ser>"));
        string plotArea = "<c:stockChart>" + series + "<c:hiLowLines/><c:upDownBars><c:gapWidth val=\"150\"/><c:upBars/><c:downBars/></c:upDownBars>" + Ids + "</c:stockChart>" + Axes;
        Assert.AreEqual("<c:plotArea>" + plotArea + "</c:plotArea>", RoundTrip(plotArea));
    }

    [TestMethod]
    public void AbsentElements_GetTheValuesThatOfficeShows()
    {
        Assert.AreEqual("<c:plotArea><c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"1\"/>" + Bar.Replace("val=\"0\"/></c:ser>", "val=\"1\"/></c:ser>", System.StringComparison.Ordinal)
            .Replace("<c:invertIfNegative val=\"1\"/>", Invert(new ChartDeck().LoadChart()), System.StringComparison.Ordinal) + Ids + "</c:barChart>" + Axes + "</c:plotArea>", RoundTrip("<c:barChart>" + S + Ids + "</c:barChart>" + Axes));

        static string Invert(Chart chart)
        {
            return "<c:invertIfNegative val=\"" + (chart.Series[0].InvertIfNegative ? "1" : "0") + "\"/>";
        }
    }

    [TestMethod]
    [DataRow("<c:gapWidth val=\"900\"/><c:overlap val=\"-300%\"/>", "<c:gapWidth val=\"500\"/><c:overlap val=\"-100\"/>")]
    [DataRow("<c:gapWidth val=\"125%\"/><c:overlap val=\"-20%\"/>", "<c:gapWidth val=\"125\"/><c:overlap val=\"-20\"/>")]
    [DataRow("<c:firstSliceAng val=\"7\"/><c:gapWidth val=\"60\"/>", "<c:firstSliceAng val=\"7\"/><c:gapWidth val=\"60\"/>")]
    public void LimitedAndForeignValues(string read, string written)
    {
        string head = "<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/>" + Vary + Bar;
        Assert.AreEqual("<c:plotArea>" + head + written + Ids + "</c:barChart>" + Axes + "</c:plotArea>", RoundTrip(head + read + Ids + "</c:barChart>" + Axes));
    }

    [TestMethod]
    public void Edits_ChangeOnlyTheirElements()
    {
        Chart chart = new ChartDeck { PlotArea = "<c:barChart>" + Vary + Bar + "<c:gapWidth val=\"70\"/>" + Ids + "</c:barChart>" + Axes }.LoadChart();
        var bar = (BarChartGroup)chart.PlotArea.Groups[0];
        (bar.GapWidth, bar.Overlap) = (80, -10);
        Assert.AreEqual("<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/>" + Vary + Bar + "<c:gapWidth val=\"80\"/><c:overlap val=\"-10\"/>" + Ids + "</c:barChart>", ChartWriting.Element(ChartWriting.Write(chart), "barChart"));

        chart = new ChartDeck { PlotArea = "<c:doughnutChart>" + Vary + S + "</c:doughnutChart>" }.LoadChart();
        var doughnut = (DoughnutChartGroup)chart.PlotArea.Groups[0];
        (doughnut.FirstSliceAngle, doughnut.HoleSize) = (45, 60);
        Assert.AreEqual("<c:doughnutChart>" + Vary + S + "<c:firstSliceAng val=\"45\"/><c:holeSize val=\"60\"/></c:doughnutChart>", ChartWriting.Element(ChartWriting.Write(chart), "doughnutChart"));
    }

    [TestMethod]
    public void StrictOutput_HasPercentages()
    {
        Presentation presentation = new ChartDeck { PlotArea = "<c:barChart>" + S + "<c:gapWidth val=\"70\"/>" + Ids + "</c:barChart>" + Axes }.Load();
        ((BarChartGroup)ChartDeck.FrameOf(presentation).Chart.PlotArea.Groups[0]).Overlap = -10;
        byte[] saved = ChartDeck.Save(presentation, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } });
        string xml = ChartDeck.Text(saved, "ppt/charts/chart1.xml");
        Assert.Contains("<c:gapWidth val=\"70%\" /><c:overlap val=\"-10%\" />", xml);
        Assert.Contains("http://purl.oclc.org/ooxml/drawingml/chart", xml);
        Assert.AreEqual((70, -10), (Group(saved).GapWidth, Group(saved).Overlap));

        static BarChartGroup Group(byte[] package)
        {
            return (BarChartGroup)ChartDeck.FrameOf(PageRoundTrip.Load(package)).Chart.PlotArea.Groups[0];
        }
    }

    [TestMethod]
    public void PlotAreaWithoutAGroup_IsRefused()
    {
        Chart chart = new ChartDeck { PlotArea = string.Empty }.LoadChart();
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => ChartWriting.Write(chart));
    }
}
