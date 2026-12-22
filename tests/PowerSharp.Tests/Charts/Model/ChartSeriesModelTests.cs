// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of the series (T16.01.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-002")]
[Requirement("FR-CHM-040")]
[Requirement("FR-CHM-042")]
[Requirement("FR-CHM-043")]
[Requirement("FR-CHM-044")]
[Requirement("FR-CHM-045")]
[Requirement("FR-CHM-049")]
public sealed class ChartSeriesModelTests
{
    [TestMethod]
    public void Series_AreInPlotOrderWithoutTheFilteredOnes()
    {
        Chart chart = NewChart();
        BarChartGroup bars = chart.AddGroup(new BarChartGroup(is3D: false));
        LineChartGroup lines = chart.AddGroup(new LineChartGroup(is3D: false));
        _ = bars.AddSeries(0, order: 2);
        _ = bars.AddSeries(1, order: 1);
        _ = lines.AddSeries(2, order: 1);
        _ = lines.AddSeries(3, order: 0);
        ChartSeries filtered = bars.AddSeries(4, order: 0);
        filtered.SetIsFiltered(true);

        Assert.AreEqual("3 1 2 0", string.Join(' ', chart.Series.Select(static series => series.Index)));
        Assert.AreEqual("1 0", string.Join(' ', bars.Series.Select(static series => series.Index)));
        Assert.AreSame(filtered, Assert.ContainsSingle(bars.FilteredSeries));
    }

    [TestMethod]
    public void EffectiveName_CountsFromTheIndex()
    {
        ChartSeries series = NewChart().AddGroup(new BarChartGroup(is3D: false)).AddSeries(4, order: 0);
        Assert.AreEqual(ChartTextKind.None, series.Name.Kind);
        Assert.AreEqual("Series 5", series.GetEffectiveName());

        series.Name.SetReference("Sheet1!$B$1", null);
        Assert.AreEqual("Series 5", series.GetEffectiveName());
        series.Name.SetReference("Sheet1!$B$1", "North");

        Assert.AreEqual("North", series.GetEffectiveName());
        Assert.AreEqual("Sheet1!$B$1", series.Name.Formula);
    }

    [TestMethod]
    public void Setters_NameTheKindThatDoesNotSupportThem()
    {
        ChartSeries bar = NewChart().AddGroup(new BarChartGroup(is3D: false)).AddSeries(0);
        ChartSeries pie = NewChart().AddGroup(new PieChartGroup(is3D: false)).AddSeries(0);
        Action[] refusedByBar =
        [
            () => bar.Smooth = true,
            () => bar.Explosion = 1,
            () => bar.Shape = BarShape.Cone,
            () => bar.Bubble3D = true,
            () => bar.GetOrCreateMarker(),
        ];
        Action[] refusedByPie =
        [
            () => pie.InvertIfNegative = true,
            () => pie.InvertedFillColor = null,
            () => pie.PictureOptions = new PictureOptions(),
            () => pie.AddTrendline(TrendlineType.Linear),
            () => pie.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, 1),
        ];
        foreach (Action set in refusedByBar)
        {
            Assert.Contains(" Bar ", Assert.ThrowsExactly<InvalidOperationException>(set).Message);
        }

        foreach (Action set in refusedByPie)
        {
            Assert.Contains(" Pie ", Assert.ThrowsExactly<InvalidOperationException>(set).Message);
        }

        bar.InvertIfNegative = true;
        pie.Explosion = 25;
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => pie.Explosion = -1);
    }

    [TestMethod]
    public void Remove_TakesWhatTheSeriesHoldsAlong()
    {
        Chart chart = NewChartInDeck(out Presentation presentation);
        BarChartGroup group = chart.AddGroup(new BarChartGroup(is3D: false));
        ChartSeries series = group.AddSeries(0);
        Trendline trendline = series.AddTrendline(TrendlineType.Linear);
        long version = presentation.Version;

        _ = group.SeriesList.DetachItem(series);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsNull(trendline.ChartOrNull);
        Assert.IsEmpty(chart.Series);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => series.Group);
    }

    [TestMethod]
    public void PointCount_IsTheLargestDimension()
    {
        ChartSeries series = NewChart().AddGroup(new BubbleChartGroup()).AddSeries(0, points: 2);
        Assert.AreEqual(ChartDimension.XValues, series.XValues.Dimension);
        Assert.IsNull(series.BubbleSizes);

        series.GetOrCreateDimension(ChartDimension.BubbleSizes).SetContent(ChartValueContent.OfNumbers(null, null, 5, new NumericValueStore()));

        Assert.AreEqual(5, series.PointCount);
        Assert.HasCount(5, series.Points);
    }

    [TestMethod]
    public void UniqueId_IsThatOfTheFile()
    {
        var series = new ChartSeries(0, 0);
        series.SetUniqueId("{00000000-1111-2222-3333-444444444444}");
        Assert.AreEqual("{00000000-1111-2222-3333-444444444444}", series.UniqueId);
    }
}
