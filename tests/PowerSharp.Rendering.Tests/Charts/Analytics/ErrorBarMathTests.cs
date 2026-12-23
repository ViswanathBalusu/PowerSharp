// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Analytics;

/// <summary>T17.18.05: the amounts as they were measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
public sealed class ErrorBarMathTests
{
    // The mean is 4 and the sum of the squares of the distances 10, so the deviation is √(10 / 3).
    private static readonly double[] s_values = [2, 5, 3, 6];

    [TestMethod]
    public void Compute_Fixed_IsTheSameEverywhere()
    {
        ErrorAmounts amounts = ChartMath.ComputeErrorAmounts(s_values, new ErrorBarSpec(ErrorBarValueType.Fixed, 2));

        AssertAmounts([2, 2, 2, 2], [2, 2, 2, 2], null, amounts);
    }

    // The amount of a negative value is negative: "plus" leads away from 0.
    [TestMethod]
    public void Compute_Percentage_HasTheSignOfTheValue()
    {
        ErrorAmounts amounts = ChartMath.ComputeErrorAmounts([4, -8, double.NaN], new ErrorBarSpec(ErrorBarValueType.Percentage, 25));

        AssertAmounts([1, -2, double.NaN], [1, -2, double.NaN], null, amounts);
    }

    [TestMethod]
    public void Compute_StandardDeviation_IsAroundTheMean()
    {
        double deviation = Math.Sqrt(10.0 / 3);

        ErrorAmounts amounts = ChartMath.ComputeErrorAmounts(s_values, new ErrorBarSpec(ErrorBarValueType.StandardDeviation, 2));

        AssertAmounts([.. Enumerable.Repeat(2 * deviation, 4)], [.. Enumerable.Repeat(2 * deviation, 4)], 4, amounts);
    }

    [TestMethod]
    public void Compute_StandardError_IsAroundThePoints()
    {
        double error = Math.Sqrt(10.0 / 3) / 2;

        ErrorAmounts amounts = ChartMath.ComputeErrorAmounts(s_values, new ErrorBarSpec(ErrorBarValueType.StandardError));

        AssertAmounts([.. Enumerable.Repeat(error, 4)], [.. Enumerable.Repeat(error, 4)], null, amounts);
    }

    [TestMethod]
    [DataRow(ErrorBarValueType.StandardDeviation)]
    [DataRow(ErrorBarValueType.StandardError)]
    public void Compute_OnePoint_HasNoDeviation(ErrorBarValueType type)
    {
        ErrorAmounts amounts = ChartMath.ComputeErrorAmounts([5, double.NaN], new ErrorBarSpec(type));

        AssertAmounts([double.NaN, double.NaN], [double.NaN, double.NaN], null, amounts);
    }

    [TestMethod]
    public void Compute_Custom_OneIsForAllAndAMissingOneIsNone()
    {
        ErrorAmounts amounts = ChartMath.ComputeErrorAmounts(s_values, new ErrorBarSpec(ErrorBarValueType.Custom) { Plus = [1.5], Minus = [1, double.NaN, -2] });

        AssertAmounts([1.5, 1.5, 1.5, 1.5], [1, double.NaN, -2, double.NaN], null, amounts);
    }

    // The largest numbers have no square.
    [TestMethod]
    public void Compute_ExtremeValues_AreFinite()
    {
        ErrorAmounts amounts = ChartMath.ComputeErrorAmounts([1e300, 3e300], new ErrorBarSpec(ErrorBarValueType.StandardDeviation));

        Assert.AreEqual(Math.Sqrt(2), amounts.Plus[0] / 1e300, 1e-12);
        Assert.AreEqual(2, amounts.Center!.Value / 1e300, 1e-12);
    }

    // In a chart with shares the amounts of the file are divided by the sum of the category, and percentages are those of the share.
    [TestMethod]
    public void Compute_Shares_ChangeTheUnit()
    {
        ErrorAmounts fixedAmounts = ErrorBarMath.Compute([0.5, 1], [0.5, 0.25], new ErrorBarSpec(ErrorBarValueType.Fixed, 2), [0.1, 0.125]);
        ErrorAmounts percentages = ErrorBarMath.Compute([0.5, 1], [0.5, 0.25], new ErrorBarSpec(ErrorBarValueType.Percentage, 10), [0.1, 0.125]);

        AssertAmounts([0.2, 0.25], [0.2, 0.25], null, fixedAmounts);
        AssertAmounts([0.05, 0.025], [0.05, 0.025], null, percentages);
    }

    private static void AssertAmounts(double[] plus, double[] minus, double? center, ErrorAmounts actual)
    {
        Assert.HasCount(plus.Length, actual.Plus);
        Assert.HasCount(minus.Length, actual.Minus);
        for (int i = 0; i < plus.Length; i++)
        {
            Assert.AreEqual(plus[i], actual.Plus[i], 1e-12, $"plus {i}");
            Assert.AreEqual(minus[i], actual.Minus[i], 1e-12, $"minus {i}");
        }

        Assert.AreEqual(center.HasValue, actual.Center.HasValue);
        Assert.AreEqual(center ?? 0, actual.Center ?? 0, 1e-12);
    }
}
