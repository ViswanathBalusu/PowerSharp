// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Model;

namespace PowerSharp.Tests.Charts;

/// <summary>The type of charts and series (T16.18.02). The groups are written out here, not taken from the presets.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-235")]
public sealed class ChartTypeDerivationTests
{
    [TestMethod]
    public void EveryBarType_IsFound()
    {
        (BarDirection Direction, BarShape? Shape, string Names)[] rows =
        [
            (BarDirection.Column, null, "ClusteredColumn StackedColumn PercentStackedColumn"),
            (BarDirection.Bar, null, "ClusteredBar StackedBar PercentStackedBar"),
            (BarDirection.Column, BarShape.Box, "ClusteredColumn3D StackedColumn3D PercentStackedColumn3D Column3D"),
            (BarDirection.Column, BarShape.Cylinder, "ClusteredCylinder StackedCylinder PercentStackedCylinder Cylinder3D"),
            (BarDirection.Column, BarShape.Cone, "ClusteredCone StackedCone PercentStackedCone Cone3D"),
            (BarDirection.Column, BarShape.Pyramid, "ClusteredPyramid StackedPyramid PercentStackedPyramid Pyramid3D"),
            (BarDirection.Bar, BarShape.Box, "ClusteredBar3D StackedBar3D PercentStackedBar3D"),
            (BarDirection.Bar, BarShape.Cylinder, "ClusteredHorizontalCylinder StackedHorizontalCylinder PercentStackedHorizontalCylinder"),
            (BarDirection.Bar, BarShape.Cone, "ClusteredHorizontalCone StackedHorizontalCone PercentStackedHorizontalCone"),
            (BarDirection.Bar, BarShape.Pyramid, "ClusteredHorizontalPyramid StackedHorizontalPyramid PercentStackedHorizontalPyramid"),
        ];
        BarGrouping[] groupings = [BarGrouping.Clustered, BarGrouping.Stacked, BarGrouping.PercentStacked, BarGrouping.Standard];
        foreach ((BarDirection direction, BarShape? shape, string names) in rows)
        {
            string[] expected = names.Split(' ');
            for (int index = 0; index < expected.Length; index++)
            {
                var group = new BarChartGroup(shape is not null) { Direction = direction, Grouping = groupings[index] };
                if (shape is { } value)
                {
                    group.Shape = value;
                }

                Assert.AreEqual(expected[index], TypeOf(group));
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Groups))]
    public void EveryOtherType_IsFound(string expected, ChartGroup group, int seriesCount, Action<ChartSeries>? look)
    {
        Assert.AreEqual(expected, TypeOf(group, seriesCount, look));
    }

    public static IEnumerable<object?[]> Groups()
    {
        Action<ChartSeries> noMarkers = static series => series.GetOrCreateMarker().Symbol = MarkerSymbol.None;
        Action<ChartSeries> exploded = static series => series.Explosion = 10;
        Action<ChartSeries> noLines = static series => series.Format.Line = new LineProperties { Fill = Fill.None };
        Action<ChartSeries> smooth = static series => series.Smooth = true;
        yield return Row("Line", new LineChartGroup(false), 1, noMarkers);
        yield return Row("LineWithMarkers", new LineChartGroup(false));
        yield return Row("StackedLine", new LineChartGroup(false) { Grouping = LineGrouping.Stacked }, 1, noMarkers);
        yield return Row("StackedLineWithMarkers", new LineChartGroup(false) { Grouping = LineGrouping.Stacked });
        yield return Row("PercentStackedLine", new LineChartGroup(false) { Grouping = LineGrouping.PercentStacked }, 1, noMarkers);
        yield return Row("PercentStackedLineWithMarkers", new LineChartGroup(false) { Grouping = LineGrouping.PercentStacked });
        yield return Row("Line3D", new LineChartGroup(true));
        yield return Row("Pie", new PieChartGroup(false));
        yield return Row("Pie3D", new PieChartGroup(true));
        yield return Row("ExplodedPie", new PieChartGroup(false), 1, exploded);
        yield return Row("ExplodedPie3D", new PieChartGroup(true), 1, exploded);
        yield return Row("PieOfPie", new OfPieChartGroup { OfPieType = OfPieType.Pie });
        yield return Row("BarOfPie", new OfPieChartGroup { OfPieType = OfPieType.Bar });
        yield return Row("Doughnut", new DoughnutChartGroup());
        yield return Row("ExplodedDoughnut", new DoughnutChartGroup(), 1, exploded);
        yield return Row("Area", new AreaChartGroup(false));
        yield return Row("StackedArea", new AreaChartGroup(false) { Grouping = LineGrouping.Stacked });
        yield return Row("PercentStackedArea", new AreaChartGroup(false) { Grouping = LineGrouping.PercentStacked });
        yield return Row("Area3D", new AreaChartGroup(true));
        yield return Row("StackedArea3D", new AreaChartGroup(true) { Grouping = LineGrouping.Stacked });
        yield return Row("PercentStackedArea3D", new AreaChartGroup(true) { Grouping = LineGrouping.PercentStacked });

        // The features of the series decide, whatever the style of the group says.
        foreach (ScatterStyle style in Enum.GetValues<ScatterStyle>())
        {
            yield return Row("ScatterWithMarkers", new ScatterChartGroup { Style = style }, 1, noLines);
            yield return Row("ScatterWithStraightLinesAndMarkers", new ScatterChartGroup { Style = style });
            yield return Row("ScatterWithStraightLines", new ScatterChartGroup { Style = style }, 1, noMarkers);
            yield return Row("ScatterWithSmoothLinesAndMarkers", new ScatterChartGroup { Style = style }, 1, smooth);
            yield return Row("ScatterWithSmoothLines", new ScatterChartGroup { Style = style }, 1, smooth + noMarkers);
        }

        yield return Row("HighLowClose", new StockChartGroup(), 3);
        yield return Row("OpenHighLowClose", new StockChartGroup(), 4);
        yield return Row("Unknown", new StockChartGroup(), 2);
        yield return Row("Surface3D", new SurfaceChartGroup(true));
        yield return Row("WireframeSurface3D", new SurfaceChartGroup(true) { Wireframe = true });
        yield return Row("Contour", new SurfaceChartGroup(false));
        yield return Row("WireframeContour", new SurfaceChartGroup(false) { Wireframe = true });
        yield return Row("Bubble", new BubbleChartGroup());
        yield return Row("BubbleWith3D", new BubbleChartGroup { Bubble3D = true });
        yield return Row("Radar", new RadarChartGroup { Style = RadarStyle.Marker }, 1, noMarkers);
        yield return Row("RadarWithMarkers", new RadarChartGroup { Style = RadarStyle.Marker });
        yield return Row("FilledRadar", new RadarChartGroup { Style = RadarStyle.Filled });
        yield return Row("Treemap", new ExtendedChartGroup(ExtendedChartLayout.Treemap));
        yield return Row("Sunburst", new ExtendedChartGroup(ExtendedChartLayout.Sunburst));
        yield return Row("Histogram", new ExtendedChartGroup(ExtendedChartLayout.Histogram));
        yield return Row("Pareto", new ExtendedChartGroup(ExtendedChartLayout.Pareto));
        yield return Row("BoxAndWhisker", new ExtendedChartGroup(ExtendedChartLayout.BoxWhisker));
        yield return Row("Waterfall", new ExtendedChartGroup(ExtendedChartLayout.Waterfall));
        yield return Row("Funnel", new ExtendedChartGroup(ExtendedChartLayout.Funnel));
        yield return Row("RegionMap", new ExtendedChartGroup(ExtendedChartLayout.RegionMap));
    }

    [TestMethod]
    [DataRow(3, ChartType.VolumeHighLowClose)]
    [DataRow(4, ChartType.VolumeOpenHighLowClose)]
    [DataRow(2, ChartType.Combination)]
    public void VolumeAndPrices_AreOneType(int prices, ChartType expected)
    {
        Chart chart = ChartFixtures.NewChart();
        _ = chart.AddGroup(new BarChartGroup(false), 1, 2).AddSeries(0);
        StockChartGroup stock = chart.AddGroup(new StockChartGroup(), 3, 4);
        for (int index = 1; index <= prices; index++)
        {
            _ = stock.AddSeries(index);
        }

        Assert.AreEqual(expected, chart.Type);
    }

    [TestMethod]
    public void MixedAndUnknown()
    {
        Chart chart = ChartFixtures.NewChart();
        Assert.AreEqual(ChartType.Unknown, chart.Type);
        ChartSeries bar = chart.AddGroup(new BarChartGroup(false), 1, 2).AddSeries(0);
        ChartSeries line = chart.AddGroup(new LineChartGroup(false), 1, 2).AddSeries(1);
        Assert.AreEqual((ChartType.Combination, ChartType.ClusteredColumn, ChartType.LineWithMarkers), (chart.Type, bar.Type, line.Type));

        Chart shapes = ChartFixtures.NewChart();
        BarChartGroup group = shapes.AddGroup(new BarChartGroup(true), 1, 2);
        _ = group.AddSeries(0);
        ChartSeries cone = group.AddSeries(1);
        cone.Shape = BarShape.Cone;
        Assert.AreEqual((ChartType.Unknown, ChartType.ClusteredCone), (shapes.Type, cone.Type));
    }

    [TestMethod]
    public void Type_FollowsAChange()
    {
        Chart chart = ChartFixtures.NewChartInDeck(out _);
        ChartSeries series = chart.AddGroup(new LineChartGroup(false), 1, 2).AddSeries(0);
        Assert.AreEqual(ChartType.LineWithMarkers, chart.Type);
        series.GetOrCreateMarker().Symbol = MarkerSymbol.None;
        Assert.AreEqual((ChartType.Line, ChartFamily.Line), (chart.Type, chart.Traits.Family));
    }

    private static object?[] Row(string expected, ChartGroup group, int count = 1, Action<ChartSeries>? look = null)
    {
        return [expected, group, count, look];
    }

    private static string TypeOf(ChartGroup group, int count = 1, Action<ChartSeries>? look = null)
    {
        Chart chart = ChartFixtures.NewChart(group is ExtendedChartGroup ? ChartKind.Extended : ChartKind.Classic);
        _ = chart.AddGroup(group);
        foreach (int index in Enumerable.Range(0, count))
        {
            ChartSeries series = group.AddSeries(index);
            look?.Invoke(series);
        }

        return chart.Type.ToString();
    }
}
