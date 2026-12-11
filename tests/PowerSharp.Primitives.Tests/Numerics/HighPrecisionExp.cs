// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// An arbitrary-precision reference for the natural logarithm, the exponential and the power function, built only
/// on <see cref="BigInteger"/> fixed-point arithmetic (T04.02.02). Fixed-point values are integers scaled by 2^bits.
/// </summary>
/// <remarks>
/// ln 2 comes from the series 2 atanh(1/3); log x from x = m 2^e with m in [sqrt(2)/2, sqrt(2)] and
/// log m = 2 atanh((m - 1) / (m + 1)); exp v from v = n ln 2 + f, f divided by 2^12, a Taylor series and 12
/// squarings. The working precision is <see cref="WorkBits"/> fraction bits, so every reference value is exact to
/// far more than the 53 + 20 bits that an ULP comparison needs (the smallest non-zero |log x| of a double is about
/// 2^-53, and pow needs y log x to 2^-70 absolute with |y log x| below 750).
/// </remarks>
internal static class HighPrecisionExp
{
    /// <summary>The number of fraction bits of the logarithms returned by <see cref="Log"/>.</summary>
    internal const int Bits = 400;

    /// <summary>The number of fraction bits of the internal computation (<see cref="Bits"/> plus guard bits).</summary>
    internal const int WorkBits = Bits + 64;

    private static readonly BigInteger s_one = BigInteger.One << WorkBits;
    private static readonly BigInteger s_ln2 = ComputeLn2(WorkBits + 64) >> 64;

    /// <summary>The classification of an exponential or power result.</summary>
    internal enum Range
    {
        /// <summary>The value is M 2^E.</summary>
        Finite,

        /// <summary>The exact value is above e^712, beyond the largest double: the rounded result is +infinity.</summary>
        Overflow,

        /// <summary>The exact value is below e^-748, below half the smallest subnormal: the rounded result is +0.</summary>
        Underflow,
    }

    /// <summary>ln 2 times 2^<see cref="WorkBits"/>.</summary>
    internal static BigInteger Ln2Fixed => s_ln2;

    /// <summary>Computes ln 2 * 2^scale by the series 2 atanh(1/3) = 2 sum 1 / ((2k + 1) 3^(2k + 1)).</summary>
    internal static BigInteger ComputeLn2(int scale)
    {
        BigInteger power = (BigInteger.One << scale) / 3;
        BigInteger sum = power;
        int k = 1;
        while (!power.IsZero)
        {
            power /= 9;
            sum += power / ((2 * k) + 1);
            k++;
        }

        return 2 * sum;
    }

    /// <summary>Computes log x for a positive finite double, scaled by 2^<see cref="Bits"/>.</summary>
    internal static BigInteger Log(double x)
    {
        return LogWork(x) >> (WorkBits - Bits);
    }

    /// <summary>Computes log x for a positive finite double, scaled by 2^<see cref="WorkBits"/>.</summary>
    internal static BigInteger LogWork(double x)
    {
        long raw = BitConverter.DoubleToInt64Bits(x);
        int exponentField = (int)((raw >> 52) & 0x7FF);
        long fraction = raw & 0xFFFFFFFFFFFFFL;
        long mantissa = exponentField == 0 ? fraction : fraction | (1L << 52);
        int e2 = exponentField == 0 ? -1074 : exponentField - 1075;

        // x = mantissa 2^e2 = m 2^e with m in [1, 2), then m in [sqrt(2)/2, sqrt(2)].
        int length = (int)((BigInteger)mantissa).GetBitLength();
        int e = e2 + length - 1;
        BigInteger m = (BigInteger)mantissa << (WorkBits - (length - 1));
        if (m * m > 2 * s_one * s_one)
        {
            m >>= 1;
            e++;
        }

        // atanh is odd: sum the series for |t| (a right shift of a negative value would never reach zero).
        BigInteger signedT = ((m - s_one) << WorkBits) / (m + s_one);
        var t = BigInteger.Abs(signedT);
        BigInteger t2 = (t * t) >> WorkBits;
        BigInteger sum = t;
        BigInteger power = t;
        for (int k = 1; ; k++)
        {
            power = (power * t2) >> WorkBits;
            if (power.IsZero)
            {
                break;
            }

            sum += power / ((2 * k) + 1);
        }

        if (signedT.Sign < 0)
        {
            sum = -sum;
        }

        return (2 * sum) + (e * s_ln2);
    }

    /// <summary>Computes e^x for a finite double as M 2^E.</summary>
    internal static Range Exp(double x, out BigInteger mantissa, out int exponent)
    {
        if (x > 712.0)
        {
            mantissa = BigInteger.Zero;
            exponent = 0;
            return Range.Overflow;
        }

        if (x < -748.0)
        {
            mantissa = BigInteger.Zero;
            exponent = 0;
            return Range.Underflow;
        }

        ExpWork(HighPrecisionTrig.ToFixed(x, WorkBits), out mantissa, out exponent);
        return Range.Finite;
    }

    /// <summary>Computes |x|^y for a finite non-zero x (other than +-1) and a finite y as M 2^E.</summary>
    internal static Range Pow(double x, double y, out BigInteger mantissa, out int exponent)
    {
        double ax = Math.Abs(x);
        double estimate = y * Math.Log(ax);
        mantissa = BigInteger.Zero;
        exponent = 0;
        if (estimate > 712.0)
        {
            return Range.Overflow;
        }

        if (estimate < -748.0)
        {
            return Range.Underflow;
        }

        BigInteger log = LogWork(ax);
        long raw = BitConverter.DoubleToInt64Bits(y);
        int exponentField = (int)((raw >> 52) & 0x7FF);
        long fraction = raw & 0xFFFFFFFFFFFFFL;
        long my = exponentField == 0 ? fraction : fraction | (1L << 52);
        int ey = exponentField == 0 ? -1074 : exponentField - 1075;
        BigInteger product = my * log;
        BigInteger v = ey >= 0 ? product << ey : product >> -ey;
        if (raw < 0)
        {
            v = -v;
        }

        ExpWork(v, out mantissa, out exponent);
        return Range.Finite;
    }

    /// <summary>Computes e^v for a fixed-point v (scaled by 2^<see cref="WorkBits"/>, |v| below about 800) as M 2^E.</summary>
    internal static void ExpWork(BigInteger v, out BigInteger mantissa, out int exponent)
    {
        // n = round(v / ln 2), f = v - n ln 2 in [-ln2/2, ln2/2].
        BigInteger shifted = v + (s_ln2 >> 1);
        var n = BigInteger.DivRem(shifted, s_ln2, out BigInteger remainder);
        if (remainder.Sign < 0)
        {
            n -= 1;
        }

        BigInteger f = v - (n * s_ln2);
        BigInteger g = f >> 12;
        BigInteger sum = s_one;
        BigInteger term = s_one;
        for (int k = 1; ; k++)
        {
            term = ((term * g) >> WorkBits) / k;
            if (term.IsZero)
            {
                break;
            }

            sum += term;
        }

        for (int i = 0; i < 12; i++)
        {
            sum = (sum * sum) >> WorkBits;
        }

        mantissa = sum;
        exponent = (int)n - WorkBits;
    }

    /// <summary>
    /// Returns the error of a non-negative <paramref name="approx"/> against the positive exact value
    /// <paramref name="mantissa"/> * 2^<paramref name="exponent"/> in units of the spacing of doubles at the exact
    /// value (the subnormal spacing 2^-1074 below 2^-1022). An infinite approximation of a finite value counts as an
    /// infinite error unless the exact value rounds to infinity.
    /// </summary>
    internal static double UlpError(double approx, BigInteger mantissa, int exponent)
    {
        long exactLog2 = (long)mantissa.GetBitLength() - 1 + exponent;
        if (double.IsPositiveInfinity(approx))
        {
            // The exact value rounds to infinity when it is at least (2 - 2^-53) 2^1023.
            BigInteger threshold = ((BigInteger.One << 54) - 1) << (1023 - 53);
            return CompareScaled(mantissa, exponent, threshold) >= 0 ? 0.0 : double.PositiveInfinity;
        }

        if (!(approx >= 0.0))
        {
            return double.PositiveInfinity;
        }

        long ulpExponent = Math.Max(exactLog2 - 52, -1074);
        long raw = BitConverter.DoubleToInt64Bits(approx);
        int exponentField = (int)((raw >> 52) & 0x7FF);
        long fraction = raw & 0xFFFFFFFFFFFFFL;
        long a = exponentField == 0 ? fraction : fraction | (1L << 52);
        int ea = exponentField == 0 ? -1074 : exponentField - 1075;
        if (a == 0)
        {
            ea = exponent;
        }

        int common = Math.Min(exponent, ea);
        var diff = BigInteger.Abs(((BigInteger)a << (ea - common)) - (mantissa << (exponent - common)));
        int excess = (int)Math.Max(0, (long)diff.GetBitLength() - 900);
        double scaled = (double)(diff >> excess);
        return Math.ScaleB(scaled, (int)(excess + common - ulpExponent));
    }

    /// <summary>Rounds M 2^E to the nearest double (ties to even), with overflow to infinity and gradual underflow.</summary>
    internal static double ToDouble(BigInteger mantissa, int exponent)
    {
        if (mantissa.IsZero)
        {
            return 0.0;
        }

        bool negative = mantissa.Sign < 0;
        var a = BigInteger.Abs(mantissa);
        long log2 = (long)a.GetBitLength() - 1 + exponent;
        if (log2 >= 1024)
        {
            return negative ? double.NegativeInfinity : double.PositiveInfinity;
        }

        // The result is a multiple of 2^q.
        long q = Math.Max(log2 - 52, -1074);
        int drop = (int)(q - exponent);
        BigInteger units;
        if (drop > 0)
        {
            units = a >> drop;
            BigInteger rest = a - (units << drop);
            BigInteger half = BigInteger.One << (drop - 1);
            if (rest > half || (rest == half && !units.IsEven))
            {
                units += 1;
            }
        }
        else
        {
            units = a << -drop;
        }

        double result = Math.ScaleB((double)units, (int)q);
        return negative ? -result : result;
    }

    private static int CompareScaled(BigInteger mantissa, int exponent, BigInteger value)
    {
        return exponent >= 0 ? (mantissa << exponent).CompareTo(value) : mantissa.CompareTo(value << -exponent);
    }
}
