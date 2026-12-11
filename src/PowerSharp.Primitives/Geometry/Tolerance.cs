// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// Comparisons of floating-point values by absolute epsilon and by distance in units in the last place (ULP)
/// (FR-CORE-096).
/// </summary>
/// <remarks>
/// <para>
/// The page-space default epsilon is <see cref="PagePoints"/>, 1/4096 pt, the resolution of the display-list
/// debug serializer (spec 03 section 9). All methods are pure, culture-invariant and deterministic.
/// </para>
/// <para>
/// NaN is never near anything, not even itself. Infinities are near only an equal infinity under the epsilon
/// comparisons; under the ULP comparisons they follow the IEEE 754 ordering, in which positive infinity is the
/// value after <see cref="double.MaxValue"/>. Positive and negative zero are equal and have distance zero.
/// </para>
/// </remarks>
public static class Tolerance
{
    /// <summary>The default page-space epsilon, 1/4096 point (exactly representable as <see cref="float"/> and <see cref="double"/>).</summary>
    public const float PagePoints = 1f / 4096f;

    /// <summary>Tells whether two values differ by at most <paramref name="epsilon"/>.</summary>
    /// <param name="a">The first value.</param>
    /// <param name="b">The second value.</param>
    /// <param name="epsilon">The largest accepted absolute difference; it must not be negative or NaN.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="a"/> equals <paramref name="b"/> or <c>|a - b| &lt;= epsilon</c>;
    /// <see langword="false"/> when either value is NaN.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="epsilon"/> is negative or NaN.</exception>
    // The signature with the optional epsilon is fixed by spec 04 section 3.3. The overloads for other types have the same parameter count but differ in the type of the first two arguments, so no call is ambiguous; RS0027 guards against adding optional parameters to an existing API, which does not apply to a new one.
#pragma warning disable RS0027
    public static bool NearlyEqual(float a, float b, float epsilon = PagePoints)
#pragma warning restore RS0027
    {
        ValidateEpsilon(epsilon);
        return a == b || Math.Abs((double)a - b) <= epsilon;
    }

    /// <summary>Tells whether two values differ by at most <paramref name="epsilon"/>.</summary>
    /// <param name="a">The first value.</param>
    /// <param name="b">The second value.</param>
    /// <param name="epsilon">The largest accepted absolute difference; it must not be negative or NaN. Pass <see cref="PagePoints"/> for the page-space default.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="a"/> equals <paramref name="b"/> or <c>|a - b| &lt;= epsilon</c>;
    /// <see langword="false"/> when either value is NaN.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="epsilon"/> is negative or NaN.</exception>
    public static bool NearlyEqual(double a, double b, double epsilon)
    {
        ValidateEpsilon(epsilon);
        return a == b || Math.Abs(a - b) <= epsilon;
    }

    /// <summary>Tells whether both coordinates of two points differ by at most <paramref name="epsilon"/>.</summary>
    /// <param name="a">The first point.</param>
    /// <param name="b">The second point.</param>
    /// <param name="epsilon">The largest accepted absolute difference per coordinate.</param>
    /// <returns><see langword="true"/> when both coordinates are <see cref="NearlyEqual(float, float, float)"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="epsilon"/> is negative or NaN.</exception>
    public static bool NearlyEqual(PointF a, PointF b, float epsilon)
    {
        return NearlyEqual(a.X, b.X, epsilon) && NearlyEqual(a.Y, b.Y, epsilon);
    }

    /// <summary>Tells whether the width and height of two sizes differ by at most <paramref name="epsilon"/>.</summary>
    /// <param name="a">The first size.</param>
    /// <param name="b">The second size.</param>
    /// <param name="epsilon">The largest accepted absolute difference per component.</param>
    /// <returns><see langword="true"/> when both components are <see cref="NearlyEqual(float, float, float)"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="epsilon"/> is negative or NaN.</exception>
    public static bool NearlyEqual(SizeF a, SizeF b, float epsilon)
    {
        return NearlyEqual(a.Width, b.Width, epsilon) && NearlyEqual(a.Height, b.Height, epsilon);
    }

    /// <summary>Tells whether the four components of two rectangles differ by at most <paramref name="epsilon"/>.</summary>
    /// <param name="a">The first rectangle.</param>
    /// <param name="b">The second rectangle.</param>
    /// <param name="epsilon">The largest accepted absolute difference per component.</param>
    /// <returns><see langword="true"/> when all four components are <see cref="NearlyEqual(float, float, float)"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="epsilon"/> is negative or NaN.</exception>
    public static bool NearlyEqual(RectangleF a, RectangleF b, float epsilon)
    {
        return NearlyEqual(a.X, b.X, epsilon)
            && NearlyEqual(a.Y, b.Y, epsilon)
            && NearlyEqual(a.Width, b.Width, epsilon)
            && NearlyEqual(a.Height, b.Height, epsilon);
    }

    /// <summary>Tells whether both coordinates of two points differ by at most <see cref="PagePoints"/>.</summary>
    /// <param name="a">The first point.</param>
    /// <param name="b">The second point.</param>
    /// <returns><see langword="true"/> when both coordinates are within the page-space default epsilon.</returns>
    public static bool NearlyEqual(PointF a, PointF b)
    {
        return NearlyEqual(a, b, PagePoints);
    }

    /// <summary>Tells whether the width and height of two sizes differ by at most <see cref="PagePoints"/>.</summary>
    /// <param name="a">The first size.</param>
    /// <param name="b">The second size.</param>
    /// <returns><see langword="true"/> when both components are within the page-space default epsilon.</returns>
    public static bool NearlyEqual(SizeF a, SizeF b)
    {
        return NearlyEqual(a, b, PagePoints);
    }

    /// <summary>Tells whether the four components of two rectangles differ by at most <see cref="PagePoints"/>.</summary>
    /// <param name="a">The first rectangle.</param>
    /// <param name="b">The second rectangle.</param>
    /// <returns><see langword="true"/> when all four components are within the page-space default epsilon.</returns>
    public static bool NearlyEqual(RectangleF a, RectangleF b)
    {
        return NearlyEqual(a, b, PagePoints);
    }
    /// <summary>Counts the representable <see cref="double"/> values between two values.</summary>
    /// <param name="a">The first value.</param>
    /// <param name="b">The second value.</param>
    /// <returns>
    /// The number of steps from one value to the other in the IEEE 754 ordering; the distance is zero for equal values
    /// and for the two zeros, one between the largest subnormal and the smallest normal value, and two between the
    /// smallest positive and the smallest negative subnormal. <see cref="ulong.MaxValue"/> when either value is NaN.
    /// </returns>
    public static ulong UlpDistance(double a, double b)
    {
        if (double.IsNaN(a) || double.IsNaN(b))
        {
            return ulong.MaxValue;
        }

        long ordered = OrderedBits(a);
        long other = OrderedBits(b);
        return unchecked(ordered >= other ? (ulong)ordered - (ulong)other : (ulong)other - (ulong)ordered);
    }

    /// <summary>Counts the representable <see cref="float"/> values between two values.</summary>
    /// <param name="a">The first value.</param>
    /// <param name="b">The second value.</param>
    /// <returns>
    /// The number of steps from one value to the other in the IEEE 754 ordering; see
    /// <see cref="UlpDistance(double, double)"/> for the rules. <see cref="uint.MaxValue"/> when either value is NaN.
    /// </returns>
    public static uint UlpDistance(float a, float b)
    {
        if (float.IsNaN(a) || float.IsNaN(b))
        {
            return uint.MaxValue;
        }

        int ordered = OrderedBits(a);
        int other = OrderedBits(b);
        return unchecked(ordered >= other ? (uint)ordered - (uint)other : (uint)other - (uint)ordered);
    }

    /// <summary>Tells whether two values are at most <paramref name="ulps"/> representable values apart.</summary>
    /// <param name="a">The first value.</param>
    /// <param name="b">The second value.</param>
    /// <param name="ulps">The largest accepted distance in ULP; it must not be negative.</param>
    /// <returns><see langword="true"/> when <see cref="UlpDistance(double, double)"/> is at most <paramref name="ulps"/>; <see langword="false"/> when either value is NaN.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ulps"/> is negative.</exception>
    public static bool WithinUlps(double a, double b, int ulps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ulps);
        return UlpDistance(a, b) <= (ulong)ulps;
    }

    /// <summary>Tells whether two values are at most <paramref name="ulps"/> representable values apart.</summary>
    /// <param name="a">The first value.</param>
    /// <param name="b">The second value.</param>
    /// <param name="ulps">The largest accepted distance in ULP; it must not be negative.</param>
    /// <returns><see langword="true"/> when <see cref="UlpDistance(float, float)"/> is at most <paramref name="ulps"/>; <see langword="false"/> when either value is NaN.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ulps"/> is negative.</exception>
    public static bool WithinUlps(float a, float b, int ulps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ulps);
        return UlpDistance(a, b) <= (uint)ulps;
    }

    // Maps the IEEE 754 bit pattern to an integer that grows with the value: negative values count down from zero
    // and both zeros map to 0, so the integer difference is the number of representable values in between.
    private static long OrderedBits(double value)
    {
        long bits = BitConverter.DoubleToInt64Bits(value);
        return bits < 0 ? long.MinValue - bits : bits;
    }

    private static int OrderedBits(float value)
    {
        int bits = BitConverter.SingleToInt32Bits(value);
        return bits < 0 ? int.MinValue - bits : bits;
    }

    private static void ValidateEpsilon(double epsilon)
    {
        if (!(epsilon >= 0d))
        {
            throw new ArgumentOutOfRangeException(nameof(epsilon), epsilon, "The epsilon must be zero or positive and not NaN.");
        }
    }
}
