// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class NiceNumbersTests
{
    private static readonly double[] s_mantissas = [1, 2, 5];

    [TestMethod]
    [DataRow(1e-9, 1e-9)]
    [DataRow(1.1e-9, 2e-9)]
    [DataRow(0.0021, 0.005)]
    [DataRow(0.3, 0.5)]
    [DataRow(0.9, 1.0)]
    [DataRow(1.0, 1.0)]
    [DataRow(2.0, 2.0)]
    [DataRow(2.0001, 5.0)]
    [DataRow(5.1, 10.0)]
    [DataRow(1234.0, 2000.0)]
    [DataRow(6e14, 1e15)]
    [DataRow(1e15, 1e15)]
    [DataRow(3e306, 5e306)]
    public void The_step_is_the_smallest_round_one_that_is_large_enough(double raw, double expected)
    {
        Assert.AreEqual(expected, NiceNumbers.StepAtLeast(raw, s_mantissas));
    }

    [TestMethod]
    public void The_next_step_follows_the_mantissas()
    {
        double step = 0.1;
        double[] steps = new double[6];
        for (int i = 0; i < steps.Length; i++)
        {
            step = NiceNumbers.NextStep(step, s_mantissas);
            steps[i] = step;
        }

        CollectionAssert.AreEqual(new[] { 0.2, 0.5, 1, 2, 5, 10 }, steps);
    }

    [TestMethod]
    [DataRow(-0.07, 0.02, -0.08, -0.06)]
    [DataRow(0.3, 0.1, 0.3, 0.3)]
    [DataRow(-0.3, 0.1, -0.3, -0.3)]
    [DataRow(87.0, 20.0, 80.0, 100.0)]
    [DataRow(-87.0, 20.0, -100.0, -80.0)]
    [DataRow(0.0, 20.0, 0.0, 0.0)]
    [DataRow(1.00000001e7, 0.5, 1e7, 10000000.5)]
    public void Bounds_round_to_multiples_of_the_unit(double value, double unit, double floor, double ceiling)
    {
        Assert.AreEqual(floor, NiceNumbers.Floor(value, unit));
        Assert.AreEqual(ceiling, NiceNumbers.Ceiling(value, unit));
    }

    [TestMethod]
    public void A_sum_with_a_binary_residue_is_a_multiple()
    {
        double sum = 0.1 + 0.2;
        Assert.AreNotEqual(0.3, sum);
        Assert.AreEqual(0.3, NiceNumbers.Ceiling(sum, 0.1));
        Assert.AreEqual(0.3, NiceNumbers.Round15(sum));
        CollectionAssert.AreEqual(new[] { 0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7 }, NiceNumbers.Ticks(0, 0.7, 0.1));
    }

    [TestMethod]
    public void Ticks_of_every_size_print_without_a_residue()
    {
        for (int exponent = -30; exponent <= 30; exponent++)
        {
            double unit = double.Parse($"2E{exponent}", System.Globalization.CultureInfo.InvariantCulture);
            double[] ticks = NiceNumbers.Ticks(-5 * unit, 5 * unit, unit);
            Assert.HasCount(11, ticks);
            for (int i = 0; i < ticks.Length; i++)
            {
                double expected = double.Parse($"{2 * (i - 5)}E{exponent}", System.Globalization.CultureInfo.InvariantCulture);
                Assert.AreEqual(expected, ticks[i], $"2E{exponent}, tick {i}");
            }
        }
    }

    [TestMethod]
    public void Ticks_stop_at_the_last_one_that_fits_and_at_the_limit()
    {
        CollectionAssert.AreEqual(new double[] { 13, 38, 63 }, NiceNumbers.Ticks(13, 77, 25));
        Assert.HasCount(NiceNumbers.MaxTicks, NiceNumbers.Ticks(0, 1e300, 1));
        Assert.IsEmpty(NiceNumbers.Ticks(0, 1, 0));
        Assert.IsEmpty(NiceNumbers.Ticks(0, 1, double.NaN));
        Assert.IsEmpty(NiceNumbers.Ticks(1, 0, 1));
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(-1.0)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public void A_step_that_is_no_step_is_refused(double step)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NiceNumbers.StepAtLeast(step, s_mantissas));
    }
}
