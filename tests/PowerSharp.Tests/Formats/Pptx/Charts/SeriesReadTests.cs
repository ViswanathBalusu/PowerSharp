// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The series of a chart (T16.05.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-034")]
[Requirement("SR-CHM-035")]
[Requirement("FR-CHM-041")]
public sealed class SeriesReadTests
{
    private const string All = "<c:invertIfNegative val=\"1\"/><c:explosion val=\"12\"/><c:smooth val=\"1\"/><c:shape val=\"cylinder\"/><c:bubble3D val=\"1\"/>";

    [TestMethod]
    [DataRow("barChart", "True 0 False Cylinder False", 3)]
    [DataRow("lineChart", "False 0 True - False", 4)]
    [DataRow("areaChart", "False 0 False - False", 5)]
    [DataRow("pieChart", "False 12 False - False", 4)]
    [DataRow("doughnutChart", "False 12 False - False", 4)]
    [DataRow("radarChart", "False 0 False - False", 5)]
    [DataRow("scatterChart", "False 0 True - False", 4)]
    [DataRow("bubbleChart", "True 0 False - True", 3)]
    [DataRow("surfaceChart", "False 0 False - False", 5)]
    public void EachSeriesType_ReadsItsChildren_AndKeepsTheOthers(string group, string expected, int kept)
    {
        var deck = new ChartDeck { PlotArea = "<c:" + group + "><c:ser><c:idx val=\"4\"/><c:order val=\"2\"/>" + All + "</c:ser></c:" + group + ">" };
        ChartSeries series = deck.LoadChart().Series.Single();

        Assert.AreEqual(expected, $"{series.InvertIfNegative} {series.Explosion} {series.Smooth} {series.Shape?.ToString() ?? "-"} {series.Bubble3D}");
        Assert.AreEqual((4, 2, kept), (series.Index, series.Order, series.Preserved.Count));
    }

    [TestMethod]
    public void Content_WithoutAMapper_StaysInItsPlace()
    {
        var deck = new ChartDeck
        {
            PlotArea = "<c:pieChart><c:ser x:a=\"1\"><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:v>Name</c:v></c:tx><c:spPr><a:ln w=\"12700\"/></c:spPr><c:explosion val=\"5\" x:b=\"2\"/><c:dLbls/><c:extLst><c:ext uri=\"{1}\"><x:e/></c:ext></c:extLst></c:ser></c:pieChart>",
        };
        ChartSeries series = deck.LoadChart().Series.Single();

        Assert.IsTrue(series.HasPreserved);
        Assert.AreEqual("idx order tx spPr explosion dLbls", string.Join(' ', series.ReadChildren));
        Assert.AreEqual("explosion", string.Join(' ', series.KeptChildren.Keys));
        Assert.IsNotNull(series.Format.Line);
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    [DataRow("0/0 0/1 2/2", "0/0 1/1 2/2", 1)]
    [DataRow("0/0 0/0 1/1", "0/0 1/1 2/2", 2)]
    [DataRow("5/7 5/7 5/7", "5/7 0/8 1/9", 4)]
    [DataRow("-/- 0/0", "0/0 1/1", 2)]
    [DataRow("x/x 0/0", "0/0 1/1", 2)]
    public void DuplicateAndMissingNumbers_GetNewOnes(string file, string expected, int repairs)
    {
        string series = string.Concat(file.Split(' ').Select(static item => item.Split('/')).Select(static item => "<c:ser>"
            + (item[0] == "-" ? string.Empty : "<c:idx val=\"" + item[0] + "\"/>") + (item[1] == "-" ? string.Empty : "<c:order val=\"" + item[1] + "\"/>") + "</c:ser>"));
        var deck = new ChartDeck { PlotArea = "<c:pieChart>" + series + "</c:pieChart>" };
        Chart chart = deck.LoadChart();

        Assert.AreEqual(expected, string.Join(' ', chart.PlotArea.Groups.Single().Series.Select(static item => $"{item.Index}/{item.Order}")));
        Assert.HasCount(repairs, deck.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString() == "PS1603"));
    }

    [TestMethod]
    public void Numbers_AreUniqueInTheWholeChart()
    {
        var deck = new ChartDeck
        {
            PlotArea = "<c:barChart>" + ChartDeck.Series + ChartDeck.AxisIds + "</c:barChart><c:lineChart>" + ChartDeck.Series + ChartDeck.AxisIds + "</c:lineChart>" + ChartDeck.Axes,
        };
        Assert.AreEqual("Bar 0/0 Line 1/1", string.Join(' ', deck.LoadChart().PlotArea.Groups.Select(static group => $"{group.Kind} {group.Series[0].Index}/{group.Series[0].Order}")));
    }
}
