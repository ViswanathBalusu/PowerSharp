// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts;

[TestClass]
public sealed class ChartSpecTests
{
    private static string Json(ChartSpec spec)
    {
        return JsonSerializer.Serialize(spec, ChartSerialization.Spec);
    }

    [TestMethod]
    [DataRow(ChartType.ClusteredColumn)]
    [DataRow(ChartType.StackedBar)]
    [DataRow(ChartType.LineWithMarkers)]
    [DataRow(ChartType.Area)]
    [DataRow(ChartType.Pie)]
    [DataRow(ChartType.Doughnut)]
    [DataRow(ChartType.ScatterWithMarkers)]
    [DataRow(ChartType.Bubble)]
    [DataRow(ChartType.Radar)]
    [DataRow(ChartType.HighLowClose)]
    [DataRow(ChartType.Surface3D)]
    public void OneChartOfEachFamilyRoundTripsThroughJson(ChartType type)
    {
        Chart source = DataCharts.New(type);
        _ = source.SetTitle("Sales");
        _ = source.ShowLegend(LegendPosition.Bottom);
        source.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;
        if (source.PlotArea.GetAxis(AxisRole.PrimaryValue) is { } axis)
        {
            _ = axis.SetTitle("Units");
            axis.Scaling = axis.Scaling with { Minimum = 0, Maximum = 500 };
            axis.NumberFormat = new AxisNumberFormat("#,##0", false);
        }

        source.Series[0].SetValues([.. Enumerable.Range(1, source.Series[0].Values.PointCount).Select(static i => (double?)(i * 10))]);
        ChartSpec spec = source.ToSpec();
        ChartSpec read = JsonSerializer.Deserialize(Json(spec), ChartSerialization.Spec)!;
        Assert.AreEqual(Json(spec), Json(read));

        // A new chart of the type takes everything over.
        Chart target = DataCharts.New(type);
        read.Apply(target);
        Assert.AreEqual(Json(spec), Json(target.ToSpec()));
        Assert.AreEqual(type, target.Type);
    }

    [TestMethod]
    public void WhatIsLeftOutStays()
    {
        Chart chart = DataCharts.Small();
        _ = chart.SetTitle("Kept");
        new ChartSpec { Legend = ChartSpecLegend.None }.Apply(chart);
        Assert.AreEqual("Kept", chart.GetEffectiveTitle());
        Assert.IsNull(chart.Legend);
        Assert.AreEqual(2, chart.Series.Count);
    }

    [TestMethod]
    public void CombinationKeepsTheSeriesTypes()
    {
        Chart chart = DataCharts.Small();
        chart.Series[1].SetType(ChartType.Line, AxisGroup.Secondary);
        ChartSpec spec = chart.ToSpec();
        Assert.AreEqual(ChartType.Combination, spec.Type);
        Chart target = DataCharts.Small();
        spec.Apply(target);
        CollectionAssert.AreEqual(new[] { ChartType.ClusteredColumn, ChartType.Line }, target.Series.Select(static series => series.Type).ToArray());
        Assert.AreEqual(AxisGroup.Secondary, target.Series[1].Group.AxisGroup);
    }

    [TestMethod]
    public void NumberFormatReachesTheValues()
    {
        Chart chart = DataCharts.Small();
        new ChartSpec { NumberFormat = "0.00" }.Apply(chart);
        Assert.AreEqual("0.00", chart.Series[1].Values.FormatCode);
    }
}
