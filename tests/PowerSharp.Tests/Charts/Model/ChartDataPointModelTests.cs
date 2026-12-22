// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Testing;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of the points (T16.01.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-090")]
[Requirement("FR-CHM-091")]
[Requirement("FR-CHM-092")]
[Requirement("FR-CHM-093")]
[Requirement("FR-CHM-094")]
public sealed class ChartDataPointModelTests
{
    [TestMethod]
    public void Points_AreViewsOfTheDimensions()
    {
        ChartSeries series = NewChart().AddGroup(new BarChartGroup(is3D: false)).AddSeries(0, points: 3);

        Assert.HasCount(3, series.Points);
        ChartDataPoint point = series.Points[2];
        Assert.AreEqual((2, 3.0, "C3"), (point.Index, point.Value.Number, point.Category.Text));
        Assert.IsNull(point.BubbleSize);
        Assert.IsNull(point.Size);
        Assert.IsNull(point.ErrorPlus(ErrorBarDirection.Y));
        Assert.IsNull(point.Format);
        Assert.IsNull(point.Label);
        Assert.AreEqual(3, series.Points.Count(value => value.Series == series));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => series.Points[3]);
    }

    [TestMethod]
    public void Format_EndsWithItsLastProperty()
    {
        ChartSeries series = NewChart().AddGroup(new PieChartGroup(is3D: false)).AddSeries(0, points: 3);
        DataPointFormat second = series.Points[2].GetOrCreateFormat();
        Assert.IsEmpty(series.PointFormats);
        second.Explosion = 5;
        DataPointFormat first = series.GetOrCreatePointFormat(0);
        first.Format.Fill = Fill.None;
        CollectionAssert.AreEqual(new[] { first, second }, series.PointFormats.ToArray());

        second.Explosion = null;
        Assert.AreSame(first, Assert.ContainsSingle(series.PointFormats));
        Assert.IsNull(series.Points[2].Format);
        second.Explosion = 6;
        Assert.AreSame(second, series.Points[2].Format);

        series.ClearPointFormat(2);
        series.ClearPointFormat(1);

        Assert.IsNull(series.Points[2].Format);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => first.Bubble3D = true);
    }

    [TestMethod]
    public void IsSubtotal_IsForWaterfallsOnly()
    {
        ChartDataPoint point = NewChart(ChartKind.Extended).AddGroup(new ExtendedChartGroup(ExtendedChartLayout.Waterfall)).AddSeries(0, points: 3).Points[1];
        point.IsSubtotal = true;
        Assert.IsTrue(point.Series.Points[1].IsSubtotal);
        Assert.IsFalse(point.Series.Points[0].IsSubtotal);
        point.IsSubtotal = false;
        Assert.IsFalse(point.IsSubtotal);

        ChartDataPoint bar = NewChart().AddGroup(new BarChartGroup(is3D: false)).AddSeries(0, points: 1).Points[0];
        Assert.IsFalse(bar.IsSubtotal);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => bar.IsSubtotal = true);
    }

    [TestMethod]
    public void Levels_AreTheDeclaredAncestors()
    {
        ChartSeries series = NewChart(ChartKind.Extended).AddGroup(new ExtendedChartGroup(ExtendedChartLayout.Treemap)).AddSeries(0, points: 3);
        var parent = new HierarchyLevelFormat(1, 1);
        parent.Format.Fill = Fill.None;
        Assert.IsTrue(series.HierarchyFormats.Add(new HierarchyLevelFormat(1, 2)));
        Assert.IsTrue(series.HierarchyFormats.Add(parent));

        Assert.AreSame(parent, Assert.ContainsSingle(series.Points[1].Levels));
        Assert.IsEmpty(series.Points[0].Levels);
    }
}
