// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Trendlines and their labels (table 5.6.3, T16.12.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-055")]
[Requirement("FR-CHM-160")]
[Requirement("FR-CHM-161")]
public sealed class TrendlineRoundTripTests
{
    private const string End = "<c:dispRSqr val=\"0\"/><c:dispEq val=\"0\"/>";

    [TestMethod]
    [DataRow("exp", TrendlineType.Exponential, "")]
    [DataRow("linear", TrendlineType.Linear, "")]
    [DataRow("log", TrendlineType.Logarithmic, "")]
    [DataRow("movingAvg", TrendlineType.MovingAverage, "<c:period val=\"2\"/>")]
    [DataRow("poly", TrendlineType.Polynomial, "<c:order val=\"2\"/>")]
    [DataRow("power", TrendlineType.Power, "")]
    public void Types(string token, TrendlineType type, string added)
    {
        Chart chart = ChartDetails.Deck("scatterChart", "<c:trendline><c:trendlineType val=\"" + token + "\"/></c:trendline>").LoadChart();
        Assert.AreEqual(type, chart.Series[0].Trendlines[0].Type);
        Assert.AreEqual("<c:trendline><c:trendlineType val=\"" + token + "\"/>" + added + End.Replace("\"0\"", "\"1\"", System.StringComparison.Ordinal) + "</c:trendline>", ChartDetails.Write(chart, "trendline"));
    }

    [TestMethod]
    public void Everything_ComesBack()
    {
        const string Xml = "<c:trendline><c:name>Trend  1</c:name>" + ChartDetails.Fill + "<c:trendlineType val=\"poly\"/><c:order val=\"5\"/><c:period val=\"3\"/><c:forward val=\"0.5\"/><c:backward val=\"1.5\"/><c:intercept val=\"-2\"/><c:dispRSqr val=\"1\"/><c:dispEq val=\"1\"/>"
            + "<c:trendlineLbl><c:layout><c:manualLayout><c:x val=\"0.25\"/><c:y val=\"-0.125\"/></c:manualLayout></c:layout><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>y = x</a:t></a:r></a:p></c:rich></c:tx><c:numFmt formatCode=\"0.00\" sourceLinked=\"0\"/>" + ChartDetails.Fill
            + "<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr b=\"1\"/></a:pPr></a:p></c:txPr></c:trendlineLbl><c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:trendline>";
        ChartDeck deck = ChartDetails.Deck("lineChart", Xml);
        Chart chart = deck.LoadChart();
        Trendline line = chart.Series[0].Trendlines[0];
        Assert.AreEqual(("Trend  1", 5, 3, 0.5, 1.5, -2.0), (line.Name, line.Order, line.Period, line.Forward, line.Backward, line.Intercept));
        Assert.IsTrue(line.DisplayEquation && line.DisplayRSquared && line.Format.IsDeclared);
        Assert.AreEqual((0.25, -0.125), (line.Label!.Layout!.X, line.Label.Layout.Y));
        Assert.AreEqual("y = x", line.Label.Text!.PlainText);
        Assert.AreEqual(new AxisNumberFormat("0.00", false), line.Label.NumberFormat);
        Assert.IsTrue(line.Label.TextFormat.DefaultRun.Bold);
        Assert.AreEqual(Xml, ChartDetails.Write(chart, "trendline"));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    [DataRow("poly", "<c:order val=\"9\"/>", "<c:order val=\"6\"/>")]
    [DataRow("poly", "<c:order val=\"1\"/>", "<c:order val=\"2\"/>")]
    [DataRow("movingAvg", "<c:period val=\"1\"/>", "<c:period val=\"2\"/>")]
    [DataRow("movingAvg", "<c:period val=\"300\"/>", "<c:period val=\"255\"/>")]
    [DataRow("linear", "<c:forward val=\"-1\"/>", "<c:forward val=\"0\"/>")]
    [DataRow("linear", "<c:intercept val=\"x\"/>", "")]
    [DataRow("linear", "<c:intercept val=\"x\"/><c:intercept val=\"2\"/>", "<c:intercept val=\"2\"/>")]
    public void WhatIsOutOfRange_IsReported(string type, string xml, string expected)
    {
        string start = "<c:trendline><c:trendlineType val=\"" + type + "\"/>";
        Assert.AreEqual("PS1602", ChartDetails.RoundTrip("barChart", start + xml + End + "</c:trendline>", start + expected + End + "</c:trendline>"));
    }

    [TestMethod]
    public void Trendlines_KeepTheirOrderAndHaveLegendEntries()
    {
        const string First = "<c:trendline><c:trendlineType val=\"linear\"/>" + End + "</c:trendline>";
        const string Second = "<c:trendline><c:name>B</c:name><c:trendlineType val=\"log\"/>" + End + "</c:trendline>";
        Chart chart = ChartDetails.Deck("barChart", First + Second, "<c:varyColors val=\"0\"/>").LoadChart();
        Legend legend = chart.ShowLegend();
        LegendItem[] entries = [.. legend.GetEntries()];
        Assert.HasCount(3, entries);
        Assert.AreEqual((LegendItemSource.Trendline, 0, "Linear (Series1)"), (entries[1].Source, entries[1].TrendlineIndex, entries[1].Text));
        Assert.AreEqual((LegendItemSource.Trendline, 1, "B"), (entries[2].Source, entries[2].TrendlineIndex, entries[2].Text));
        Assert.Contains(First + Second, ChartDetails.Write(chart, "ser"));
    }

    [TestMethod]
    public void AnUnreadableNumberFormat_IsKept()
    {
        const string Xml = "<c:trendline><c:trendlineType val=\"linear\"/>" + End + "<c:trendlineLbl><c:layout/><c:numFmt sourceLinked=\"1\"/></c:trendlineLbl></c:trendline>";
        Assert.AreEqual("PS1602", ChartDetails.RoundTrip("barChart", Xml));
    }
}
