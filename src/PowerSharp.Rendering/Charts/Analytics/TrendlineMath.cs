// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>A trendline that was computed: its numbers and its curve.</summary>
/// <param name="Type">The type.</param>
/// <param name="Coefficients">The coefficients as <see cref="TrendlineFit.Coefficients"/> has them.</param>
/// <param name="RSquared">R², or <see langword="null"/> when all values are equal or the type has none.</param>
/// <param name="Start">The smallest X value of the line.</param>
/// <param name="End">The largest X value of the line.</param>
/// <param name="Evaluate">Gets the value at an X value; <see langword="null"/> for a moving average.</param>
/// <param name="Points">The points of a moving average; else empty.</param>
internal sealed record FittedTrendline(TrendlineType Type, IReadOnlyList<double> Coefficients, double? RSquared, double Start, double End, Func<double, double>? Evaluate, IReadOnlyList<(double X, double Y)> Points);

/// <summary>Fits trendlines (T17.18.01, FR-CHR-100 to FR-CHR-106). The formulas and the exceptions are those that were measured in PowerPoint.</summary>
internal static class TrendlineMath
{
    private const int MaxPeriod = 255;

    /// <summary>Fits a trendline.</summary>
    /// <param name="x">The X values in the order of the data.</param>
    /// <param name="y">The values; a pair with a number that is not finite is left out.</param>
    /// <param name="spec">What to fit.</param>
    /// <returns>The trendline, or <see langword="null"/> when the data does not allow one.</returns>
    internal static FittedTrendline? Fit(ReadOnlySpan<double> x, ReadOnlySpan<double> y, TrendlineSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.Type == TrendlineType.MovingAverage)
        {
            return Average(x, y, spec.Period);
        }

        var pairs = new List<(double X, double Y)>();
        for (int i = 0; i < x.Length && i < y.Length; i++)
        {
            if (double.IsFinite(x[i]) && double.IsFinite(y[i]))
            {
                pairs.Add((x[i], y[i]));
            }
        }

        if (pairs.Count < 2)
        {
            return null;
        }

        double[] xs = [.. pairs.Select(static pair => pair.X)];
        double[] ys = [.. pairs.Select(static pair => pair.Y)];
        (double start, double end) = GetDomain(xs, spec);
        return Fit(xs, ys, spec) is not var (coefficients, evaluate) || !coefficients.All(double.IsFinite) ? null
            : new FittedTrendline(spec.Type, coefficients, GetRSquared(ys, Array.ConvertAll(xs, value => evaluate(value)), spec is { Type: TrendlineType.Linear, Intercept: 0 }), start, end, evaluate, []);
    }

    private static (double[] Coefficients, Func<double, double> Evaluate)? Fit(double[] x, double[] y, TrendlineSpec spec)
    {
        bool isLogX = spec.Type is TrendlineType.Logarithmic or TrendlineType.Power;
        bool isLogY = spec.Type is TrendlineType.Exponential or TrendlineType.Power;
        if ((isLogX && x.Any(static value => value <= 0)) || (isLogY && y.Any(static value => value <= 0)))
        {
            return null;
        }

        switch (spec.Type)
        {
            case TrendlineType.Linear or TrendlineType.Polynomial:
                return PolynomialFit.Fit(x, y, spec.Type == TrendlineType.Linear ? 1 : Math.Clamp(spec.Order, 2, 6), spec.Intercept) is { } polynomial ? ([.. polynomial.Coefficients], polynomial.Evaluate) : null;
            case TrendlineType.Logarithmic:
                return PolynomialFit.Fit(Array.ConvertAll(x, DeterministicMath.Log), y, 1) is { } logarithmic ? ([.. logarithmic.Coefficients], value => logarithmic.Evaluate(DeterministicMath.Log(value))) : null;
            case TrendlineType.Power:
                if (PolynomialFit.Fit(Array.ConvertAll(x, DeterministicMath.Log), Array.ConvertAll(y, DeterministicMath.Log), 1) is not { } power)
                {
                    return null;
                }

                // A factor that is too small for a number is 0, and so is the line then.
                double first = DeterministicMath.Exp(power.Coefficients[0]);
                return ([first, power.Coefficients[1]], value => first == 0 ? 0 : DeterministicMath.Exp(power.Evaluate(DeterministicMath.Log(value))));
            case TrendlineType.Exponential when !(spec.Intercept < 0):

                // PowerPoint computes the slope for an intercept of 0 as for one of 1, and then draws a line at 0.
                double? intercept = spec.Intercept is { } set ? set == 0 ? 0 : DeterministicMath.Log(set) : null;
                double factor = spec.Intercept == 0 ? 0 : 1;
                return PolynomialFit.Fit(x, Array.ConvertAll(y, DeterministicMath.Log), 1, intercept) is { } exponential
                    ? ([spec.Intercept ?? DeterministicMath.Exp(exponential.Coefficients[0]), exponential.Coefficients[1]], value => factor * DeterministicMath.Exp(exponential.Evaluate(value)))
                    : null;
            default:
                return null;
        }
    }

    private static (double Start, double End) GetDomain(double[] x, TrendlineSpec spec)
    {
        double least = x.Min();
        double start = least - Math.Max(0, spec.Backward);
        double end = x.Max() + Math.Max(0, spec.Forward);

        // A logarithm has no value at 0; so near to it the line has left every plot area.
        return (spec.Type is TrendlineType.Logarithmic or TrendlineType.Power && start <= 0 ? least / 1000 : Math.Max(start, -double.MaxValue), Math.Min(end, double.MaxValue));
    }

    // The mean of the values that a window of points has. Each sum is a new one, so that no rounding error goes on; a period is small.
    private static FittedTrendline? Average(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int period)
    {
        if (period is < 2 or > MaxPeriod || period > y.Length || x.Length != y.Length)
        {
            return null;
        }

        var points = new List<(double X, double Y)>();
        for (int i = period - 1; i < y.Length; i++)
        {
            double sum = 0;
            int count = 0;
            foreach (double value in y.Slice(i - period + 1, period))
            {
                if (double.IsFinite(value))
                {
                    sum += value / period;
                    count++;
                }
            }

            if (count > 0 && double.IsFinite(x[i]))
            {
                points.Add((x[i], sum / count * period));
            }
        }

        return points.Count == 0 ? null : new FittedTrendline(TrendlineType.MovingAverage, [], null, points[0].X, points[^1].X, null, points);
    }

    // PowerPoint shows the square of the correlation between the values and the line, also for exponential and power lines and with an intercept, but not for a
    // straight line through 0.
    private static double? GetRSquared(double[] y, double[] fitted, bool isThroughZero)
    {
        if (!fitted.All(double.IsFinite))
        {
            return null;
        }

        double largest = Math.Max(y.Max(Math.Abs), fitted.Max(Math.Abs));
        int exponent = largest > 0 ? Math.ILogB(largest) : 0;
        double meanY = 0;
        double meanF = 0;
        double squares = 0;
        double residuals = 0;
        for (int i = 0; i < y.Length; i++)
        {
            (y[i], fitted[i]) = (Math.ScaleB(y[i], -exponent), Math.ScaleB(fitted[i], -exponent));
            meanY += y[i] / y.Length;
            meanF += fitted[i] / y.Length;
            squares += y[i] * y[i];
            residuals += (y[i] - fitted[i]) * (y[i] - fitted[i]);
        }

        if (y.All(value => value == y[0]))
        {
            return null;
        }

        if (isThroughZero)
        {
            return 1 - (residuals / squares);
        }

        double both = 0;
        double ofY = 0;
        double ofF = 0;
        for (int i = 0; i < y.Length; i++)
        {
            both += (y[i] - meanY) * (fitted[i] - meanF);
            ofY += (y[i] - meanY) * (y[i] - meanY);
            ofF += (fitted[i] - meanF) * (fitted[i] - meanF);
        }

        // The rounding errors of a level line are related to nothing.
        return ofF <= 1e-24 * ofY ? 0 : Math.Min(1, both / ofY * (both / ofF));
    }
}
