// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Model;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The writer of a series and the numbers of new series and axes (T16.06.04).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-034")]
[Requirement("SR-CHM-035")]
[Requirement("SR-CHM-131")]
[Requirement("SR-CHM-134")]
public sealed class SeriesRoundTripTests
{
    private const string Head = "<c:idx val=\"4\"/><c:order val=\"2\"/>";
    private const string Line = "<c:spPr><a:ln w=\"12700\"/></c:spPr>";

    // The parts of each place; their order is that of the schema.
    private const string Decorations = "<c:dPt><c:idx val=\"0\"/><c:bubble3D val=\"0\"/></c:dPt><c:dPt><c:idx val=\"2\"/><c:bubble3D val=\"0\"/></c:dPt>" + ChartDetails.Labels + ChartDetails.Trendline + ChartDetails.ErrorBars;
    private const string Extension = "<c:extLst><c:ext uri=\"{1}\"><x:e/></c:ext></c:extLst>";

    [TestMethod]
    [DataRow("barChart", Head + Line + "<c:invertIfNegative val=\"1\"/>" + Decorations + "<c:shape val=\"cylinder\"/>" + Extension)]
    [DataRow("lineChart", Head + Line + Decorations + "<c:smooth val=\"1\"/>" + Extension)]
    [DataRow("areaChart", Head + Line + Decorations + Extension)]
    [DataRow("pieChart", Head + Line + "<c:explosion val=\"12\"/><c:dPt><c:idx val=\"0\"/><c:bubble3D val=\"0\"/></c:dPt>" + ChartDetails.Labels + Extension)]
    [DataRow("doughnutChart", Head + "<c:explosion val=\"0\"/>")]
    [DataRow("radarChart", Head + Line + ChartDetails.Labels)]
    [DataRow("scatterChart", Head + Line + Decorations + "<c:smooth val=\"0\"/>")]
    [DataRow("bubbleChart", Head + Line + "<c:invertIfNegative val=\"0\"/>" + Decorations + "<c:bubble3D val=\"1\"/>")]
    [DataRow("surfaceChart", Head + Line + Extension)]
    public void EachSeriesType_IsWrittenAsItWasRead(string group, string content)
    {
        Chart chart = new ChartDeck { PlotArea = "<c:" + group + "><c:ser x:kept=\"1\">" + content + "</c:ser></c:" + group + ">" }.LoadChart();
        Assert.AreEqual("<c:ser x:kept=\"1\">" + content + "</c:ser>", ChartWriting.Element(ChartWriting.Write(chart), "ser"));
    }

    [TestMethod]
    public void RepairedNumbers_AreWritten()
    {
        Chart chart = new ChartDeck { PlotArea = "<c:pieChart>" + ChartDeck.Series + ChartDeck.Series + "</c:pieChart>" }.LoadChart();
        Assert.AreEqual("<c:pieChart><c:varyColors val=\"1\"/>" + ChartDeck.Series + "<c:ser><c:idx val=\"1\"/><c:order val=\"1\"/></c:ser></c:pieChart>", ChartWriting.Element(ChartWriting.Write(chart), "pieChart"));
    }

    [TestMethod]
    public void Allocator_GivesFreeNumbers()
    {
        Chart chart = ChartFixtures.NewChart();
        PlotArea plotArea = chart.PlotArea;
        Assert.AreEqual((0, 0, 1u), (ChartIdAllocator.GetSeriesIndex(plotArea), ChartIdAllocator.GetSeriesOrder(plotArea), ChartIdAllocator.GetAxisId(plotArea)));

        ChartGroup group = chart.AddGroup(new BarChartGroup(false), 5, 9);
        _ = group.AddSeries(0, 7);
        _ = group.AddSeries(2, 3);
        _ = chart.AddAxis(5, AxisKind.Category, 9);
        Assert.AreEqual((1, 8, 10u), (ChartIdAllocator.GetSeriesIndex(plotArea), ChartIdAllocator.GetSeriesOrder(plotArea), ChartIdAllocator.GetAxisId(plotArea)));

        _ = group.AddSeries(1, int.MaxValue);
        _ = chart.AddAxis(uint.MaxValue, AxisKind.Value, 5);
        Assert.AreEqual((3, int.MaxValue, 1u), (ChartIdAllocator.GetSeriesIndex(plotArea), ChartIdAllocator.GetSeriesOrder(plotArea), ChartIdAllocator.GetAxisId(plotArea)));
    }
}
