// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Analytics;

/// <summary>T17.18.02.</summary>
[TestClass]
public sealed class PolynomialFitTests
{
    // Powers of 2020 up to the sixth have 20 digits, so sums of them in double precision would leave nothing of the values.
    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    public void Fit_Years_GoesThroughExactData(int order)
    {
        double[] x = [.. Enumerable.Range(2014, 12).Select(static year => (double)year)];
        double[] y = [.. x.Select(value => Polynomial(value - 2019.5, order))];

        PolynomialFit fit = PolynomialFit.Fit(x, y, order)!;

        double largest = y.Max(Math.Abs);
        foreach (double value in new[] { 2014, 2016.25, 2019.5, 2025 })
        {
            Assert.AreEqual(Polynomial(value - 2019.5, order), fit.Evaluate(value), 1e-12 * largest);
        }

        double leading = 1.0 / (order + 1);
        Assert.AreEqual(leading, fit.Coefficients[order], 1e-10 * leading);
    }

    [TestMethod]
    public void Fit_ExactLineAsAHigherOrder_HasNoRoundingErrors()
    {
        PolynomialFit fit = PolynomialFit.Fit([1, 2, 3, 4], [2, 4, 6, 8], 3)!;

        Assert.AreEqual(0, fit.Coefficients[0]);
        Assert.AreEqual(2, fit.Coefficients[1], 1e-14);
        Assert.AreEqual(0, fit.Coefficients[2]);
        Assert.AreEqual(0, fit.Coefficients[3]);
    }

    // As measured in PowerPoint: with fewer places the order is lower, and two or more are enough.
    [TestMethod]
    public void Fit_FewPlaces_LowerTheOrder()
    {
        Assert.HasCount(3, PolynomialFit.Fit([3, 4, 5], [1, 2, 4], 6)!.Coefficients);
        Assert.HasCount(2, PolynomialFit.Fit([3, 4, 4], [1, 2, 4], 6)!.Coefficients);
        Assert.IsNull(PolynomialFit.Fit([3, 3], [1, 2], 2));
    }

    [TestMethod]
    public void Fit_Intercept_IsKept()
    {
        double[] x = [1, 2, 3, 4];
        double[] y = [.. x.Select(static value => 1.5 + (2 * value) - (0.25 * value * value))];

        PolynomialFit fit = PolynomialFit.Fit(x, y, 2, 1.5)!;

        Assert.AreEqual(1.5, fit.Coefficients[0]);
        Assert.AreEqual(2, fit.Coefficients[1], 1e-13);
        Assert.AreEqual(-0.25, fit.Coefficients[2], 1e-13);
        Assert.AreEqual(1.5, fit.Evaluate(0), 1e-15);
    }

    [TestMethod]
    [DataRow(1e300)]
    [DataRow(1e-300)]
    public void Fit_ExtremeValues_StayInRange(double scale)
    {
        PolynomialFit fit = PolynomialFit.Fit([1, 2, 3], [1 * scale, 2 * scale, 4 * scale], 1)!;

        Assert.AreEqual(1.5, fit.Coefficients[1] / scale, 1e-13);
    }

    private static double Polynomial(double x, int order)
    {
        double sum = 0;
        for (int i = order; i >= 0; i--)
        {
            sum = (sum * x) + (1.0 / (i + 1));
        }

        return sum;
    }
}
