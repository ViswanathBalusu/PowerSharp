// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of trendlines, error bars, markers, the 3D view and the data table (T16.01.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-160")]
[Requirement("FR-CHM-161")]
[Requirement("FR-CHM-162")]
[Requirement("FR-CHM-163")]
[Requirement("FR-CHM-164")]
[Requirement("FR-CHM-165")]
[Requirement("FR-CHM-166")]
[Requirement("FR-CHM-180")]
[Requirement("FR-CHM-182")]
[Requirement("FR-CHM-184")]
public sealed class ChartDecorationModelTests
{
    [TestMethod]
    public void Setters_RefuseValuesOutOfRange()
    {
        var trendline = new Trendline(TrendlineType.Polynomial);
        var marker = new Marker();
        var view = new View3D();
        var bars = new UpDownBars();
        (Action<int> Set, int Minimum, int Maximum)[] rows =
        [
            (value => trendline.Order = value, 2, 6),
            (value => trendline.Period = value, 2, 255),
            (value => marker.Size = value, 2, 72),
            (value => view.RotationX = value, -90, 90),
            (value => view.RotationY = value, 0, 360),
            (value => view.HeightPercent = value, 5, 500),
            (value => view.DepthPercent = value, 20, 2000),
            (value => view.Perspective = value, 0, 240),
            (value => bars.GapWidth = value, 0, 500),
        ];
        foreach ((Action<int> set, int minimum, int maximum) in rows)
        {
            set(minimum);
            set(maximum);
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => set(minimum - 1));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => set(maximum + 1));
        }

        view.HeightPercent = null;
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => trendline.Forward = -0.1);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => trendline.Backward = -0.1);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureOptions { StackUnit = 0 });
        Assert.HasCount(12, Enum.GetValues<MarkerSymbol>());
        Assert.AreEqual(150, new UpDownBars().GapWidth);
    }

    [TestMethod]
    public void ErrorBars_HaveTheDirectionsOfTheKind()
    {
        ChartSeries bar = NewChart().AddGroup(new BarChartGroup(is3D: false)).AddSeries(0);
        ChartSeries scatter = NewChart().AddGroup(new ScatterChartGroup()).AddSeries(0);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => bar.SetErrorBars(ErrorBarDirection.X, ErrorBarValueType.Fixed, 1));
        ErrorBars vertical = bar.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, 1);
        Assert.AreSame(vertical, bar.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Percentage, 5));
        Assert.AreEqual((ErrorBarValueType.Percentage, 5.0), (vertical.ValueType, vertical.Value));
        _ = scatter.SetErrorBars(ErrorBarDirection.X, ErrorBarValueType.Fixed, 1);
        _ = scatter.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.StandardError, 0);
        Assert.HasCount(2, scatter.ErrorBars);
        scatter.RemoveErrorBars(ErrorBarDirection.X);
        Assert.AreEqual(ErrorBarDirection.Y, Assert.ContainsSingle(scatter.ErrorBars).Direction);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bar.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => vertical.Value = double.NaN);
    }

    [TestMethod]
    public void CustomAmounts_AreReadByPoint()
    {
        ChartSeries series = NewChart().AddGroup(new BarChartGroup(is3D: false)).AddSeries(0, points: 3);
        series.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, 1).SetCustomValues([0.5, null, 2], null);

        Assert.AreEqual(ErrorBarValueType.Custom, series.ErrorBars[0].ValueType);
        Assert.AreEqual(2, series.Points[2].ErrorPlus(ErrorBarDirection.Y)!.Value.Number);
        Assert.AreEqual(ChartValueKind.Blank, series.Points[1].ErrorPlus(ErrorBarDirection.Y)!.Value.Kind);
        Assert.IsNull(series.Points[2].ErrorMinus(ErrorBarDirection.Y));
    }

    [TestMethod]
    public void Trendlines_AreForKindsThatHaveThem()
    {
        BarChartGroup group = NewChart().AddGroup(new BarChartGroup(is3D: false));
        ChartSeries series = group.AddSeries(0, points: 3);
        Trendline average = series.AddTrendline(TrendlineType.MovingAverage);
        average.Period = 100;
        Trendline linear = series.AddTrendline(TrendlineType.Linear);
        Assert.AreEqual(100, average.Period);
        Assert.HasCount(2, series.Trendlines);
        series.RemoveTrendline(average);
        Assert.AreSame(linear, Assert.ContainsSingle(series.Trendlines));
        _ = Assert.ThrowsExactly<ArgumentException>(() => series.RemoveTrendline(average));

        group.Grouping = BarGrouping.Stacked;
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => series.AddTrendline(TrendlineType.Linear));
    }

    [TestMethod]
    [Requirement("FR-CHM-185")]
    public void DataTable_IsNotForPies()
    {
        Chart pie = NewChart();
        _ = pie.AddGroup(new PieChartGroup(is3D: false));
        Assert.Contains(" Pie ", Assert.ThrowsExactly<InvalidOperationException>(() => pie.PlotArea.ShowDataTable()).Message);
        Assert.IsNull(pie.PlotArea.DataTable);

        Chart bar = NewChart();
        _ = bar.AddGroup(new BarChartGroup(is3D: false));
        ChartDataTable table = bar.PlotArea.ShowDataTable();
        Assert.IsTrue(table is { ShowHorizontalBorder: true, ShowVerticalBorder: true, ShowOutline: true, ShowLegendKeys: true });
        bar.PlotArea.HideDataTable();
        Assert.IsNull(bar.PlotArea.DataTable);
    }

    [TestMethod]
    public void WallsAndFloor_AreHeldBy2DCharts()
    {
        Chart chart = NewChart();
        chart.Floor.Thickness = 5;
        chart.BackWall.PictureOptions = new PictureOptions { Format = PictureFormat.StackScale, StackUnit = 10 };

        Assert.AreEqual(5, chart.Floor.Thickness);
        Assert.AreEqual(10, chart.BackWall.PictureOptions!.StackUnit);
        Assert.IsNull(chart.SideWall.Thickness);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => chart.Floor.Thickness = -1);
    }
}
