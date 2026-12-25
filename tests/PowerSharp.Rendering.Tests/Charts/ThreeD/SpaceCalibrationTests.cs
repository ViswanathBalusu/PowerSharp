// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>What the comparison with PowerPoint 16.0 build 20625 showed for charts in space (S17.27, spec 17 sections 6.9.10 and 6.10).</summary>
[TestClass]
public sealed class SpaceCalibrationTests
{
    // Seen from above, the unit of the values depends on the number of categories, and not on the size of the chart.
    [TestMethod]
    [DataRow(4, 480, -21.0, 181.0, 50.0)]
    [DataRow(4, 480, -45.0, 45.0, 20.0)]
    [DataRow(4, 480, 0.1, 4.71, 1.0)]
    [DataRow(4, 240, 0.1, 4.71, 1.0)]
    [DataRow(4, 480, 0.1, 5.66, 2.0)]
    [DataRow(5, 480, -13.0, 172.0, 50.0)]
    [DataRow(6, 480, -21.0, 172.0, 50.0)]
    [DataRow(7, 480, -21.0, 181.0, 100.0)]
    public void Contour_UnitOfTheValues_FollowsTheCategories(int categories, double height, double low, double high, double expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddContour(deck, categories, height, high, low);

        Rendering.Charts.Axes.AxisScale scale = deck.LayOut(chart).Axes!.PrimaryValue!.Scale!;

        Assert.AreEqual(expected, scale.MajorUnit);
    }

    // The names are below the area, also when the values cross them at zero.
    [TestMethod]
    public void Contour_NegativeValues_KeepTheBandOfTheCategories()
    {
        using var positive = new ChartTestDeck();
        using var negative = new ChartTestDeck();

        double expected = positive.LayOut(AddContour(positive, 4, 480, 181, 5)).PlotInner.Bottom;
        double actual = negative.LayOut(AddContour(negative, 4, 480, 181)).PlotInner.Bottom;

        Assert.AreEqual(expected, actual, 0.02);
    }

    // A ribbon is 0.003 of the length of the axis thick, across its direction. Seen from the front there is only its front.
    [TestMethod]
    [DataRow(5.0, 5.5)]
    [DataRow(2.0, 8.0)]
    public void Ribbon_FromTheFront_HasItsThickness(double first, double last)
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: true));
        _ = FamilyTestChart.AddSeries(group, 200, null, first, last);
        View3D view = group.Chart.View3D;
        (view.RotationX, view.RotationY, view.RightAngleAxes) = (0, 0, true);

        string[] items = FamilyTestChart.List(deck.Build());

        // The corners are the lower and the upper start, after the lower and the upper end.
        string face = items.Last(static item => item.StartsWith("fill ", StringComparison.Ordinal));
        double[][] points = [.. face.Split(' ')[2..^1].Select(static part => part.TrimStart('M', 'L').Split(',').Select(static number => double.Parse(number, CultureInfo.InvariantCulture)).ToArray())];
        Assert.HasCount(4, points);
        (double x, double y) = (points[1][0] - points[0][0], points[1][1] - points[0][1]);
        double across = Math.Abs(((points[3][0] - points[0][0]) * y) - ((points[3][1] - points[0][1]) * x)) / Math.Sqrt((x * x) + (y * y));

        // Two categories have their middles half of the axis apart.
        Assert.AreEqual(0.003 * 2 * Math.Abs(x), across, 0.03);
    }

    // Without formats of their own all bands have that of the first series.
    [TestMethod]
    public void Bands_OfAFormattedSeries_HaveItsFill()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddContour(deck, 4, 300, 181);
        chart.Series[0].Format.Fill = ChartTestDeck.Solid(77);
        var own = (SurfaceChartGroup)chart.PlotArea.Groups[0];
        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);
        input = ChartRenderInputBuilder.Build(chart, bands: ChartRenderer.GetBands(input, deck.LayOut(chart, input)));

        Assert.IsGreaterThan(2, input.Groups[0].BandStyles.Length);
        Assert.IsEmpty(own.BandFormats);
        Assert.IsTrue(input.Groups[0].BandStyles.All(static style => Equals(style.Fill, ChartTestDeck.Solid(77))));
    }

    private static Chart AddContour(ChartTestDeck deck, int categories, double height, double high, double low = -21)
    {
        Chart chart = deck.AddChart(840, height);
        SurfaceChartGroup group = ChartTestDeck.AddGroup(chart, new SurfaceChartGroup(is3D: false), 1, 2, 3);
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left).CrossBetween = CrossBetween.MidpointOfCategory;
        _ = ChartTestDeck.AddAxis(chart, 3, AxisKind.Series, 1, AxisPosition.Bottom);
        for (int i = 0; i < 3; i++)
        {
            _ = ChartTestDeck.AddSeries(group, i, "S" + i.ToString(CultureInfo.InvariantCulture), [.. Enumerable.Range(0, categories).Select(k => (double?)(k == 1 ? low : k == 2 ? high : high / 2))]);
        }

        (chart.View3D.RotationX, chart.View3D.RotationY, chart.View3D.RightAngleAxes, chart.View3D.Perspective) = (90, 0, false, 0);
        return chart;
    }
}
