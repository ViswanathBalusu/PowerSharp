// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class StackedRangeTests
{
    [TestMethod]
    public void Positive_and_negative_values_add_up_separately()
    {
        // Partial sums by category: 10 and -5; -20 and 15; 30 and 74.
        Assert.AreEqual(new DataRange(-20, 74), StackedRangeCalculator.Stacked([V(10, -20, 30), V(-5, 15, 44)]));
        Assert.AreEqual(new DataRange(10, 74), StackedRangeCalculator.Stacked([V(10, 20, 30), V(5, 15, 44)]));
        Assert.AreEqual(new DataRange(-74, -10), StackedRangeCalculator.Stacked([V(-10, -20, -30), V(-5, -15, -44)]));
    }

    [TestMethod]
    public void Lines_and_areas_add_positive_and_negative_values_together()
    {
        // Partial sums: 10 and 5; -20 and -5; 30 and 74. Shares: 30/40 and 20/40.
        Assert.AreEqual(new DataRange(-20, 74), StackedRangeCalculator.Stacked([V(10, -20, 30), V(-5, 15, 44)], bySign: false));
        Assert.AreEqual(new DataRange(0.5, 0.75), StackedRangeCalculator.Percent([V(30), V(-10)], bySign: false));
    }

    [TestMethod]
    public void Shares_are_of_the_sum_of_the_sizes()
    {
        Assert.AreEqual(new DataRange(-0.75, 1), StackedRangeCalculator.Percent([V(10, 5), V(-30, 5)]));
        Assert.AreEqual(new DataRange(0.25, 1), StackedRangeCalculator.Percent([V(10, 5), V(30, 5)]));
        Assert.AreEqual(new DataRange(0, 0), StackedRangeCalculator.Percent([V(0)]));
    }

    [TestMethod]
    public void Blanks_short_series_and_values_that_are_no_numbers_are_left_out()
    {
        Assert.AreEqual(new DataRange(4, 12), StackedRangeCalculator.Stacked([V(5, double.NaN, 4), V(7, double.PositiveInfinity)]));
        Assert.IsNull(StackedRangeCalculator.Stacked([V(double.NaN)]));
        Assert.IsNull(StackedRangeCalculator.Percent([]));
    }

    [TestMethod]
    public void A_sum_of_huge_values_stays_plottable()
    {
        Assert.AreEqual(new DataRange(1e307, 1e307), StackedRangeCalculator.Stacked([V(1e307), V(1e307), V(1e307)]));
    }

    private static ReadOnlyMemory<double> V(params double[] values)
    {
        return values;
    }
}
