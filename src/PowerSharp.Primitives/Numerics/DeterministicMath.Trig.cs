// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Deterministic trigonometry (spec 04 section 6.6, FR-CORE-110, FR-CORE-111, FR-CORE-113, T04.02.01).
//
// WHY THIS EXISTS
//
// System.Math.Sin, Cos, Tan, Atan and Atan2 call the C runtime of the platform (or a hardware instruction), and
// their last bits differ between operating systems, CPU architectures, runtime versions and JIT versus NativeAOT.
// Saved and exported output must not. This file computes the same bits everywhere by fixing the algorithm:
//
//   * Only IEEE 754 basic operations are used: +, -, *, /, comparison, conversion between double and integers,
//     Math.Abs (a bit operation) and integer arithmetic. There is no call to a transcendental function of Math or
//     MathF, no Math.FusedMultiplyAdd, no Math.Sqrt, and no vector code. The .NET JIT never contracts a * b + c
//     into a fused multiply-add on its own, and double arithmetic is done in SSE2/AdvSimd scalar registers, never
//     in x87 extended precision, so every operation rounds exactly once to double in the order written here.
//   * Products that must be exact (Cody-Waite) are exact by construction: one factor has at most 33 significant
//     bits and the other is an integer below 2^20. Error terms of products come from Dekker's algorithm
//     (Veltkamp splitting), which needs no fused multiply-add.
//   * NaN results are the constant double.NaN and never the result of an operation, because the sign bit of a
//     NaN produced by hardware differs between x64 and arm64.
//
// ALGORITHMS AND ERROR BOUNDS (U = unit in the last place of the exact result; the measured maxima are in the
// test project, DeterministicTrigTests)
//
// SinCos, Sin, Cos (measured maximum 0.77 U over 1.6 million random and 22,000 edge arguments; analysis bound 0.8 U)
//   1. x = +-0, NaN, infinity and |x| < 2^-27 are answered directly.
//   2. Argument reduction to x = n pi/2 + (yHi + yLo) with |y| <= pi/4 (+ 2^-33) and the error of y below 2^-66
//      relative to y, in three tiers:
//        |x| <= pi/4       no reduction.
//        |x| < 2^20        Cody-Waite with four parts of pi/2 (see Constants): n = round(x 2/pi), then
//                          x - n P1 (exact, Sterbenz), then n P2 and n P3 subtracted with TwoSum (exact), then
//                          n P4 in double. The result is a double-double. The neglected tail
//                          (pi/2 - P1 - P2 - P3 - P4) n is below 2^-140; |y| is at least 2^-62 for every double,
//                          so the relative error of y is below 2^-78.
//        |x| >= 2^20       Payne-Hanek: x = m 2^e with m a 53-bit integer. Only bits i >= e - 1 of the binary
//                          expansion of 2/pi matter modulo 4. A 192-bit window F of the table starting at bit
//                          max(1, e - 1) is multiplied by m exactly (245-bit product, 128-bit UInt128 arithmetic).
//                          The two bits at the units position are n mod 4, the next 128 bits are the fraction f
//                          (truncation error below 2^-128 absolute, F truncation below 2^-137). f is rounded to
//                          the nearest integer (n + 1 and f - 1 when f >= 1/2), converted to a double-double
//                          fHi + fLo (106 bits kept) and multiplied by the double-double pi/2 (Dekker product).
//                          The smallest |y| over all doubles is about 2^-61, so the relative error of y is below
//                          2^-66 (the kept fraction has 128 bits; a sine or cosine is off by 2^-66 relative, which
//                          is 0.0001 U).
//   3. Kernels on (y, yLo), |y| <= 0.79, fixed-order Horner evaluation of minimax polynomials (Constants file):
//        sin(y + yLo) = y + (y z P(z) + yLo (1 - z/2))                        z = y y
//        cos(y + yLo) = w + (((1 - w) - z/2) + (z z Q(z) - y yLo)),  w = 1 - z/2
//      The sum y + tail has a tail below 0.1 |y|, so the tail's own rounding error is about 0.05 U and the final
//      addition rounds once (0.5 U). In the cosine kernel (1 - w) - z/2 recovers the rounding error of w exactly
//      (w is in [0.69, 1], so 1 - w is exact), leaving the rounding error of z (0.15 U) as the largest other term.
//   4. Quadrant: n mod 4 = 0: (S, C); 1: (C, -S); 2: (-S, -C); 3: (-C, S). sin is odd, cos is even.
//
// Tan (measured maximum 0.73 U over 400,000 random and 22,000 edge arguments; analysis bound 0.8 U)
//   Same reduction. tan(y + yLo) = y + y^3 T1 + y^3 z R(z) + yLo (1 + w w), where T1 + z R(z) is a degree-14
//   minimax polynomial in z (error 3.6e-18 relative to y) and w is the tangent to double precision. The leading
//   term y^3 T1 (up to 0.2 y, the largest rounding risk) is computed from z = y y and y^3 as exact double-doubles
//   (Dekker products), the remaining terms in double, and the sum is a double-double wHi + wLo. For even n the
//   result is wHi; for odd n it is -1 / tan(y): q = 1 / wHi with one correction step (residual from an exact
//   Dekker product), so the division adds at most 0.5 U.
//
// Atan2 and Atan (measured maximum 0.51 U over 800,000 random and 14,000 edge pairs; analysis bound 0.55 U)
//   atan2(y, x) works on a = min(|x|, |y|) / max(|x|, |y|) in [0, 1] and puts the angle back by octant.
//     1. q = a rounded to double; the exact residual num - q den (Dekker product) gives the low part qLo, so
//        q + qLo is a to 2^-106 relative.
//     2. k = round(8 q), c = k / 8 (exact). u = (a - c) / (1 + a c) is computed in double-double: the numerator
//        q - c is exact (TwoSum), the denominator comes from a Dekker product, and one division with a residual
//        correction gives u = u0 + u1 with |u| < 1/16 and relative error 2^-100.
//     3. atan(a) = atan(c) + atan(u) with atan(c) from a double-double table (Constants) and atan(u) = u + u z P(z)
//        with a degree-4 minimax polynomial (error 1.5e-19 relative to u). The result is a double-double
//        (hi, lo) assembled with TwoSum, so the only rounding of the result is the final one.
//     4. Octant: pi/2 - theta when |y| > |x|, pi - theta when x < 0 (and pi/2 + theta for both), using
//        double-double pi and pi/2; the sign of y is applied last. Ratios below 2^-30 return q directly.
//   atan(x) is atan2(x, 1).
//
// SPECIAL VALUES (IEEE 754 / C99 Annex F)
//   sin(+-0) = +-0, cos(+-0) = 1, tan(+-0) = +-0; sin, cos, tan of NaN or +-infinity are NaN.
//   atan2(+-0, +0) = +-0, atan2(+-0, -0) = +-pi, atan2(+-0, x < 0) = +-pi, atan2(+-0, x > 0) = +-0,
//   atan2(y > 0, +-0) = +pi/2 (and -pi/2 for y < 0), atan2(+-inf, +inf) = +-pi/4, atan2(+-inf, -inf) = +-3pi/4,
//   atan2(+-inf, finite) = +-pi/2, atan2(finite, +inf) = +-0, atan2(finite, -inf) = +-pi, any NaN gives NaN.
//   For the argument pi/2 given as double the result is that of the double, not of the real pi/2 (cos is
//   6.12e-17, not 0); exact results at multiples of 90 degrees are the job of Angle.SinCos (FR-CORE-044), which
//   checks the integer units first.
using System;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// Trigonometric, exponential, power and logarithm functions whose results are bit-identical on every supported
/// runtime identifier and runtime (JIT and NativeAOT), because they use a fixed algorithm built from IEEE 754
/// basic operations instead of the platform C runtime (spec 04 section 6.6, FR-CORE-110).
/// </summary>
/// <remarks>
/// <para>
/// Unit conversions, color transforms and geometry helpers whose results can reach saved or exported output must
/// use these functions instead of the transcendental functions of <see cref="Math"/> (FR-CORE-112). Every function
/// is accurate to within 1 unit in the last place (ULP) of the exact result over its whole domain
/// (FR-CORE-111) and allocation-free.
/// </para>
/// <para>
/// The implementation uses neither fused multiply-add nor vector instructions (FR-CORE-113).
/// </para>
/// </remarks>
public static partial class DeterministicMath
{
    /// <summary>Computes the sine and the cosine of an angle in radians with one argument reduction.</summary>
    /// <param name="radians">The angle in radians. Any finite double is accepted, including huge ones.</param>
    /// <returns>
    /// The sine and the cosine, each within 1 ULP of the exact value of the double <paramref name="radians"/>.
    /// Both are NaN for NaN and for positive and negative infinity. The sine of positive or negative zero is zero
    /// with the same sign and its cosine is 1.
    /// </returns>
    /// <remarks>
    /// The result is for the exact value of the double: the argument <c>Math.PI / 2</c> is not exactly a quarter
    /// turn, so its cosine is 6.12e-17 and not zero. Use <c>Angle.SinCos</c> for exact results at multiples of
    /// 90 degrees.
    /// </remarks>
    public static (double Sin, double Cos) SinCos(double radians)
    {
        if (radians == 0.0)
        {
            return (radians, 1.0);
        }

        double ax = Math.Abs(radians);
        if (!(ax <= double.MaxValue))
        {
            return (double.NaN, double.NaN);
        }

        if (ax < TinyArgument)
        {
            return (radians, 1.0);
        }

        int n = Reduce(ax, out double y, out double yLo);
        double s = SinKernel(y, yLo);
        double c = CosKernel(y, yLo);
        double sin;
        double cos;
        switch (n & 3)
        {
            case 0:
                sin = s;
                cos = c;
                break;
            case 1:
                sin = c;
                cos = -s;
                break;
            case 2:
                sin = -s;
                cos = -c;
                break;
            default:
                sin = -c;
                cos = s;
                break;
        }

        return (radians < 0.0 ? -sin : sin, cos);
    }

    /// <summary>Computes the sine of an angle in radians.</summary>
    /// <param name="radians">The angle in radians. Any finite double is accepted.</param>
    /// <returns>
    /// The sine, within 1 ULP of the exact value. NaN for NaN and for infinities; the sine of a signed zero is that
    /// zero.
    /// </returns>
    public static double Sin(double radians)
    {
        if (radians == 0.0)
        {
            return radians;
        }

        double ax = Math.Abs(radians);
        if (!(ax <= double.MaxValue))
        {
            return double.NaN;
        }

        if (ax < TinyArgument)
        {
            return radians;
        }

        int n = Reduce(ax, out double y, out double yLo);
        double r = (n & 1) == 0 ? SinKernel(y, yLo) : CosKernel(y, yLo);
        if ((n & 2) != 0)
        {
            r = -r;
        }

        return radians < 0.0 ? -r : r;
    }

    /// <summary>Computes the cosine of an angle in radians.</summary>
    /// <param name="radians">The angle in radians. Any finite double is accepted.</param>
    /// <returns>The cosine, within 1 ULP of the exact value. NaN for NaN and for infinities.</returns>
    public static double Cos(double radians)
    {
        double ax = Math.Abs(radians);
        if (!(ax <= double.MaxValue))
        {
            return double.NaN;
        }

        if (ax < TinyArgument)
        {
            return 1.0;
        }

        int n = Reduce(ax, out double y, out double yLo);
        double r = (n & 1) == 0 ? CosKernel(y, yLo) : SinKernel(y, yLo);
        return ((n + 1) & 2) != 0 ? -r : r;
    }

    /// <summary>Computes the tangent of an angle in radians.</summary>
    /// <param name="radians">The angle in radians. Any finite double is accepted.</param>
    /// <returns>
    /// The tangent, within 1 ULP of the exact value of the double <paramref name="radians"/>. NaN for NaN and for
    /// infinities; the tangent of a signed zero is that zero.
    /// </returns>
    public static double Tan(double radians)
    {
        if (radians == 0.0)
        {
            return radians;
        }

        double ax = Math.Abs(radians);
        if (!(ax <= double.MaxValue))
        {
            return double.NaN;
        }

        if (ax < TinyArgument)
        {
            return radians;
        }

        int n = Reduce(ax, out double y, out double yLo);
        double wHi = TanKernel(y, yLo, out double wLo);
        double result;
        if ((n & 1) == 0)
        {
            result = wHi;
        }
        else
        {
            double q = 1.0 / wHi;
            double p = TwoProd(q, wHi, out double pe);
            double r = ((1.0 - p) - pe) - (q * wLo);
            result = -(q + (r / wHi));
        }

        return radians < 0.0 ? -result : result;
    }

    /// <summary>Computes the arc tangent of a value.</summary>
    /// <param name="value">The tangent value.</param>
    /// <returns>
    /// The angle in radians in [-pi/2, pi/2], within 1 ULP of the exact value. NaN for NaN; the signed zero for a
    /// signed zero; +-pi/2 (rounded to double) for infinities.
    /// </returns>
    public static double Atan(double value)
    {
        return Atan2(value, 1.0);
    }

    /// <summary>
    /// Computes the angle in radians in [-pi, pi] of the point (<paramref name="x"/>, <paramref name="y"/>), that
    /// is the arc tangent of <c>y / x</c> in the quadrant of the point.
    /// </summary>
    /// <param name="y">The ordinate.</param>
    /// <param name="x">The abscissa.</param>
    /// <returns>
    /// The angle, within 1 ULP of the exact value, with the special values of ISO C Annex F and IEEE 754: the sign
    /// of a zero ordinate is the sign of the result for a zero or positive abscissa and the angle is +-pi for a
    /// negative or negative-zero abscissa; any NaN argument gives NaN.
    /// </returns>
    public static double Atan2(double y, double x)
    {
        if (double.IsNaN(y) || double.IsNaN(x))
        {
            return double.NaN;
        }

        bool yNegative = double.IsNegative(y);
        bool xNegative = double.IsNegative(x);
        double ay = Math.Abs(y);
        double ax = Math.Abs(x);
        double r;
        if (ay == 0.0)
        {
            r = xNegative ? PiHi : 0.0;
        }
        else if (ax == 0.0)
        {
            r = PiOver2Hi;
        }
        else if (double.IsInfinity(ay))
        {
            r = double.IsInfinity(ax) ? (xNegative ? ThreePiOver4 : PiOver4) : PiOver2Hi;
        }
        else if (double.IsInfinity(ax))
        {
            r = xNegative ? PiHi : 0.0;
        }
        else
        {
            bool swap = ay > ax;
            double hi = AtanRatio(swap ? ax : ay, swap ? ay : ax, out double lo);
            if (!swap && !xNegative)
            {
                r = hi;
            }
            else
            {
                double baseHi;
                double baseLo;
                double sign;
                if (!swap)
                {
                    // pi - theta
                    baseHi = PiHi;
                    baseLo = PiLo;
                    sign = -1.0;
                }
                else if (!xNegative)
                {
                    // pi/2 - theta
                    baseHi = PiOver2Hi;
                    baseLo = PiOver2Lo;
                    sign = -1.0;
                }
                else
                {
                    // pi - (pi/2 - theta) = pi/2 + theta
                    baseHi = PiOver2Hi;
                    baseLo = PiOver2Lo;
                    sign = 1.0;
                }

                double s = TwoSum(baseHi, sign * hi, out double e);
                e += baseLo + (sign * lo);
                r = s + e;
            }
        }

        return yNegative ? -r : r;
    }

    // ---- Range reduction ----------------------------------------------------------------------------------------

    /// <summary>
    /// Reduces a positive finite argument: x = n pi/2 + (y + yLo) with |y| at most pi/4 (plus 2^-33) and the error
    /// of y + yLo below 2^-66 relative to y.
    /// </summary>
    /// <param name="ax">A positive finite argument.</param>
    /// <param name="y">The high part of the reduced argument.</param>
    /// <param name="yLo">The low part of the reduced argument, at most 2^-52 of <paramref name="y"/>.</param>
    /// <returns>The integer n modulo 4 (the full n for the Cody-Waite tier).</returns>
    internal static int Reduce(double ax, out double y, out double yLo)
    {
        if (ax <= NoReductionLimit)
        {
            y = ax;
            yLo = 0.0;
            return 0;
        }

        if (ax < MediumReductionLimit)
        {
            return ReduceCodyWaite(ax, out y, out yLo);
        }

        return ReducePayneHanek(ax, out y, out yLo);
    }

    /// <summary>Cody-Waite reduction for 0 &lt; ax &lt; 2^20; see the file header.</summary>
    /// <param name="ax">The argument, positive and below 2^20.</param>
    /// <param name="y">The high part of the reduced argument.</param>
    /// <param name="yLo">The low part of the reduced argument.</param>
    /// <returns>The nearest integer to ax * 2/pi.</returns>
    internal static int ReduceCodyWaite(double ax, out double y, out double yLo)
    {
        int n = (int)((ax * TwoOverPi) + 0.5);
        double nd = n;
        double t = ax - (nd * PiOver2Part1);
        double a2 = nd * PiOver2Part2;
        double s = TwoSum(t, -a2, out double e1);
        double a3 = nd * PiOver2Part3;
        double s2 = TwoSum(s, -a3, out double e2);
        double lo = (e1 + e2) - (nd * PiOver2Part4);
        y = TwoSum(s2, lo, out yLo);
        return n;
    }

    /// <summary>Payne-Hanek reduction for any finite ax of at least 1; see the file header.</summary>
    /// <param name="ax">The argument, finite and at least 1.</param>
    /// <param name="y">The high part of the reduced argument.</param>
    /// <param name="yLo">The low part of the reduced argument.</param>
    /// <returns>The nearest integer to ax * 2/pi modulo 4.</returns>
    internal static int ReducePayneHanek(double ax, out double y, out double yLo)
    {
        ulong bits = BitConverter.DoubleToUInt64Bits(ax);
        int exponentField = (int)(bits >> 52);
        ulong m = (bits & 0xFFFFFFFFFFFFFUL) | (1UL << 52);
        int e = exponentField - 1075;
        int i0 = Math.Max(1, e - 1);
        int offset = i0 - 1;
        int word = offset >> 6;
        int shiftLeft = offset & 63;

        ReadOnlySpan<ulong> table = TwoOverPiBits;
        ulong f2 = Window(table, word, shiftLeft);
        ulong f1 = Window(table, word + 1, shiftLeft);
        ulong f0 = Window(table, word + 2, shiftLeft);

        // The 245-bit product m * F as hiPart * 2^128 + loPart.
        UInt128 a0 = (UInt128)m * f0;
        UInt128 a1 = (UInt128)m * f1;
        UInt128 a2 = (UInt128)m * f2;
        UInt128 loPart = a0 + (a1 << 64);
        UInt128 carry = loPart < a0 ? UInt128.One : UInt128.Zero;
        UInt128 hiPart = (a1 >> 64) + a2 + carry;

        // The units bit of m F 2^(e - i0 - 191) is bit u; the 128 bits below it are the fraction.
        int u = 191 + i0 - e;
        int sh = u - 128;
        UInt128 fraction = (loPart >> sh) | (hiPart << (128 - sh));
        int n = (int)((hiPart >> sh) & 3UL);

        bool negative = false;
        if ((fraction >> 127) != UInt128.Zero)
        {
            n = (n + 1) & 3;
            fraction = ~fraction + UInt128.One;
            negative = true;
        }

        if (fraction == UInt128.Zero)
        {
            y = 0.0;
            yLo = 0.0;
            return n;
        }

        int lz = (int)UInt128.LeadingZeroCount(fraction);
        UInt128 normalized = fraction << lz;
        ulong hiBits = (ulong)(normalized >> 75);
        ulong loBits = (ulong)((normalized & ((UInt128.One << 75) - UInt128.One)) >> 22);
        double fHi = hiBits * PowerOfTwo(-53 - lz);
        double fLo = loBits * PowerOfTwo(-106 - lz);

        double p = TwoProd(fHi, PiOver2Hi, out double pe);
        pe += (fHi * PiOver2Lo) + (fLo * PiOver2Hi);
        double yh = p + pe;
        double yl = pe - (yh - p);
        if (negative)
        {
            yh = -yh;
            yl = -yl;
        }

        y = yh;
        yLo = yl;
        return n;
    }

    /// <summary>Takes 64 bits of the table starting <paramref name="shiftLeft"/> bits into word <paramref name="index"/>.</summary>
    private static ulong Window(ReadOnlySpan<ulong> table, int index, int shiftLeft)
    {
        return shiftLeft == 0
            ? table[index]
            : (table[index] << shiftLeft) | (table[index + 1] >> (64 - shiftLeft));
    }

    /// <summary>Returns 2^k exactly for k in [-1022, 1023].</summary>
    private static double PowerOfTwo(int k)
    {
        return BitConverter.UInt64BitsToDouble((ulong)(k + 1023) << 52);
    }

    // ---- Kernels ------------------------------------------------------------------------------------------------

    /// <summary>sin(y + yLo) for |y| at most 0.79.</summary>
    private static double SinKernel(double y, double yLo)
    {
        double z = y * y;
        double poly = SinS1 + (z * (SinS2 + (z * (SinS3 + (z * (SinS4 + (z * (SinS5 + (z * SinS6)))))))));
        return y + ((y * z * poly) + (yLo * (1.0 - (0.5 * z))));
    }

    /// <summary>cos(y + yLo) for |y| at most 0.79.</summary>
    private static double CosKernel(double y, double yLo)
    {
        double z = y * y;
        double halfZ = 0.5 * z;
        double w = 1.0 - halfZ;
        double q = CosC1 + (z * (CosC2 + (z * (CosC3 + (z * (CosC4 + (z * (CosC5 + (z * CosC6)))))))));
        double r = (z * z * q) - (y * yLo);
        return w + (((1.0 - w) - halfZ) + r);
    }

    /// <summary>tan(y + yLo) for |y| at most 0.79 as a double-double: the return value is the high part and <paramref name="lo"/> the low part.</summary>
    private static double TanKernel(double y, double yLo, out double lo)
    {
        // z = y^2 and y^3 as double-doubles, so that the leading term T1 y^3 (up to 0.2 y) is accurate to 2^-100.
        double z = TwoProd(y, y, out double zLo);
        double y3 = TwoProd(y, z, out double y3Lo);
        y3Lo += y * zLo;
        double lead = TwoProd(y3, TanT1, out double leadLo);
        leadLo += y3Lo * TanT1;
        double r = TanT15;
        r = TanT14 + (z * r);
        r = TanT13 + (z * r);
        r = TanT12 + (z * r);
        r = TanT11 + (z * r);
        r = TanT10 + (z * r);
        r = TanT9 + (z * r);
        r = TanT8 + (z * r);
        r = TanT7 + (z * r);
        r = TanT6 + (z * r);
        r = TanT5 + (z * r);
        r = TanT4 + (z * r);
        r = TanT3 + (z * r);
        r = TanT2 + (z * r);
        double rest = y3 * z * r;
        double s = TwoSum(y, lead, out double e);
        double w = s;
        double tail = e + ((leadLo + rest) + (yLo * (1.0 + (w * w))));
        double hi = TwoSum(s, tail, out lo);
        return hi;
    }

    /// <summary>
    /// atan(num / den) for 0 &lt; num &lt;= den, both finite, as a double-double: the return value is the high
    /// part and <paramref name="lo"/> the low part.
    /// </summary>
    private static double AtanRatio(double num, double den, out double lo)
    {
        double q = num / den;
        if (q < TinyRatio)
        {
            // atan(a) = a (1 - a^2/3 ...): the difference is below 2^-60 relative.
            lo = 0.0;
            return q;
        }

        // Dekker products need exponents far from overflow and underflow; the scaling is exact.
        if (den > LargeScaleLimit)
        {
            num *= ScaleDown;
            den *= ScaleDown;
        }
        else if (den < SmallScaleLimit)
        {
            num *= ScaleUp;
            den *= ScaleUp;
        }

        double p = TwoProd(q, den, out double pe);
        double qLo = ((num - p) - pe) / den;
        return AtanKernel(q, qLo, out lo);
    }

    /// <summary>atan(q + qLo) for 0 &lt; q at most 1, as a double-double.</summary>
    private static double AtanKernel(double q, double qLo, out double lo)
    {
        int k = (int)((q * 8.0) + 0.5);
        double u0;
        double u1;
        double baseHi;
        double baseLo;
        if (k == 0)
        {
            u0 = q;
            u1 = qLo;
            baseHi = 0.0;
            baseLo = 0.0;
        }
        else
        {
            double c = k * 0.125;
            double n0 = TwoSum(q, -c, out double n0Lo);
            double pc = TwoProd(c, q, out double pce);
            double dh = TwoSum(1.0, pc, out double dl);
            dl += pce + (c * qLo);
            u0 = n0 / dh;
            double p = TwoProd(u0, dh, out double pe);
            double r = ((n0 - p) - pe) + ((n0Lo + qLo) - (u0 * dl));
            u1 = r / dh;
            baseHi = AtanTableHi[k];
            baseLo = AtanTableLo[k];
        }

        double z = u0 * u0;
        double poly = AtanA1 + (z * (AtanA2 + (z * (AtanA3 + (z * (AtanA4 + (z * AtanA5)))))));
        double tail = u0 * z * poly;
        double small = (baseLo + u1) + tail;
        double h = TwoSum(baseHi, u0, out double l0);
        double l = l0 + small;
        double hh = h + l;
        lo = l - (hh - h);
        return hh;
    }

    // ---- Error-free transformations -----------------------------------------------------------------------------

    /// <summary>Knuth's TwoSum: returns fl(a + b) and sets <paramref name="err"/> so that the sum is exact.</summary>
    private static double TwoSum(double a, double b, out double err)
    {
        double s = a + b;
        double bb = s - a;
        err = (a - (s - bb)) + (b - bb);
        return s;
    }

    /// <summary>
    /// Dekker's product: returns fl(a * b) and sets <paramref name="err"/> so that the product is exact, without a
    /// fused multiply-add. The operands must be below 2^996 in magnitude and their product above 2^-900.
    /// </summary>
    private static double TwoProd(double a, double b, out double err)
    {
        double p = a * b;
        double ca = SplitFactor * a;
        double ah = ca - (ca - a);
        double al = a - ah;
        double cb = SplitFactor * b;
        double bh = cb - (cb - b);
        double bl = b - bh;
        err = ((((ah * bh) - p) + (ah * bl)) + (al * bh)) + (al * bl);
        return p;
    }
}
