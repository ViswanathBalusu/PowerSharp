// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-133")]
[Requirement("RR-CHR-233")]
public sealed class BoxWhiskerRendererTests
{
    // In each category the quartiles are 4 and 6, the whiskers end there, 4.5, 5 and 5.5 are between them, and 0 and 10 are outliers. The mean is 5.
    private static readonly double?[] s_values = [4, 4.5, 5, 5.5, 6, 10, 0, 4, 4.5, 5, 5.5, 6, 10, 0];

    public static IEnumerable<object[]> Flags => Enumerable.Range(0, 16).Select(static i => new object[] { (i & 1) != 0, (i & 2) != 0, (i & 4) != 0, (i & 8) != 0 });

    private static ImmutableArray<PlottedBoxes> LayOut(ChartTestDeck deck, Action<BoxWhiskerSettings> set)
    {
        Chart chart = ExtendedTestChart.Add(deck, ChartType.BoxAndWhisker, [new NewChartSeries("One", s_values), new NewChartSeries("Two", s_values)], ExtendedTestChart.Level("a,a,a,a,a,a,a,b,b,b,b,b,b,b"));
        chart.PlotArea.Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue).Scaling = new AxisScaling(Minimum: 0, Maximum: 10);
        chart.PlotArea.Axes.Single(static axis => axis.Role == AxisRole.PrimaryCategory).CategoryGapWidth = 100;
        foreach (ChartSeries series in chart.Series)
        {
            set((BoxWhiskerSettings)series.Extended!);
        }

        return ExtendedTestChart.LayOut<ImmutableArray<PlottedBoxes>>(deck, chart);
    }

    private static int Count(Graphics.Paths.Path path, PathVerb verb)
    {
        return path.Verbs.ToArray().Count(item => item == verb);
    }

    [TestMethod]
    [DynamicData(nameof(Flags))]
    public void Layout_EachFlag_ShowsItsMarks(bool meanLine, bool means, bool inner, bool outliers)
    {
        using var deck = new ChartTestDeck();

        ImmutableArray<PlottedBoxes> series = LayOut(deck, settings => (settings.ShowMeanLine, settings.ShowMeanMarkers, settings.ShowInnerPoints, settings.ShowOutliers) = (meanLine, means, inner, outliers));

        Assert.HasCount(2, series);
        foreach (PlottedBoxes item in series)
        {
            Assert.HasCount(2, item.Boxes);

            // A median, two whiskers and two ends in each category; a symbol of a mean has two lines.
            Assert.AreEqual(10, Count(item.Lines, PathVerb.MoveTo));
            Assert.AreEqual(means ? 4 : 0, Count(item.Crosses, PathVerb.MoveTo));
            Assert.AreEqual(2 * ((inner ? 3 : 0) + (outliers ? 2 : 0)), Count(item.Dots, PathVerb.MoveTo));
            Assert.AreEqual(meanLine ? (1, 1) : (0, 0), (Count(item.MeanLine, PathVerb.MoveTo), Count(item.MeanLine, PathVerb.LineTo)));
        }
    }

    // The slots are 200 points wide and the boxes of one share 100 of them, with a tenth of a box between them: 100 / 2.15 and 1.1 times that. A value is 24 points high.
    [TestMethod]
    public void Layout_TwoSeries_StandBesideEachOther()
    {
        using var deck = new ChartTestDeck();

        ImmutableArray<PlottedBoxes> series = LayOut(deck, static _ => { });

        double width = 100 / 2.15;
        AssertBox(series[0].Boxes[0].Path, 100, width);
        AssertBox(series[1].Boxes[0].Path, 100 + (1.1 * width), width);
        AssertBox(series[0].Boxes[1].Path, 300, width);
        AssertBox(series[1].Boxes[1].Path, 300 + (1.1 * width), width);
    }

    private static void AssertBox(Graphics.Paths.Path path, double x, double width)
    {
        System.Numerics.Vector2[] points = path.Points.ToArray();
        Assert.AreEqual(x, points.Min(static point => point.X), 0.01);
        Assert.AreEqual(x + width, points.Max(static point => point.X), 0.01);
        Assert.AreEqual(270 - (6 * 24), points.Min(static point => point.Y), 0.01);
        Assert.AreEqual(270 - (4 * 24), points.Max(static point => point.Y), 0.01);
    }
}
