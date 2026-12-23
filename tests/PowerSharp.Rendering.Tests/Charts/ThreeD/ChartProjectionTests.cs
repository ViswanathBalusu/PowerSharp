// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>T17.14.01 and RR-CHR-150. The expected places are computed with the formulas of spec 17 section 6.10 by hand.</summary>
[TestClass]
public sealed class ChartProjectionTests
{
    private static readonly ChartRect s_area = new(50, 30, 400, 240);

    private static ScenePoint[] Corners(double width, double height, double depth)
    {
        return new SceneCell(0, width, 0, height, 0, depth).GetCorners();
    }

    private static void AssertPlace(ChartPlace actual, double x, double y, double tolerance = 1e-9)
    {
        Assert.AreEqual(x, actual.X, tolerance);
        Assert.AreEqual(y, actual.Y, tolerance);
    }

    // At 30 and 30 degrees the depth goes half of its length to the right and upwards: 2.5 by 1.5 units, of which the height of 236 points has 157.33 each.
    [TestMethod]
    public void Project_RightAngles_ShiftsTheDepth()
    {
        var projection = ChartProjection.Fit(ChartView.Create(30, 30, 30, true), Corners(2, 1, 1), s_area);

        AssertPlace(projection.Project(new ScenePoint(0, 0, 0)), 250 - 196.667, 150 + 118, 0.01);
        AssertPlace(projection.Project(new ScenePoint(2, 0, 0)), 250 - 196.667 + 314.667, 150 + 118, 0.01);
        AssertPlace(projection.Project(new ScenePoint(2, 1, 1)), 250 + 196.667, 150 - 118, 0.01);
        Assert.AreEqual(Math.Min(394 / 2.5, 236 / 1.5), projection.Scale, 1e-9);
    }

    [TestMethod]
    public void Project_FromTheFrontWithoutPerspective_IsFlat()
    {
        var projection = ChartProjection.Fit(ChartView.Create(0, 0, 0, false), Corners(1, 1, 5), s_area);

        double half = 120 * 35.0 / 36;
        AssertPlace(projection.Project(new ScenePoint(0, 0, 0)), 250 - half, 150 + half);
        AssertPlace(projection.Project(new ScenePoint(1, 1, 5)), 250 + half, 150 - half);
    }

    // The front fills the field of view, and the back is smaller by the ratio of the distances.
    [TestMethod]
    public void Project_FromTheFrontWithPerspective_ShrinksTheBack()
    {
        var projection = ChartProjection.Fit(ChartView.Create(0, 0, 60, false), Corners(1, 1, 0.5), s_area);

        double half = 120 * 35.0 / 36;
        double distance = 0.5 / (Math.Tan(15 * Math.PI / 180) * 35 / 36);
        AssertPlace(projection.Project(new ScenePoint(1, 1, 0)), 250 + half, 150 - half);
        AssertPlace(projection.Project(new ScenePoint(1, 1, 0.5)), 250 + (half * distance / (distance + 0.5)), 150 - (half * distance / (distance + 0.5)));
    }

    [TestMethod]
    public void Project_FromAbove_ShowsTheDepthUpwards()
    {
        var projection = ChartProjection.Fit(ChartView.Above, Corners(2, 7, 1), s_area);

        double unit = 400 * 35.0 / 36 / 2;
        AssertPlace(projection.Project(new ScenePoint(0, 3, 0)), 250 - unit, 150 + (unit / 2));
        AssertPlace(projection.Project(new ScenePoint(2, 0, 1)), 250 + unit, 150 - (unit / 2));
    }

    // Every rotation of the grid fills the area: the farthest points are at the margin of one direction, and none is beyond it.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fit_TwelveViews_FillTheArea(bool isRightAngle)
    {
        foreach (int elevation in new[] { 0, 15, 45, 90 })
        {
            foreach (int rotation in new[] { 0, 20, 110, 200, 290 })
            {
                ScenePoint[] corners = Corners(1, 0.7, 0.4);
                var projection = ChartProjection.Fit(ChartView.Create(elevation, rotation, 30, isRightAngle), corners, s_area);
                ChartPlace[] places = [.. corners.Select(projection.Project)];

                double x = places.Max(static place => Math.Abs(place.X - 250)) / 200;
                double y = places.Max(static place => Math.Abs(place.Y - 150)) / 120;
                Assert.IsLessThanOrEqualTo(1, Math.Max(x, y), $"{elevation} {rotation}");
                Assert.IsGreaterThan(0.95, Math.Max(x, y), $"{elevation} {rotation}");
            }
        }
    }

    [TestMethod]
    [DataRow(120.0, 400.0, 300.0, 90.0, 360.0)]
    [DataRow(-120.0, -5.0, -1.0, -90.0, 0.0)]
    public void Create_OutOfRange_IsClamped(double x, double y, double perspective, double expectedX, double expectedY)
    {
        var view = ChartView.Create(x, y, perspective, false);

        Assert.IsTrue(view.IsClamped);
        Assert.AreEqual(expectedX, view.RotationX);
        Assert.AreEqual(expectedY, view.RotationY);
        Assert.IsFalse(ChartView.Create(15, 20, 30, false).IsClamped);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(240)]
    public void Draw_EndsOfTheRange_ReportNothing(int perspective)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: true));
        _ = FamilyTestChart.AddSeries(group, 200, null, 3, 5);
        deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.View3D.Perspective = perspective;

        _ = deck.Build();

        deck.Sink.AssertNone();
    }
}
