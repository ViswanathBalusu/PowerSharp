// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts;

/// <summary>Types and axes of single series (T16.18.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-234")]
[Requirement("FR-CHM-047")]
[Requirement("FR-CHM-111")]
[Requirement("FR-CHM-032")]
public sealed class SeriesTypeChangeTests
{
    [TestMethod]
    public void LineOnSecondaryAxes_AndBack()
    {
        Chart chart = DataCharts.New();
        ChartSeries line = chart.Series[2];

        line.SetType(ChartType.Line, AxisGroup.Secondary);

        Assert.AreEqual((ChartType.Combination, AxisGroup.Secondary, 4), (chart.Type, line.Group.AxisGroup, chart.PlotArea.Axes.Count));
        ChartAxis category = chart.PlotArea.Axes[2];
        ChartAxis value = chart.PlotArea.Axes[3];
        uint largest = Math.Max(chart.PlotArea.Axes[0].Id, chart.PlotArea.Axes[1].Id);
        Assert.AreEqual((largest + 1, largest + 2), (category.Id, value.Id));
        Assert.AreEqual((AxisKind.Category, AxisPosition.Bottom, true, value.Id), (category.Kind, category.Position, category.IsDeleted, category.CrossAxisId));
        Assert.AreEqual((AxisKind.Value, AxisPosition.Right, false, category.Id, AxisCrosses.Maximum), (value.Kind, value.Position, value.IsDeleted, value.CrossAxisId, value.Crosses));
        Assert.IsNull(value.MajorGridlines);
        Assert.AreEqual((ChartType.Combination, AxisGroup.Secondary), (DataCharts.Reload(chart).Type, DataCharts.Reload(chart).Series[2].Group.AxisGroup));

        line.SetAxisGroup(AxisGroup.Primary);
        Assert.AreEqual((ChartType.Line, 2, 2), (line.Type, chart.PlotArea.Axes.Count, chart.PlotArea.Groups.Count));

        line.SetType(ChartType.ClusteredColumn);
        Assert.AreEqual((ChartType.ClusteredColumn, 1), (chart.Type, chart.PlotArea.Groups.Count));
        Assert.AreEqual("Series 1 Series 2 Series 3", string.Join(' ', chart.Series.Select(static series => series.Name.PlainText)));
    }

    [TestMethod]
    public void LastSecondarySeries_TakesTheAxesWithIt()
    {
        Chart chart = DataCharts.New();
        chart.Series[1].SetAxisGroup(AxisGroup.Secondary);
        Assert.HasCount(4, chart.PlotArea.Axes);
        chart.Data.RemoveSeries(chart.Series[1]);
        Assert.AreEqual((2, 1), (chart.PlotArea.Axes.Count, chart.PlotArea.Groups.Count));
    }

    [TestMethod]
    public void LastPrimarySeries_LeavesThePrimaryAxesToTheOthers()
    {
        Chart chart = DataCharts.Small();
        chart.Series[1].SetType(ChartType.Line, AxisGroup.Secondary);
        uint primary = chart.PlotArea.Axes[0].Id;
        chart.Data.RemoveSeries(chart.Series[0]);
        Assert.AreEqual((2, primary, AxisGroup.Primary, false), (chart.PlotArea.Axes.Count, chart.PlotArea.Axes[0].Id, chart.Series[0].Group.AxisGroup, chart.PlotArea.Axes[0].IsDeleted));
    }

    [TestMethod]
    public void SecondaryAxes_OfBars_AreAtTheirSides()
    {
        Chart chart = DataCharts.New(ChartType.ClusteredBar);
        ((BarChartGroup)chart.PlotArea.Groups[0]).GapWidth = 33;
        chart.Series[0].SetAxisGroup(AxisGroup.Secondary);
        Assert.AreEqual((AxisPosition.Left, AxisPosition.Top), (chart.PlotArea.Axes[2].Position, chart.PlotArea.Axes[3].Position));
        Assert.AreEqual(33, ((BarChartGroup)chart.PlotArea.Groups[1]).GapWidth);
    }

    [TestMethod]
    public void RefusedMoves_ChangeNothing()
    {
        Chart pie = DataCharts.New(ChartType.Pie);
        _ = Assert.ThrowsExactly<ChartCombinationException>(() => pie.Series[0].SetAxisGroup(AxisGroup.Secondary));

        // Nothing would be left on the primary axes.
        Chart single = DataCharts.New(ChartType.ClusteredColumn, new ChartSampleData([new("Only", [1, 2])]) { Levels = [["a", "b"]] });
        _ = Assert.ThrowsExactly<ChartCombinationException>(() => single.Series[0].SetAxisGroup(AxisGroup.Secondary));
        _ = Assert.ThrowsExactly<ArgumentException>(() => single.Series[0].SetType(ChartType.VolumeHighLowClose));
        Assert.AreEqual((ChartType.ClusteredColumn, 2), (single.Type, single.PlotArea.Axes.Count));
    }

    [TestMethod]
    public void SeriesWithoutCompany_ChangesTheWholeChart()
    {
        Chart chart = DataCharts.New(ChartType.Pie);
        chart.Series[0].SetType(ChartType.ScatterWithSmoothLines);
        Assert.AreEqual((ChartType.ScatterWithSmoothLines, 2, ChartDimension.XValues), (chart.Type, chart.PlotArea.Axes.Count, chart.Series[0].Categories.Dimension));
        chart.Series[0].SetType(ChartType.Cone3D);
        Assert.AreEqual((ChartType.Cone3D, 3), (chart.Type, chart.PlotArea.Axes.Count));
    }
}
