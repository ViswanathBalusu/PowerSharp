// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

[TestClass]
public sealed class LegendBandLayoutTests
{
    private static readonly ChartRect s_chart = new(0, 0, 500, 300);

    // A legend of 60 x 40 pt in a chart of 500 x 300 pt whose content is inside by 6 pt.
    [TestMethod]
    [DataRow(LegendPosition.Right, 434.0, 130.0, 6.0, 6.0, 422.0, 288.0)]
    [DataRow(LegendPosition.Left, 6.0, 130.0, 72.0, 6.0, 422.0, 288.0)]
    [DataRow(LegendPosition.Top, 220.0, 6.0, 6.0, 52.0, 488.0, 242.0)]
    [DataRow(LegendPosition.Bottom, 220.0, 254.0, 6.0, 6.0, 488.0, 242.0)]

    // As measured in PowerPoint, the corner takes the height too.
    [DataRow(LegendPosition.TopRight, 434.0, 6.0, 6.0, 46.0, 422.0, 242.0)]
    public void Place_EachSide_TakesItsSpace(LegendPosition position, double x, double y, double left, double top, double width, double height)
    {
        ChartRect content = s_chart.Deflate(6);

        ChartRect legend = LegendBandLayout.Place(position, false, 60, 40, s_chart, ref content, new ChartLayoutParameters());

        ChartTestDeck.AssertRect(legend, x, y, 60, 40);
        ChartTestDeck.AssertRect(content, left, top, width, height);
    }

    [TestMethod]
    [DataRow(LegendPosition.Right)]
    [DataRow(LegendPosition.Left)]
    [DataRow(LegendPosition.Top)]
    [DataRow(LegendPosition.Bottom)]
    [DataRow(LegendPosition.TopRight)]
    public void Place_Overlaid_TakesNoSpace(LegendPosition position)
    {
        ChartRect content = s_chart.Deflate(6);

        _ = LegendBandLayout.Place(position, true, 60, 40, s_chart, ref content, new ChartLayoutParameters());

        ChartTestDeck.AssertRect(content, 6, 6, 488, 288);
    }

    [TestMethod]
    public void Place_BelowATitle_IsInTheMiddleOfTheRest()
    {
        // The title ends at 30.
        var content = ChartRect.FromEdges(6, 36, 494, 294);

        ChartRect legend = LegendBandLayout.Place(LegendPosition.Right, false, 60, 40, s_chart, ref content, new ChartLayoutParameters());

        Assert.AreEqual(145, legend.Y, 1e-9);
    }

    // Entries of a character of 5 pt and a line of 12 pt: the key is 5.4 pt wide in a slot of 10.8 pt, and the rows are 18 pt apart.
    [TestMethod]
    public void Layout_VerticalLegend_IsAsWideAsItsWidestEntry()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3);
        _ = chart.ShowLegend(LegendPosition.Right);

        ChartPlacedLegend legend = deck.LayOut(chart).Legend!;

        ChartTestDeck.AssertRect(legend.Bounds, 467.2, 123, 26.8, 54);
        ChartTestDeck.AssertRect(legend.Entries[1].Text.Bounds, 479.5, 144, 10, 12);
        ChartTestDeck.AssertRect(legend.Entries[1].Key, 471.4, 146.7, 5.4, 5.4);
    }

    [TestMethod]
    public void Layout_VerticalLegendWithALongName_HasEqualRowsAndTextAtTheLeft()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(300, 300);
        ChartGroup group = ChartTestDeck.AddGroup(chart, new BarChartGroup(is3D: false));
        _ = ChartTestDeck.AddSeries(group, 0, "aaaaaaaa bbbbbbbb cccccccc", 1);
        _ = ChartTestDeck.AddSeries(group, 1, "b", 1);
        _ = chart.ShowLegend(LegendPosition.Right);

        ChartPlacedLegend legend = deck.LayOut(chart).Legend!;

        // A third of the width less 3 pt and the key are 86.2 pt: 17 characters of 5 pt fit, so every row has two lines.
        Assert.AreEqual(2, legend.Entries[0].Text.Text.LineCount);
        Assert.AreEqual(2 * 30, legend.Bounds.Height, 0.02);
        Assert.AreEqual(30, legend.Entries[1].Bounds.Y - legend.Entries[0].Bounds.Y, 0.02);
        Assert.AreEqual(RichText.TextAlignment.Left, legend.Entries[0].Text.Text.Body.Paragraphs[0].Properties.Alignment);
    }

    // As measured in PowerPoint: one line key gives all keys the slot of 24 pt and a length of 20 pt.
    [TestMethod]
    public void Layout_LineAmongColumns_GivesAllKeysItsPlace()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        LineChartGroup lines = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false), 1, 2);
        _ = ChartTestDeck.AddSeries(lines, 1, "S2", 1, 2, 3);
        _ = chart.ShowLegend(LegendPosition.Right);

        ChartPlacedLegend legend = deck.LayOut(chart).Legend!;

        Assert.AreEqual(24 + 10 + 6, legend.Bounds.Width, 0.05);
        Assert.AreEqual(20, legend.Entries[0].Key.Width, 0.05);
        Assert.AreEqual(5.4, legend.Entries[0].Key.Height, 0.05);
        Assert.AreEqual(legend.Entries[0].Text.Bounds.X, legend.Entries[1].Text.Bounds.X, 1e-6);
    }

    [TestMethod]
    public void Layout_HorizontalLegend_IsOneCenteredRow()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3);
        _ = chart.ShowLegend(LegendPosition.Bottom);

        ChartPlacedLegend legend = deck.LayOut(chart).Legend!;

        // Three entries of 20.8 pt, and four gaps of 0.15 times that.
        Assert.AreEqual(1.2 * 3 * 20.8, legend.Bounds.Width, 0.05);
        Assert.AreEqual(250, legend.Bounds.CenterX, 0.02);
        Assert.AreEqual(276, legend.Bounds.Y, 0.02);
        Assert.AreEqual(294, legend.Bounds.Bottom, 0.02);
    }

    [TestMethod]
    public void Layout_ManyEntries_ShareColumnsAndRowsThatDoNotFitAreLeftOut()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 9, width: 100, height: 60);
        _ = chart.ShowLegend(LegendPosition.Bottom);

        ChartPlacedLegend legend = deck.LayOut(chart).Legend!;

        // Of 90 pt four columns of 20.8 pt; nine entries need three rows and so only three columns, and 0.65 times 60 pt hold two rows.
        Assert.HasCount(6, legend.Entries);
        Assert.AreEqual(3, legend.TruncatedEntryCount);
        Assert.AreEqual(3 * 20.8, legend.Bounds.Width, 0.05);
    }

    [TestMethod]
    public void Layout_VerticalLegendThatIsTooHigh_LeavesOutEntries()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 9, height: 100);
        _ = chart.ShowLegend(LegendPosition.Right);

        // 88 pt hold four rows of 18 pt.
        Assert.HasCount(4, deck.LayOut(chart).Legend!.Entries);
    }

    [TestMethod]
    public void Layout_HiddenEntry_TakesNoSpace()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3);
        chart.ShowLegend(LegendPosition.Right).HideEntry(1);

        ChartPlacedLegend legend = deck.LayOut(chart).Legend!;

        ChartTestDeck.AssertItems("S1|S3", legend.Entries.Select(static entry => entry.Text.Text.Input.Text));
        Assert.AreEqual(36, legend.Bounds.Height, 0.02);
    }
}
