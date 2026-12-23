// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class PieGeometryTests
{
    [TestMethod]
    [DataRow(0, "0:90|90:90|180:180")]
    [DataRow(90, "90:90|180:90|270:180")]
    [DataRow(270, "270:90|360:90|450:180")]
    public void Layout_FirstSliceAngle_CountsFromTheTop(int angle, string expected)
    {
        PlottedSlices pie = LayOut(group => group.FirstSliceAngle = angle, 1, 1, 2);

        AssertAngles(expected, pie);
        Assert.IsTrue(pie.Slices.All(static slice => (slice.CenterX, slice.CenterY, slice.Radius, slice.Hole) == (250, 150, 120, 0)));
    }

    // A value counts without its sign, a zero is a line, and a blank is nothing.
    [TestMethod]
    [DataRow("0:180|180:0|180:180", -2.0, 0.0, null, 2.0)]
    [DataRow("0:360", 5.0)]
    [DataRow("0:0|0:0", 0.0, 0.0)]
    [DataRow("", null)]
    public void Layout_NegativeAndZeroValues_AreSizes(string expected, params object?[]? values)
    {
        AssertAngles(expected, LayOut(static _ => { }, [.. (values ?? [null]).Select(static value => (double?)value)]));
    }

    // All slices move by 40 % of a radius that is so much smaller, and end where the pie would.
    [TestMethod]
    public void Layout_ExplodedSeries_MakesThePieSmaller()
    {
        PlottedSlices pie = LayOut(static group => group.Series[0].Explosion = 40, 1, 1);

        Assert.AreEqual(120 / 1.4, pie.Slices[0].Radius, 0.001);
        Assert.AreEqual(250 + (0.4 * 120 / 1.4), pie.Slices[0].CenterX, 0.001);
        Assert.AreEqual(370, pie.Slices[0].CenterX + pie.Slices[0].Radius, 0.001);
        Assert.AreEqual(250 - (0.4 * 120 / 1.4), pie.Slices[1].CenterX, 0.001);
    }

    // A point moves without making the pie smaller, but stays in the chart: here 25 % of 120 points are left above the pie.
    [TestMethod]
    [DataRow(0, 298.0, 150.0)]
    [DataRow(270, 250.0, 120.0)]
    public void Layout_ExplodedPoint_KeepsTheRadius(int angle, double x, double y)
    {
        PlottedSlices pie = LayOut(
            group =>
            {
                group.FirstSliceAngle = angle;
                group.Series[0].GetOrCreatePointFormat(0).Explosion = 40;
            },
            1,
            1);

        Assert.AreEqual((250.0, 150.0, 120.0), (pie.Slices[1].CenterX, pie.Slices[1].CenterY, pie.Slices[1].Radius));
        Assert.AreEqual(120, pie.Slices[0].Radius);
        Assert.AreEqual(x, pie.Slices[0].CenterX, 0.001);
        Assert.AreEqual(y, pie.Slices[0].CenterY, 0.001);
    }

    [TestMethod]
    public void Layout_PointInAnExplodedSeries_CanStay()
    {
        PlottedSlices pie = LayOut(
            static group =>
            {
                group.Series[0].Explosion = 100;
                group.Series[0].GetOrCreatePointFormat(1).Explosion = 0;
            },
            1,
            1);

        Assert.AreEqual((310.0, 250.0, 60.0), (Math.Round(pie.Slices[0].CenterX, 3), pie.Slices[1].CenterX, pie.Slices[1].Radius));
    }

    [TestMethod]
    public void Draw_Slices_AreOutlinedOneByOne()
    {
        using var deck = new ChartTestDeck();
        PieChartGroup group = FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false));
        _ = FamilyTestChart.AddSeries(group, 1, 2, 1, 3);
        _ = FamilyTestChart.AddSeries(group, 3, 3, 1, 3);

        string[] items = FamilyTestChart.List(deck.Build());

        // Only the first series is seen.
        Assert.HasCount(4, items);
        Assert.AreEqual("fill 010000 M250,150 L250,30 C316.27,30 370,83.73 370,150 Z", items[0]);
        Assert.AreEqual(items[0].Replace("fill 010000", "line 1 020000", StringComparison.Ordinal), items[1]);
        StringAssert.StartsWith(items[2], "fill 010000 M250,150 L370,150 C");
    }

    [TestMethod]
    [DataRow(double.MaxValue, 1.0)]
    [DataRow(1e-320, 1e-320)]
    public void Divide_ExtremeValues_AreFinite(double first, double second)
    {
        List<(int, double)> weights = PieGeometry.GetWeights(new[] { first, second, double.PositiveInfinity });
        List<PieSlice> slices = PieGeometry.Divide(weights, PieGeometry.GetTotal(weights), new PieSlice(0, 0, 0, 0, 10, 0, Math.Tau));

        Assert.HasCount(3, slices);
        Assert.IsTrue(slices.All(static slice => double.IsFinite(slice.Start) && slice.Sweep is >= 0 and <= Math.Tau));
    }

    private static PlottedSlices LayOut(Action<PieChartGroup> change, params double?[] values)
    {
        using var deck = new ChartTestDeck();
        PieChartGroup group = FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false));
        _ = FamilyTestChart.AddSeries(group, 1, null, values);
        change(group);
        return (PlottedSlices)FamilyTestChart.LayOut(deck, deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart)!;
    }

    private static void AssertAngles(string expected, PlottedSlices pie)
    {
        ChartTestDeck.AssertItems(expected, pie.Slices.Select(static slice => FormattableString.Invariant($"{Math.Round((slice.Start * 180 / Math.PI) + 90, 3) + 0.0}:{Math.Round(slice.Sweep * 180 / Math.PI, 3)}")));
    }
}
