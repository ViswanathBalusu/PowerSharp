// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

[TestClass]
public sealed class PlotAreaTargetTests
{
    [TestMethod]
    public void Layout_InnerTarget_IsTheAreaBetweenTheAxes()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.Layout = Layout(LayoutTarget.Inner);

        ChartFrameLayout layout = deck.LayOut(chart);

        ChartTestDeck.AssertRect(layout.PlotInner, 100, 60, 250, 150);

        // The labels of the categories are 12 + 1.5 + 6.667 pt below, those of the values 1.5 + 9.333 pt and their width at the left.
        Assert.AreEqual(210 + 20.167, layout.PlotOuter.Bottom, 0.02);
        Assert.IsLessThan(100 - 10.833, layout.PlotOuter.X);
    }

    [TestMethod]
    public void Layout_OuterTarget_HoldsTheLabels()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.Layout = Layout(LayoutTarget.Outer);

        ChartFrameLayout layout = deck.LayOut(chart);

        ChartTestDeck.AssertRect(layout.PlotOuter, 100, 60, 250, 150);
        Assert.AreEqual(210 - 20.167, layout.PlotInner.Bottom, 0.02);

        // Half of the highest label is above the axis.
        Assert.AreEqual(66, layout.PlotInner.Y, 0.02);
    }

    [TestMethod]
    public void Layout_WithoutLabels_BothTargetsAreTheSame()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.IsDeleted = true;
        }

        foreach (LayoutTarget target in new[] { LayoutTarget.Inner, LayoutTarget.Outer })
        {
            chart.PlotArea.Layout = Layout(target);
            ChartTestDeck.AssertRect(deck.LayOut(chart).PlotInner, 100, 60, 250, 150);
        }
    }

    // As measured in PowerPoint: a pie takes a square also of an inner target.
    [TestMethod]
    [DataRow(LayoutTarget.Inner)]
    [DataRow(LayoutTarget.Outer)]
    public void Layout_Pie_IsASquareInTheTarget(LayoutTarget target)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new PieChartGroup(is3D: false)), 0, "A", 1, 2);
        chart.PlotArea.Layout = Layout(target);

        ChartTestDeck.AssertRect(deck.LayOut(chart).PlotInner, 150, 60, 150, 150);
    }

    // Measured in PowerPoint with labels that need 15.85 pt at the left, 6.1 pt above and 20.05 pt below, in a chart of 500 x 300 pt.
    [TestMethod]
    [DataRow(5.0, 3.0, 250.0, 150.0, 15.85, 6.1, 250.0, 150.0)]
    [DataRow(150.0, 135.0, 250.0, 150.0, 150.0, 135.0, 250.0, 150.0)]
    [DataRow(150.0, 210.0, 250.0, 87.0, 150.0, 192.95, 250.0, 87.0)]
    [DataRow(250.0, 150.0, 250.0, 150.0, 250.0, 129.95, 250.0, 150.0)]
    [DataRow(0.0, 0.0, 500.0, 300.0, 15.85, 6.1, 484.15, 273.85)]
    [DataRow(150.0, 6.0, 250.0, 291.0, 150.0, 6.1, 250.0, 273.85)]
    [DataRow(10.0, 90.0, 485.0, 150.0, 15.85, 90.0, 484.15, 150.0)]
    public void FitInner_LabelsOutsideTheChart_MoveTheArea(double x, double y, double width, double height, double left, double top, double newWidth, double newHeight)
    {
        ChartRect fitted = PlotAreaLayout.FitInner(new ChartRect(x, y, width, height), new ChartInsets(15.85, 6.1, 0, 20.05), new ChartRect(0, 0, 500, 300), new ChartLayoutParameters());

        ChartTestDeck.AssertRect(fitted, left, top, newWidth, newHeight);
    }

    // Measured in PowerPoint with space below the area for labels whose text starts 7.85 pt (10 pt) and 14.2 pt (20 pt) below it.
    [TestMethod]
    [DataRow(6.0, 20.05, 7.85, 300.0, 279.95)]
    [DataRow(8.0, 20.05, 7.85, 300.0, 292.0)]
    [DataRow(14.0, 38.6, 14.2, 300.0, 261.4)]
    [DataRow(18.0, 38.6, 14.2, 300.0, 282.0)]
    [DataRow(14.0, 38.6, 14.2, 460.0, 421.4)]
    [DataRow(20.0, 38.6, 14.2, 460.0, 440.0)]
    public void FitInner_LabelsBelow_MoveTheAreaOnlyWhenTheirTextStartsOutside(double space, double band, double textStart, double height, double bottom)
    {
        ChartRect fitted = PlotAreaLayout.FitInner(new ChartRect(100, 100, 250, height - 100 - space), new ChartInsets(0, 0, 0, band), new ChartRect(0, 0, 500, height), new ChartLayoutParameters(), textStart);

        Assert.AreEqual(bottom, fitted.Bottom, 1e-9);
    }

    private static ManualLayout Layout(LayoutTarget target)
    {
        return new ManualLayout(target, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.2, 0.2, 0.5, 0.5);
    }
}
