// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Numerics;

namespace PowerSharp.Primitives;

/// <summary>
/// A proportion stored as a signed 32-bit count of 1/100,000 (100,000 is 100 percent), the unit of the OOXML simple
/// types of the <c>ST_Percentage</c> family (FR-CORE-060). The default value is zero. The numerator-and-denominator
/// complex type <c>CT_Ratio</c> is <see cref="Rational"/>, not this type.
/// </summary>
/// <remarks>
/// Values outside 0 to 100,000, including negative values, are valid and kept exactly as created or read, so that
/// files round-trip unchanged; clamping happens when a value is used or written (use <see cref="Clamp"/>).
/// Addition, subtraction and negation use checked 32-bit arithmetic and throw <see cref="OverflowException"/>
/// when the result does not fit (FR-CORE-064), independent of the <c>checked</c>/<c>unchecked</c> context of the caller.
/// </remarks>
[JsonConverter(typeof(RatioLiteralJsonConverter))]
public readonly partial record struct Ratio :
    IComparable<Ratio>,
    IAdditionOperators<Ratio, Ratio, Ratio>,
    ISubtractionOperators<Ratio, Ratio, Ratio>,
    IUnaryNegationOperators<Ratio, Ratio>,
    IComparisonOperators<Ratio, Ratio, bool>
{
    /// <summary>Units in a whole, 100 percent (100,000).</summary>
    public const int UnitsPerWhole = 100_000;

    private const int UnitsPerPercent = 1_000;

    /// <summary>The ratio of 0 percent. Equal to <see langword="default"/>.</summary>
    public static readonly Ratio Zero = new(0);

    /// <summary>The ratio of 100 percent (100,000 units).</summary>
    public static readonly Ratio One = new(UnitsPerWhole);

    /// <summary>Initializes a ratio from a number of 1/100,000.</summary>
    /// <param name="units">The ratio in 1/100,000. Any <see cref="int"/> value is accepted and kept as given.</param>
    public Ratio(int units)
    {
        Units = units;
    }

    /// <summary>Gets the ratio in units of 1/100,000, exactly as created or read.</summary>
    public int Units { get; }

    /// <summary>Gets the ratio as a percentage, <c>units / 1,000.0</c> (100,000 units is 100.0).</summary>
    public double Percent => Units / (double)UnitsPerPercent;

    /// <summary>Creates a ratio from a percentage, rounded to the nearest unit with ties away from zero.</summary>
    /// <param name="percent">The percentage; 12.5 is 12,500 units.</param>
    /// <returns>The ratio.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="percent"/> is NaN or infinite, or the ratio does not fit in a signed 32-bit count of 1/100,000.</exception>
    public static Ratio FromPercent(double percent)
    {
        return new Ratio(Rounding.ToInt32(percent * UnitsPerPercent, nameof(percent)));
    }

    /// <summary>Creates a ratio from a fraction of a whole, rounded to the nearest unit with ties away from zero.</summary>
    /// <param name="fraction">The fraction; 0.125 is 12,500 units and 1.0 is 100,000 units.</param>
    /// <returns>The ratio.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fraction"/> is NaN or infinite, or the ratio does not fit in a signed 32-bit count of 1/100,000.</exception>
    public static Ratio FromFraction(double fraction)
    {
        return new Ratio(Rounding.ToInt32(fraction * UnitsPerWhole, nameof(fraction)));
    }

    /// <summary>Adds two ratios with checked arithmetic.</summary>
    /// <param name="left">The first ratio.</param>
    /// <param name="right">The second ratio.</param>
    /// <returns>The sum.</returns>
    /// <exception cref="OverflowException">The sum does not fit in 32 bits of units.</exception>
    public static Ratio operator +(Ratio left, Ratio right)
    {
        return new Ratio(checked(left.Units + right.Units));
    }

    /// <summary>Subtracts two ratios with checked arithmetic.</summary>
    /// <param name="left">The ratio to subtract from.</param>
    /// <param name="right">The ratio to subtract.</param>
    /// <returns>The difference.</returns>
    /// <exception cref="OverflowException">The difference does not fit in 32 bits of units.</exception>
    public static Ratio operator -(Ratio left, Ratio right)
    {
        return new Ratio(checked(left.Units - right.Units));
    }

    /// <summary>Negates a ratio with checked arithmetic.</summary>
    /// <param name="value">The ratio to negate.</param>
    /// <returns>The ratio with the opposite sign.</returns>
    /// <exception cref="OverflowException"><paramref name="value"/> is <see cref="int.MinValue"/> units, whose negation does not fit.</exception>
    public static Ratio operator -(Ratio value)
    {
        return new Ratio(checked(-value.Units));
    }

    /// <summary>Tells whether one ratio is less than another.</summary>
    /// <param name="left">The first ratio.</param>
    /// <param name="right">The second ratio.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is less than <paramref name="right"/>.</returns>
    public static bool operator <(Ratio left, Ratio right)
    {
        return left.Units < right.Units;
    }

    /// <summary>Tells whether one ratio is less than or equal to another.</summary>
    /// <param name="left">The first ratio.</param>
    /// <param name="right">The second ratio.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is not greater than <paramref name="right"/>.</returns>
    public static bool operator <=(Ratio left, Ratio right)
    {
        return left.Units <= right.Units;
    }

    /// <summary>Tells whether one ratio is greater than another.</summary>
    /// <param name="left">The first ratio.</param>
    /// <param name="right">The second ratio.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is greater than <paramref name="right"/>.</returns>
    public static bool operator >(Ratio left, Ratio right)
    {
        return left.Units > right.Units;
    }

    /// <summary>Tells whether one ratio is greater than or equal to another.</summary>
    /// <param name="left">The first ratio.</param>
    /// <param name="right">The second ratio.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is not less than <paramref name="right"/>.</returns>
    public static bool operator >=(Ratio left, Ratio right)
    {
        return left.Units >= right.Units;
    }

    /// <summary>Compares this ratio with another by unit count.</summary>
    /// <param name="other">The ratio to compare with.</param>
    /// <returns>A negative number, zero or a positive number when this ratio is less than, equal to or greater than <paramref name="other"/>.</returns>
    public int CompareTo(Ratio other)
    {
        return Units.CompareTo(other.Units);
    }

    /// <summary>Gets the ratio as a fraction of a whole, <c>units / 100,000.0</c> (1.0 for 100 percent).</summary>
    /// <returns>The fraction.</returns>
    public double ToFraction()
    {
        return Units / (double)UnitsPerWhole;
    }

    /// <summary>Limits the ratio to an inclusive range.</summary>
    /// <param name="min">The lower bound.</param>
    /// <param name="max">The upper bound.</param>
    /// <returns><paramref name="min"/> when the ratio is below it, <paramref name="max"/> when it is above, otherwise the ratio itself.</returns>
    /// <exception cref="ArgumentException"><paramref name="min"/> is greater than <paramref name="max"/>.</exception>
    public Ratio Clamp(Ratio min, Ratio max)
    {
        if (min.Units > max.Units)
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The lower bound ({min.Units} units) is greater than the upper bound ({max.Units} units)."),
                nameof(min));
        }

        if (Units < min.Units)
        {
            return min;
        }

        return Units > max.Units ? max : this;
    }

    /// <summary>Takes this proportion of a length: <c>emu × units / 100,000</c>, rounded to the nearest EMU with ties away from zero.</summary>
    /// <remarks>The product is formed in 128 bits and divided once, so the result is exact (correctly rounded) for every input whose result is in range (FR-CORE-062).</remarks>
    /// <param name="length">The length to take a proportion of.</param>
    /// <returns>The proportional length.</returns>
    /// <exception cref="OverflowException">The result does not fit in 64 bits of EMU (only possible when this ratio is above 100 percent or below -100 percent).</exception>
    public Length Of(Length length)
    {
        Int128 product = (Int128)length.Emu * Units;
        Int128 result = Rounding.Divide(product, UnitsPerWhole, RoundingMode.NearestAwayFromZero);
        return new Length(checked((long)result));
    }
}
