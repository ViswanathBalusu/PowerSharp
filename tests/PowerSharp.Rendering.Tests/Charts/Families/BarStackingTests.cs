// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class BarStackingTests
{
    private const double Blank = double.NaN;

    // Four categories: mixed signs, mostly negative, a blank, and zeros.
    private static readonly double[][] s_values = [[1, -2, Blank, 0], [3, 4, 5, -1], [-2, -3, 1, 0]];

    [TestMethod]
    [DataRow(0, "0:1|0:-2|NaN:NaN|0:0", "1:4|0:4|0:5|0:-1", "0:-2|-2:-5|5:6|0:0")]
    [DataRow(1, "0:0.1667|0:-0.2222|NaN:NaN|0:0", "0.1667:0.6667|0:0.4444|0:0.8333|0:-1", "0:-0.3333|-0.2222:-0.5556|0.8333:1|0:0")]
    public void Stack_BySign_KeepsPositiveAndNegativeApart(int percent, string first, string second, string third)
    {
        AssertEnds(BarStacking.Stack(Values, percent == 1 ? AxisStacking.Percent : AxisStacking.Stacked, 0), first, second, third);
    }

    [TestMethod]
    public void Stack_NotStacked_StartsAtTheAxis()
    {
        AssertEnds(BarStacking.Stack(Values, AxisStacking.None, 7), "7:1|7:-2|NaN:NaN|7:0", "7:3|7:4|7:5|7:-1", "7:-2|7:-3|7:1|7:0");
    }

    // Lines and areas add up everything, and a blank is a zero.
    [TestMethod]
    public void Stack_NotBySign_AddsEverything()
    {
        AssertEnds(BarStacking.Stack(Values, AxisStacking.Stacked, 0, bySign: false, blanksAreZero: true), "0:1|0:-2|0:0|0:0", "1:4|-2:2|0:5|0:-1", "4:2|2:-1|5:6|-1:-1");
    }

    [TestMethod]
    public void Stack_ShortSeriesAndZeros_AreFinite()
    {
        (double Start, double End)[][] ends = BarStacking.Stack([new double[] { 0 }, new double[] { 0, double.MaxValue }, new double[] { 0, double.MaxValue }], AxisStacking.Percent, 0, blanksAreZero: true);

        Assert.HasCount(2, ends[0]);
        Assert.IsTrue(ends.SelectMany(static series => series).All(static end => double.IsFinite(end.Start) && double.IsFinite(end.End)));
        Assert.AreEqual((0.0, 0.0), ends[2][0]);
        Assert.IsEmpty(BarStacking.Stack([], AxisStacking.Stacked, 0));
    }

    [TestMethod]
    public void Draw_Stacked_UsesTheOverlapOfTheFile()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), -10, 10);
        (group.Grouping, group.GapWidth) = (BarGrouping.Stacked, 0);
        _ = FamilyTestChart.AddSeries(group, 1, null, 5, -5);
        _ = FamilyTestChart.AddSeries(group, 2, null, 2, 3);

        // Without c:overlap, PowerPoint puts also stacked bars side by side.
        FamilyTestChart.AssertDrawn(deck, "fill 010000 R 50 90 100 60 R 250 150 100 60", "fill 020000 R 150 66 100 24 R 350 114 100 36");
    }

    private static ReadOnlyMemory<double>[] Values => [.. s_values.Select(static values => (ReadOnlyMemory<double>)values)];

    private static void AssertEnds((double Start, double End)[][] ends, params string[] expected)
    {
        string[] actual = [.. ends.Select(static series => string.Join('|', series.Select(static end => FormattableString.Invariant($"{Math.Round(end.Start, 4) + 0.0}:{Math.Round(end.End, 4) + 0.0}"))))];
        CollectionAssert.AreEqual(expected, actual);
    }
}
