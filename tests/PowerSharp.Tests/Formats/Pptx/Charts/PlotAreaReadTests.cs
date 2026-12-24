// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The groups and the axes of a plot area (T16.05.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-030")]
[Requirement("SR-CHM-031")]
[Requirement("SR-CHM-032")]
[Requirement("SR-CHM-033")]
[Requirement("FR-CHM-101")]
public sealed class PlotAreaReadTests
{
    private const string S = ChartDeck.Series;
    private const string Ids = ChartDeck.AxisIds;
    private const string Axes = ChartDeck.Axes;
    private const string AxesDump = "Category 1 x 2 Bottom\nValue 2 x 1 Left\n";
    private const string SeriesAxis = "<c:serAx><c:axId val=\"3\"/><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"1\"/></c:serAx>";
    private const string TwoValueAxes = "<c:valAx><c:axId val=\"1\"/><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:valAx><c:valAx><c:axId val=\"2\"/><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx>";

    private static (string Dump, string Codes) Read(string plotArea)
    {
        var deck = new ChartDeck { PlotArea = plotArea };
        Chart chart = deck.LoadChart();
        return (ChartModelDump.Of(chart.PlotArea), deck.Codes);
    }

    [TestMethod]
    [MappingRow("5.4.1", "c:barChart")]
    [DataRow("<c:barChart><c:barDir val=\"bar\"/><c:grouping val=\"stacked\"/><c:varyColors val=\"0\"/>" + S + "<c:gapWidth val=\"70\"/><c:overlap val=\"100\"/><c:serLines/>" + Ids + "</c:barChart>" + Axes, "Bar(Bar Stacked 70 100 True vary False) axes 1,2 series 0/0\n" + AxesDump)]
    [DataRow("<c:bar3DChart><c:barDir val=\"col\"/><c:grouping val=\"standard\"/>" + S + "<c:gapDepth val=\"30\"/><c:shape val=\"cone\"/>" + Ids + "<c:axId val=\"3\"/></c:bar3DChart>" + Axes + SeriesAxis, "Bar3D(Column Standard 150 30 Cone vary -) axes 1,2,3 series 0/0\n" + AxesDump + "Series 3 x 1 Bottom\n")]
    [DataRow("<c:lineChart><c:grouping val=\"percentStacked\"/>" + S + "<c:dropLines/><c:hiLowLines/><c:upDownBars><c:gapWidth val=\"60\"/><c:upBars/></c:upDownBars><c:marker val=\"1\"/>" + Ids + "</c:lineChart>" + Axes, "Line(PercentStacked True True 60 True vary -) axes 1,2 series 0/0\n" + AxesDump)]
    [DataRow("<c:line3DChart>" + S + Ids + "<c:axId val=\"3\"/></c:line3DChart>" + Axes + SeriesAxis, "Line3D(Standard False False - 150 vary -) axes 1,2,3 series 0/0\n" + AxesDump + "Series 3 x 1 Bottom\n")]
    [DataRow("<c:areaChart><c:grouping val=\"stacked\"/>" + S + "<c:dropLines/>" + Ids + "</c:areaChart>" + Axes, "Area(Stacked True - vary -) axes 1,2 series 0/0\n" + AxesDump)]
    [DataRow("<c:area3DChart>" + S + "<c:gapDepth val=\"0\"/>" + Ids + "<c:axId val=\"0\"/></c:area3DChart>" + Axes, "Area3D(Standard False 0 vary -) axes 1,2 series 0/0\n" + AxesDump)]
    [DataRow("<c:pieChart><c:varyColors val=\"1\"/>" + S + "<c:firstSliceAng val=\"90\"/></c:pieChart>", "Pie(90 vary True) axes  series 0/0\n")]
    [DataRow("<c:pie3DChart>" + S + "</c:pie3DChart>", "Pie3D(- vary -) axes  series 0/0\n")]
    [DataRow("<c:doughnutChart>" + S + "<c:holeSize val=\"50\"/></c:doughnutChart>", "Doughnut(0 50 vary -) axes  series 0/0\n")]
    [DataRow("<c:doughnutChart>" + S + "<c:holeSize/></c:doughnutChart>", "Doughnut(0 10 vary -) axes  series 0/0\n")]
    [DataRow("<c:doughnutChart>" + S + "</c:doughnutChart>", "Doughnut(0 0 vary -) axes  series 0/0\n")]
    [DataRow("<c:ofPieChart><c:ofPieType val=\"bar\"/>" + S + "<c:gapWidth val=\"100\"/><c:splitType val=\"cust\"/><c:splitPos val=\"2.5\"/><c:custSplit><c:secondPiePt val=\"4\"/><c:secondPiePt val=\"2\"/></c:custSplit><c:secondPieSize val=\"60\"/><c:serLines/></c:ofPieChart>", "OfPie(Bar 100 Custom 2.5 2+4 60 True vary -) axes  series 0/0\n")]
    [DataRow("<c:radarChart><c:radarStyle val=\"filled\"/>" + S + Ids + "</c:radarChart>" + Axes, "Radar(Filled vary -) axes 1,2 series 0/0\n" + AxesDump)]
    [DataRow("<c:scatterChart><c:scatterStyle val=\"smooth\"/>" + S + Ids + "</c:scatterChart>" + TwoValueAxes, "Scatter(Smooth vary -) axes 1,2 series 0/0\nValue 1 x 2 Bottom\nValue 2 x 1 Left\n")]
    [DataRow("<c:surfaceChart><c:wireframe val=\"1\"/>" + S + "<c:bandFmts><c:bandFmt><c:idx val=\"3\"/><c:spPr><a:noFill/></c:spPr></c:bandFmt><c:bandFmt><c:idx val=\"1\"/><c:spPr><a:noFill/></c:spPr></c:bandFmt></c:bandFmts>" + Ids + "<c:axId val=\"3\"/></c:surfaceChart>" + Axes + SeriesAxis, "Surface(True 1+3 vary -) axes 1,2,3 series 0/0\n" + AxesDump + "Series 3 x 1 Bottom\n")]
    [DataRow("<c:surface3DChart>" + S + Ids + "<c:axId val=\"3\"/></c:surface3DChart>" + Axes + SeriesAxis, "Surface3D(False  vary -) axes 1,2,3 series 0/0\n" + AxesDump + "Series 3 x 1 Bottom\n")]
    [DataRow("<c:bubbleChart>" + S + "<c:bubble3D val=\"1\"/><c:bubbleScale val=\"40\"/><c:showNegBubbles val=\"1\"/><c:sizeRepresents val=\"w\"/>" + Ids + "</c:bubbleChart>" + TwoValueAxes, "Bubble(True 40 True Width vary -) axes 1,2 series 0/0\nValue 1 x 2 Bottom\nValue 2 x 1 Left\n")]
    public void EachGroupElement_MapsToItsGroup(string plotArea, string expected)
    {
        Assert.AreEqual((expected, string.Empty), Read(plotArea));
    }

    [TestMethod]
    public void StockChart_HasThreeOrFourSeries()
    {
        const string Three = S + "<c:ser><c:idx val=\"1\"/><c:order val=\"1\"/></c:ser><c:ser><c:idx val=\"2\"/><c:order val=\"2\"/></c:ser>";
        Assert.AreEqual(("Stock(False True - vary -) axes 1,2 series 0/0,1/1,2/2\n" + AxesDump, string.Empty), Read("<c:stockChart>" + Three + "<c:hiLowLines/>" + Ids + "</c:stockChart>" + Axes));
        Assert.AreEqual(("Stock(False False - vary -) axes 1,2 series 0/0\n" + AxesDump, "PS1602"), Read("<c:stockChart>" + S + Ids + "</c:stockChart>" + Axes));
    }

    [TestMethod]
    [DataRow("<c:barChart>" + S + "<c:gapWidth val=\"125%\"/><c:overlap val=\"-20%\"/>" + Ids + "</c:barChart>" + Axes, "Bar(Column Clustered 125 -20 False vary -)", "")]
    [DataRow("<c:barChart>" + S + "<c:gapWidth val=\"900\"/><c:overlap val=\"-300%\"/>" + Ids + "</c:barChart>" + Axes, "Bar(Column Clustered 500 -100 False vary -)", "PS1602 PS1602")]
    [DataRow("<c:doughnutChart>" + S + "<c:holeSize val=\"0\"/></c:doughnutChart>", "Doughnut(0 1 vary -)", "PS1602")]
    [DataRow("<c:doughnutChart>" + S + "<c:firstSliceAng val=\"x\"/><c:holeSize val=\"99999999999999999999\"/></c:doughnutChart>", "Doughnut(0 10 vary -)", "PS1602 PS1602")]
    [DataRow("<c:barChart><c:barDir val=\"up\"/><c:grouping val=\"heaped\"/>" + S + Ids + "</c:barChart>" + Axes, "Bar(Column Clustered 150 0 False vary -)", "PS1602 PS1602")]
    public void Values_ReadInBothForms_AndAreLimitedToTheirRange(string plotArea, string expected, string codes)
    {
        (string dump, string reported) = Read(plotArea);
        Assert.AreEqual((expected, codes), (dump[..(dump.IndexOf(')') + 1)], reported));
    }

    [TestMethod]
    [DataRow("<c:barChart>" + S + "<c:axId val=\"1\"/><c:axId val=\"9\"/></c:barChart>" + Axes, "1,2", AxesDump, "PS1604")]
    [DataRow("<c:barChart>" + S + "</c:barChart>" + Axes, "1,2", AxesDump, "PS1604")]
    [DataRow("<c:barChart>" + S + "</c:barChart>", "1,2", "Category 1 x 2 Bottom deleted\nValue 2 x 1 Left deleted\n", "PS1604 PS1604 PS1604")]
    [DataRow("<c:scatterChart>" + S + Ids + "</c:scatterChart>" + Axes, "2,3", "Category 1 x 2 Bottom\nValue 2 x 1 Left\nValue 3 x 2 Left deleted\n", "PS1604 PS1604")]
    [DataRow("<c:barChart>" + S + Ids + "</c:barChart><c:catAx><c:axId val=\"1\"/><c:delete val=\"0\"/><c:crossAx val=\"8\"/></c:catAx><c:valAx><c:axId val=\"2\"/><c:delete val=\"0\"/><c:axPos val=\"l\"/></c:valAx>", "1,2", AxesDump, "PS1604 PS1604")]
    [DataRow("<c:barChart>" + S + Ids + "</c:barChart>" + Axes + "<c:catAx><c:axId val=\"1\"/><c:delete val=\"1\"/><c:crossAx val=\"2\"/></c:catAx>", "1,2", AxesDump + "Category 3 x 2 Bottom deleted\n", "PS1604")]
    public void BrokenAxisReferences_AreRepaired(string plotArea, string axes, string axesDump, string codes)
    {
        (string dump, string reported) = Read(plotArea);
        int line = dump.IndexOf('\n') + 1;
        Assert.Contains(" axes " + axes + " series", dump[..line]);
        Assert.AreEqual((axesDump, codes), (dump[line..], reported));
    }

    [TestMethod]
    public void DataTableAndFormat_AreRead()
    {
        var deck = new ChartDeck
        {
            PlotArea = "<c:pieChart/><c:dTable><c:showHorzBorder val=\"1\"/><c:showKeys/></c:dTable><c:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></c:spPr>",
        };
        PlotArea plotArea = deck.LoadChart().PlotArea;

        ChartDataTable table = plotArea.DataTable!;
        Assert.AreEqual((true, true, true, true), (table.ShowHorizontalBorder, table.ShowVerticalBorder, table.ShowOutline, table.ShowLegendKeys));
        Assert.IsInstanceOfType<PowerSharp.Formatting.SolidFill>(plotArea.Format.Fill);
        Assert.IsTrue(plotArea.Format.IsDeclared);
    }
}
