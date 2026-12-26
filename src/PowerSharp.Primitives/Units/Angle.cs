// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Numerics;

namespace PowerSharp.Primitives;

/// <summary>
/// A rotation angle stored as a signed 32-bit count of 1/60,000 degree, the unit of the OOXML simple type
/// <c>ST_Angle</c> (FR-CORE-040). The default value is zero.
/// </summary>
/// <remarks>
/// <para>
/// An angle is never normalized implicitly: a value such as 21,600,000 (a full turn) or -5,400,000 is kept as it was
/// created so that files round-trip unchanged (FR-CORE-046). Use <see cref="Normalize"/> or
/// <see cref="NormalizeSigned"/> when an angle in a fixed range is needed. Equality, ordering and hashing use the
/// unit count only, so 0 and 21,600,000 are different values.
/// </para>
/// <para>
/// Addition, subtraction and negation use checked 32-bit arithmetic and throw <see cref="OverflowException"/> when the
/// result does not fit (FR-CORE-042), independent of the <c>checked</c>/<c>unchecked</c> context of the caller.
/// </para>
/// </remarks>
[JsonConverter(typeof(AngleLiteralJsonConverter))]
public readonly partial record struct Angle :
    IComparable<Angle>,
    IAdditionOperators<Angle, Angle, Angle>,
    ISubtractionOperators<Angle, Angle, Angle>,
    IUnaryNegationOperators<Angle, Angle>,
    IComparisonOperators<Angle, Angle, bool>
{
    /// <summary>Units in one degree (60,000).</summary>
    public const int UnitsPerDegree = 60_000;

    /// <summary>Units in a full turn, 360 degrees (21,600,000).</summary>
    public const int FullCircleUnits = 21_600_000;

    private const int QuarterUnits = 5_400_000;
    private const int HalfUnits = 10_800_000;

    /// <summary>The angle of 0 degrees. Equal to <see langword="default"/>.</summary>
    public static readonly Angle Zero = new(0);

    /// <summary>The angle of 90 degrees (5,400,000 units).</summary>
    public static readonly Angle Quarter = new(QuarterUnits);

    /// <summary>The angle of 180 degrees (10,800,000 units).</summary>
    public static readonly Angle Half = new(HalfUnits);

    /// <summary>Initializes an angle from a number of 1/60,000 degree.</summary>
    /// <param name="units">The angle in 1/60,000 degree. Any <see cref="int"/> value is accepted and kept as given.</param>
    public Angle(int units)
    {
        Units = units;
    }

    /// <summary>Gets the angle in units of 1/60,000 degree, exactly as created or read.</summary>
    public int Units { get; }

    /// <summary>Gets the angle in degrees, computed as <c>units / 60,000.0</c>.</summary>
    public double Degrees => Units / (double)UnitsPerDegree;

    /// <summary>Gets the angle in radians, computed as <c>units × π / 10,800,000</c> in double precision.</summary>
    public double Radians => Units * Math.PI / HalfUnits;

    /// <summary>Gets a value that tells whether the angle is a whole multiple of 90 degrees (including 0, negative and larger-than-a-turn values).</summary>
    public bool IsMultipleOfQuarter => Units % QuarterUnits == 0;

    /// <summary>Creates an angle from degrees, rounded to the nearest unit with ties away from zero.</summary>
    /// <param name="degrees">The angle in degrees.</param>
    /// <returns>The angle.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="degrees"/> is NaN or infinite, or the angle does not fit in a signed 32-bit count of 1/60,000 degree.</exception>
    public static Angle FromDegrees(double degrees)
    {
        return new Angle(Rounding.ToInt32(degrees * UnitsPerDegree, nameof(degrees)));
    }

    /// <summary>Creates an angle from radians, rounded to the nearest unit with ties away from zero.</summary>
    /// <param name="radians">The angle in radians.</param>
    /// <returns>The angle.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="radians"/> is NaN or infinite, or the angle does not fit in a signed 32-bit count of 1/60,000 degree.</exception>
    public static Angle FromRadians(double radians)
    {
        return new Angle(Rounding.ToInt32(radians * HalfUnits / Math.PI, nameof(radians)));
    }

    /// <summary>Adds two angles with checked arithmetic.</summary>
    /// <param name="left">The first angle.</param>
    /// <param name="right">The second angle.</param>
    /// <returns>The sum, not normalized.</returns>
    /// <exception cref="OverflowException">The sum does not fit in 32 bits of units.</exception>
    public static Angle operator +(Angle left, Angle right)
    {
        return new Angle(checked(left.Units + right.Units));
    }

    /// <summary>Subtracts two angles with checked arithmetic.</summary>
    /// <param name="left">The angle to subtract from.</param>
    /// <param name="right">The angle to subtract.</param>
    /// <returns>The difference, not normalized.</returns>
    /// <exception cref="OverflowException">The difference does not fit in 32 bits of units.</exception>
    public static Angle operator -(Angle left, Angle right)
    {
        return new Angle(checked(left.Units - right.Units));
    }

    /// <summary>Negates an angle with checked arithmetic.</summary>
    /// <param name="value">The angle to negate.</param>
    /// <returns>The angle with the opposite sign.</returns>
    /// <exception cref="OverflowException"><paramref name="value"/> is <see cref="int.MinValue"/> units, whose negation does not fit.</exception>
    public static Angle operator -(Angle value)
    {
        return new Angle(checked(-value.Units));
    }

    /// <summary>Tells whether one angle is less than another.</summary>
    /// <param name="left">The first angle.</param>
    /// <param name="right">The second angle.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> has fewer units than <paramref name="right"/>.</returns>
    public static bool operator <(Angle left, Angle right)
    {
        return left.Units < right.Units;
    }

    /// <summary>Tells whether one angle is less than or equal to another.</summary>
    /// <param name="left">The first angle.</param>
    /// <param name="right">The second angle.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> does not have more units than <paramref name="right"/>.</returns>
    public static bool operator <=(Angle left, Angle right)
    {
        return left.Units <= right.Units;
    }

    /// <summary>Tells whether one angle is greater than another.</summary>
    /// <param name="left">The first angle.</param>
    /// <param name="right">The second angle.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> has more units than <paramref name="right"/>.</returns>
    public static bool operator >(Angle left, Angle right)
    {
        return left.Units > right.Units;
    }

    /// <summary>Tells whether one angle is greater than or equal to another.</summary>
    /// <param name="left">The first angle.</param>
    /// <param name="right">The second angle.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> does not have fewer units than <paramref name="right"/>.</returns>
    public static bool operator >=(Angle left, Angle right)
    {
        return left.Units >= right.Units;
    }

    /// <summary>Compares this angle with another by unit count (not by direction on the circle).</summary>
    /// <param name="other">The angle to compare with.</param>
    /// <returns>A negative number, zero or a positive number when this angle has fewer, as many or more units than <paramref name="other"/>.</returns>
    public int CompareTo(Angle other)
    {
        return Units.CompareTo(other.Units);
    }

    /// <summary>Maps the angle into [0°, 360°), that is into 0 to 21,599,999 units.</summary>
    /// <remarks>Computed as <c>((units mod 21,600,000) + 21,600,000) mod 21,600,000</c> in 64 bits, so every <see cref="int"/> value is accepted.</remarks>
    /// <returns>The equivalent angle in the half-open range.</returns>
    public Angle Normalize()
    {
        return new Angle(NormalizeUnits(Units));
    }

    /// <summary>Maps the angle into (-180°, 180°], that is into -10,799,999 to 10,800,000 units.</summary>
    /// <returns>The equivalent angle in the range; 180 degrees stays +180 degrees.</returns>
    public Angle NormalizeSigned()
    {
        int value = NormalizeUnits(Units);
        return new Angle(value > HalfUnits ? value - FullCircleUnits : value);
    }

    /// <summary>Computes the sine and cosine of the angle.</summary>
    /// <remarks>
    /// For every multiple of 90 degrees (see <see cref="IsMultipleOfQuarter"/>), in any turn, the result is exactly
    /// 0, 1 or -1 (never negative zero); it is decided from the unit count, because the radian value of such an angle is
    /// not exact in a double. Every other angle uses <see cref="DeterministicMath.SinCos(double)"/> of <see cref="Radians"/>
    /// and so gives the same bits on every platform (FR-CORE-044).
    /// </remarks>
    /// <returns>The sine and the cosine.</returns>
    public (double Sin, double Cos) SinCos()
    {
        if (IsMultipleOfQuarter)
        {
            int quarter = (Units / QuarterUnits) & 3;
            switch (quarter)
            {
                case 0:
                    return (0.0, 1.0);
                case 1:
                    return (1.0, 0.0);
                case 2:
                    return (0.0, -1.0);
                default:
                    return (-1.0, 0.0);
            }
        }

        return DeterministicMath.SinCos(Radians);
    }

    private static int NormalizeUnits(int units)
    {
        long value = units % (long)FullCircleUnits;
        if (value < 0)
        {
            value += FullCircleUnits;
        }

        return (int)value;
    }
}
