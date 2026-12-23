// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Charts.Model;

namespace PowerSharp.Tests.Charts;

/// <summary>Changes of the type of whole charts (T16.18.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-232")]
[Requirement("FR-CHM-233")]
public sealed class ChartTypeChangeTests
{
    [TestMethod]
    public void LineToColumn_LosesMarkers_AndKeepsTheRest()
    {
        Chart chart = Formatted();
        string references = DataCharts.Refs(chart);

        ChartTypeChangeResult result = chart.SetType(ChartType.ClusteredColumn);

        Assert.AreEqual((ChartType.LineWithMarkers, ChartType.ClusteredColumn, ChartType.ClusteredColumn), (result.Previous, result.Current, chart.Type));
        Assert.AreEqual("0:Marker 0:DataLabels.Position", Dropped(result));
        ChartSeries first = chart.Series[0];
        Assert.IsInstanceOfType<NoFill>(first.Format.Fill);
        Assert.AreEqual((1, 1), (first.Trendlines.Count, first.PointFormatList.All.Count));
        Assert.IsNull(first.DataLabels!.Position);
        Assert.AreEqual((references, "Sales"), (DataCharts.Refs(chart), chart.PlotArea.Axes[1].Title!.Text!.PlainText));
        Assert.AreEqual(2, chart.PlotArea.Axes.Count);
    }

    [TestMethod]
    public void LineToPie_LosesTrendlinesErrorBarsAndAxes()
    {
        Chart chart = Formatted();
        ChartTypeChangeResult result = chart.SetType(ChartType.Pie);

        Assert.AreEqual("0:Marker 0:Trendlines 0:ErrorBarsY 0:DataLabels.Position", Dropped(result));
        Assert.AreEqual((ChartType.Pie, 0, 3), (chart.Type, chart.PlotArea.Axes.Count, chart.Series.Count));
        Assert.IsInstanceOfType<NoFill>(chart.Series[0].Format.Fill);
        Assert.AreEqual(ChartType.Pie, DataCharts.Reload(chart).Type);
    }

    [TestMethod]
    public void LineToScatter_KeepsAllThatBothHave()
    {
        Chart chart = Formatted();
        ChartTypeChangeResult result = chart.SetType(ChartType.ScatterWithStraightLinesAndMarkers);

        Assert.AreEqual(string.Empty, Dropped(result));
        ChartSeries first = chart.Series[0];
        Assert.AreEqual((MarkerSymbol.Diamond, 1, DataLabelPosition.Top), (first.Marker!.Symbol, first.Trendlines.Count, first.DataLabels!.Position!.Value));
        Assert.AreEqual((ChartDimension.XValues, ChartDimension.YValues), (first.Categories.Dimension, first.Values.Dimension));
        Assert.IsTrue(chart.PlotArea.Axes.All(static axis => axis.Kind == AxisKind.Value));

        // The missing lines of this type do not stay.
        _ = chart.SetType(ChartType.ScatterWithMarkers);
        _ = chart.SetType(ChartType.Line);
        Assert.AreEqual(ChartType.Line, chart.Type);
        Assert.IsNull(chart.Series[1].Format.Line);
    }

    [TestMethod]
    public void WithoutFormats_AllIsAutomatic()
    {
        Chart chart = Formatted();
        _ = chart.SetType(ChartType.ClusteredColumn, new ChartTypeChangeOptions { KeepFormatting = false });
        Assert.IsNull(chart.Series[0].Format.Fill);
        Assert.IsEmpty(chart.Series[0].PointFormatList.All);
    }

    [TestMethod]
    public void From3D_LosesTheView()
    {
        Chart chart = DataCharts.New(ChartType.ClusteredColumn3D);
        chart.View3D.RotationX = 30;
        Assert.AreEqual(":View3D", Dropped(chart.SetType(ChartType.ClusteredBar)));
        Assert.AreEqual((AxisPosition.Left, AxisPosition.Bottom), (chart.PlotArea.Axes[0].Position, chart.PlotArea.Axes[1].Position));
        Assert.IsNull(chart.View3D.RotationX);
    }

    [TestMethod]
    public void StockCharts_NeedTheirSeries()
    {
        Chart chart = DataCharts.New();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => chart.SetType(ChartType.OpenHighLowClose));
        _ = chart.Data.AddSeries("Close", [1, 2, 3, 4]);
        _ = chart.SetType(ChartType.VolumeHighLowClose);
        Assert.AreEqual((ChartType.VolumeHighLowClose, 4), (chart.Type, chart.PlotArea.Axes.Count));
        _ = chart.SetType(ChartType.StackedArea);
        Assert.AreEqual((ChartType.StackedArea, 2, 1), (chart.Type, chart.PlotArea.Axes.Count, chart.PlotArea.Groups.Count));
        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.SetType(ChartType.Combination));
    }

    [TestMethod]
    public void EveryClassicType_CanBecomeEveryOther()
    {
        ChartType[] types = [.. ChartTypes.All.Where(static type => ChartPresets.Find(type) is { Kind: not ChartGroupKind.Extended, StockSeries: 0 })];
        Chart chart = DataCharts.New();
        foreach (ChartType type in types.Concat(types.Reverse()))
        {
            _ = chart.SetType(type);
            Assert.AreEqual(type, chart.Type);
            Assert.AreEqual(ChartTypes.GetTraits(type).HasAxes, chart.PlotArea.Axes.Count > 0);
            Assert.HasCount(1, chart.PlotArea.Groups);
        }
    }

    [TestMethod]
    public void ExtendedCharts_AreNotConvertedYet()
    {
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => DataCharts.New().SetType(ChartType.Waterfall));
        Chart extended = ChartFixtures.NewChart(ChartKind.Extended);
        _ = extended.AddGroup(new ExtendedChartGroup(ExtendedChartLayout.Funnel)).AddSeries(0);
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => extended.SetType(ChartType.Line));
    }

    private static Chart Formatted()
    {
        Chart chart = DataCharts.New(ChartType.LineWithMarkers);
        ChartSeries first = chart.Series[0];
        first.Format.Fill = new NoFill();
        first.GetOrCreateMarker().Symbol = MarkerSymbol.Diamond;
        _ = first.AddTrendline(TrendlineType.Linear);
        _ = first.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, 1);
        first.GetOrCreateDataLabels().Position = DataLabelPosition.Top;
        first.Points[1].GetOrCreateFormat().Format.Fill = new NoFill();
        chart.PlotArea.Axes[1].SetTitle("Sales");
        return chart;
    }

    private static string Dropped(ChartTypeChangeResult result)
    {
        return string.Join(' ', result.Dropped.Select(static item => item.SeriesIndex + ":" + item.Property));
    }
}
