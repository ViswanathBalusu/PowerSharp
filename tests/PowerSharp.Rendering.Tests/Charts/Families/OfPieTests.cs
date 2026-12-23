// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class OfPieTests
{
    // Every row was read from a chart that PowerPoint 16 drew. A 1 is a point of the second plot.
    [TestMethod]
    [DataRow(OfPieSplitType.Auto, null, "000011")]
    [DataRow(OfPieSplitType.Position, null, "000111")]
    [DataRow(OfPieSplitType.Position, 0.0, "000000")]
    [DataRow(OfPieSplitType.Position, 1.0, "000001")]
    [DataRow(OfPieSplitType.Position, 4.0, "001111")]
    [DataRow(OfPieSplitType.Position, 9.0, "111111")]
    [DataRow(OfPieSplitType.Value, null, "000000")]
    [DataRow(OfPieSplitType.Value, 3.0, "000011")]
    [DataRow(OfPieSplitType.Value, 100.0, "111111")]
    [DataRow(OfPieSplitType.Percent, null, "000011")]
    [DataRow(OfPieSplitType.Percent, 11.2, "000111")]
    [DataRow(OfPieSplitType.Percent, 30.0, "111111")]
    [DataRow(OfPieSplitType.Custom, null, "111000")]
    public void Split_EveryType_IsThatOfPowerPoint(OfPieSplitType type, double? position, string expected)
    {
        Assert.AreEqual(expected, Split([8, 7, 6, 3, 2, 1], type, position));
    }

    // The last third, rounded up; without a list, a custom split has the first third and one point more.
    [TestMethod]
    [DataRow(1, "1", "1")]
    [DataRow(2, "01", "10")]
    [DataRow(3, "001", "110")]
    [DataRow(4, "0011", "1100")]
    [DataRow(7, "0000111", "1110000")]
    [DataRow(9, "000000111", "111100000")]
    public void Split_AutoAndCustom_DependOnTheCount(int count, string auto, string custom)
    {
        double[] values = [.. Enumerable.Repeat(1.0, count)];

        Assert.AreEqual(auto, Split(values, OfPieSplitType.Auto, null));
        Assert.AreEqual(custom, Split(values, OfPieSplitType.Custom, null));
    }

    [TestMethod]
    public void Split_DamagedValues_AreLimited()
    {
        Assert.AreEqual("1010", Split([1, 2, 3, 4], OfPieSplitType.Custom, null, 0, 2, 99, -1));
        Assert.AreEqual("0000", Split([1, 2, 3, 4], OfPieSplitType.Position, -5));
        Assert.AreEqual("1111", Split([1, 2, 3, 4], OfPieSplitType.Position, 1e300));
        Assert.AreEqual("0100", Split([1, double.NaN, double.NaN, 4], OfPieSplitType.Custom, null, 1));
        Assert.AreEqual(string.Empty, Split([], OfPieSplitType.Auto, null));
    }

    // The first pie, the second plot, and the lines between them, as PowerPoint 16 drew them for 8, 7, 6, 3, 2 and 1; its PDF files are exact to 0.12 points.
    [TestMethod]
    [DataRow(false, 75, 100, 138.89, 88.89, 383.33, 66.67, "222.42,119.6 367.97,85.13 222.42,180.4 367.97,214.87")]
    [DataRow(false, 150, 100, 116.67, 66.67, 350.0, 100.0, "179.31,127.2 303.22,61.62 179.31,172.8 303.22,238.38")]
    [DataRow(true, 75, 100, 175.0, 120.0, 355.0, 90.0, "287.76,108.96 355,60 287.76,191.04 355,240")]
    [DataRow(true, 150, 100, 175.0, 60.0, 265.0, 120.0, "231.38,129.48 265,30 231.38,170.52 265,270")]
    public void Layout_SizesAndLines_AreThoseOfPowerPoint(bool isBar, int size, int gap, double center1, double radius1, double place2, double size2, string lines)
    {
        OfPieGeometry pie = LayOut(isBar, group => (group.SecondPieSize, group.GapWidth) = (size, gap));

        Assert.AreEqual(center1, pie.First[0].CenterX, 0.12);
        Assert.AreEqual(radius1, pie.First[0].Radius, 0.12);
        if (isBar)
        {
            Assert.AreEqual(place2, pie.Bars[0].Bounds.X, 0.12);
            Assert.AreEqual(size2, pie.Bars[0].Bounds.Width, 0.12);
        }
        else
        {
            Assert.AreEqual(place2, pie.Second[0].CenterX, 0.12);
            Assert.AreEqual(size2, pie.Second[0].Radius, 0.12);
        }

        double[] expected = [.. lines.Split(' ', ',').Select(static text => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture))];
        double[] actual = [.. pie.Lines!.Points.ToArray().SelectMany(static point => new double[] { point.X, point.Y })];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], 0.12, $"number {i}");
        }
    }

    // The slice of the second plot has its middle at the right and comes last, and both pies start at its end.
    [TestMethod]
    public void Layout_OtherSlice_PointsToTheSecondPlot()
    {
        OfPieGeometry pie = LayOut(false, static _ => { });

        PieSlice other = pie.First[^1];
        Assert.AreEqual(6, other.Point);
        Assert.AreEqual(0, other.Middle, 1e-9);
        Assert.AreEqual(40, other.Sweep * 180 / Math.PI, 0.001);
        Assert.AreEqual(other.End, pie.First[0].Start, 1e-9);
        Assert.AreEqual(other.End, pie.Second[0].Start, 1e-9);
        ChartTestDeck.AssertItems("4|5", pie.Second.Select(static slice => slice.Point));
    }

    [TestMethod]
    public void Layout_EmptySecondPlot_IsAPieAlone()
    {
        OfPieGeometry pie = LayOut(true, static group => (group.SplitType, group.SplitPosition) = (OfPieSplitType.Position, 0));

        Assert.HasCount(6, pie.First);
        Assert.IsNull(pie.Lines);
        Assert.IsEmpty(pie.Bars);
        Assert.AreEqual(0, pie.First[0].Start, 1e-9);
    }

    // The bar is not exploded; the pies are, each by a part of its own radius.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Layout_Explosion_MakesPiesSmaller(bool isBar)
    {
        OfPieGeometry still = LayOut(isBar, static _ => { });
        OfPieGeometry pie = LayOut(isBar, static group => group.Series[0].Explosion = 25);

        Assert.AreEqual(still.First[^1].Radius / 1.25, pie.First[^1].Radius, 0.001);
        Assert.AreEqual(still.First[^1].CenterX + (pie.First[^1].Radius / 4), pie.First[^1].CenterX, 0.001);
        if (isBar)
        {
            CollectionAssert.AreEqual(still.Bars, pie.Bars);
        }
        else
        {
            Assert.AreEqual(still.Second[0].Radius / 1.25, pie.Second[0].Radius, 0.001);
        }
    }

    // First the lines, then the slices of the pie, and the second plot at the end.
    [TestMethod]
    public void Draw_BarOfPie_IsInOrder()
    {
        using var deck = new ChartTestDeck();
        OfPieChartGroup group = Add(deck, isBar: true);
        group.Series[0].Format.Fill = ChartTestDeck.Solid(5);

        string[] items = FamilyTestChart.List(deck.Build());

        Assert.HasCount(1 + 5 + 2, items);
        StringAssert.StartsWith(items[0], "line 0.5 1c2230 M");
        Assert.AreEqual("fill 050000 R 355 60 90 120", items[6]);
        Assert.AreEqual("fill 050000 R 355 180 90 60", items[7]);
    }

    private static OfPieChartGroup Add(ChartTestDeck deck, bool isBar)
    {
        OfPieChartGroup group = FamilyTestChart.AddRound(deck, new OfPieChartGroup());
        (group.OfPieType, group.GapWidth) = (isBar ? OfPieType.Bar : OfPieType.Pie, 100);
        _ = group.ShowSeriesLines();
        _ = FamilyTestChart.AddSeries(group, null, null, 8, 7, 6, 3, 2, 1);
        return group;
    }

    private static OfPieGeometry LayOut(bool isBar, Action<OfPieChartGroup> change)
    {
        using var deck = new ChartTestDeck();
        change(Add(deck, isBar));
        return (OfPieGeometry)FamilyTestChart.LayOut(deck, deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart)!;
    }

    private static string Split(double[] values, OfPieSplitType type, double? position, params int[] points)
    {
        return string.Concat(OfPieGeometry.Split(values, new OfPieGroupOptions(false, type, position, [.. points], 75, 100, null)).Select(static isSecond => isSecond ? '1' : '0'));
    }
}
