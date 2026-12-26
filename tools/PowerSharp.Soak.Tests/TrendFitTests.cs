// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Soak.Tests;

/// <summary>The trend of a soak run and its judgement (T35.10.01, NFR-NFR-150), on samples of the test.</summary>
[TestClass]
public sealed class TrendFitTests
{
    private const long Megabyte = 1024 * 1024;

    [TestMethod]
    public void Fit_PointsOfALine_GivesTheLine()
    {
        var trend = Trend.Fit([(10, 5), (20, 7), (40, 11)]);

        Assert.AreEqual(5, trend.Start, 1e-9);
        Assert.AreEqual(11, trend.End, 1e-9);
        Assert.AreEqual(1.2, trend.Growth, 1e-9);
    }

    // The sums by hand: mean of the times 2.5, of the values 3.5, slope 7 / 5.
    [TestMethod]
    public void Fit_ScatteredPoints_GivesTheLeastSquares()
    {
        var trend = Trend.Fit([(1, 1), (2, 3), (3, 5), (4, 5)]);

        Assert.AreEqual(3.5 - (1.5 * 1.4), trend.Start, 1e-9);
        Assert.AreEqual(3.5 + (1.5 * 1.4), trend.End, 1e-9);
    }

    [TestMethod]
    public void Fit_OneTime_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => Trend.Fit([(1, 1), (1, 2)]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Trend.Fit([]));
    }

    [TestMethod]
    [DataRow(1.00, true)]
    [DataRow(1.049, true)]
    [DataRow(1.051, false)]
    [DataRow(0.5, true)]
    public void WorkingSet_MayGrowByFivePercentAfterTheWarmUp(double factor, bool passes)
    {
        // The first hour grows tenfold, which does not count.
        var verdict = SoakVerdict.Of(Day(minute => (long)(minute < 60 ? (100 + (minute * 15)) * Megabyte : 1000 * Megabyte * (1 + ((factor - 1) * (minute - 60) / (1439 - 60))))), TimeSpan.FromHours(1));

        Assert.AreEqual(passes, verdict.Passed, string.Join('\n', verdict.Problems));
        Assert.AreEqual(factor - 1, verdict.WorkingSet.Growth, 1e-6);
    }

    /// <summary>The garbage collector makes a saw of the working set. Its teeth are not growth.</summary>
    [TestMethod]
    public void WorkingSet_ThatSwings_IsNotGrowth()
    {
        var verdict = SoakVerdict.Of(Day(static minute => (1000 + (minute % 37 * 8)) * Megabyte), TimeSpan.FromHours(1));

        Assert.IsTrue(verdict.Passed, string.Join('\n', verdict.Problems));
    }

    [TestMethod]
    public void HandlesAndThreads_HaveToBeFlat()
    {
        SoakSample[] samples = Day(static _ => 1000 * Megabyte);

        var handles = SoakVerdict.Of([.. samples.Select(static (sample, minute) => sample with { Handles = 100 + (minute / 200) })], TimeSpan.FromHours(1));
        var threads = SoakVerdict.Of([.. samples.Select(static (sample, minute) => sample with { Threads = 20 + (minute / 200) })], TimeSpan.FromHours(1));
        var noise = SoakVerdict.Of([.. samples.Select(static (sample, minute) => sample with { Threads = 20 + (minute % 3), Handles = 100 + (minute % 5) })], TimeSpan.FromHours(1));

        StringAssert.Contains(handles.Problems.Single(), "handles", StringComparison.Ordinal);
        StringAssert.Contains(threads.Problems.Single(), "threads", StringComparison.Ordinal);
        Assert.IsTrue(noise.Passed);
    }

    [TestMethod]
    public void RunWithoutWorkOrSamples_Fails()
    {
        SoakSample[] samples = Day(static _ => 1000 * Megabyte);

        Assert.IsFalse(SoakVerdict.Of([.. samples.Select(static sample => sample with { Rounds = 3 })], TimeSpan.FromHours(1)).Passed);
        Assert.IsFalse(SoakVerdict.Of(samples[..65], TimeSpan.FromHours(1)).Passed);
    }

    private static SoakSample[] Day(Func<int, long> workingSet)
    {
        return [.. Enumerable.Range(0, 24 * 60).Select(minute => new SoakSample(TimeSpan.FromMinutes(minute), workingSet(minute), 100 * Megabyte, 100, 20, minute * 4))];
    }
}
