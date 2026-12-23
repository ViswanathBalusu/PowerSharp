// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.16.01: the order series, category, value, percentage, bubble size, and the separators, as measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
public sealed class DataLabelTextComposerTests
{
    private static ChartSeries Add(ChartTestDeck deck, string kind)
    {
        ChartGroup group = kind switch
        {
            "column" => FamilyTestChart.Add(deck, new BarChartGroup(is3D: false)),
            "scatter" => FamilyTestChart.Add(deck, new ScatterChartGroup(), categories: AxisKind.Value),
            _ => FamilyTestChart.Add(deck, new BubbleChartGroup(), categories: AxisKind.Value),
        };
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, null, 7);
        if (kind != "column")
        {
            series.XValues.SetContent(ChartTestDeck.Numbers(3));
        }

        if (kind == "bubble")
        {
            series.GetOrCreateDimension(ChartDimension.BubbleSizes).SetContent(ChartTestDeck.Numbers(9));
        }

        return series;
    }

    // Each kind with each combination of the four parts. A column has no size.
    [TestMethod]
    [DataRow("column", "C1", "")]
    [DataRow("scatter", "3", "")]
    [DataRow("bubble", "3", "9")]
    public void Build_EveryCombination_HasTheFixedOrder(string kind, string category, string size)
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = Add(deck, kind);
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        for (int flags = 0; flags < 16; flags++)
        {
            labels.ShowSeriesName = (flags & 1) != 0;
            labels.ShowCategoryName = (flags & 2) != 0;
            labels.ShowValue = (flags & 4) != 0;
            labels.ShowBubbleSize = (flags & 8) != 0;
            string[] parts = [(flags & 1) != 0 ? "S0" : "", (flags & 2) != 0 ? category : "", (flags & 4) != 0 ? "7" : "", (flags & 8) != 0 ? size : ""];

            string expected = string.Join(", ", parts.Where(static part => part.Length > 0));
            Assert.AreEqual(expected, string.Join('|', LabelTestChart.Texts(series.Group)), $"{kind} {flags}");
        }
    }

    [TestMethod]
    [DataRow("; ", "S0; 7")]
    [DataRow("\n", "S0\n7")]
    [DataRow("", "S07")]
    public void Build_Separator_IsThatOfTheFile(string separator, string expected)
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = Add(deck, "column");
        DataLabelSettings labels = LabelTestChart.ShowValues(series);
        labels.ShowSeriesName = true;
        labels.Separator = separator;

        ChartTestDeck.AssertItems(expected, LabelTestChart.Texts(series.Group));
    }

    [TestMethod]
    public void Build_NumberFormat_IsThatOfTheLabelThenOfTheData()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = Add(deck, "column");
        DataLabelSettings labels = LabelTestChart.ShowValues(series);

        labels.NumberFormat = new AxisNumberFormat("0.00", false);
        ChartTestDeck.AssertItems("7.00", LabelTestChart.Texts(series.Group));

        labels.NumberFormat = new AxisNumberFormat("0.00", true);
        ChartTestDeck.AssertItems("7", LabelTestChart.Texts(series.Group));
    }

    [TestMethod]
    public void Build_TooManyLabels_AreCutAtTheLimit()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 1, 2, 3));

        Rendering.Charts.ChartRenderInput input = Rendering.Charts.ChartRenderInputBuilder.Build(group.Chart, limits: new Rendering.Charts.ChartRenderLimits { MaxDataLabels = 2 });

        Assert.HasCount(2, input.Groups[0].Series[0].Labels!.Labels);
        Assert.IsTrue(input.IsLimited);
    }
}
