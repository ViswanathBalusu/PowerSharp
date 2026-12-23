// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Analytics;

/// <summary>T17.18.01, T17.18.07: the fits against numbers that were computed with 60 digits. Which R² a type has was measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
public sealed class TrendlineMathTests
{
    private static readonly double[] s_x = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly double[] s_y = [2.1, 3.9, 4.2, 6.8, 7.1, 8.9, 8.2, 9.7];

    [TestMethod]
    public void FitTrendline_ReferenceData_AgreesToNineDigits()
    {
        string file = PowerSharp.Tests.Diagnostics.RepositoryFiles.Path("tests/PowerSharp.Rendering.Tests/Charts/Analytics/Reference/trendline-reference.json");
        using var reference = JsonDocument.Parse(File.ReadAllText(file));
        int count = 0;
        foreach (JsonElement item in reference.RootElement.GetProperty("fits").EnumerateArray())
        {
            JsonElement data = reference.RootElement.GetProperty("data").GetProperty(item.GetProperty("data").GetString()!);
            var spec = new TrendlineSpec(Enum.Parse<TrendlineType>(item.GetProperty("type").GetString()!, ignoreCase: true))
            {
                Order = item.GetProperty("order").GetInt32(),
                Intercept = item.GetProperty("intercept").ValueKind == JsonValueKind.Null ? null : item.GetProperty("intercept").GetDouble(),
            };

            TrendlineFit fit = ChartMath.FitTrendline(Numbers(data.GetProperty("x")), Numbers(data.GetProperty("y")), spec)!;

            double[] expected = [.. item.GetProperty("coefficients").EnumerateArray().Select(static text => Parse(text.GetString()!))];
            Assert.HasCount(expected.Length, fit.Coefficients);
            string name = $"{item.GetProperty("data")} {spec.Type} {spec.Order} {spec.Intercept}";
            for (int i = 0; i < expected.Length; i++)
            {
                AssertRelative(expected[i], fit.Coefficients[i], 1e-9, $"{name} coefficient {i}");
            }

            // A factor below the smallest number is 0, and PowerPoint, too, writes "y = 0x^…" with an R² of 0 then.
            double rSquared = spec.Type == TrendlineType.Power && fit.Coefficients[0] == 0 ? 0 : Parse(item.GetProperty("rSquared").GetString()!);
            AssertRelative(rSquared, fit.RSquared!.Value, 1e-9, name + " R²");
            count++;
        }

        Assert.AreEqual(57, count);
    }

    [TestMethod]
    public void FitTrendline_MovingAverage_IsTheMeanOfTheValuesInTheWindow()
    {
        // Measured: a blank counts as a point of the window but not of the mean.
        FittedTrendline fit = TrendlineMath.Fit([1, 2, 3, 4, 5, 6], [2, double.NaN, 4, 7, double.NaN, 9], new TrendlineSpec(TrendlineType.MovingAverage))!;

        ChartTestDeck.AssertItems("(2, 2)|(3, 4)|(4, 5.5)|(5, 7)|(6, 9)", fit.Points.Select(static point => FormattableString.Invariant($"({point.X}, {point.Y})")));
        Assert.IsNull(fit.RSquared);
        Assert.IsEmpty(fit.Coefficients);
        Assert.IsNull(TrendlineMath.Fit([1, 2], [2, 3], new TrendlineSpec(TrendlineType.MovingAverage) { Period = 3 }));
    }

    [TestMethod]
    [DataRow(TrendlineType.Logarithmic)]
    [DataRow(TrendlineType.Power)]
    public void FitTrendline_XWithoutALogarithm_IsNothing(TrendlineType type)
    {
        Assert.IsNull(ChartMath.FitTrendline([0, 1, 2], [1, 2, 3], new TrendlineSpec(type)));
    }

    [TestMethod]
    [DataRow(TrendlineType.Exponential)]
    [DataRow(TrendlineType.Power)]
    public void FitTrendline_ValueWithoutALogarithm_IsNothing(TrendlineType type)
    {
        Assert.IsNull(ChartMath.FitTrendline([1, 2, 3], [1, -2, 3], new TrendlineSpec(type)));
    }

    [TestMethod]
    [DataRow(TrendlineType.Linear)]
    [DataRow(TrendlineType.Polynomial)]
    [DataRow(TrendlineType.Exponential)]
    public void FitTrendline_OnePlace_IsNothing(TrendlineType type)
    {
        Assert.IsNull(ChartMath.FitTrendline([], [], new TrendlineSpec(type)));
        Assert.IsNull(ChartMath.FitTrendline([3], [2], new TrendlineSpec(type)));
        Assert.IsNull(ChartMath.FitTrendline([3, 3], [2, 5], new TrendlineSpec(type)));
    }

    // Measured: the slope is that of ln y through 0, and the line is at 0.
    [TestMethod]
    public void FitTrendline_ExponentialThroughZero_IsZero()
    {
        TrendlineFit fit = ChartMath.FitTrendline(s_x, s_y, new TrendlineSpec(TrendlineType.Exponential) { Intercept = 0 })!;

        double slope = s_x.Zip(s_y, static (x, y) => x * Math.Log(y)).Sum() / s_x.Sum(static x => x * x);
        Assert.AreEqual(0, fit.Coefficients[0]);
        Assert.AreEqual(slope, fit.Coefficients[1], 1e-12);
        Assert.AreEqual(0, fit.RSquared);
        Assert.AreEqual("y = 0e^0.3493x", fit.EquationText);
    }

    [TestMethod]
    public void FitTrendline_EqualValues_HasNoRSquared()
    {
        TrendlineFit fit = ChartMath.FitTrendline([1, 2, 3, 4], [5, 5, 5, 5], new TrendlineSpec(TrendlineType.Linear))!;

        Assert.IsNull(fit.RSquared);
        Assert.AreEqual("y = 5", fit.EquationText);
        Assert.AreEqual("R² = #N/A", fit.RSquaredText);
    }

    [TestMethod]
    public void FitTrendline_Domain_GoesOnAtBothEnds()
    {
        TrendlineFit linear = ChartMath.FitTrendline(s_x, s_y, new TrendlineSpec(TrendlineType.Linear) { Forward = 1.5, Backward = 0.5 })!;
        Assert.AreEqual((0.5, 9.5), (linear.DomainStart, linear.DomainEnd));

        TrendlineFit power = ChartMath.FitTrendline(s_x, s_y, new TrendlineSpec(TrendlineType.Power) { Backward = 5 })!;
        Assert.IsGreaterThan(0, power.DomainStart);
    }

    [TestMethod]
    public void FitTrendline_DifferentLengths_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => ChartMath.FitTrendline([1, 2], [1], new TrendlineSpec(TrendlineType.Linear)));
    }

    private static double Parse(string text)
    {
        return double.Parse(text, CultureInfo.InvariantCulture);
    }

    private static double[] Numbers(JsonElement list)
    {
        return [.. list.EnumerateArray().Select(static item => item.GetDouble())];
    }

    private static void AssertRelative(double expected, double actual, double tolerance, string name)
    {
        Assert.IsLessThanOrEqualTo(tolerance * Math.Abs(expected), Math.Abs(expected - actual), $"{name}: {expected:R} and {actual:R}");
    }
}
