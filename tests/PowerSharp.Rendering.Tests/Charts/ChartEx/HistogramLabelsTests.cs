// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-127")]
[Requirement("FR-CHR-128")]
public sealed class HistogramLabelsTests
{
    private static readonly double[] s_values = [10, 15, 20, 20, 25, 30, 31, 40];

    private static string Labels(HistogramBinningSpec spec, string? code = null)
    {
        return string.Join('|', HistogramLabels.Get(ChartMath.ComputeHistogramBins(s_values, spec), spec.Closure, code));
    }

    [TestMethod]
    public void Get_Intervals_HaveBracketsAtTheClosedEnds()
    {
        Assert.AreEqual("[10, 20]|(20, 30]|(30, 40]", Labels(new HistogramBinningSpec { BinWidth = 10 }));
        Assert.AreEqual("[10, 20)|[20, 30)|[30, 40]", Labels(new HistogramBinningSpec { BinWidth = 10, Closure = BinIntervalClosure.Left }));
    }

    [TestMethod]
    public void Get_Limits_HaveSigns()
    {
        var spec = new HistogramBinningSpec { BinWidth = 10, Underflow = new BinLimit(BinLimitKind.Value, 15), Overflow = new BinLimit(BinLimitKind.Value, 30) };

        Assert.AreEqual("≤ 15|(15, 25]|(25, 30]|> 30", Labels(spec));
    }

    [TestMethod]
    public void Get_FormatOfTheAxis_IsUsed()
    {
        Assert.AreEqual("[10.0, 20.0]|(20.0, 30.0]|(30.0, 40.0]", Labels(new HistogramBinningSpec { BinWidth = 10 }, "0.0"));
    }

    // 10 + 3 * 0.1 is not 10.3 in binary numbers.
    [TestMethod]
    public void Get_SumsOfWidths_HaveNoNoise()
    {
        HistogramBins bins = ChartMath.ComputeHistogramBins([10, 10.3], new HistogramBinningSpec { BinWidth = 0.1 });

        ChartTestDeck.AssertItems("[10, 10.1]|(10.1, 10.2]|(10.2, 10.3]", HistogramLabels.Get(bins, BinIntervalClosure.Right));
    }

    [TestMethod]
    public void Adapt_ByCategory_AddsUpInTheOrderOfTheData()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Histogram, [1, 2, 3, null, 5], ExtendedTestChart.Level("b,a,b,c,a"));
        ((HistogramBinning)chart.Series[0].Extended!).Mode = HistogramBinMode.ByCategory;

        ChartFamilyContext context = ExtendedTestChart.NewContext(deck, chart);

        ChartTestDeck.AssertItems("4|7|0", context.Group.Series[0].Values.ToArray());
        ChartTestDeck.AssertItems("b|a|c", context.Input.Categories);
    }
}
