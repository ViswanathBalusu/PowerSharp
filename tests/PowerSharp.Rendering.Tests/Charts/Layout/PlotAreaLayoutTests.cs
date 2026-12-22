// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

[TestClass]
public sealed class PlotAreaLayoutTests
{
    private static readonly ChartLayoutParameters s_parameters = new();

    [TestMethod]
    public void GetTarget_Automatic_IsTheContentWithinItsPadding()
    {
        PlotAreaTarget target = PlotAreaLayout.GetTarget(null, new ChartRect(6, 40, 400, 200), new ChartRect(0, 0, 500, 300), s_parameters, []);

        ChartTestDeck.AssertRect(target.Bounds, 11, 45, 390, 190);
        Assert.IsFalse(target.IsInner);
        Assert.AreEqual(6, target.Overhang);
    }

    // Bands take only what is more than their overhang.
    [TestMethod]
    public void GetInner_Bands_ReachOverTheOuterArea()
    {
        ChartTestDeck.AssertRect(PlotAreaLayout.GetInner(new ChartRect(10, 10, 100, 100), new ChartInsets(20, 5, 0, 7), 6), 24, 10, 86, 99);
        ChartTestDeck.AssertRect(PlotAreaLayout.GetInner(new ChartRect(10, 10, 100, 100), new ChartInsets(20, 5, 0, 7), 0), 30, 15, 80, 88);
    }

    [TestMethod]
    [DataRow(ChartPlotKind.Square, 150.0, 10.0, 200.0, 200.0)]
    [DataRow(ChartPlotKind.Whole, 100.0, 10.0, 300.0, 200.0)]
    [DataRow(ChartPlotKind.Rectangle, 100.0, 10.0, 300.0, 200.0)]
    public void GetShape_WithoutLabels_DependsOnTheKind(ChartPlotKind shape, double x, double y, double width, double height)
    {
        using var deck = new ChartTestDeck();

        ChartTestDeck.AssertRect(PlotAreaLayout.GetShape((ChartPlotShape)shape, new ChartRect(100, 10, 300, 200), [], deck.NewMeasurer(deck.AddChart()), s_parameters), x, y, width, height);
    }

    // Labels of 20 pt at the sides and of 40 pt above: 20 + 5.73 - 3 pt at the sides, 12 + 3.18 - 5.26 pt above and below.
    [TestMethod]
    [DataRow(200.0, 400.0, 154.54)]
    [DataRow(400.0, 200.0, 180.16)]
    public void GetShape_Web_LeavesSpaceForTheLabels(double width, double height, double side)
    {
        using var deck = new ChartTestDeck();
        ChartTextStyle style = ChartTestDeck.Style();
        ChartTextInput[] labels = [new("abcdefgh", style), new("abcd", style), new("ab", style), new("abc", style)];

        ChartRect web = PlotAreaLayout.GetShape(ChartPlotShape.Web, new ChartRect(0, 0, width, height), labels, deck.NewMeasurer(deck.AddChart()), s_parameters);

        Assert.AreEqual(side, web.Width, 0.02);
        Assert.AreEqual(side, web.Height, 0.02);
        Assert.AreEqual(width / 2, web.CenterX, 1e-6);
        Assert.AreEqual(height / 2, web.CenterY, 1e-6);
    }

    [TestMethod]
    public void Layout_Pie_IsASquareInTheRestOfTheChart()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new PieChartGroup(is3D: false)), 0, "A", 1, 2);

        ChartTestDeck.AssertRect(deck.LayOut(chart).PlotInner, 111, 11, 278, 278);
    }

    // The same as the internal enumeration, which a public test method cannot take.
    public enum ChartPlotKind
    {
        Rectangle = 0,
        Square = 1,
        Whole = 3,
    }
}
