// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class BarDecorationsTests
{
    [TestMethod]
    public void Draw_SeriesLines_JoinTheEndsOfBars()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        (group.Grouping, group.GapWidth, group.Overlap) = (BarGrouping.Stacked, 100, 100);
        _ = group.ShowSeriesLines();
        _ = FamilyTestChart.AddSeries(group, 1, null, 2, 3);
        _ = FamilyTestChart.AddSeries(group, 2, null, 1, 4);

        FamilyTestChart.AssertDrawn(
            deck,
            "fill 010000 R 100 222 100 48 R 300 198 100 72",
            "line 0.5 1c2230 M200,222 L300,198",
            "fill 020000 R 100 198 100 24 R 300 102 100 96",
            "line 0.5 1c2230 M200,198 L300,102");
    }

    // The line goes over categories without a value.
    [TestMethod]
    public void Draw_SeriesLinesWithABlank_GoOverIt()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        (group.Grouping, group.GapWidth, group.Overlap) = (BarGrouping.PercentStacked, 0, 100);
        group.ShowSeriesLines().Format.Line = FamilyTestChart.Line(7, 2);
        _ = FamilyTestChart.AddSeries(group, 1, null, 1, null, null, 1);

        string[] items = FamilyTestChart.List(deck.Build());

        Assert.HasCount(2, items);
        StringAssert.StartsWith(items[1], "line 2 070000 M150,");
        StringAssert.Contains(items[1], " L350,");
    }

    [TestMethod]
    [DataRow(null, null, "ffffff", "line 0.75 1c2230")]
    [DataRow(null, 7, "070000", null)]
    [DataRow(3, null, "ffffff", "line 1 030000")]
    [DataRow(3, 7, "070000", "line 1 030000")]
    public void Draw_BarsBelowTheAxis_HaveTheInvertedFill(int? line, int? inverted, string fill, string? outline)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), -10, 10);
        group.GapWidth = 0;
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, (byte?)line, 5, -5);
        series.InvertIfNegative = true;
        series.InvertedFillColor = inverted is { } red ? ColorSpec.FromSrgb((byte)red, 0, 0) : null;

        string[] expected =
        [
            "fill 010000 R 50 90 200 60",
            .. line is null ? Array.Empty<string>() : ["line 1 030000 R 50 90 200 60"],
            $"fill {fill} R 250 150 200 60",
            .. outline is null ? Array.Empty<string>() : [outline + " R 250 150 200 60"],
        ];
        FamilyTestChart.AssertDrawn(deck, expected);
    }

    // Not the sign decides, but the side of the axis. A point can have its own word; one that says nothing is inverted.
    [TestMethod]
    public void Draw_Points_FollowTheirOwnSetting()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        group.GapWidth = 0;
        deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.PlotArea.Axes[0].CrossesAt = 5;
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, 2, 4, 3, 2, 6);
        series.InvertIfNegative = true;
        series.GetOrCreatePointFormat(1).InvertIfNegative = false;
        series.GetOrCreatePointFormat(2).Format.Fill = ChartTestDeck.Solid(5);

        string[] fills = [.. FamilyTestChart.List(deck.Build()).Where(static item => item.StartsWith("fill", StringComparison.Ordinal))];

        ChartTestDeck.AssertItems("fill ffffff R 50 150 100 24|fill 010000 R 150 150 100 48|fill ffffff R 250 150 100 72|fill 010000 R 350 126 100 24", fills);
    }

    [TestMethod]
    public void Draw_Gradient_IsNotInverted()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), -10, 10);
        ChartSeries series = FamilyTestChart.AddSeries(group, null, null, 5, -5);
        series.Format.Fill = Fill.LinearGradient(Primitives.Angle.FromDegrees(90), new GradientStop(Primitives.Ratio.Zero, ColorSpec.FromSrgb(1, 1, 1)), new GradientStop(Primitives.Ratio.One, ColorSpec.FromSrgb(200, 1, 1)));
        series.InvertIfNegative = true;

        // Every bar has the whole gradient.
        string[] items = FamilyTestChart.List(deck.Build());
        Assert.HasCount(2, items);
        Assert.IsTrue(items.All(static item => item.StartsWith("fill other R", StringComparison.Ordinal)));
    }
}
