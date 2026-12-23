// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Web.Html5;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>Keyframes in place of samples (T30.15.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-163")]
public sealed class KeyframeReducerTests
{
    private static TrackValue[] Values(IEnumerable<double> numbers)
    {
        return [.. numbers.Select(static number => new TrackValue("n", number))];
    }

    [TestMethod]
    public void AStraightLine_KeepsItsEnds()
    {
        double[] times = [.. Enumerable.Range(0, 61).Select(static i => i / 60.0)];
        CollectionAssert.AreEqual((int[])[0, 60], KeyframeReducer.Reduce(times, Values(times.Select(static t => 100 * t)), 0.5).ToArray());
    }

    [TestMethod]
    [DataRow(0.5)]
    [DataRow(5.0)]
    [DataRow(0.01)]
    public void ACurve_StaysWithinTheTolerance(double tolerance)
    {
        double[] times = [.. Enumerable.Range(0, 121).Select(static i => i / 120.0)];
        double[] numbers = [.. times.Select(static t => (300 * Math.Sin(7 * t)) + (40 * t * t))];

        int[] kept = [.. KeyframeReducer.Reduce(times, Values(numbers), tolerance)];

        Assert.AreEqual(0, kept[0]);
        Assert.AreEqual(120, kept[^1]);
        Assert.IsLessThan(121, kept.Length);
        for (int k = 1; k < kept.Length; k++)
        {
            Assert.IsGreaterThan(kept[k - 1], kept[k]);
            (double t0, double t1, double v0, double v1) = (times[kept[k - 1]], times[kept[k]], numbers[kept[k - 1]], numbers[kept[k]]);
            for (int i = kept[k - 1]; i <= kept[k]; i++)
            {
                Assert.AreEqual(numbers[i], v0 + ((v1 - v0) * (times[i] - t0) / (t1 - t0)), tolerance + 1e-9);
            }
        }
    }

    // Two values at one time are a jump, which stays one.
    [TestMethod]
    public void AJump_KeepsBothSides()
    {
        CollectionAssert.AreEqual((int[])[0, 1, 2, 3], KeyframeReducer.Reduce([0, 0.5, 0.5, 1], Values([0, 0, 10, 10]), 0.5).ToArray());
    }

    [TestMethod]
    public void AChangeOfTheForm_IsKept()
    {
        TrackValue[] values = [new("none"), new("none"), new("path", 1, 2), new("path", 1, 2)];
        CollectionAssert.IsSubsetOf((int[])[1, 2], KeyframeReducer.Reduce([0, 0.3, 0.6, 1], values, 0.5).ToArray());
    }

    [TestMethod]
    public void TimesThatFall_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => KeyframeReducer.Reduce([0, 0.5, 0.4], Values([0, 1, 2]), 0.5));
    }
}
