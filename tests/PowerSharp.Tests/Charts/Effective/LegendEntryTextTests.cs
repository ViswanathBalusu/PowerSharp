// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Effective;

/// <summary>TR-CHM-007, T16.16.05: the entries of legends (spec 16 section 6.6), as PowerPoint 16.0 build 20625 lists them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-124")]
public sealed class LegendEntryTextTests
{
    private const string Points = "<c:val><c:numLit><c:ptCount val=\"{0}\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt></c:numLit></c:val>";
    private const string Categories = "<c:cat><c:strLit><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>A</c:v></c:pt><c:pt idx=\"1\"><c:v>B</c:v></c:pt></c:strLit></c:cat>";

    private static string Series(int index, string inside)
    {
        return "<c:ser><c:idx val=\"" + index + "\"/><c:order val=\"" + index + "\"/><c:tx><c:v>S" + index + "</c:v></c:tx>" + inside + "</c:ser>";
    }

    private static string Of(int count)
    {
        return Points.Replace("{0}", count.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static string Entries(string group, string content, string axes = ChartDeck.Axes)
    {
        bool hasAxes = !group.Contains("ie", StringComparison.Ordinal) && !group.StartsWith("dough", StringComparison.Ordinal);
        Chart chart = ChartStyleDeck.Load(string.Empty, "<c:" + group + ">" + content + (hasAxes ? ChartDeck.AxisIds : string.Empty) + "</c:" + group + ">" + (hasAxes ? axes : string.Empty));
        return string.Join('|', chart.ShowLegend().GetEntries().Select(static entry => entry.Text));
    }

    [TestMethod]
    public void SeriesComeFirst_ThenAllTrendlines()
    {
        const string Trend = "<c:trendline><c:trendlineType val=\"linear\"/><c:dispRSqr val=\"0\"/><c:dispEq val=\"0\"/></c:trendline>";
        Assert.AreEqual("S0|S1|Linear (S0)|Linear (S1)", Entries("lineChart", "<c:varyColors val=\"0\"/>" + Series(0, Trend + Of(2)) + Series(1, Trend + Of(2))));
    }

    [TestMethod]
    [DataRow("pieChart", "A|B")]
    [DataRow("pie3DChart", "A|B")]
    [DataRow("barChart", "A|B")]
    [DataRow("lineChart", "A|B")]
    [DataRow("areaChart", "S0")]
    public void ASingleVariedSeries_ListsItsPoints(string group, string expected)
    {
        Assert.AreEqual(expected, Entries(group, Series(0, Categories + Of(2))));
    }

    [TestMethod]
    public void ADoughnut_ListsThePointsOfItsLongestSeries()
    {
        Assert.AreEqual("A|B|", Entries("doughnutChart", Series(0, Categories + Of(2)) + Series(1, Categories + Of(3))));
        Assert.AreEqual("1|2|3", Entries("doughnutChart", Series(0, Of(2)) + Series(1, Of(3))));
    }

    [TestMethod]
    public void DatesOfCategories_AreFormatted()
    {
        const string Dates = "<c:cat><c:numLit><c:formatCode>yyyy-mm-dd</c:formatCode><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>45000</c:v></c:pt></c:numLit></c:cat>";
        Assert.AreEqual("2023-03-15", Entries("pieChart", Series(0, Dates + Of(1))));
    }
}
