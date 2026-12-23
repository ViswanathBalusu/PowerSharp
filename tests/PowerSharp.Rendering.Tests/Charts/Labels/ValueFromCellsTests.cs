// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.16.04: texts from cells, and keys. The measures of the keys are those of PowerPoint 16.0 build 20625.</summary>
[TestClass]
public sealed class ValueFromCellsTests
{
    [TestMethod]
    public void Build_ValueFromCells_IsTheCachedTextOrNothing()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.Add(deck, new BarChartGroup(is3D: false)), 1, null, 4, 6, 8);
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        labels.ShowValueFromCells = true;
        var range = new ChartValues(ChartDimension.Values);
        range.SetContent(ChartValueContent.OfTexts("Sheet1!$D$2:$D$4", 3, ["one", null, "three"]));
        labels.LoadValueFromCellsRange(range);
        ChartTestDeck.AssertItems("one|three", LabelTestChart.Texts(series.Group));

        // PowerPoint keeps the separator of a cell without a text.
        labels.ShowValue = true;
        ChartTestDeck.AssertItems("one, 4|, 6|three, 8", LabelTestChart.Texts(series.Group));

        labels.LoadValueFromCellsRange(null);
        ChartTestDeck.AssertItems("4|6|8", LabelTestChart.Texts(series.Group));
    }

    // The key is 0.45 lines large, 0.225 lines and 3.75 points from the left; with it the label is 0.9 lines and 3 points wider. A line is 12 points high.
    [TestMethod]
    public void Place_LegendKey_IsBeforeTheText()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.Add(deck, new BarChartGroup(is3D: false)), 1, null, 5);
        LabelTestChart.ShowValues(series, DataLabelPosition.OutsideEnd).ShowLegendKey = true;

        PlacedDataLabel label = LabelTestChart.Place(deck, series.Group).Labels.Single();

        // The column is around 250 and ends at 150; the label is 13.8 + 11 wide.
        ChartTestDeck.AssertRect(label.Text.Bounds, 250 - 12.4 + 13.8, 132, 11, 15);
        ChartTestDeck.AssertRect(label.Key!.Value, 250 - 12.4 + 2.7 + 3.75, 139.5 - 2.7, 5.4, 5.4);
    }

    [TestMethod]
    public void Build_KeyWithoutAText_IsNothing()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.Add(deck, new BarChartGroup(is3D: false)), 1, null, 5);
        series.GetOrCreateDataLabels().ShowLegendKey = true;

        Assert.IsNull(ChartRenderInputBuilder.Build(series.Chart).Groups[0].Series[0].Labels);
    }
}
