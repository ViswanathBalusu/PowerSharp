// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Model;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Extended;

/// <summary>What extended charts cannot have (T16.14.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-217")]
[Requirement("FR-CHM-220")]
public sealed class ExtendedChartRulesTests
{
    [TestMethod]
    [DataRow(ExtendedChartLayout.Treemap)]
    [DataRow(ExtendedChartLayout.Sunburst)]
    [DataRow(ExtendedChartLayout.Histogram)]
    [DataRow(ExtendedChartLayout.Pareto)]
    [DataRow(ExtendedChartLayout.BoxWhisker)]
    [DataRow(ExtendedChartLayout.Waterfall)]
    [DataRow(ExtendedChartLayout.Funnel)]
    [DataRow(ExtendedChartLayout.RegionMap)]
    public void WhatOnlyClassicChartsHave_IsRejected(ExtendedChartLayout layout)
    {
        Chart chart = ChartFixtures.NewChart(ChartKind.Extended);
        ChartSeries series = chart.AddGroup(new ExtendedChartGroup(layout)).AddSeries(0, points: 2);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => series.AddTrendline(TrendlineType.Linear));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => series.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, 1));
        Assert.AreEqual(ChartCombinationRule.ExtendedNotCombinable, Assert.ThrowsExactly<ChartCombinationException>(() => ExtendedChartRules.RequireSecondaryAxis(series)).Rule);
        Assert.AreEqual(
            (ChartCombinationRule.ExtendedNotCombinable, ChartType.ClusteredColumn, ChartGroupKind.Extended),
            Assert.ThrowsExactly<ChartCombinationException>(() => ExtendedChartRules.RequireSameLayout(chart, ChartType.ClusteredColumn)) is { } error ? (error.Rule, error.Requested, error.Conflicting!.Value) : default);
        ChartType other = layout == ExtendedChartLayout.Funnel ? ChartType.Treemap : ChartType.Funnel;
        _ = Assert.ThrowsExactly<ChartCombinationException>(() => ExtendedChartRules.RequireSameLayout(chart, other));
        ExtendedChartRules.RequireSameLayout(chart, series.Type);
    }

    [TestMethod]
    public void AClassicChart_TakesNoExtendedSeries()
    {
        Chart chart = ChartFixtures.NewChart();
        ExtendedChartRules.RequireSameLayout(chart, ChartType.ClusteredColumn);
        ChartSeries series = chart.AddGroup(new BarChartGroup(false)).AddSeries(0);
        ExtendedChartRules.RequireSecondaryAxis(series);
        _ = Assert.ThrowsExactly<ChartCombinationException>(() => ExtendedChartRules.RequireSameLayout(chart, ChartType.Pareto));
    }

    [TestMethod]
    public void ARemovedParetoSeries_TakesItsLineAlong()
    {
        Chart chart = ChartExText.Load(ChartExText.Space(ChartExText.Series("clusteredColumn") + "<cx:series layoutId=\"paretoLine\" ownerIdx=\"0\"/>"));
        ChartSeries series = chart.Series.Single();
        Assert.IsTrue(series.Group.SeriesList.DetachItem(series));
        Assert.DoesNotContain("<cx:series", ChartExText.Write(chart));
    }
}
