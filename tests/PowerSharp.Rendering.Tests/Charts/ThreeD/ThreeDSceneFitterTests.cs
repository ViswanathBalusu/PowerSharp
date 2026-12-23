// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>T17.14.05, FR-CHR-026 and RR-CHR-156.</summary>
[TestClass]
public sealed class ThreeDSceneFitterTests
{
    // Two series of three categories with labels and all three axes.
    private static Chart AddChart(ChartTestDeck deck, int elevation, int rotation, bool isRightAngle, BarGrouping grouping = BarGrouping.Standard, int? height = null)
    {
        Chart chart = deck.AddChart();
        BarChartGroup group = ChartTestDeck.AddGroup(chart, new BarChartGroup(is3D: true), 1, 2, 3);
        group.Grouping = grouping;
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        ChartAxis values = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        values.Scaling = new AxisScaling(Minimum: 0, Maximum: 10);
        if (grouping == BarGrouping.Standard)
        {
            _ = ChartTestDeck.AddAxis(chart, 3, AxisKind.Series, 1, AxisPosition.Bottom);
        }

        _ = FamilyTestChart.AddSeries(group, 1, null, 4, 7, 5);
        _ = FamilyTestChart.AddSeries(group, 2, null, 6, 3, 8);
        (chart.View3D.RotationX, chart.View3D.RotationY, chart.View3D.RightAngleAxes, chart.View3D.Perspective, chart.View3D.HeightPercent) = (elevation, rotation, isRightAngle, 30, height);
        return chart;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fit_TwelveViews_StayInThePlotArea(bool isRightAngle)
    {
        foreach (int elevation in new[] { -20, 15, 60 })
        {
            foreach (int rotation in new[] { 0, 20, 110, 200, 290 })
            {
                using var deck = new ChartTestDeck();
                ChartFrameLayout layout = deck.LayOut(AddChart(deck, elevation, rotation, isRightAngle));
                ChartRect plot = layout.PlotInner;

                foreach (ScenePoint point in ThreeDSceneFitter.GetPoints(layout.Space!))
                {
                    ChartPlace place = layout.Space!.Projection.Project(point);
                    Assert.IsTrue(place.X >= plot.X - 0.01 && place.X <= plot.Right + 0.01 && place.Y >= plot.Y - 0.01 && place.Y <= plot.Bottom + 0.01, $"{elevation} {rotation}: {place} of {plot}");
                }

                Assert.IsTrue(layout.AxisLabels.All(static label => label.Bounds.X > -1 && label.Bounds.Right < 501 && label.Bounds.Y > -1 && label.Bounds.Bottom < 301), $"{elevation} {rotation}");
            }
        }
    }

    // Three categories and two series with the gaps of 150: the depth is 2/3 of the width for rows, and (1 + 1.5) / (2 + 1.5) / 3 of it side by side.
    [TestMethod]
    [DataRow(BarGrouping.Standard, 100, 2.0 / 3, 2.0 / 3)]
    [DataRow(BarGrouping.Clustered, 50, 0.5, 2.5 / 3.5 / 3)]
    [DataRow(BarGrouping.Stacked, 200, 2.0, 1.0 / 3)]
    public void GetBox_Percentages_GiveTheSizes(BarGrouping grouping, int height, double expectedHeight, double expectedDepth)
    {
        using var deck = new ChartTestDeck();

        SceneBox box = deck.LayOut(AddChart(deck, 15, 20, false, grouping, height)).Space!.Box;

        Assert.AreEqual(1, box.Width);
        Assert.AreEqual(expectedHeight, box.Height, 1e-9);
        Assert.AreEqual(expectedDepth, box.Depth, 1e-9);
    }

    // The values stand at the outer edge, the categories below the front, and the names of the series beside the right side.
    [TestMethod]
    public void Place_Axes_AreOnTheOuterEdges()
    {
        using var deck = new ChartTestDeck();
        ChartFrameLayout layout = deck.LayOut(AddChart(deck, 15, 20, false));
        ChartSpace space = layout.Space!;

        ChartRect top = Find("10").Bounds;
        Assert.AreEqual(At(0, space.Box.Height, 0).Y, top.CenterY, 0.01);
        Assert.IsLessThan(At(0, space.Box.Height, 0).X, top.Right);
        ChartRect middle = Find("C2").Bounds;
        Assert.AreEqual(At(0.5, 0, 0).X, middle.CenterX, 0.01);
        Assert.IsGreaterThan(At(0.5, 0, 0).Y, middle.Y);
        ChartRect first = Find("S0").Bounds;
        Assert.AreEqual(At(1, 0, space.Box.Depth / 4).Y, first.CenterY, 0.01);
        Assert.IsGreaterThan(At(1, 0, space.Box.Depth / 4).X, first.X);

        ChartPlacedText Find(string text)
        {
            return layout.AxisLabels.Single(label => label.Text.Input.Text == text);
        }

        ChartPlace At(double x, double y, double z)
        {
            return space.Projection.Project(new ScenePoint(x, y, z));
        }
    }

    // Measured in PowerPoint with a chart of 500 points: the free side has 11 points, and labels of the values at the right get no room.
    [TestMethod]
    [DataRow(60, false)]
    [DataRow(110, true)]
    [DataRow(160, false)]
    [DataRow(200, true)]
    [DataRow(250, false)]
    [DataRow(340, false)]
    public void Place_AutomaticLayout_KeepsRoomAtOneSide(int rotation, bool isLeftFree)
    {
        using var deck = new ChartTestDeck();

        ChartRect plot = deck.LayOut(AddChart(deck, 15, rotation, false)).PlotInner;

        (double free, double taken) = isLeftFree ? (plot.X, 500 - plot.Right) : (500 - plot.Right, plot.X);
        Assert.AreEqual(11.05, free, 0.2);
        Assert.IsGreaterThan(15, taken);
    }

    [TestMethod]
    public void Place_FromBelow_HasOnlyTheValues()
    {
        using var deck = new ChartTestDeck();

        ChartFrameLayout layout = deck.LayOut(AddChart(deck, -20, 20, false));

        Assert.IsTrue(layout.AxisLabels.All(static label => char.IsAsciiDigit(label.Text.Input.Text[0])));
        Assert.IsFalse(layout.AxisLabels.IsEmpty);
    }
}
