// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts;

/// <summary>Which types can be together (T16.18.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-240")]
[Requirement("FR-CHM-241")]
[Requirement("FR-CHM-242")]
[Requirement("FR-CHM-243")]
[Requirement("FR-CHM-244")]
[Requirement("FR-CHM-246")]
[Requirement("TR-CHM-017")]
public sealed class ChartCombinationRulesTests
{
    [TestMethod]
    [DataRow(ChartType.ClusteredColumn3D, ChartType.ClusteredColumn3D, AxisGroup.Primary, null)]
    [DataRow(ChartType.ClusteredColumn3D, ChartType.Line, AxisGroup.Primary, ChartCombinationRule.Mixed2DAnd3D)]
    [DataRow(ChartType.ClusteredColumn, ChartType.Area3D, AxisGroup.Primary, ChartCombinationRule.Mixed2DAnd3D)]
    [DataRow(ChartType.ClusteredColumn, ChartType.Waterfall, AxisGroup.Primary, ChartCombinationRule.ExtendedNotCombinable)]
    [DataRow(ChartType.Bubble, ChartType.Bubble, AxisGroup.Primary, null)]
    [DataRow(ChartType.Bubble, ChartType.ScatterWithMarkers, AxisGroup.Primary, ChartCombinationRule.TypeNotCombinable)]
    [DataRow(ChartType.ClusteredColumn, ChartType.Contour, AxisGroup.Primary, ChartCombinationRule.TypeNotCombinable)]
    [DataRow(ChartType.Pie, ChartType.Pie, AxisGroup.Primary, null)]
    [DataRow(ChartType.Pie, ChartType.Doughnut, AxisGroup.Primary, ChartCombinationRule.AxesNotCombinable)]
    [DataRow(ChartType.ClusteredColumn, ChartType.Pie, AxisGroup.Primary, ChartCombinationRule.AxesNotCombinable)]
    [DataRow(ChartType.Radar, ChartType.RadarWithMarkers, AxisGroup.Primary, null)]
    [DataRow(ChartType.Radar, ChartType.Line, AxisGroup.Primary, ChartCombinationRule.AxesNotCombinable)]
    [DataRow(ChartType.ClusteredColumn, ChartType.HighLowClose, AxisGroup.Secondary, null)]
    [DataRow(ChartType.ClusteredColumn, ChartType.HighLowClose, AxisGroup.Primary, ChartCombinationRule.TypeNotCombinable)]
    [DataRow(ChartType.Line, ChartType.HighLowClose, AxisGroup.Secondary, ChartCombinationRule.TypeNotCombinable)]
    [DataRow(ChartType.ClusteredColumn, ChartType.Line, AxisGroup.Primary, null)]
    [DataRow(ChartType.ClusteredColumn, ChartType.Line, AxisGroup.Secondary, null)]
    [DataRow(ChartType.ClusteredColumn, ChartType.StackedColumn, AxisGroup.Secondary, null)]
    [DataRow(ChartType.ClusteredColumn, ChartType.StackedColumn, AxisGroup.Primary, ChartCombinationRule.TooManyAxisGroups)]
    [DataRow(ChartType.ClusteredColumn, ChartType.ScatterWithMarkers, AxisGroup.Secondary, null)]
    [DataRow(ChartType.ClusteredColumn, ChartType.ScatterWithMarkers, AxisGroup.Primary, ChartCombinationRule.AxesNotCombinable)]
    public void EveryRule_HasBothAnswers(ChartType existing, ChartType requested, AxisGroup axisGroup, ChartCombinationRule? expected)
    {
        Chart chart = DataCharts.New(existing);
        long version = chart.Presentation!.Version;
        Assert.AreEqual(expected is null, ChartTypes.CanCombine(chart, requested, axisGroup));
        Assert.AreEqual(expected, ChartCombinationRules.Find([.. chart.PlotArea.GroupList], ChartPresets.Find(requested)!.CreateGroup(), axisGroup)?.Rule);
        Assert.AreEqual(version, chart.Presentation.Version);
    }

    [TestMethod]
    public void CanCombine_SaysWhatTheEditDoes()
    {
        ChartType[] types =
        [
            ChartType.ClusteredColumn, ChartType.ClusteredColumn3D, ChartType.Line, ChartType.Line3D, ChartType.Area, ChartType.Area3D, ChartType.Pie, ChartType.Pie3D, ChartType.PieOfPie,
            ChartType.Doughnut, ChartType.Radar, ChartType.ScatterWithMarkers, ChartType.HighLowClose, ChartType.Contour, ChartType.Surface3D, ChartType.Bubble,
        ];
        foreach (ChartType existing in types)
        {
            // Without a sheet: the first series stays, so that the second one meets it.
            Chart chart = DataCharts.New(existing);
            ChartSeries moving = chart.Data.AddSeries("Moving", [1, 2]);
            foreach (ChartType requested in types)
            {
                foreach (AxisGroup axisGroup in Enum.GetValues<AxisGroup>())
                {
                    bool canCombine = ChartTypes.CanCombine(chart, requested, axisGroup);
                    bool isDone = true;
                    try
                    {
                        moving.SetType(requested, axisGroup);
                        Assert.AreEqual(axisGroup, ChartTypes.GetTraits(requested).HasAxes ? moving.Group.AxisGroup : axisGroup);
                    }
                    catch (ChartCombinationException error)
                    {
                        isDone = false;
                        Assert.AreEqual(requested, error.Requested);
                    }

                    Assert.AreEqual(canCombine, isDone, existing + " with " + requested + " " + axisGroup);
                    moving.SetType(existing);
                }
            }
        }
    }

    [TestMethod]
    public void Refusal_NamesTheRule_AndChangesNothing()
    {
        Chart chart = DataCharts.New();
        long version = chart.Presentation!.Version;
        string references = DataCharts.Refs(chart);

        ChartCombinationException error = Assert.ThrowsExactly<ChartCombinationException>(() => chart.Series[0].SetType(ChartType.Pie));

        Assert.AreEqual((ChartCombinationRule.AxesNotCombinable, ChartType.Pie, (ChartGroupKind?)ChartGroupKind.Bar), (error.Rule, error.Requested, error.Conflicting));
        Assert.AreEqual((version, references, 1), (chart.Presentation.Version, DataCharts.Refs(chart), chart.PlotArea.Groups.Count));
        Assert.IsFalse(ChartTypes.CanCombine(chart, ChartType.Combination));
        Assert.IsFalse(ChartTypes.CanCombine(chart, ChartType.VolumeHighLowClose));
    }
}
