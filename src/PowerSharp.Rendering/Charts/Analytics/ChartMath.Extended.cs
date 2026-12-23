// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

#pragma warning disable PSR003 // The widths of tiles and bins are numbers of the caller, not lengths on a page.

/// <summary>A rectangle with the precision of the chart algorithms.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public readonly record struct RectD(double X, double Y, double Width, double Height);

/// <summary>How a histogram makes its bins.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record HistogramBinningSpec
{
    /// <summary>Gets the width of a bin, or <see langword="null"/>.</summary>
    public double? BinWidth { get; init; }

    /// <summary>Gets the number of bins between the limits, or <see langword="null"/>. It counts only without <see cref="BinWidth"/>.</summary>
    public int? BinCount { get; init; }

    /// <summary>Gets which end of its interval belongs to a bin.</summary>
    public BinIntervalClosure Closure { get; init; }

    /// <summary>Gets the limit at or below which the values share the first bin.</summary>
    public BinLimit Underflow { get; init; }

    /// <summary>Gets the limit above which the values share the last bin.</summary>
    public BinLimit Overflow { get; init; }
}

/// <summary>What a bin of a histogram collects.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum HistogramBinKind
{
    /// <summary>The values of an interval.</summary>
    Interval = 0,

    /// <summary>The values up to the end of the bin.</summary>
    Underflow = 1,

    /// <summary>The values above the start of the bin.</summary>
    Overflow = 2,
}

/// <summary>A bin of a histogram.</summary>
/// <param name="Kind">What the bin collects.</param>
/// <param name="Start">The lower end; that of an underflow bin is the smallest value.</param>
/// <param name="End">The upper end; that of an overflow bin is the largest value.</param>
/// <param name="Count">The number of values.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public readonly record struct HistogramBin(HistogramBinKind Kind, double Start, double End, int Count);

/// <summary>The bins of a histogram.</summary>
/// <param name="Bins">The bins in ascending order; empty without a value.</param>
/// <param name="BinWidth">The width of an interval.</param>
/// <param name="IsClamped">Whether the bins were widened, because there were more than 10,000.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record HistogramBins(IReadOnlyList<HistogramBin> Bins, double BinWidth, bool IsClamped);

/// <summary>The numbers of a box-and-whisker chart.</summary>
/// <param name="Count">The number of values; without one, all other numbers are NaN.</param>
/// <param name="LowerWhisker">The smallest value that is no outlier.</param>
/// <param name="LowerQuartile">The first quartile.</param>
/// <param name="Median">The median.</param>
/// <param name="UpperQuartile">The third quartile.</param>
/// <param name="UpperWhisker">The largest value that is no outlier.</param>
/// <param name="Mean">The mean of all values.</param>
/// <param name="InnerPoints">The values between the ends of the whiskers in ascending order, without those that are such an end.</param>
/// <param name="Outliers">The values farther from the box than 1.5 times its height, in ascending order.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record BoxStatistics(
    int Count,
    double LowerWhisker,
    double LowerQuartile,
    double Median,
    double UpperQuartile,
    double UpperWhisker,
    double Mean,
    IReadOnlyList<double> InnerPoints,
    IReadOnlyList<double> Outliers);

public static partial class ChartMath
{
    /// <summary>Divides values into the bins of a histogram as PowerPoint does. Values that are not finite are left out.</summary>
    /// <param name="values">The values.</param>
    /// <param name="spec">How the bins are made.</param>
    /// <returns>The bins.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width of the bins is not a finite number greater than zero, or their number is less than 1.</exception>
    public static HistogramBins ComputeHistogramBins(ReadOnlySpan<double> values, HistogramBinningSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return HistogramBinner.Compute(values, spec, HistogramBinner.MaxHistogramBins);
    }

    /// <summary>Computes the box, the whiskers and the outliers of values. Values that are not finite are left out.</summary>
    /// <param name="values">The values.</param>
    /// <param name="method">The method for the quartiles.</param>
    /// <returns>The numbers.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="method"/> is not a member of <see cref="QuartileMethod"/>.</exception>
    public static BoxStatistics ComputeBoxStatistics(ReadOnlySpan<double> values, QuartileMethod method)
    {
        return BoxStatisticsCalculator.Compute(values, method);
    }

    /// <summary>Divides a rectangle into tiles whose areas are in proportion to sizes and that are as close to squares as the squarified algorithm makes them (Bruls, Huizing and van Wijk, 2000).</summary>
    /// <param name="sizes">The sizes. The tiles are laid out in this order, which is best a descending one. A size that is not finite or not greater than zero has an empty tile.</param>
    /// <param name="bounds">The rectangle.</param>
    /// <param name="result">Takes a tile for each size.</param>
    /// <exception cref="ArgumentException"><paramref name="result"/> is shorter than <paramref name="sizes"/>.</exception>
    public static void Squarify(ReadOnlySpan<double> sizes, RectD bounds, Span<RectD> result)
    {
        if (result.Length < sizes.Length)
        {
            throw new ArgumentException("There is no room for a tile of each size.", nameof(result));
        }

        Squarifier.Divide(sizes, bounds, result);
    }
}
