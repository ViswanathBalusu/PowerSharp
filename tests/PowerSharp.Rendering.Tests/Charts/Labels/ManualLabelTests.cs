// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.17.03: labels that were moved or have a size.</summary>
[TestClass]
public sealed class ManualLabelTests
{
    // A tenth of the chart is 50 and 30 points. The offset of a negative column is mirrored, as measured in PowerPoint.
    [TestMethod]
    public void Place_Offset_IsAShareOfTheChart()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), -10, 10);
        DataLabelSettings labels = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 5, -5));
        foreach (int point in new[] { 0, 1 })
        {
            DataLabel label = labels.GetOrCreateLabel(point);
            label.ShowValue = true;
            label.Layout = new ManualLayout(LayoutTarget.Outer, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, 0.1, 0.1, null, null);
        }

        Assert.AreEqual("5@194.5,102|-5@392,183", LabelTestChart.List(LabelTestChart.Place(deck, group)));
    }

    [TestMethod]
    public void Place_FarAway_StaysInTheChart()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        DataLabel label = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 5)).GetOrCreateLabel(0);
        label.ShowValue = true;
        label.Layout = new ManualLayout(LayoutTarget.Outer, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, 0.9, -0.9, null, null);

        Assert.AreEqual("5@489,0", LabelTestChart.List(LabelTestChart.Place(deck, group)));
    }

    // The box is 60 by 45 points large: 54 points for lines of at most ten characters.
    [TestMethod]
    public void Place_OwnSize_BreaksTheText()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        ChartSeries series = ChartTestDeck.AddSeries(group, 0, "five words are in here", 5);
        DataLabel label = series.GetOrCreateDataLabels().GetOrCreateLabel(0);
        label.ShowSeriesName = true;
        label.ReadSizeLayout = new ManualLayout(LayoutTarget.Outer, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, null, null, 0.12, 0.15);

        Rendering.Charts.PlacedDataLabel placed = LabelTestChart.Place(deck, group).Labels.Single();

        Assert.AreEqual(60, placed.Text.Bounds.Width, 0.01);
        Assert.AreEqual(45, placed.Text.Bounds.Height, 0.01);
        Assert.AreEqual(3, placed.Text.Text.LineCount);
    }
}
