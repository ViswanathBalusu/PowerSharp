// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.16.02: the shares of a pie, as measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
public sealed class PercentageLabelTests
{
    private static ChartSeries AddPie(ChartTestDeck deck, params double?[] values)
    {
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false)), 1, null, values);
        series.GetOrCreateDataLabels().ShowPercentage = true;
        return series;
    }

    [TestMethod]
    public void Build_NegativeValue_CountsWithItsSizeAndKeepsItsSign()
    {
        using var deck = new ChartTestDeck();

        ChartTestDeck.AssertItems("40%|-20%|30%|10%", LabelTestChart.Texts(AddPie(deck, 4, -2, 3, 1).Group));
    }

    [TestMethod]
    public void Build_WholePercents_CompleteEachOtherToOneHundred()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = AddPie(deck, 1, 1, 1);

        int[] percents = [.. LabelTestChart.Texts(series.Group).Select(static text => int.Parse(text.TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture))];
        Assert.AreEqual(100, percents.Sum());

        series.DataLabels!.NumberFormat = new AxisNumberFormat("0.0%", false);
        ChartTestDeck.AssertItems("33.3%|33.3%|33.3%", LabelTestChart.Texts(series.Group));
    }

    // Without a sum there is no share, and nothing may divide by it.
    [TestMethod]
    public void Draw_ZeroTotal_HasNoWrongNumber()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = AddPie(deck, 0, 0);

        foreach (string text in LabelTestChart.Texts(series.Group))
        {
            Assert.AreEqual("0%", text);
        }

        _ = deck.Build();
    }

    [TestMethod]
    public void Build_Column_IgnoresTheRequest()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.Add(deck, new BarChartGroup(is3D: false)), 1, null, 4, 6);
        series.GetOrCreateDataLabels().ShowPercentage = true;
        ChartTestDeck.AssertItems(string.Empty, LabelTestChart.Texts(series.Group));

        series.DataLabels!.ShowValue = true;
        ChartTestDeck.AssertItems("4|6", LabelTestChart.Texts(series.Group));
    }
}
