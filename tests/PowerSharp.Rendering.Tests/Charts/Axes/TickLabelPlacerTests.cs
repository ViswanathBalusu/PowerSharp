// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>Values from -5 to 5, so that the category axis runs through the middle of the plot area. Its labels are 10 pt wide and 12 pt high.</summary>
[TestClass]
public sealed class TickLabelPlacerTests
{
    [TestMethod]
    [DataRow(TickLabelPosition.NextTo)]
    [DataRow(TickLabelPosition.Low)]
    [DataRow(TickLabelPosition.High)]
    [DataRow(TickLabelPosition.None)]
    public void Place_LabelPosition_IsAtTheAxisOrAtAnEdge(TickLabelPosition position)
    {
        using var deck = new ChartTestDeck();
        ChartFrameLayout layout = deck.LayOut(NewChart(deck, axis => axis.TickLabelPosition = position));
        ChartRect inner = layout.PlotInner;
        ChartPlacedAxis axis = layout.PlacedAxes[0];

        // The axis itself stays in the middle.
        Assert.AreEqual(inner.CenterY, axis.Line, 0.02);
        if (position == TickLabelPosition.None)
        {
            Assert.IsEmpty(axis.Labels);
            return;
        }

        double top = position switch
        {
            TickLabelPosition.NextTo => inner.CenterY + 6.667,
            TickLabelPosition.Low => inner.Bottom + 6.667,
            _ => inner.Y - 6.667 - 12,
        };
        ChartTestDeck.AssertRect(axis.Labels[0].Bounds, inner.X + (inner.Width / 4) - 5, top, 10, 12);
        ChartTestDeck.AssertRect(axis.Labels[1].Bounds, inner.X + (inner.Width * 3 / 4) - 5, top, 10, 12);
    }

    [TestMethod]
    [DataRow(LabelAlignment.Left, 0.0)]
    [DataRow(LabelAlignment.Right, 0.5)]
    public void Place_Alignment_IsAtTheEdgeOfTheSlot(LabelAlignment alignment, double edge)
    {
        using var deck = new ChartTestDeck();
        ChartFrameLayout layout = deck.LayOut(NewChart(deck, axis => axis.LabelAlignment = alignment));
        ChartRect box = layout.PlacedAxes[0].Labels[0].Bounds;

        Assert.AreEqual(layout.PlotInner.X + (edge * layout.PlotInner.Width), alignment == LabelAlignment.Left ? box.X : box.Right, 0.02);
    }

    // A quarter of the height of a line (12 pt) belongs to 100 percent of the distance, which is two thirds of the ascent (10 pt).
    [TestMethod]
    [DataRow(0, 3.667)]
    [DataRow(100, 6.667)]
    [DataRow(200, 9.667)]
    public void Place_Offset_MovesTheLabels(int offset, double gap)
    {
        using var deck = new ChartTestDeck();
        ChartFrameLayout layout = deck.LayOut(NewChart(deck, axis => axis.LabelOffset = offset));

        Assert.AreEqual(layout.PlotInner.CenterY + gap, layout.PlacedAxes[0].Labels[0].Bounds.Y, 0.02);
    }

    // The upper right end of a rising text is at its category: its middle is half of 40 pt away.
    [TestMethod]
    [DataRow(-45.0, -1)]
    [DataRow(45.0, 1)]
    [DataRow(-90.0, 0)]
    public void Place_TurnedLabel_StandsAtItsTick(double degrees, int side)
    {
        using var deck = new ChartTestDeck();
        Chart chart = NewChart(deck, axis => axis.TickLabelRotation = Angle.FromDegrees(degrees));
        chart.Series[0].Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$A$3", 2, ["abcdefgh", "abcdefgh"]));
        ChartFrameLayout layout = deck.LayOut(chart);

        Assert.AreEqual(layout.PlotInner.X + (layout.PlotInner.Width / 4) + (side * 20 * Math.Sqrt(0.5)), layout.PlacedAxes[0].Labels[0].Bounds.CenterX, 0.02);
    }

    // Values along a horizontal axis: "3.5" is 15 pt wide, and half of it reaches over the end.
    [TestMethod]
    public void Measure_EndLabel_MakesThePlotAreaSmaller()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!.Position = AxisPosition.Left;
        chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.Position = AxisPosition.Bottom;

        ChartFrameLayout layout = deck.LayOut(chart);

        Assert.AreEqual(489 - 7.5, layout.PlotInner.Right, 0.02);
        Assert.AreEqual(489, layout.PlacedAxes[1].Labels[^1].Bounds.Right, 0.02);

        // The first category is below, and the labels end 5/6 of the ascent and half of the descent from the axis.
        ChartRect first = layout.PlacedAxes[0].Labels[0].Bounds;
        Assert.AreEqual(layout.PlotInner.Bottom - (layout.PlotInner.Height / 6), first.CenterY, 0.02);
        Assert.AreEqual(layout.PlotInner.X - 9.333, first.Right, 0.02);
    }

    private static Chart NewChart(ChartTestDeck deck, Action<ChartAxis> change)
    {
        Chart chart = deck.AddChart();
        BarChartGroup group = ChartTestDeck.AddGroup(chart, new BarChartGroup(is3D: false), 1, 2);
        change(ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom));
        _ = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        _ = ChartTestDeck.AddSeries(group, 0, "A", -5, 5);
        return chart;
    }
}
