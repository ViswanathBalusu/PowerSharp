// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-125")]
[Requirement("FR-CHR-126")]
[Requirement("FR-CHR-129")]
public sealed class HistogramBinnerTests
{
    private static readonly double[] s_values = [10, 15, 20, 20, 25, 30, 31, 40];

    private static string List(HistogramBins bins)
    {
        return string.Join('|', bins.Bins.Select(static bin => FormattableString.Invariant($"{Math.Round(bin.Start, 6)}-{Math.Round(bin.End, 6)}:{bin.Count}")));
    }

    // A value on the edge of two bins belongs to the lower one when the right ends are closed, and to the upper one else.
    [TestMethod]
    [DataRow(BinIntervalClosure.Right, "10-20:4|20-30:2|30-40:2")]
    [DataRow(BinIntervalClosure.Left, "10-20:2|20-30:3|30-40:3")]
    public void Compute_BinWidth_PutsEdgesOnTheClosedSide(BinIntervalClosure closure, string expected)
    {
        Assert.AreEqual(expected, List(ChartMath.ComputeHistogramBins(s_values, new HistogramBinningSpec { BinWidth = 10, Closure = closure })));
    }

    [TestMethod]
    public void Compute_BinCount_DividesTheRange()
    {
        HistogramBins bins = ChartMath.ComputeHistogramBins([.. Enumerable.Range(0, 11).Select(static i => (double)i)], new HistogramBinningSpec { BinCount = 5 });

        Assert.AreEqual("0-2:3|2-4:2|4-6:2|6-8:2|8-10:2", List(bins));
        Assert.AreEqual(2.0, bins.BinWidth);
    }

    // The deviation of 1 to 27 is the root of 27 * 28 / 12 = 63, and the cube root of their number is 3: 3.5 * 7.937 / 3 = 9.26, or 9.3 on two digits.
    [TestMethod]
    public void Compute_Automatic_HasTheWidthOfScott()
    {
        HistogramBins bins = ChartMath.ComputeHistogramBins([.. Enumerable.Range(1, 27).Select(static i => (double)i)], new HistogramBinningSpec());

        Assert.AreEqual(9.3, bins.BinWidth);
        Assert.AreEqual("1-10.3:10|10.3-19.6:9|19.6-28.9:8", List(bins));
    }

    [TestMethod]
    public void Compute_EqualValues_HaveOneBin()
    {
        Assert.AreEqual("7-12:3", List(ChartMath.ComputeHistogramBins([7, 7, 7], new HistogramBinningSpec())));
        Assert.IsEmpty(ChartMath.ComputeHistogramBins([double.NaN, double.PositiveInfinity], new HistogramBinningSpec()).Bins);
    }

    [TestMethod]
    public void Compute_Limits_CollectWhatIsBeyondThem()
    {
        var spec = new HistogramBinningSpec { BinWidth = 10, Underflow = new BinLimit(BinLimitKind.Value, 15), Overflow = new BinLimit(BinLimitKind.Value, 30) };

        HistogramBins bins = ChartMath.ComputeHistogramBins(s_values, spec);

        Assert.AreEqual("10-15:2|15-25:3|25-30:1|30-40:2", List(bins));
        ChartTestDeck.AssertItems("Underflow|Interval|Interval|Overflow", bins.Bins.Select(static bin => bin.Kind));
    }

    // The mean of -100, 26 zeros and 100 is 0 and the deviation the root of 20000 / 27 = 27.2: the limits are 82 to both sides.
    [TestMethod]
    public void Compute_AutomaticLimits_AreThreeDeviationsFromTheMean()
    {
        var automatic = new BinLimit(BinLimitKind.Automatic, 0);

        HistogramBins bins = ChartMath.ComputeHistogramBins([-100, .. new double[26], 100], new HistogramBinningSpec { BinWidth = 100, Underflow = automatic, Overflow = automatic });

        Assert.AreEqual("-100--82:1|-82-18:26|18-82:0|82-100:1", List(bins));
    }

    [TestMethod]
    public void Compute_TooManyBins_WidensThem()
    {
        HistogramBins bins = ChartMath.ComputeHistogramBins([0, 1, 1_000_000], new HistogramBinningSpec { BinWidth = 1 });

        Assert.IsTrue(bins.IsClamped);
        Assert.HasCount(10_000, bins.Bins);
        Assert.AreEqual(100.0, bins.BinWidth);
        Assert.AreEqual(3, bins.Bins.Sum(static bin => bin.Count));
    }

    [TestMethod]
    public void Draw_TooManyBins_IsReported()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Histogram, [0, 1, 1_000_000]);
        ((HistogramBinning)chart.Series[0].Extended!).BinWidth = 1;

        _ = deck.Build();

        deck.Sink.AssertCodes("PS1712");
    }

    [TestMethod]
    [DataRow(0.0, 1)]
    [DataRow(-1.0, 1)]
    [DataRow(double.NaN, 1)]
    [DataRow(1.0, 0)]
    public void Compute_InvalidNumbers_Throw(double width, int count)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ChartMath.ComputeHistogramBins(s_values, new HistogramBinningSpec { BinWidth = width, BinCount = count }));
    }
}
