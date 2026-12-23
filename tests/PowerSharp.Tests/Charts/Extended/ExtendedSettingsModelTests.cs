// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Model;

namespace PowerSharp.Tests.Charts.Extended;

/// <summary>The settings of the layouts of extended charts (T16.14.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-213")]
[Requirement("FR-CHM-214")]
[Requirement("FR-CHM-215")]
[Requirement("FR-CHM-216")]
[Requirement("FR-CHM-217")]
[Requirement("FR-CHM-218")]
public sealed class ExtendedSettingsModelTests
{
    private static ChartSeries NewSeries(ExtendedChartLayout layout, int points = 3)
    {
        Chart chart = ChartFixtures.NewChart(ChartKind.Extended);
        _ = chart.AddAxis(0, AxisKind.Category, 1);
        ChartSeries series = chart.AddGroup(new ExtendedChartGroup(layout), 0).AddSeries(0, points: points);
        chart.MarkLoaded();
        return series;
    }

    [TestMethod]
    [DataRow(ExtendedChartLayout.Treemap, typeof(TreemapSettings), ExtendedSeriesLayout.Treemap)]
    [DataRow(ExtendedChartLayout.Sunburst, typeof(SunburstSettings), ExtendedSeriesLayout.Sunburst)]
    [DataRow(ExtendedChartLayout.Histogram, typeof(HistogramBinning), ExtendedSeriesLayout.ClusteredColumn)]
    [DataRow(ExtendedChartLayout.Pareto, typeof(ParetoSettings), ExtendedSeriesLayout.ClusteredColumn)]
    [DataRow(ExtendedChartLayout.BoxWhisker, typeof(BoxWhiskerSettings), ExtendedSeriesLayout.BoxWhisker)]
    [DataRow(ExtendedChartLayout.Waterfall, typeof(WaterfallSettings), ExtendedSeriesLayout.Waterfall)]
    [DataRow(ExtendedChartLayout.Funnel, typeof(FunnelSettings), ExtendedSeriesLayout.Funnel)]
    [DataRow(ExtendedChartLayout.RegionMap, typeof(RegionMapSettings), ExtendedSeriesLayout.RegionMap)]
    public void EveryLayout_HasItsSettings(ExtendedChartLayout layout, Type type, ExtendedSeriesLayout expected)
    {
        ChartSeries series = NewSeries(layout);
        ExtendedSeriesSettings settings = series.Extended!;
        Assert.AreEqual((type, expected), (settings.GetType(), settings.Layout));
        Assert.AreSame(settings, series.Extended);
        Assert.IsFalse(series.Chart.IsChanged);
    }

    [TestMethod]
    public void AClassicSeries_HasNone()
    {
        Assert.IsNull(ChartFixtures.NewChart().AddGroup(new BarChartGroup(false)).AddSeries(0).Extended);
    }

    [TestMethod]
    public void Binning_ChecksItsValues()
    {
        var binning = (HistogramBinning)NewSeries(ExtendedChartLayout.Histogram).Extended!;
        Assert.AreEqual(HistogramBinMode.Automatic, binning.Mode);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => binning.BinWidth = 0);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => binning.BinWidth = double.NaN);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => binning.BinCount = 0);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => binning.BinCount = 1001);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => binning.Overflow = new BinLimit(BinLimitKind.Value, double.PositiveInfinity));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => binning.Mode = HistogramBinMode.BinWidth);
        Assert.IsFalse(binning.Chart.IsChanged);

        binning.BinWidth = 0.5;
        Assert.AreEqual(HistogramBinMode.BinWidth, binning.Mode);
        binning.BinCount = 1000;
        Assert.AreEqual(HistogramBinMode.BinCount, binning.Mode);
        binning.BinCount = null;
        Assert.AreEqual(HistogramBinMode.Automatic, binning.Mode);
        binning.Mode = HistogramBinMode.BinWidth;
        Assert.AreEqual(0.5, binning.BinWidth);
        Assert.IsTrue(binning.Chart.IsChanged);
    }

    [TestMethod]
    public void AParetoChart_IsOneSeriesWithItsLine()
    {
        ChartSeries series = NewSeries(ExtendedChartLayout.Pareto);
        var pareto = (ParetoSettings)series.Extended!;
        pareto.LineFormat.Line = new LineProperties { Width = Length.FromPoints(2) };
        pareto.Binning!.BinCount = 4;

        Assert.HasCount(1, series.Chart.Series);
        Assert.IsTrue(series.Chart.IsChanged);
        string written = PowerSharp.Tests.Formats.Pptx.Charts.ChartExText.Write(series.Chart);
        Assert.Contains("<cx:binCount>4</cx:binCount>", written);
        Assert.Contains("<cx:series layoutId=\"paretoLine\" ownerIdx=\"0\"><cx:spPr><a:ln w=\"25400\"/></cx:spPr>", written);
    }

    [TestMethod]
    public void Subtotals_AreWithinThePoints()
    {
        ChartSeries series = NewSeries(ExtendedChartLayout.Waterfall);
        var waterfall = (WaterfallSettings)series.Extended!;
        waterfall.SetSubtotal(2, true);
        waterfall.SetSubtotal(0, true);
        Assert.AreEqual("0 2", string.Join(' ', waterfall.Subtotals));
        Assert.IsTrue(series.Points[2].IsSubtotal);
        waterfall.SetSubtotal(0, false);
        Assert.AreEqual(2, waterfall.Subtotals.Single());
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => waterfall.SetSubtotal(3, true));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => waterfall.SetSubtotal(-1, true));
    }

    [TestMethod]
    public void AFunnel_HasTheGapOfItsAxis()
    {
        ChartSeries series = NewSeries(ExtendedChartLayout.Funnel);
        var funnel = (FunnelSettings)series.Extended!;
        Assert.IsNull(funnel.GapWidth);
        funnel.GapWidth = 6;
        Assert.AreEqual(6, series.Group.Axes[0].CategoryGapWidth);
        series.Group.AxisIds = [];
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => funnel.GapWidth = 7);
    }

    [TestMethod]
    public void AMap_ChecksItsColors()
    {
        var map = (RegionMapSettings)NewSeries(ExtendedChartLayout.RegionMap).Extended!;
        var scale = new ValueColorScale(ColorSpec.FromSrgb(1, 2, 3), null, ColorSpec.FromSrgb(4, 5, 6), default, null, new ColorScalePosition(ColorScalePositionKind.Percent, 90));
        map.ValueColors = scale;
        Assert.AreEqual(scale, map.ValueColors);
        _ = Assert.ThrowsExactly<ArgumentException>(() => map.ValueColors = scale with { Min = null! });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.ValueColors = scale with { MinPosition = new ColorScalePosition(ColorScalePositionKind.Number, double.NaN) });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.Projection = (RegionMapProjection)9);
        Assert.IsNull(map.Attribution);
        Assert.IsNull(map.Cache);
    }

    [TestMethod]
    public void ACopy_HasTheSameSettings()
    {
        ChartSeries series = NewSeries(ExtendedChartLayout.BoxWhisker);
        var box = (BoxWhiskerSettings)series.Extended!;
        box.ShowMeanLine = true;
        box.QuartileMethod = QuartileMethod.Inclusive;
        var copy = (BoxWhiskerSettings)new ChartCloner().Clone(series.Chart).Series.Single().Extended!;
        Assert.AreNotSame(box, copy);
        Assert.AreEqual((true, QuartileMethod.Inclusive), (copy.ShowMeanLine, copy.QuartileMethod));
    }
}
