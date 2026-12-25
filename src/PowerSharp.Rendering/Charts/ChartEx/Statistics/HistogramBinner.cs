// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>Divides the values of a histogram into bins (T17.20.01, spec 17 section 6.11.3). The rules without a source in the file format were measured on PowerPoint 16.0 build 20625.</summary>
internal static class HistogramBinner
{
    /// <summary>The most bins between the limits (FR-CHR-129).</summary>
    internal const int MaxHistogramBins = 10_000;

    // The automatic width: this times the standard deviation over the cube root of the number of values, on two digits.
    private const double WidthFactor = 3.5;
    private const int WidthDigits = 2;

    // The width when the values do not spread.
    private const double SingleWidth = 5;

    // Automatic limits are so many standard deviations from the mean, on a whole number.
    private const double LimitDeviations = 3;

    // Quotients this close to a whole number are taken as it.
    private const double Tolerance = 1e-9;

    internal static HistogramBins Compute(ReadOnlySpan<double> values, HistogramBinningSpec spec, int limit)
    {
        if (spec.BinWidth is { } declared && !(double.IsFinite(declared) && declared > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(spec), declared, "The width of the bins must be a finite number greater than zero.");
        }

        if (spec.BinCount is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(spec), spec.BinCount, "There must be at least one bin.");
        }

        (int count, double min, double max, double mean, double deviation) = Summarize(values);
        if (count == 0)
        {
            return new HistogramBins([], spec.BinWidth ?? SingleWidth, false);
        }

        // A limit that no value is beyond changes nothing.
        double? underflow = GetLimit(spec.Underflow, mean - (LimitDeviations * deviation)) is { } low && low > min ? low : null;
        double? overflow = GetLimit(spec.Overflow, mean + (LimitDeviations * deviation)) is { } high && high < max && !(high < underflow) ? high : null;
        double start = underflow ?? min;
        double end = Math.Max(start, overflow ?? max);
        double range = end - start;
        bool spreads = deviation > 0 && count > 1;
        double width = spec.BinWidth
            ?? (spec.BinCount is { } bins ? range > 0 ? range / bins : SingleWidth : spreads ? RoundWidth(WidthFactor * deviation / DeterministicMath.Cbrt(count)) : SingleWidth);
        bool isClamped = range / width > limit;
        width = isClamped ? range / limit : width;

        int intervals = isClamped ? limit : Math.Clamp((int)Math.Ceiling(Snap(range / width)), 1, limit);
        int[] counts = new int[intervals];
        int below = 0;
        int above = 0;
        foreach (double value in values)
        {
            if (!double.IsFinite(value))
            {
                continue;
            }

            if (underflow is not null && value <= underflow)
            {
                below++;
            }
            else if (overflow is not null && value > overflow)
            {
                above++;
            }
            else
            {
                double place = Snap((value - start) / width);
                int index = spec.Closure == BinIntervalClosure.Left ? (int)Math.Floor(place) : (int)Math.Ceiling(place) - 1;
                counts[Math.Clamp(index, 0, intervals - 1)]++;
            }
        }

        var result = new List<HistogramBin>(intervals + 2);
        if (underflow is { } lower)
        {
            result.Add(new HistogramBin(HistogramBinKind.Underflow, min, lower, below));
        }

        for (int i = 0; i < intervals; i++)
        {
            // Only an overflow bin cuts the last interval.
            double to = start + ((i + 1) * width);
            result.Add(new HistogramBin(HistogramBinKind.Interval, start + (i * width), i == intervals - 1 && overflow is { } cut ? cut : to, counts[i]));
        }

        if (overflow is { } upper)
        {
            result.Add(new HistogramBin(HistogramBinKind.Overflow, upper, max, above));
        }

        return new HistogramBins(result, width, isClamped);
    }

    private static (int Count, double Min, double Max, double Mean, double Deviation) Summarize(ReadOnlySpan<double> values)
    {
        // Welford's method needs one pass and loses no digits to large sums.
        (int count, double min, double max, double mean, double squares) = (0, double.PositiveInfinity, double.NegativeInfinity, 0, 0);
        foreach (double value in values)
        {
            if (double.IsFinite(value))
            {
                count++;
                (min, max) = (Math.Min(min, value), Math.Max(max, value));
                double before = value - mean;
                mean += before / count;
                squares += before * (value - mean);
            }
        }

        return (count, min, max, mean, count > 1 && min < max ? Math.Sqrt(squares / (count - 1)) : 0);
    }

    private static double? GetLimit(BinLimit limit, double automatic)
    {
        return limit.Kind switch
        {
            BinLimitKind.Value => limit.Value,
            BinLimitKind.Automatic => Math.Round(automatic, MidpointRounding.AwayFromZero),
            _ => null,
        };
    }

    private static double RoundWidth(double width)
    {
        return RoundTo(width, WidthDigits);
    }

    // Decimal powers are exact up to 10^22, so that a rounded number is the one that its digits say.
    private static double RoundTo(double value, int digits)
    {
        if (value == 0 || !double.IsFinite(value))
        {
            return value;
        }

        int shift = digits - 1 - (int)Math.Floor(DeterministicMath.Log10(Math.Abs(value)));
        double rounded = shift is >= 0 and <= 22 ? Math.Round(value * Power(shift), MidpointRounding.AwayFromZero) / Power(shift)
            : shift is < 0 and >= -22 ? Math.Round(value / Power(-shift), MidpointRounding.AwayFromZero) * Power(-shift)
            : value;
        return double.IsFinite(rounded) && rounded != 0 ? rounded : value;
    }

    private static double Power(int exponent)
    {
        double power = 1;
        for (int i = 0; i < exponent; i++)
        {
            power *= 10;
        }

        return power;
    }

    private static double Snap(double quotient)
    {
        double whole = Math.Round(quotient);
        return Math.Abs(quotient - whole) <= Tolerance * Math.Max(1, Math.Abs(quotient)) ? whole : quotient;
    }
}
