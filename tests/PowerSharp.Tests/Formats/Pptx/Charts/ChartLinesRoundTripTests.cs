// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Up and down bars, drop lines, high-low lines and series lines (table 5.6.5, T16.12.03). Gridlines are in <see cref="AxisRoundTripTests"/>, leader lines in <see cref="DataLabelReadTests"/>.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-056")]
[Requirement("FR-CHM-164")]
[Requirement("FR-CHM-165")]
public sealed class ChartLinesRoundTripTests
{
    private const string Lines = ChartDetails.Fill;

    [TestMethod]
    [DataRow("lineChart", "<c:dropLines/>")]
    [DataRow("lineChart", "<c:dropLines>" + Lines + "</c:dropLines><c:hiLowLines/>")]
    [DataRow("line3DChart", "<c:dropLines>" + Lines + "</c:dropLines>")]
    [DataRow("areaChart", "<c:dropLines/>")]
    [DataRow("stockChart", "<c:hiLowLines>" + Lines + "</c:hiLowLines><c:upDownBars><c:gapWidth val=\"90\"/><c:upBars>" + Lines + "</c:upBars><c:downBars/></c:upDownBars>")]
    [DataRow("barChart", "<c:serLines>" + Lines + "</c:serLines>")]
    [DataRow("ofPieChart", "<c:serLines/>")]
    public void Lines_ComeBack(string group, string xml)
    {
        Assert.Contains(xml, ChartDetails.Write(ChartDetails.Deck(group, string.Empty, after: xml).LoadChart(), group));
    }

    [TestMethod]
    public void RepeatedSeriesLines_AreKept()
    {
        const string Xml = "<c:serLines>" + Lines + "</c:serLines><c:serLines/>";
        Chart chart = ChartDetails.Deck("barChart", string.Empty, after: Xml).LoadChart();
        Assert.IsTrue(((BarChartGroup)chart.PlotArea.Groups[0]).SeriesLines!.Format.IsDeclared);
        Assert.Contains(Xml, ChartDetails.Write(chart, "barChart"));
    }

    [TestMethod]
    [DataRow("<c:gapWidth val=\"600\"/>", 500, "PS1602")]
    [DataRow("<c:gapWidth/>", 150, "")]
    [DataRow("", 150, "")]
    public void GapWidth(string xml, int width, string codes)
    {
        ChartDeck deck = ChartDetails.Deck("lineChart", string.Empty, after: "<c:upDownBars>" + xml + "</c:upDownBars>");
        Assert.AreEqual(width, ((LineChartGroup)deck.LoadChart().PlotArea.Groups[0]).UpDownBars!.GapWidth);
        Assert.AreEqual(codes, deck.Codes);
    }

    [TestMethod]
    public void AGroupThatDoesNotAllowThem_KeepsThem()
    {
        Chart chart = ChartDetails.Deck("radarChart", string.Empty, after: "<c:dropLines/>").LoadChart();
        Assert.Contains("<c:dropLines/>", ChartDetails.Write(chart, "radarChart"));
    }
}
