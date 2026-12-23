// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a trendline is asked for.</summary>
/// <param name="Type">The type.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record TrendlineSpec(TrendlineType Type)
{
    /// <summary>Gets the order of a polynomial, from 2 to 6.</summary>
    public int Order { get; init; } = 2;

    /// <summary>Gets the number of points of a moving average, from 2 to 255.</summary>
    public int Period { get; init; } = 2;

    /// <summary>Gets how far the line goes on after the last point, in units of X.</summary>
    public double Forward { get; init; }

    /// <summary>Gets how far the line starts before the first point, in units of X.</summary>
    public double Backward { get; init; }

    /// <summary>Gets the value at 0 that a linear, exponential or polynomial line must have, or <see langword="null"/>.</summary>
    public double? Intercept { get; init; }
}

/// <summary>A trendline that was fitted to numbers.</summary>
/// <param name="Type">The type.</param>
/// <param name="Coefficients">
/// The coefficients: of a linear or polynomial line that of the power 0 first, of y = c·e^(b·x) and y = c·x^b the numbers c and b, of y = b·ln(x) + a the
/// numbers a and b, and none of a moving average.
/// </param>
/// <param name="RSquared">The square of the correlation between the values and the line, or <see langword="null"/> when there is none.</param>
/// <param name="DomainStart">The smallest X value of the line.</param>
/// <param name="DomainEnd">The largest X value of the line.</param>
/// <param name="EquationText">The equation as a label shows it, with ^ before an exponent; empty for a moving average.</param>
/// <param name="RSquaredText">The text of R², or <see langword="null"/> for a moving average.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record TrendlineFit(
    TrendlineType Type,
    IReadOnlyList<double> Coefficients,
    double? RSquared,
    double DomainStart,
    double DomainEnd,
    string EquationText,
    string? RSquaredText);

/// <summary>What error bars are asked for.</summary>
/// <param name="ValueType">How the amounts are computed.</param>
/// <param name="Value">The amount, the percentage or the number of standard deviations.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record ErrorBarSpec(ErrorBarValueType ValueType, double Value = 1)
{
    /// <summary>Gets the custom amounts towards larger values, NaN for a missing one. One amount is that of all points.</summary>
    public IReadOnlyList<double> Plus { get; init; } = [];

    /// <summary>Gets the custom amounts towards smaller values, NaN for a missing one. One amount is that of all points.</summary>
    public IReadOnlyList<double> Minus { get; init; } = [];
}

/// <summary>The amounts of error bars.</summary>
/// <param name="Plus">The amount from the center towards larger values for each point; NaN for no bar.</param>
/// <param name="Minus">The amount from the center towards smaller values for each point; NaN for no bar.</param>
/// <param name="Center">The center of all bars, or <see langword="null"/> when each bar is at its point.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record ErrorAmounts(IReadOnlyList<double> Plus, IReadOnlyList<double> Minus, double? Center);

/// <summary>The formulas of the analysis elements of charts, with which PowerPoint draws them (spec 17 sections 6.7 and 6.8). The results are equal on every platform.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static partial class ChartMath
{
    /// <summary>Fits a trendline.</summary>
    /// <param name="x">The X values in the order of the data; for categories 1, 2, 3 and so on.</param>
    /// <param name="y">The values. A pair with a number that is not finite is left out.</param>
    /// <param name="spec">What to fit.</param>
    /// <returns>The trendline, or <see langword="null"/> when the data does not allow one: fewer than two different X values, or numbers without a logarithm.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="x"/> and <paramref name="y"/> have different lengths.</exception>
    public static TrendlineFit? FitTrendline(ReadOnlySpan<double> x, ReadOnlySpan<double> y, TrendlineSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (x.Length != y.Length)
        {
            throw new ArgumentException("There must be as many Y values as X values.", nameof(y));
        }

        return TrendlineMath.Fit(x, y, spec) is { } fit ? Describe(fit) : null;
    }

    /// <summary>Gets the numbers and the texts of a trendline.</summary>
    internal static TrendlineFit Describe(FittedTrendline fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        var texts = new TrendlineLabelFormatter(null);
        bool isAverage = fit.Type == TrendlineType.MovingAverage;
        return new TrendlineFit(fit.Type, [.. fit.Coefficients], fit.RSquared, fit.Start, fit.End, TrendlineLabelFormatter.ToText(texts.GetEquation(fit)), isAverage ? null : TrendlineLabelFormatter.ToText(texts.GetRSquared(fit)));
    }

    /// <summary>Computes the amounts of error bars.</summary>
    /// <param name="y">The values; NaN for a point without one.</param>
    /// <param name="spec">How to compute them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    public static ErrorAmounts ComputeErrorAmounts(ReadOnlySpan<double> y, ErrorBarSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return ErrorBarMath.Compute(y, y, spec);
    }
}
