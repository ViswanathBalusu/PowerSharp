// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Rendering.Tests.Charts.Labels;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>T17.22.01: what the layout has. The plot area of the charts of <see cref="FamilyTestChart"/> is 50 to 450 and 30 to 270, with values from 0 to 10.</summary>
[TestClass]
public sealed class ChartLayoutPopulationTests
{
    public static IEnumerable<object[]> Families()
    {
        yield return [ChartGroupKind.Bar, PointGeometryKind.Bar];
        yield return [ChartGroupKind.Bar3D, PointGeometryKind.Bar];
        yield return [ChartGroupKind.Line, PointGeometryKind.Marker];
        yield return [ChartGroupKind.Line3D, PointGeometryKind.Marker];
        yield return [ChartGroupKind.Area, PointGeometryKind.AreaVertex];
        yield return [ChartGroupKind.Area3D, PointGeometryKind.AreaVertex];
        yield return [ChartGroupKind.Pie, PointGeometryKind.Slice];
        yield return [ChartGroupKind.Pie3D, PointGeometryKind.Slice];
        yield return [ChartGroupKind.Doughnut, PointGeometryKind.RingSegment];
        yield return [ChartGroupKind.OfPie, PointGeometryKind.Slice];
        yield return [ChartGroupKind.Radar, PointGeometryKind.Marker];
        yield return [ChartGroupKind.Scatter, PointGeometryKind.Marker];
        yield return [ChartGroupKind.Stock, PointGeometryKind.Marker];
        yield return [ChartGroupKind.Bubble, PointGeometryKind.Bubble];
        yield return [ChartGroupKind.Surface, PointGeometryKind.None];
        yield return [ChartGroupKind.Surface3D, PointGeometryKind.None];
    }

    private static ChartGroup Create(ChartGroupKind kind)
    {
        return kind switch
        {
            ChartGroupKind.Bar or ChartGroupKind.Bar3D => new BarChartGroup(kind == ChartGroupKind.Bar3D),
            ChartGroupKind.Line or ChartGroupKind.Line3D => new LineChartGroup(kind == ChartGroupKind.Line3D),
            ChartGroupKind.Area or ChartGroupKind.Area3D => new AreaChartGroup(kind == ChartGroupKind.Area3D),
            ChartGroupKind.Pie or ChartGroupKind.Pie3D => new PieChartGroup(kind == ChartGroupKind.Pie3D),
            ChartGroupKind.Surface or ChartGroupKind.Surface3D => new SurfaceChartGroup(kind == ChartGroupKind.Surface3D),
            ChartGroupKind.Doughnut => new DoughnutChartGroup(),
            ChartGroupKind.OfPie => new OfPieChartGroup(),
            ChartGroupKind.Radar => new RadarChartGroup(),
            ChartGroupKind.Scatter => new ScatterChartGroup(),
            ChartGroupKind.Stock => new StockChartGroup(),
            _ => new BubbleChartGroup(),
        };
    }

    private static void AssertInside(ChartBox outer, ChartBox inner, string what)
    {
        Assert.IsTrue(inner.X >= outer.X && inner.Y >= outer.Y && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom, $"{what}: {inner} is not in {outer}");
    }

    private static void AssertBox(double x, double y, double width, double height, ChartBox actual)
    {
        ChartTestDeck.AssertRect(new ChartRect(actual.X.ToPoints(), actual.Y.ToPoints(), actual.Width.ToPoints(), actual.Height.ToPoints()), x, y, width, height);
    }

    // 24 points for each unit, four rooms of 100 points, and columns of 100 / 2.5.
    [TestMethod]
    public void Points_OfColumns_HaveTheDrawnBoxes()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        _ = FamilyTestChart.AddSeries(group, 1, null, 2, 5, null, 12);

        ChartLayout layout = deck.GetLayout(group.Chart!);

        SeriesLayout series = layout.Series.Single();
        Assert.HasCount(4, series.Points);
        AssertBox(80, 222, 40, 48, series.Points[0].Bounds);
        AssertBox(180, 150, 40, 120, series.Points[1].Bounds);
        Assert.IsTrue(series.Points[2] is { NotPlotted: true, Clipped: false, Kind: PointGeometryKind.None });

        // The value 12 is cut at the end of the axis.
        AssertBox(380, 30, 40, 240, series.Points[3].Bounds);
        Assert.IsTrue(series.Points[3] is { NotPlotted: false, Clipped: true });
        Assert.IsTrue(layout.Axes.All(static axis => axis is { Deleted: true, LineBounds: null, TickLabels.Count: 0 }));
        Assert.AreEqual(10, layout.Axes[1].Scale.Maximum);
        Assert.IsFalse(layout.Axes[1].Scale.MaximumIsAuto);
    }

    [TestMethod]
    public void Areas_LieInEachOther_AndLabelsAtTheirPoints()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        _ = chart.SetTitle("Sales");
        _ = chart.ShowLegend(LegendPosition.Right);
        _ = chart.PlotArea.Axes[1].SetTitle("Units");
        foreach (ChartSeries series in chart.Series)
        {
            _ = LabelTestChart.ShowValues(series, DataLabelPosition.OutsideEnd);
        }

        ChartLayout layout = deck.GetLayout(chart);

        AssertInside(layout.ChartArea, layout.PlotAreaOuter, "outer plot area");
        AssertInside(layout.PlotAreaOuter, layout.PlotAreaInner, "inner plot area");
        AssertInside(layout.ChartArea, layout.Title!.Bounds, "title");
        AssertInside(layout.ChartArea, layout.Legend!.Bounds, "legend");
        Assert.AreEqual("Sales", layout.Title.Text);
        Assert.AreEqual(LegendFlow.Vertical, layout.Legend.Flow);
        Assert.AreEqual((1, 2), (layout.Legend.Columns, layout.Legend.Rows));
        ChartTestDeck.AssertItems("S1:0|S2:1", layout.Legend.Entries.OrderBy(static entry => entry.SeriesIndex).Select(static entry => $"{entry.Text.Text}:{entry.SeriesIndex}"));
        foreach (LegendEntryLayout entry in layout.Legend.Entries)
        {
            AssertInside(layout.Legend.Bounds, entry.KeyBounds, "key");
            AssertInside(layout.Legend.Bounds, entry.Text.Bounds, "entry");
        }

        AxisLayout categories = layout.Axes[0];
        AxisLayout values = layout.Axes[1];
        Assert.AreEqual((AxisRole.PrimaryCategory, AxisRole.PrimaryValue), (categories.Role, values.Role));
        ChartTestDeck.AssertItems("0:1:C1|1:2:C2|2:3:C3", categories.TickLabels.Select(static label => $"{label.Index}:{label.Value}:{label.Text}"));
        Assert.AreEqual((1d, 3d), (categories.Scale.Minimum, categories.Scale.Maximum));
        Assert.AreEqual((0d, 0d), (values.Scale.Minimum, values.Scale.CrossingValue));
        Assert.AreEqual(1, categories.TickLabelLines);
        Assert.AreEqual("Units", values.Title!.Text);
        Assert.IsNull(values.DisplayUnitsLabel);
        Assert.AreEqual(-90, values.Title.Rotation.Degrees);
        foreach (TickLabelLayout label in values.TickLabels)
        {
            // Every label is beside its value on the axis.
            double y = layout.PlotAreaInner.Bottom.ToPoints() - (label.Value / values.Scale.Maximum * layout.PlotAreaInner.Height.ToPoints());
            Assert.AreEqual(y, label.Bounds.Y.ToPoints() + (label.Bounds.Height.ToPoints() / 2), 0.05);
            AssertInside(values.BandBounds, label.Bounds, "tick label");
        }

        foreach (DataPointLayout point in layout.Series.SelectMany(static series => series.Points))
        {
            double height = (point.PointIndex + 1) / values.Scale.Maximum * layout.PlotAreaInner.Height.ToPoints();
            Assert.AreEqual(height, point.Bounds.Height.ToPoints(), 0.05);
            Assert.AreEqual(DataLabelPosition.OutsideEnd, point.Label!.EffectivePosition);
            Assert.AreEqual((point.PointIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), point.Label.Text.Text);
            ChartBox label = point.Label.Text.Bounds;
            Assert.AreEqual(point.Bounds.X.ToPoints() + (point.Bounds.Width.ToPoints() / 2), label.X.ToPoints() + (label.Width.ToPoints() / 2), 0.05);
            Assert.IsLessThan(6, point.Bounds.Y.ToPoints() - label.Bottom.ToPoints());
        }
    }

    [TestMethod]
    [DynamicData(nameof(Families))]
    public void Points_OfEveryKind_AreInTheChart(ChartGroupKind kind, PointGeometryKind expected)
    {
        using var deck = new ChartTestDeck();
        ChartGroup group = Create(kind);
        bool isXy = kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
        group = expected is PointGeometryKind.Slice or PointGeometryKind.RingSegment ? FamilyTestChart.AddRound(deck, group) : FamilyTestChart.Add(deck, group, categories: isXy ? AxisKind.Value : AxisKind.Category);
        for (int i = 0; i < 3; i++)
        {
            ChartSeries series = FamilyTestChart.AddSeries(group, 1, 2, 2 + i, 5, 4, 3);
            if (isXy)
            {
                series.XValues.SetContent(ChartTestDeck.Numbers(2, 4, 6, 8));
            }

            if (kind == ChartGroupKind.Bubble)
            {
                series.GetOrCreateDimension(ChartDimension.BubbleSizes).SetContent(ChartTestDeck.Numbers(1, 2, 3, 4));
            }
        }

        ChartLayout layout = deck.GetLayout(group.Chart!);

        Assert.HasCount(3, layout.Series);
        Assert.IsTrue(layout.Series.All(series => series.GroupKind == kind));
        DataPointLayout[] points = [.. layout.Series.SelectMany(static series => series.Points)];
        foreach (DataPointLayout point in points.Where(static point => !point.NotPlotted))
        {
            Assert.IsTrue(point.Kind == expected || (kind == ChartGroupKind.OfPie && point.Kind == PointGeometryKind.Bar));
            AssertInside(layout.ChartArea, point.Bounds, "point " + point.PointIndex);
        }

        // Only the first series of a pie is drawn, and a surface has no points of its own.
        int drawn = expected switch { PointGeometryKind.None => 0, PointGeometryKind.Slice => kind == ChartGroupKind.OfPie ? 5 : 4, _ => 12 };
        Assert.AreEqual(drawn, points.Count(static point => !point.NotPlotted));
    }

    [TestMethod]
    public void AnalysisLines_HaveTheirNumbers()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, null, 2, 4, 6);
        _ = series.AddTrendline(TrendlineType.Linear);
        ChartSeries single = FamilyTestChart.AddSeries(group, 1, null, 3);
        _ = single.AddTrendline(TrendlineType.Linear);

        ChartLayout layout = deck.GetLayout(group.Chart!);

        TrendlineFit fit = layout.Series[0].Trendlines.Single().Fit!;
        Assert.AreEqual(1, fit.RSquared!.Value, 1e-12);
        Assert.IsNotNull(layout.Series[0].Trendlines[0].Bounds);
        Assert.IsTrue(layout.Series[1].Trendlines.Single() is { Fit: null, Label: null, Bounds: null });
        ChartLayoutNote note = layout.Notes.Single(static note => note.Kind == ChartLayoutNoteKind.TrendlineNotComputed);
        Assert.AreEqual((1, "PS1703"), (note.Count, note.Code));
    }
}
