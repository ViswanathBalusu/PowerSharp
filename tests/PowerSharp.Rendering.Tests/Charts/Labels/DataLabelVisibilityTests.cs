// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.16.05: which points have a label.</summary>
[TestClass]
public sealed class DataLabelVisibilityTests
{
    [TestMethod]
    public void Build_BlankAndDeleted_HaveNone()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.Add(deck, new BarChartGroup(is3D: false)), 1, null, 1, null, 3, 4);
        LabelTestChart.ShowValues(series).GetOrCreateLabel(2).IsDeleted = true;
        ChartTestDeck.AssertItems("1|4", LabelTestChart.Texts(series.Group));

        series.DataLabels!.IsDeleted = true;
        ChartTestDeck.AssertItems(string.Empty, LabelTestChart.Texts(series.Group));
    }

    [TestMethod]
    public void Place_BeyondTheAxis_DependsOnTheChart()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.Add(deck, new LineChartGroup(is3D: false), 2, 10), null, 1, 1, 5, 12);
        _ = LabelTestChart.ShowValues(series);

        series.Chart.ShowDataLabelsOverMaximum = true;
        ChartTestDeck.AssertItems("1|5|12", LabelTestChart.Place(deck, series.Group).Labels.Select(static label => label.Text.Text.Input.Text));

        series.Chart.ShowDataLabelsOverMaximum = false;
        ChartTestDeck.AssertItems("5", LabelTestChart.Place(deck, series.Group).Labels.Select(static label => label.Text.Text.Input.Text));
    }

    [TestMethod]
    public void Build_Surface_HasNone()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.Add(deck, new SurfaceChartGroup(is3D: false)), 1, null, 1, 2);
        _ = LabelTestChart.ShowValues(series);

        ChartTestDeck.AssertItems(string.Empty, LabelTestChart.Texts(series.Group));
    }
}
