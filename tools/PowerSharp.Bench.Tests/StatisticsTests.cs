// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class StatisticsTests
{
    private static double[] Around(double center)
    {
        return [.. Enumerable.Range(0, 20).Select(i => center * (1 + (((i % 5) - 2) * 0.005)))];
    }

    [TestMethod]
    public void MedianAndPercentile_OfKnownValues()
    {
        double[] values = [5, 1, 4, 2, 3];

        Assert.AreEqual(3.0, Statistics.Median(values));
        Assert.AreEqual(4.8, Statistics.Percentile(values, 0.95), 1e-9);
        Assert.AreEqual(2.5, Statistics.Median([1, 2, 3, 4]));
        Assert.AreEqual(0.0, Statistics.CoefficientOfVariation([7, 7, 7]));
        Assert.AreEqual(Math.Sqrt(2) / 2, Statistics.CoefficientOfVariation([1, 3]), 1e-9);
    }

    [TestMethod]
    public void Bootstrap_IsDeterministicAndContainsTheRatio()
    {
        double[] baseline = Around(10);
        double[] candidate = Around(12);

        (double lower, double upper) = Statistics.BootstrapRatioInterval(baseline, candidate);

        Assert.AreEqual((lower, upper), Statistics.BootstrapRatioInterval(baseline, candidate));
        Assert.IsGreaterThan(1.1, lower);
        Assert.IsLessThan(1.3, upper);
    }

    [TestMethod]
    [DataRow(12.0, 1000L, ComparisonVerdict.Regression)]
    [DataRow(8.0, 1000L, ComparisonVerdict.Improvement)]
    [DataRow(10.5, 1000L, ComparisonVerdict.Unchanged)]
    [DataRow(10.0, 1021L, ComparisonVerdict.Regression)]
    [DataRow(10.0, 1020L, ComparisonVerdict.Unchanged)]
    [DataRow(10.0, 900L, ComparisonVerdict.Improvement)]
    public void Compare_Classifies(double median, long allocated, ComparisonVerdict expected)
    {
        ComparisonEntry entry = Comparer.Compare(Fake.Run(Fake.Result("a", Around(10))), Fake.Run(Fake.Result("a", Around(median), allocated)))[0];

        Assert.AreEqual(expected, entry.Verdict);
        Assert.AreEqual(allocated - 1000, entry.AllocationDelta);
    }

    [TestMethod]
    public void Compare_ChangedInputNewAndMissing()
    {
        BenchmarkRun baseline = Fake.Run(Fake.Result("b", Around(10)), Fake.Result("c", Around(10)));
        BenchmarkRun candidate = Fake.Run(Fake.Result("b", Around(20), hash: "bb"), Fake.Result("a", Around(10)));

        IReadOnlyList<ComparisonEntry> entries = Comparer.Compare(baseline, candidate);

        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, entries.Select(entry => entry.Id).ToArray());
        CollectionAssert.AreEqual(
            new[] { ComparisonVerdict.NewBaseline, ComparisonVerdict.NewBaseline, ComparisonVerdict.Missing },
            entries.Select(entry => entry.Verdict).ToArray());
        Assert.Contains("| a | NewBaseline |", Comparer.ToMarkdown(entries));
    }
}
