// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Deterministic arc sine, decimal logarithm, cube root, hypotenuse, and sine and cosine of degrees, from the kernels of
// DeterministicMath.Trig.cs and DeterministicMath.Exp.cs (spec 04 section 6.6, FR-CORE-110, FR-CORE-111, FR-CORE-113).
//
// The rules of those files apply, with one more operation: Math.Sqrt, which IEEE 754 requires to be correctly rounded (FR-CORE-111).
// Every function keeps its intermediate results as double-doubles and rounds once at the end, so each is within 1 ULP:
//
//   Asin            c = sqrt(1 - x^2) as h + l, where 1 - x^2 is a double-double and l = (1 - x^2 - h^2) / 2h. The angle is atan(x / h) and
//                   d atan(x / c) / dc = -x on the unit circle, so l adds -x l. From atan(x / h) up to 45 degrees and pi/2 - atan(h / x) above.
//   Log10           (hi + lo) of LogCore, times 1 / ln 10 as a double-double. The result of a power of ten is the integer.
//   Cbrt            exp((hi + lo) / 3) with LogCore and ExpCore. The result of a cube is its root.
//   Hypot           sqrt(x^2 + y^2) as h + l, like Asin, after an exact scaling by a power of two.
//   SinCosDegrees   r = degrees - 90 n is exact (IEEE 754 remainder), and r pi / 180 is a double-double for the kernels.
using System;

namespace PowerSharp.Primitives.Geometry;

public static partial class DeterministicMath
{
    /// <summary>Computes the arc sine of a value.</summary>
    /// <param name="value">The sine value, in [-1, 1].</param>
    /// <returns>
    /// The angle in radians in [-pi/2, pi/2], within 1 ULP of the exact value. NaN for NaN and for values outside [-1, 1]; the signed zero for a
    /// signed zero.
    /// </returns>
    public static double Asin(double value)
    {
        double x = Math.Abs(value);
        if (!(x <= 1.0))
        {
            return double.NaN;
        }

        if (x < TinyArgument)
        {
            return value;
        }

        double r;
        if (x == 1.0)
        {
            r = PiOver2Hi;
        }
        else
        {
            double square = TwoProd(x, x, out double squareLo);
            double rest = TwoSum(1.0, -square, out double restLo);
            double h = SqrtCore(rest, restLo - squareLo, out double l);
            if (x <= h)
            {
                double hi = AtanRatio(x, h, out double lo);
                r = hi + (lo - (x * l));
            }
            else
            {
                double hi = AtanRatio(h, x, out double lo);
                double s = TwoSum(PiOver2Hi, -hi, out double e);
                r = s + (e + ((PiOver2Lo - lo) - (x * l)));
            }
        }

        return value < 0.0 ? -r : r;
    }

    /// <summary>Computes the decimal (base 10) logarithm of a value.</summary>
    /// <param name="x">The value.</param>
    /// <returns>
    /// The decimal logarithm, within 1 ULP of the exact value, and exactly the exponent for a power of ten. -infinity for positive or negative
    /// zero, +0 for 1, +infinity for +infinity, and NaN for negative values and NaN.
    /// </returns>
    public static double Log10(double x)
    {
        if (!(x > 0.0) || x > double.MaxValue || x == 1.0)
        {
            return Log(x);
        }

        double hi = LogCore(x, out double lo);
        double p = TwoProd(hi, InvLn10Hi, out double e);
        return p + (e + ((hi * InvLn10Lo) + (lo * InvLn10Hi)));
    }

    /// <summary>Computes the cube root of a value.</summary>
    /// <param name="x">The value. It may be negative.</param>
    /// <returns>
    /// The cube root with the sign of <paramref name="x"/>, within 1 ULP of the exact value, and exactly the root for a cube. Zeros, infinities and
    /// NaN are returned as they are.
    /// </returns>
    public static double Cbrt(double x)
    {
        double ax = Math.Abs(x);
        if (ax == 0.0 || !(ax <= double.MaxValue))
        {
            return x;
        }

        double r = 1.0;
        if (ax != 1.0)
        {
            double hi = LogCore(ax, out double lo);
            double q = hi / 3.0;
            double p = TwoProd(q, 3.0, out double e);
            r = ExpCore(q, (((hi - p) - e) + lo) / 3.0);
        }

        return x < 0.0 ? -r : r;
    }

    /// <summary>Computes the length of the hypotenuse of a right triangle, without overflow or underflow on the way.</summary>
    /// <param name="x">The length of one leg. The sign has no effect.</param>
    /// <param name="y">The length of the other leg. The sign has no effect.</param>
    /// <returns>
    /// The square root of the sum of the squares, within 1 ULP of the exact value. +infinity when an argument is infinite, even when the other one is
    /// NaN; otherwise NaN when an argument is NaN.
    /// </returns>
    public static double Hypot(double x, double y)
    {
        double large = Math.Abs(x);
        double small = Math.Abs(y);
        if (double.IsInfinity(large) || double.IsInfinity(small))
        {
            return double.PositiveInfinity;
        }

        if (double.IsNaN(large) || double.IsNaN(small))
        {
            return double.NaN;
        }

        if (large < small)
        {
            (large, small) = (small, large);
        }

        // The smaller leg adds less than a quarter of a unit in the last place: small^2 / (2 large).
        if (small == 0.0 || small < large * TinyRatio)
        {
            return large;
        }

        int exponent = Math.ILogB(large);
        large = Math.ScaleB(large, -exponent);
        small = Math.ScaleB(small, -exponent);
        double a = TwoProd(large, large, out double aLo);
        double b = TwoProd(small, small, out double bLo);
        double sum = TwoSum(a, b, out double e);
        double h = SqrtCore(sum, e + (aLo + bLo), out double l);
        return Math.ScaleB(h + l, exponent);
    }

    /// <summary>Computes the sine and the cosine of an angle in degrees.</summary>
    /// <param name="degrees">The angle in degrees. Any finite double is accepted.</param>
    /// <returns>
    /// The sine and the cosine, each within 1 ULP of the exact value of the double <paramref name="degrees"/>, and exactly 0, 1 or -1 for a multiple
    /// of 90 degrees. Both are NaN for NaN and for infinities. The sine of a signed zero is that zero.
    /// </returns>
    /// <remarks>An angle in degrees that is multiplied by <c>Math.PI / 180</c> first has a cosine of 6.12e-17 at 90 degrees; this function gives 0.</remarks>
    public static (double Sin, double Cos) SinCosDegrees(double degrees)
    {
        if (!(Math.Abs(degrees) <= double.MaxValue))
        {
            return (double.NaN, double.NaN);
        }

        if (degrees == 0.0)
        {
            return (degrees, 1.0);
        }

        // Both remainders are exact.
        double turn = degrees % 360.0;
        double r = Math.IEEERemainder(turn, 90.0);
        int n = (int)Math.Round((turn - r) / 90.0);
        double sin;
        double cos;
        if (Math.Abs(r) < TinyArgument)
        {
            sin = r * PiOver180Hi;
            cos = 1.0;
        }
        else
        {
            double y = TwoProd(r, PiOver180Hi, out double yLo);
            yLo += r * PiOver180Lo;
            sin = SinKernel(y, yLo);
            cos = CosKernel(y, yLo);
        }

        // 0.0 - v, so that a zero has no sign.
        return (n & 3) switch
        {
            0 => (sin, cos),
            1 => (cos, 0.0 - sin),
            2 => (0.0 - sin, -cos),
            _ => (-cos, 0.0 + sin),
        };
    }

    /// <summary>The square root of the double-double hi + lo, hi in [2^-60, 2^60], as a double-double: the correctly rounded root of hi and the rest.</summary>
    private static double SqrtCore(double hi, double lo, out double rootLo)
    {
        double h = Math.Sqrt(hi);
        double square = TwoProd(h, h, out double squareLo);
        rootLo = (((hi - square) - squareLo) + lo) / (2.0 * h);
        return h;
    }

    // ---- Constants, derived like those of the other files: the nearest double and the nearest double to the remainder --------------------

    /// <summary>pi / 180 rounded to double.</summary>
    internal const double PiOver180Hi = 1.74532925199432954744E-02;

    /// <summary>pi / 180 minus <see cref="PiOver180Hi"/>, rounded to double.</summary>
    internal const double PiOver180Lo = 2.94865227087016868684E-19;

    /// <summary>1 / ln 10 rounded to double.</summary>
    internal const double InvLn10Hi = 4.34294481903251816668E-01;

    /// <summary>1 / ln 10 minus <see cref="InvLn10Hi"/>, rounded to double.</summary>
    internal const double InvLn10Lo = 1.09831965021676507274E-17;
}
