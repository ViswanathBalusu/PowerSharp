// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// The audit of the 1-ULP bound of every function of <see cref="DeterministicMath"/> (T04.11.03, FR-CORE-111) on dense, evenly spaced grids over the ranges that units,
/// geometry and colors use, against the arbitrary-precision references <see cref="HighPrecisionTrig"/> and <see cref="HighPrecisionExp"/>. The tests of the functions
/// themselves take random and edge arguments; a grid does not leave out a part of a range by chance. Each test writes the largest error it met.
/// </summary>
// Its tests use every processor themselves; beside them, small tests of other classes got none for ten seconds.
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[TestCategory(TestCategories.Slow)]
[Requirement("FR-CORE-111")]
public sealed class AccuracyAuditTests
{
    private const int Points = 100_000;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(-6.283185307179586, 6.283185307179586, DisplayName = "two turns")]
    [DataRow(-1000.0, 1000.0, DisplayName = "many turns")]
    public void SinCosTan(double from, double to)
    {
        Audit("sin, cos and tan", from, to, static x =>
        {
            (double sin, double cos) = DeterministicMath.SinCos(x);
            HighPrecisionTrig.SinCos(x, out BigInteger exactSin, out BigInteger exactCos, out int bits);
            double error = Math.Max(HighPrecisionTrig.UlpError(sin, exactSin, bits), HighPrecisionTrig.UlpError(cos, exactCos, bits));
            return x == 0 ? error : Math.Max(error, HighPrecisionTrig.UlpError(DeterministicMath.Tan(x), HighPrecisionTrig.Divide(exactSin, exactCos, bits), bits));
        });
    }

    // Every angle unit of a:xfrm@rot would be 21.6 million arguments; the grid takes each 216th.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SinCosDegrees_AnglesOfAFullTurn()
    {
        Audit("sin and cos of degrees", 0.0018, 360, static x =>
        {
            (double sin, double cos) = DeterministicMath.SinCosDegrees(x);
            int bits = HighPrecisionTrig.BitsFor(x) + 8;
            HighPrecisionTrig.SinCosFixed((HighPrecisionTrig.ToFixed(x, bits) * HighPrecisionTrig.PiFixed / 180) >> HighPrecisionTrig.PiScale, bits, out BigInteger exactSin, out BigInteger exactCos);

            // The exact zeros and ones of the quarter turns have a test of their own (ExactResults_AreExact); the reference is rounded there.
            return x % 90 == 0 ? 0 : Math.Max(HighPrecisionTrig.UlpError(sin, exactSin, bits), HighPrecisionTrig.UlpError(cos, exactCos, bits));
        });
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Atan2_DirectionsAroundTheOrigin()
    {
        // The directions to the points of a square around the origin, so that every octant is met evenly.
        Audit("atan2", 0, 8, static t =>
        {
            (double x, double y) = Square(t);
            return CheckAtan2(y, x);
        });
        Audit("atan", -20, 20, static x => CheckAtan(x));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Asin_WholeDomain()
    {
        Audit("asin", -0.99999, 0.99999, static x =>
        {
            double r = DeterministicMath.Asin(x);
            if (r == 0)
            {
                return x == 0 ? 0 : double.PositiveInfinity;
            }

            // One Newton step from the result: the rest is of the order of the square of its error.
            HighPrecisionTrig.SinCos(r, out BigInteger sin, out BigInteger cos, out int bits);
            return HighPrecisionTrig.UlpError(r, HighPrecisionTrig.ToFixed(r, bits) + HighPrecisionTrig.Divide(HighPrecisionTrig.ToFixed(x, bits) - sin, cos, bits), bits);
        });
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ExpLogAndLog10()
    {
        Audit("exp", -50, 50, static x => CheckFinite(DeterministicMath.Exp(x), HighPrecisionExp.Exp(x, out BigInteger mantissa, out int exponent), mantissa, exponent));
        BigInteger ln10 = HighPrecisionExp.Log(10);
        Audit("log and log10", 0.00004, 4, x =>
        {
            BigInteger exact = HighPrecisionExp.Log(x);
            return Math.Max(
                HighPrecisionTrig.UlpError(DeterministicMath.Log(x), exact, HighPrecisionExp.Bits),
                HighPrecisionTrig.UlpError(DeterministicMath.Log10(x), HighPrecisionTrig.Divide(exact, ln10, HighPrecisionExp.Bits), HighPrecisionExp.Bits));
        });
    }

    // The exponents of the sRGB transfer function, of a:gamma, of CIEDE2000 and of the cube root of CIELAB.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(2.4)]
    [DataRow(1 / 2.4)]
    [DataRow(2.2)]
    [DataRow(1 / 2.2)]
    [DataRow(7.0)]
    [DataRow(1.0 / 3)]
    public void Pow_UnitInterval(double y)
    {
        Audit("pow " + y.ToString("R", CultureInfo.InvariantCulture), 0.00001, 1, x => CheckFinite(DeterministicMath.Pow(x, y), HighPrecisionExp.Pow(x, y, out BigInteger mantissa, out int exponent), mantissa, exponent));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void CbrtAndHypot()
    {
        const int Bits = 400;
        Audit("cbrt", 0.00004, 4, static x =>
        {
            double r = DeterministicMath.Cbrt(x);
            BigInteger root = HighPrecisionTrig.ToFixed(r, Bits);
            BigInteger square = (root * root) >> Bits;
            return HighPrecisionTrig.UlpError(r, root + HighPrecisionTrig.Divide(HighPrecisionTrig.ToFixed(x, Bits) - ((square * root) >> Bits), 3 * square, Bits), Bits);
        });
        Audit("hypot", 0, 8, static t =>
        {
            (double x, double y) = Square(t);
            double r = DeterministicMath.Hypot(x, y);
            BigInteger a = HighPrecisionTrig.ToFixed(x, Bits);
            BigInteger b = HighPrecisionTrig.ToFixed(y, Bits);
            BigInteger root = HighPrecisionTrig.ToFixed(r, Bits);
            return HighPrecisionTrig.UlpError(r, root + (((a * a) + (b * b) - (root * root)) / (2 * root)), Bits);
        });
    }

    // The point at a distance along the border of the square from (-1, -1) to (1, 1), which has the length 8.
    private static (double X, double Y) Square(double t)
    {
        return t switch
        {
            < 2 => (t - 1, -1),
            < 4 => (1, t - 3),
            < 6 => (5 - t, 1),
            _ => (-1, 7 - t),
        };
    }

    private static double CheckAtan2(double y, double x)
    {
        double actual = DeterministicMath.Atan2(y, x);
        if (y == 0 || x == 0)
        {
            // On the axes the angle is 0, half of pi with the sign of y, or pi.
            BigInteger angle = x == 0 ? Math.Sign(y) * (HighPrecisionTrig.PiFixed >> 1) : x > 0 ? BigInteger.Zero : HighPrecisionTrig.PiFixed;
            return HighPrecisionTrig.UlpError(actual, angle, HighPrecisionTrig.PiScale);
        }

        return HighPrecisionTrig.UlpError(actual, HighPrecisionTrig.Atan2(y, x, out int bits), bits);
    }

    private static double CheckAtan(double x)
    {
        return x == 0 ? Math.Abs(DeterministicMath.Atan(x)) : HighPrecisionTrig.UlpError(DeterministicMath.Atan(x), HighPrecisionTrig.Atan2(x, 1, out int bits), bits);
    }

    private static double CheckFinite(double actual, HighPrecisionExp.Range range, BigInteger mantissa, int exponent)
    {
        return range == HighPrecisionExp.Range.Finite ? HighPrecisionExp.UlpError(actual, mantissa, exponent) : double.PositiveInfinity;
    }

    private void Audit(string function, double from, double to, Func<double, double> error)
    {
        var worst = new Lock();
        double largest = 0;
        double argument = 0;
        _ = Parallel.For(
            0,
            Points + 1,
            static () => (Error: 0.0, Argument: 0.0),
            (i, _, local) =>
            {
                double x = from + ((to - from) * i / Points);
                double e = error(x);
                return e <= local.Error ? local : (double.IsNaN(e) ? double.PositiveInfinity : e, x);
            },
            local =>
            {
                lock (worst)
                {
                    (largest, argument) = local.Error > largest ? local : (largest, argument);
                }
            });

        string message = string.Create(CultureInfo.InvariantCulture, $"{function} from {from:R} to {to:R}: the largest error of {Points + 1} arguments is {largest:F4} ULP at {argument:R}.");
        TestContext.WriteLine(message);
        Assert.IsLessThanOrEqualTo(1.0, largest, message);
    }
}
