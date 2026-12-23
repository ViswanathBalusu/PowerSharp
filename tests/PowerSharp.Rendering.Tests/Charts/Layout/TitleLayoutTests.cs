// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

[TestClass]
public sealed class TitleLayoutTests
{
    // A title with a text of its own has 18 pt: a character is 9 pt wide and a line 21.6 pt high, and the box is 3 pt larger.
    [TestMethod]
    public void Layout_Title_IsCenteredAtTheTopAndTakesItsHeight()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = SetLargeTitle(chart, "Sales");

        ChartFrameLayout layout = deck.LayOut(chart);

        ChartTestDeck.AssertRect(layout.Title!.Bounds, 224.5, 6, 51, 24.6);
        ChartTestDeck.AssertRect(layout.PlotOuter, 11, 41.6, 478, 247.4);
    }

    // As measured in PowerPoint: with default formatting in the paragraph, even an empty one, the title has 1.2 times the size of the chart.
    [TestMethod]
    [DataRow(null, true, 18.0)]
    [DataRow(null, false, 10.0)]
    [DataRow(14.0, true, 16.8)]
    public void Layout_TitleWithParagraphDefaults_FollowsTheChart(double? chartSize, bool hasOffice2010Style, double expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        chart.HasOffice2010Style = hasOffice2010Style;
        ChartTitle title = chart.SetTitle("Sales");
        _ = title.Text!.Rich!.Paragraphs[0].Properties.DefaultRunProperties;
        if (chartSize is { } size)
        {
            chart.TextFormat.DefaultRun.Size = Primitives.Length.FromPoints(size);
        }

        Assert.AreEqual((1.2 * expected) + 3, deck.LayOut(chart).Title!.Bounds.Height, 0.05);
    }

    // As measured in PowerPoint: the first paragraph decides for the whole title.
    [TestMethod]
    [DataRow(0, 10.0)]
    [DataRow(1, 18.0)]
    public void Layout_TitleOfTwoParagraphs_FollowsTheFirst(int withDefaults, double expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        var text = new PowerSharp.RichText.TextBody();
        text.SetText("Sales\nYear");
        Assert.HasCount(2, text.Paragraphs);
        _ = text.Paragraphs[withDefaults].Properties.DefaultRunProperties;
        chart.HasOffice2010Style = false;
        chart.SetTitle("-").Text!.SetRich(text);

        Assert.AreEqual((2 * 1.2 * expected) + 3, deck.LayOut(chart).Title!.Bounds.Height, 0.05);
    }

    [TestMethod]
    public void Layout_OverlaidTitle_TakesNoSpace()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        SetLargeTitle(chart, "Sales").Overlay = true;

        ChartFrameLayout layout = deck.LayOut(chart);

        ChartTestDeck.AssertRect(layout.Title!.Bounds, 224.5, 6, 51, 24.6);
        ChartTestDeck.AssertRect(layout.PlotOuter, 11, 11, 478, 278);
    }

    [TestMethod]
    public void Layout_LongTitle_WrapsAtFourFifthsOfTheWidth()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(width: 200);

        // 160 pt hold 17 characters of 9 pt.
        _ = SetLargeTitle(chart, "Sales of the year by region");

        ChartRect bounds = deck.LayOut(chart).Title!.Bounds;

        Assert.AreEqual((2 * 21.6) + 3, bounds.Height, 0.02);
        Assert.AreEqual(100, bounds.CenterX, 0.02);
    }

    // As measured in PowerPoint: a title that was moved by hand keeps its automatic space.
    [TestMethod]
    public void Layout_MovedTitle_KeepsItsSizeAndItsSpace()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        SetLargeTitle(chart, "Sales").Layout = new ManualLayout(LayoutTarget.Outer, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.1, 0.5, 0.9, 0.9);

        ChartFrameLayout layout = deck.LayOut(chart);

        ChartTestDeck.AssertRect(layout.Title!.Bounds, 50, 150, 51, 24.6);
        Assert.AreEqual(41.6, layout.PlotOuter.Y, 0.02);
    }

    [TestMethod]
    [DataRow(false, 1, "S1")]
    [DataRow(true, 1, null)]
    public void Layout_AutomaticTitle_IsTheNameOfTheOnlySeriesUnlessItWasDeleted(bool isDeleted, int series, string? expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series);
        chart.AutoTitleDeleted = isDeleted;

        Assert.AreEqual(expected, deck.LayOut(chart).Title?.Text.Input.Text);
    }

    [TestMethod]
    public void Strings_Defaults_AreEnglish()
    {
        ChartStrings strings = ChartStrings.Default;

        Assert.AreEqual("Chart Title", strings.ChartTitle);
        Assert.AreEqual("Axis Title", strings.AxisTitle);
        Assert.AreEqual("Other", strings.OtherSlice);
        Assert.AreEqual("Increase Decrease Total", strings.Increase + " " + strings.Decrease + " " + strings.Total);
    }

    // A character is 9 pt wide and a line 21.6 pt high.
    private static ChartTitle SetLargeTitle(Chart chart, string text)
    {
        ChartTitle title = chart.SetTitle(text);
        (title.TextFormat.DefaultRun.Size, title.TextFormat.DefaultRun.Bold) = (Primitives.Length.FromPoints(18), false);
        return title;
    }
}
