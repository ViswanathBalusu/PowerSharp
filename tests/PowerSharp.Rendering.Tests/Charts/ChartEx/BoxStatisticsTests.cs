// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-131")]
[Requirement("FR-CHR-132")]
public sealed class BoxStatisticsTests
{
    // Definitions 6 and 7 of Hyndman and Fan (1996). For the values 1 to n a quantile is its own rank: (n + 1) p and (n - 1) p + 1, kept from 1 to n.
    [TestMethod]
    [DataRow(1, 1, 1, 1, 1, 1)]
    [DataRow(2, 1, 1.5, 2, 1.25, 1.75)]
    [DataRow(3, 1, 2, 3, 1.5, 2.5)]
    [DataRow(4, 1.25, 2.5, 3.75, 1.75, 3.25)]
    [DataRow(5, 1.5, 3, 4.5, 2, 4)]
    [DataRow(6, 1.75, 3.5, 5.25, 2.25, 4.75)]
    [DataRow(7, 2, 4, 6, 2.5, 5.5)]
    [DataRow(8, 2.25, 4.5, 6.75, 2.75, 6.25)]
    [DataRow(9, 2.5, 5, 7.5, 3, 7)]
    [DataRow(10, 2.75, 5.5, 8.25, 3.25, 7.75)]
    public void Compute_OneToN_HasTheQuartilesOfTheTable(int n, double exclusiveLower, double median, double exclusiveUpper, double inclusiveLower, double inclusiveUpper)
    {
        double[] values = [.. Enumerable.Range(1, n).Select(static i => (double)i).Reverse()];

        BoxStatistics exclusive = ChartMath.ComputeBoxStatistics(values, QuartileMethod.Exclusive);
        BoxStatistics inclusive = ChartMath.ComputeBoxStatistics(values, QuartileMethod.Inclusive);

        Assert.AreEqual((exclusiveLower, median, exclusiveUpper), (exclusive.LowerQuartile, exclusive.Median, exclusive.UpperQuartile));
        Assert.AreEqual((inclusiveLower, median, inclusiveUpper), (inclusive.LowerQuartile, inclusive.Median, inclusive.UpperQuartile));
        Assert.AreEqual((n, (n + 1) / 2.0), (exclusive.Count, exclusive.Mean));
    }

    // Quartiles 3.5 and 9.5: values below -5.5 and above 18.5 are outliers.
    [TestMethod]
    public void Compute_Outliers_AreBeyondTheWhiskers()
    {
        BoxStatistics box = ChartMath.ComputeBoxStatistics([2, 5, 6, 7, 8, 9, 10, 30, -20, double.NaN], QuartileMethod.Exclusive);

        Assert.AreEqual((9, 3.5, 7.0, 9.5), (box.Count, box.LowerQuartile, box.Median, box.UpperQuartile));
        Assert.AreEqual((2.0, 10.0), (box.LowerWhisker, box.UpperWhisker));
        Assert.AreEqual(57 / 9.0, box.Mean, 1e-12);
        ChartTestDeck.AssertItems("5|6|7|8|9", box.InnerPoints);
        ChartTestDeck.AssertItems("-20|30", box.Outliers);
    }

    [TestMethod]
    public void Compute_NoValues_HasNoNumbers()
    {
        BoxStatistics box = ChartMath.ComputeBoxStatistics([double.NaN], QuartileMethod.Inclusive);

        Assert.AreEqual(0, box.Count);
        Assert.IsTrue(double.IsNaN(box.Median));
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => ChartMath.ComputeBoxStatistics([1], (QuartileMethod)9));
    }
}
