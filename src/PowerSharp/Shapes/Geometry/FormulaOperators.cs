// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The value of each of the 17 operators of <c>ST_GeomGuideFormula</c> in IEEE double precision (spec 09 section 6.5,
/// FR-SHP-102 to FR-SHP-117, FR-SHP-118; ECMA-376 Part 1 section 20.1.9.11).
/// </summary>
/// <remarks>
/// <para>
/// <b>Operands and results.</b> Every operand and every result is a <see cref="double"/>; no value is rounded or truncated to an
/// integer in between (FR-SHP-118). An operand that a formula names but the operator does not take (the third operand of
/// <c>sin</c>, say) is ignored. Angles are in 60,000ths of a degree, as the file holds them, so a quarter turn is 5,400,000.
/// </para>
/// <para>
/// <b>Edge cases that the spec defines</b> give the defined value and never throw: <c>*/</c> and <c>+/</c> with a divisor of 0 give
/// 0, <c>at2 0 0</c> gives 0, <c>cat2 x 0 0</c> gives x, <c>sat2 x 0 0</c> gives 0, <c>sqrt</c> of a negative number gives 0 and a
/// <c>tan</c> that is not finite gives 0. <c>pin</c> with a lower limit above the upper one is the formula as written: it gives the
/// lower limit when y is below it and the upper limit otherwise. Operands that are not finite (they can only come from an
/// earlier guide that overflowed) are not defined by the spec; the operators let them flow into the result as an infinity or NaN,
/// except that a NaN condition of <c>?:</c> selects the third operand, and the evaluator reports a path with a non-finite value
/// (FR-SHP-139). No result is a negative zero, so that text and hashes of evaluated geometry do not depend on the sign of a zero.
/// </para>
/// <para>
/// <b>Determinism.</b> The results are the same on every platform and runtime. Only the basic IEEE 754 operations, <see cref="Math.Sqrt(double)"/>
/// (correctly rounded) and <see cref="DeterministicMath"/> are used, and no fused multiply-add: the JIT does not contract
/// <c>a * b + c</c>, so every operation rounds once, in the order written. The platform functions <c>Math.Sin</c>, <c>Math.Cos</c>,
/// <c>Math.Tan</c> and <c>Math.Atan2</c> are not used (FR-CORE-112). The order is that of the spec: <c>x·y/z</c> is
/// <c>(x·y)/z</c>, <c>x² + y² + z²</c> is added from left to right, an angle in radians is <c>(y·π)/10,800,000</c> (as
/// <see cref="Angle.Radians"/> is) and an angle from <c>at2</c> is <c>(atan2·10,800,000)/π</c>.
/// </para>
/// <para>
/// <b>Exact quarter turns.</b> As <see cref="Angle.SinCos"/> does (FR-CORE-044), <c>sin</c>, <c>cos</c> and <c>tan</c> decide a
/// whole multiple of 90 degrees (a multiple of 5,400,000 units, in any turn) from the number of units, not from the radian
/// value, which is not exact in a double: the sine and cosine are exactly 0, 1 or -1, so <c>cos 100 5400000</c> is 0 and not
/// 6.1e-15, and the tangent of an odd quarter, which is infinite, gives 0 by the rule for a tangent that is not finite. The
/// same holds for the four axes of <c>at2</c>: the angle of a point on an axis is exactly 0, 5,400,000, 10,800,000 or
/// -5,400,000.
/// </para>
/// <para>
/// <b>cat2 and sat2</b> are computed from the direction (y, z) with one square root, <c>x·y/h</c> and <c>x·z/h</c> with
/// <c>h = √(y² + z²)</c> (the operands are scaled by the larger magnitude first, so that no square overflows or underflows). This is
/// the value of <c>x·cos(atan2(z, y))</c> and <c>x·sin(atan2(z, y))</c> of the spec to within the rounding of double arithmetic, and
/// it is exact where the trigonometric form is not: <c>sat2 x -1 0</c> is 0, where the sine of the double nearest to π is 1.2e-16.
/// </para>
/// </remarks>
internal static class FormulaOperators
{
    private const double QuarterTurnUnits = 5_400_000.0;
    private const double HalfTurnUnits = 10_800_000.0;

    /// <summary>
    /// Computes the value of an operator for operands that are already numbers.
    /// </summary>
    /// <param name="op">The operator.</param>
    /// <param name="x">The first operand.</param>
    /// <param name="y">The second operand; ignored by the operators that take one operand.</param>
    /// <param name="z">The third operand; ignored by the operators that take fewer than three.</param>
    /// <returns>The value, never a negative zero.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="op"/> is not a member of <see cref="GuideOperator"/>; no value of an operand raises an exception.</exception>
    internal static double Evaluate(GuideOperator op, double x, double y = 0.0, double z = 0.0)
    {
        double value = op switch
        {
            GuideOperator.MultiplyDivide => MultiplyDivide(x, y, z),
            GuideOperator.AddSubtract => AddSubtract(x, y, z),
            GuideOperator.AddDivide => AddDivide(x, y, z),
            GuideOperator.IfElse => IfElse(x, y, z),
            GuideOperator.Absolute => Absolute(x),
            GuideOperator.ArcTan2 => ArcTan2(x, y),
            GuideOperator.CosArcTan2 => CosArcTan2(x, y, z),
            GuideOperator.Cosine => Cosine(x, y),
            GuideOperator.Maximum => Maximum(x, y),
            GuideOperator.Minimum => Minimum(x, y),
            GuideOperator.Modulus => Modulus(x, y, z),
            GuideOperator.Pin => Pin(x, y, z),
            GuideOperator.SinArcTan2 => SinArcTan2(x, y, z),
            GuideOperator.Sine => Sine(x, y),
            GuideOperator.SquareRoot => SquareRoot(x),
            GuideOperator.Tangent => Tangent(x, y),
            GuideOperator.Value => Value(x),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not a guide operator."),
        };

        return Canonical(value);
    }

    /// <summary><c>*/ x y z</c> (FR-SHP-102): <c>(x·y)/z</c>, and 0 when z is 0.</summary>
    internal static double MultiplyDivide(double x, double y, double z)
    {
        return Canonical(z == 0.0 ? 0.0 : x * y / z);
    }

    /// <summary><c>+- x y z</c> (FR-SHP-103): <c>(x + y) - z</c>.</summary>
    internal static double AddSubtract(double x, double y, double z)
    {
        return Canonical(x + y - z);
    }

    /// <summary><c>+/ x y z</c> (FR-SHP-104): <c>(x + y)/z</c>, and 0 when z is 0.</summary>
    internal static double AddDivide(double x, double y, double z)
    {
        return Canonical(z == 0.0 ? 0.0 : (x + y) / z);
    }

    /// <summary><c>?: x y z</c> (FR-SHP-105): y when x is above 0, else z (also when x is NaN).</summary>
    internal static double IfElse(double x, double y, double z)
    {
        return Canonical(x > 0.0 ? y : z);
    }

    /// <summary><c>abs x</c> (FR-SHP-106): the absolute value.</summary>
    internal static double Absolute(double x)
    {
        return Math.Abs(x);
    }

    /// <summary>
    /// <c>at2 x y</c> (FR-SHP-107): the angle of the point (x, y), <c>atan2(y, x)</c> in 60,000ths of a degree, from -10,800,000
    /// (exclusive) to 10,800,000; 0 when both operands are 0. A point on an axis gives the exact angle of the axis.
    /// </summary>
    internal static double ArcTan2(double x, double y)
    {
        if (y == 0.0)
        {
            // The sign of a zero y would pick -180 or +180 degrees on the negative x axis; the spec has no negative zero.
            return x < 0.0 ? HalfTurnUnits : 0.0;
        }

        if (x == 0.0)
        {
            return y > 0.0 ? QuarterTurnUnits : -QuarterTurnUnits;
        }

        return Canonical(DeterministicMath.Atan2(y, x) * HalfTurnUnits / Math.PI);
    }

    /// <summary><c>cat2 x y z</c> (FR-SHP-108): <c>x·cos(atan2(z, y))</c>, which is x when y and z are 0.</summary>
    internal static double CosArcTan2(double x, double y, double z)
    {
        double scale = Math.Max(Math.Abs(y), Math.Abs(z));
        if (scale == 0.0)
        {
            return Canonical(x);
        }

        double a = y / scale;
        double b = z / scale;
        double h = Math.Sqrt((a * a) + (b * b));
        return Canonical(x * a / h);
    }

    /// <summary><c>cos x y</c> (FR-SHP-109): <c>x·cos(y)</c> with y in 60,000ths of a degree.</summary>
    internal static double Cosine(double x, double y)
    {
        int quarter = QuarterOf(y);
        if (quarter >= 0)
        {
            return Canonical(quarter switch
            {
                0 => x,
                2 => -x,
                _ => 0.0,
            });
        }

        return Canonical(x * DeterministicMath.Cos(ToRadians(y)));
    }

    /// <summary><c>max x y</c> (FR-SHP-110): the larger operand.</summary>
    internal static double Maximum(double x, double y)
    {
        return Canonical(Math.Max(x, y));
    }

    /// <summary><c>min x y</c> (FR-SHP-110): the smaller operand.</summary>
    internal static double Minimum(double x, double y)
    {
        return Canonical(Math.Min(x, y));
    }

    /// <summary><c>mod x y z</c> (FR-SHP-111): <c>√(x² + y² + z²)</c>, the squares added from left to right.</summary>
    internal static double Modulus(double x, double y, double z)
    {
        return Math.Sqrt((x * x) + (y * y) + (z * z));
    }

    /// <summary><c>pin x y z</c> (FR-SHP-112): x when y &lt; x, else z when y &gt; z, else y. With x above z the result is x or z, never y.</summary>
    internal static double Pin(double x, double y, double z)
    {
        return Canonical(y < x ? x : (y > z ? z : y));
    }

    /// <summary><c>sat2 x y z</c> (FR-SHP-113): <c>x·sin(atan2(z, y))</c>, which is 0 when y and z are 0.</summary>
    internal static double SinArcTan2(double x, double y, double z)
    {
        double scale = Math.Max(Math.Abs(y), Math.Abs(z));
        if (scale == 0.0)
        {
            return 0.0;
        }

        double a = y / scale;
        double b = z / scale;
        double h = Math.Sqrt((a * a) + (b * b));
        return Canonical(x * b / h);
    }

    /// <summary><c>sin x y</c> (FR-SHP-114): <c>x·sin(y)</c> with y in 60,000ths of a degree.</summary>
    internal static double Sine(double x, double y)
    {
        int quarter = QuarterOf(y);
        if (quarter >= 0)
        {
            return Canonical(quarter switch
            {
                1 => x,
                3 => -x,
                _ => 0.0,
            });
        }

        return Canonical(x * DeterministicMath.Sin(ToRadians(y)));
    }

    /// <summary><c>sqrt x</c> (FR-SHP-115): <c>√x</c>, and 0 when x is negative.</summary>
    internal static double SquareRoot(double x)
    {
        return Canonical(x < 0.0 ? 0.0 : Math.Sqrt(x));
    }

    /// <summary><c>tan x y</c> (FR-SHP-116): <c>x·tan(y)</c> with y in 60,000ths of a degree; 0 when that is not finite, as it is at every odd quarter turn.</summary>
    internal static double Tangent(double x, double y)
    {
        int quarter = QuarterOf(y);
        if (quarter >= 0)
        {
            // Even quarters: tan is 0. Odd quarters: tan is infinite, and a result that is not finite is 0.
            return 0.0;
        }

        double value = x * DeterministicMath.Tan(ToRadians(y));
        return double.IsFinite(value) ? Canonical(value) : 0.0;
    }

    /// <summary><c>val x</c> (FR-SHP-117): the value itself.</summary>
    internal static double Value(double x)
    {
        return Canonical(x);
    }

    // An angle in 60,000ths of a degree as radians, in the order of Angle.Radians: units times pi, divided by 180 * 60,000.
    private static double ToRadians(double units)
    {
        return units * Math.PI / HalfTurnUnits;
    }

    // The number of quarter turns modulo 4 (0 to 3) when the angle is a whole multiple of 90 degrees, else -1. The remainder
    // of a double division is exact, so this is decided from the units. A value that is not finite is not a multiple.
    private static int QuarterOf(double units)
    {
        if (units % QuarterTurnUnits != 0.0 || !double.IsFinite(units))
        {
            return -1;
        }

        double turns = (units / QuarterTurnUnits) % 4.0;
        int quarter = (int)turns;
        return quarter < 0 ? quarter + 4 : quarter;
    }

    // Replaces a negative zero by 0, so that the sign of a zero never shows in a result.
    private static double Canonical(double value)
    {
        return value == 0.0 ? 0.0 : value;
    }
}
