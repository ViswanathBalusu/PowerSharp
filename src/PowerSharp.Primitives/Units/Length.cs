// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;

namespace PowerSharp.Primitives;

/// <summary>
/// A signed distance stored as a whole number of English metric units (EMU, 1/914,400 inch), the exact unit of
/// OOXML coordinates and sizes (FR-CORE-001). The default value is zero.
/// </summary>
/// <remarks>
/// <para>
/// Addition, subtraction, negation and multiplication by an integer use checked 64-bit arithmetic and throw
/// <see cref="OverflowException"/> when the result does not fit (FR-CORE-003), independent of the
/// <c>checked</c>/<c>unchecked</c> context of the caller. Equality, ordering and hashing use the EMU value only
/// (FR-CORE-005).
/// </para>
/// <para>
/// A value read from a file is kept exactly as read, including values outside the ranges of
/// <c>ST_Coordinate</c> and <c>ST_Coordinate32</c>; <see cref="IsCoordinate"/> and <see cref="IsCoordinate32"/>
/// tell whether a value can be written to such an attribute (FR-CORE-006).
/// </para>
/// </remarks>
[JsonConverter(typeof(LengthLiteralJsonConverter))]
public readonly partial record struct Length :
    IComparable<Length>,
    IAdditionOperators<Length, Length, Length>,
    ISubtractionOperators<Length, Length, Length>,
    IMultiplyOperators<Length, long, Length>,
    IUnaryNegationOperators<Length, Length>,
    IComparisonOperators<Length, Length, bool>
{
    /// <summary>EMU in one inch (914,400).</summary>
    public const long EmuPerInch = 914_400;

    /// <summary>EMU in one centimeter (360,000).</summary>
    public const long EmuPerCentimeter = 360_000;

    /// <summary>EMU in one millimeter (36,000).</summary>
    public const long EmuPerMillimeter = 36_000;

    /// <summary>EMU in one point, 1/72 inch (12,700).</summary>
    public const long EmuPerPoint = 12_700;

    /// <summary>EMU in one pica, 12 points (152,400).</summary>
    public const long EmuPerPica = 152_400;

    /// <summary>EMU in one twip, 1/20 point (635).</summary>
    public const long EmuPerTwip = 635;

    /// <summary>EMU in one centipoint, 1/100 point (127).</summary>
    public const long EmuPerCentipoint = 127;

    /// <summary>EMU in one hundredth of a millimeter (360).</summary>
    public const long EmuPerHundredthMillimeter = 360;

    /// <summary>EMU in one pixel at 96 DPI (9,525).</summary>
    public const long EmuPerPixelAt96Dpi = 9_525;

    /// <summary>EMU in one PPT master unit, 1/576 inch (1,587.5), as defined by [MS-PPT].</summary>
    public const double EmuPerMasterUnit = 1_587.5;

    /// <summary>The smallest value of <c>ST_Coordinate</c>, -27,273,042,329,600 EMU.</summary>
    private const long MinCoordinateEmu = -27_273_042_329_600;

    /// <summary>The largest value of <c>ST_Coordinate</c>, 27,273,042,316,900 EMU.</summary>
    private const long MaxCoordinateEmu = 27_273_042_316_900;

    /// <summary>The length of zero EMU. Equal to <see langword="default"/>.</summary>
    public static readonly Length Zero = new(0);

    /// <summary>The smallest length of <c>ST_Coordinate</c> (<c>ST_CoordinateUnqualified</c>): -27,273,042,329,600 EMU.</summary>
    public static readonly Length MinCoordinate = new(MinCoordinateEmu);

    /// <summary>The largest length of <c>ST_Coordinate</c> (<c>ST_CoordinateUnqualified</c>): 27,273,042,316,900 EMU.</summary>
    public static readonly Length MaxCoordinate = new(MaxCoordinateEmu);

    /// <summary>Initializes a length from a number of EMU.</summary>
    /// <param name="emu">The length in EMU. Any <see cref="long"/> value is accepted.</param>
    public Length(long emu)
    {
        Emu = emu;
    }

    /// <summary>Gets the length in EMU.</summary>
    public long Emu { get; }

    /// <summary>Gets a value that tells whether the length is within the range of <c>ST_Coordinate</c> (<see cref="MinCoordinate"/> to <see cref="MaxCoordinate"/>, inclusive).</summary>
    public bool IsCoordinate => Emu >= MinCoordinateEmu && Emu <= MaxCoordinateEmu;

    /// <summary>Gets a value that tells whether the length is within the range of <c>ST_Coordinate32</c> (the <see cref="int"/> range, inclusive).</summary>
    public bool IsCoordinate32 => Emu >= int.MinValue && Emu <= int.MaxValue;

    /// <summary>Adds two lengths with checked arithmetic.</summary>
    /// <param name="left">The first length.</param>
    /// <param name="right">The second length.</param>
    /// <returns>The sum.</returns>
    /// <exception cref="OverflowException">The sum does not fit in 64 bits of EMU.</exception>
    public static Length operator +(Length left, Length right)
    {
        return new Length(checked(left.Emu + right.Emu));
    }

    /// <summary>Subtracts two lengths with checked arithmetic.</summary>
    /// <param name="left">The length to subtract from.</param>
    /// <param name="right">The length to subtract.</param>
    /// <returns>The difference.</returns>
    /// <exception cref="OverflowException">The difference does not fit in 64 bits of EMU.</exception>
    public static Length operator -(Length left, Length right)
    {
        return new Length(checked(left.Emu - right.Emu));
    }

    /// <summary>Negates a length with checked arithmetic.</summary>
    /// <param name="value">The length to negate.</param>
    /// <returns>The length with the opposite sign.</returns>
    /// <exception cref="OverflowException"><paramref name="value"/> is <see cref="long.MinValue"/> EMU, whose negation does not fit.</exception>
    public static Length operator -(Length value)
    {
        return new Length(checked(-value.Emu));
    }

    /// <summary>Multiplies a length by an integer with checked arithmetic.</summary>
    /// <param name="left">The length.</param>
    /// <param name="right">The integer factor.</param>
    /// <returns>The product.</returns>
    /// <exception cref="OverflowException">The product does not fit in 64 bits of EMU.</exception>
    public static Length operator *(Length left, long right)
    {
        return new Length(checked(left.Emu * right));
    }

    /// <summary>Tells whether one length is less than another.</summary>
    /// <param name="left">The first length.</param>
    /// <param name="right">The second length.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is less than <paramref name="right"/>.</returns>
    public static bool operator <(Length left, Length right)
    {
        return left.Emu < right.Emu;
    }

    /// <summary>Tells whether one length is less than or equal to another.</summary>
    /// <param name="left">The first length.</param>
    /// <param name="right">The second length.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is not greater than <paramref name="right"/>.</returns>
    public static bool operator <=(Length left, Length right)
    {
        return left.Emu <= right.Emu;
    }

    /// <summary>Tells whether one length is greater than another.</summary>
    /// <param name="left">The first length.</param>
    /// <param name="right">The second length.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is greater than <paramref name="right"/>.</returns>
    public static bool operator >(Length left, Length right)
    {
        return left.Emu > right.Emu;
    }

    /// <summary>Tells whether one length is greater than or equal to another.</summary>
    /// <param name="left">The first length.</param>
    /// <param name="right">The second length.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is not less than <paramref name="right"/>.</returns>
    public static bool operator >=(Length left, Length right)
    {
        return left.Emu >= right.Emu;
    }

    /// <summary>Returns the smaller of two lengths.</summary>
    /// <param name="a">The first length.</param>
    /// <param name="b">The second length.</param>
    /// <returns>The smaller length; <paramref name="a"/> when they are equal.</returns>
    public static Length Min(Length a, Length b)
    {
        return b.Emu < a.Emu ? b : a;
    }

    /// <summary>Returns the larger of two lengths.</summary>
    /// <param name="a">The first length.</param>
    /// <param name="b">The second length.</param>
    /// <returns>The larger length; <paramref name="a"/> when they are equal.</returns>
    public static Length Max(Length a, Length b)
    {
        return b.Emu > a.Emu ? b : a;
    }

    /// <summary>Compares this length with another by EMU value.</summary>
    /// <param name="other">The length to compare with.</param>
    /// <returns>A negative number, zero or a positive number when this length is less than, equal to or greater than <paramref name="other"/>.</returns>
    public int CompareTo(Length other)
    {
        return Emu.CompareTo(other.Emu);
    }

    /// <summary>Returns the absolute value of the length.</summary>
    /// <returns>The length without its sign.</returns>
    /// <exception cref="OverflowException">The length is <see cref="long.MinValue"/> EMU, whose absolute value does not fit.</exception>
    public Length Abs()
    {
        return Emu < 0 ? new Length(checked(-Emu)) : this;
    }

    /// <summary>Limits the length to an inclusive range.</summary>
    /// <param name="min">The lower bound.</param>
    /// <param name="max">The upper bound.</param>
    /// <returns><paramref name="min"/> when the length is below it, <paramref name="max"/> when it is above, otherwise the length itself.</returns>
    /// <exception cref="ArgumentException"><paramref name="min"/> is greater than <paramref name="max"/>.</exception>
    public Length Clamp(Length min, Length max)
    {
        if (min.Emu > max.Emu)
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The lower bound ({min.Emu} EMU) is greater than the upper bound ({max.Emu} EMU)."),
                nameof(min));
        }

        if (Emu < min.Emu)
        {
            return min;
        }

        return Emu > max.Emu ? max : this;
    }
}
