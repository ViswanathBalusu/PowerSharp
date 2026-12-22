// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>Round steps and tick values (spec 17 section 6.3.3). Every value it returns has at most 15 significant digits, so that no residue of binary arithmetic reaches a label (FR-CHR-049).</summary>
internal static class NiceNumbers
{
    /// <summary>The most ticks of one axis. It bounds the memory that a damaged fixed unit can ask for.</summary>
    internal const int MaxTicks = 10_000;

    // How near a quotient must be to a whole number to count as one, relative to its size.
    private const double WholeTolerance = 1e-10;

    /// <summary>Gets the smallest m × 10^k that is at least <paramref name="step"/>, with m from <paramref name="mantissas"/>.</summary>
    /// <param name="step">The raw step, finite and greater than zero.</param>
    /// <param name="mantissas">The mantissas, ascending, from 1 to below 10.</param>
    internal static double StepAtLeast(double step, ReadOnlySpan<double> mantissas)
    {
        if (!(step > 0) || !double.IsFinite(step))
        {
            throw new ArgumentOutOfRangeException(nameof(step), step, "The step must be finite and greater than zero.");
        }

        int exponent = (int)Math.Floor(Math.Log10(step));
        for (int k = exponent - 1; ; k++)
        {
            foreach (double mantissa in mantissas)
            {
                double candidate = Scale(mantissa, k);
                if (candidate >= step * (1 - WholeTolerance) && candidate > 0)
                {
                    return candidate;
                }
            }
        }
    }

    /// <summary>Gets the next larger step after <paramref name="step"/>.</summary>
    internal static double NextStep(double step, ReadOnlySpan<double> mantissas)
    {
        return StepAtLeast(step * (1 + (WholeTolerance * 100)), mantissas);
    }

    /// <summary>Rounds down to a multiple of <paramref name="unit"/>. A value that is a multiple but for its last digits counts as one.</summary>
    internal static double Floor(double value, double unit)
    {
        double quotient = value / unit;
        double nearest = Math.Round(quotient);
        return Multiple(IsWhole(quotient, nearest) ? nearest : Math.Floor(quotient), unit);
    }

    /// <summary>Rounds up to a multiple of <paramref name="unit"/>. A value that is a multiple but for its last digits counts as one.</summary>
    internal static double Ceiling(double value, double unit)
    {
        double quotient = value / unit;
        double nearest = Math.Round(quotient);
        return Multiple(IsWhole(quotient, nearest) ? nearest : Math.Ceiling(quotient), unit);
    }

    /// <summary>Gets a value indicating whether <paramref name="value"/> is a multiple of <paramref name="unit"/>.</summary>
    internal static bool IsMultiple(double value, double unit)
    {
        double quotient = value / unit;
        return IsWhole(quotient, Math.Round(quotient));
    }

    /// <summary>Gets the values <paramref name="minimum"/> + i × <paramref name="unit"/> that do not exceed <paramref name="maximum"/>, at most <see cref="MaxTicks"/>.</summary>
    internal static double[] Ticks(double minimum, double maximum, double unit)
    {
        if (!(unit > 0) || !(maximum >= minimum) || !double.IsFinite(minimum) || !double.IsFinite(maximum))
        {
            return [];
        }

        // Halved, so that the distance of two huge bounds does not overflow.
        double intervals = ((maximum / 2) - (minimum / 2)) / (unit / 2);
        double nearest = Math.Round(intervals);
        double whole = IsWhole(intervals, nearest) ? nearest : Math.Floor(intervals);
        double[] ticks = new double[(int)Math.Min(whole + 1, MaxTicks)];
        for (int i = 0; i < ticks.Length; i++)
        {
            ticks[i] = Sum(minimum, i, unit);
        }

        return ticks;
    }

    /// <summary>Rounds to 15 significant digits.</summary>
    internal static double Round15(double value)
    {
        // The largest finite numbers round up to infinity; they stay as they are.
        double rounded = double.Parse(value.ToString("E14", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return double.IsFinite(rounded) ? rounded + 0.0 : value;
    }

    // Decimal arithmetic is exact for the sizes that charts have; the rest falls back to binary arithmetic with rounding.
    private static double Sum(double start, int count, double unit)
    {
        return TryDecimal(start, out decimal exactStart) && TryDecimal(unit, out decimal exactUnit) && Math.Abs(unit) < 1e20
            ? Round15((double)(exactStart + (count * exactUnit)))
            : Round15(start + (count * unit));
    }

    private static double Multiple(double count, double unit)
    {
        return Math.Abs(count) < 1e15 && TryDecimal(unit, out decimal exact) && Math.Abs(count * unit) < 1e27
            ? Round15((double)((decimal)count * exact))
            : Round15(count * unit);
    }

    private static bool TryDecimal(double value, out decimal exact)
    {
        exact = 0;
        double size = Math.Abs(value);
        if (size is 0)
        {
            return true;
        }

        // A decimal has 28 places, so a smaller number would lose digits.
        return size is >= 1e-12 and < 1e27
            && decimal.TryParse(value.ToString("E14", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out exact);
    }

    private static double Scale(double mantissa, int exponent)
    {
        return double.Parse(string.Create(CultureInfo.InvariantCulture, $"{mantissa}E{exponent}"), CultureInfo.InvariantCulture);
    }

    private static bool IsWhole(double quotient, double nearest)
    {
        return Math.Abs(quotient - nearest) <= WholeTolerance * Math.Max(1, Math.Abs(quotient));
    }
}
