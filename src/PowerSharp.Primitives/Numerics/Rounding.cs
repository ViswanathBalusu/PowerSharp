// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Primitives.Numerics;

/// <summary>
/// The rounding rules shared by the unit types (spec 04 section 6, "Round" without qualification means round to
/// nearest with ties away from zero, applied once at the end of a computation). Only IEEE 754 basic operations and
/// integer arithmetic are used, so the results are identical on every platform.
/// </summary>
internal static class Rounding
{
    // 2^63 and 2^31 as doubles are exact. A rounded double r is in the long range when -2^63 <= r < 2^63.
    private const double TwoPow63 = 9_223_372_036_854_775_808.0;
    private const double TwoPow31 = 2_147_483_648.0;

    /// <summary>Rounds a double to the nearest <see cref="long"/>, ties away from zero.</summary>
    /// <param name="value">The value to round.</param>
    /// <param name="paramName">The name reported by the exception.</param>
    /// <returns>The rounded value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite, or the rounded value is outside the <see cref="long"/> range.</exception>
    public static long ToInt64(double value, string paramName)
    {
        if (!double.IsFinite(value))
        {
            throw NotFinite(value, paramName);
        }

        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (rounded < -TwoPow63 || rounded >= TwoPow63)
        {
            throw OutOfRange(value, paramName, "64-bit");
        }

        return (long)rounded;
    }

    /// <summary>Rounds a double to the nearest <see cref="int"/>, ties away from zero.</summary>
    /// <param name="value">The value to round.</param>
    /// <param name="paramName">The name reported by the exception.</param>
    /// <returns>The rounded value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite, or the rounded value is outside the <see cref="int"/> range.</exception>
    public static int ToInt32(double value, string paramName)
    {
        if (!double.IsFinite(value))
        {
            throw NotFinite(value, paramName);
        }

        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (rounded < -TwoPow31 || rounded >= TwoPow31)
        {
            throw OutOfRange(value, paramName, "32-bit");
        }

        return (int)rounded;
    }

    /// <summary>Divides an integer by a positive integer and rounds the exact quotient with the given mode.</summary>
    /// <param name="numerator">The dividend.</param>
    /// <param name="denominator">The divisor, greater than zero.</param>
    /// <param name="mode">How an inexact quotient is rounded.</param>
    /// <returns>The rounded quotient.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined <see cref="RoundingMode"/>.</exception>
    public static Int128 Divide(Int128 numerator, Int128 denominator, RoundingMode mode)
    {
        if (mode < RoundingMode.NearestAwayFromZero || mode > RoundingMode.Ceiling)
        {
            throw new ArgumentOutOfRangeException(
                nameof(mode),
                mode,
                string.Create(CultureInfo.InvariantCulture, $"The rounding mode {(int)mode} is not defined."));
        }

        Int128 quotient = numerator / denominator;
        Int128 remainder = numerator % denominator;
        if (remainder == 0)
        {
            return quotient;
        }

        // The exact quotient lies strictly between quotient and quotient + sign (sign of the exact quotient).
        int sign = numerator < 0 ? -1 : 1;
        var magnitude = Int128.Abs(remainder);
        Int128 complement = denominator - magnitude;

        switch (mode)
        {
            case RoundingMode.TowardZero:
                return quotient;
            case RoundingMode.Floor:
                return sign < 0 ? quotient - 1 : quotient;
            case RoundingMode.Ceiling:
                return sign > 0 ? quotient + 1 : quotient;
            case RoundingMode.NearestEven:
                if (magnitude == complement)
                {
                    return Int128.IsEvenInteger(quotient) ? quotient : quotient + sign;
                }

                return magnitude > complement ? quotient + sign : quotient;
            default:
                return magnitude >= complement ? quotient + sign : quotient;
        }
    }

    private static ArgumentOutOfRangeException NotFinite(double value, string paramName)
    {
        return new ArgumentOutOfRangeException(
            paramName,
            value,
            "The value must be a finite number.");
    }

    private static ArgumentOutOfRangeException OutOfRange(double value, string paramName, string size)
    {
        return new ArgumentOutOfRangeException(
            paramName,
            value,
            string.Create(CultureInfo.InvariantCulture, $"The rounded value does not fit in a signed {size} integer."));
    }
}
