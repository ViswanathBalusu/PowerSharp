// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// An arbitrary-precision reference for sine, cosine, tangent and the two-argument arc tangent, built only on
/// <see cref="BigInteger"/> fixed-point arithmetic (T04.02.01). Values are integers scaled by 2^bits.
/// </summary>
/// <remarks>
/// pi comes from Machin's formula (pi = 16 atan(1/5) - 4 atan(1/239)) to 3,000 bits, sine and cosine from Taylor
/// series after reduction modulo pi/2, and atan2 from Newton iteration on the sine and cosine of the angle. The
/// working precision is at least 320 bits, so the reference is exact to far more than the 53 + 20 bits that an ULP
/// comparison at the hardest argument (relative size 2^-62 after reduction) needs.
/// </remarks>
internal static class HighPrecisionTrig
{
    /// <summary>The number of fraction bits of the stored value of pi.</summary>
    internal const int PiScale = 3000;

    private const int BaseBits = 320;

    private static readonly BigInteger s_pi = ComputePi(PiScale);

    /// <summary>pi times 2^<see cref="PiScale"/>, rounded down.</summary>
    internal static BigInteger PiFixed => s_pi;

    /// <summary>Computes pi * 2^scale by Machin's formula.</summary>
    internal static BigInteger ComputePi(int scale)
    {
        const int Guard = 64;
        BigInteger a = ArctanInverse(5, scale + Guard);
        BigInteger b = ArctanInverse(239, scale + Guard);
        return ((16 * a) - (4 * b)) >> Guard;
    }

    private static BigInteger ArctanInverse(int n, int scale)
    {
        BigInteger power = (BigInteger.One << scale) / n;
        BigInteger n2 = (BigInteger)n * n;
        BigInteger sum = power;
        int k = 1;
        bool subtract = true;
        while (!power.IsZero)
        {
            power /= n2;
            k += 2;
            BigInteger term = power / k;
            sum += subtract ? -term : term;
            subtract = !subtract;
        }

        return sum;
    }

    /// <summary>Returns the number of fraction bits used for an argument of the given magnitude.</summary>
    internal static int BitsFor(double x)
    {
        double ax = Math.Abs(x);
        if (ax >= 1.0 || ax == 0.0)
        {
            return BaseBits;
        }

        return BaseBits + Math.Max(0, -Math.ILogB(ax));
    }

    /// <summary>Converts a finite double exactly to a fixed-point integer (scaled by 2^bits), truncating toward zero if bits are lost.</summary>
    internal static BigInteger ToFixed(double value, int bits)
    {
        long raw = BitConverter.DoubleToInt64Bits(value);
        bool negative = raw < 0;
        int exponentField = (int)((raw >> 52) & 0x7FF);
        long fraction = raw & 0xFFFFFFFFFFFFFL;
        long mantissa;
        int e;
        if (exponentField == 0)
        {
            mantissa = fraction;
            e = -1074;
        }
        else
        {
            mantissa = fraction | (1L << 52);
            e = exponentField - 1075;
        }

        int shift = e + bits;
        BigInteger magnitude = shift >= 0 ? (BigInteger)mantissa << shift : (BigInteger)mantissa >> -shift;
        return negative ? -magnitude : magnitude;
    }

    /// <summary>Computes sin(x) and cos(x) of a double, scaled by 2^bits.</summary>
    internal static void SinCos(double x, out BigInteger sin, out BigInteger cos, out int bits)
    {
        bits = BitsFor(x);
        double ax = Math.Abs(x);
        if (ax <= 1.0)
        {
            SinCosSeries(ToFixed(x, bits), bits, out sin, out cos);
            return;
        }

        // x = m 2^e exactly; reduce modulo pi/2 with pi to 3,000 bits.
        BigInteger xs = ToFixed(ax, PiScale);
        BigInteger halfPi = s_pi >> 1;
        BigInteger q = (xs + (halfPi >> 1)) / halfPi;
        BigInteger y = xs - (q * halfPi);
        BigInteger yBits = y >> (PiScale - bits);
        SinCosSeries(yBits, bits, out BigInteger s, out BigInteger c);
        ApplyQuadrant((int)(q & 3), s, c, out sin, out cos);
        if (x < 0)
        {
            sin = -sin;
        }
    }

    /// <summary>Computes sin and cos of a fixed-point angle (scaled by 2^bits) of any size up to a few thousand radians.</summary>
    internal static void SinCosFixed(BigInteger angle, int bits, out BigInteger sin, out BigInteger cos)
    {
        bool negative = angle.Sign < 0;
        var a = BigInteger.Abs(angle);
        BigInteger halfPi = s_pi >> (PiScale - bits + 1);
        BigInteger q = (a + (halfPi >> 1)) / halfPi;
        BigInteger y = a - (q * halfPi);
        SinCosSeries(y, bits, out BigInteger s, out BigInteger c);
        ApplyQuadrant((int)(q & 3), s, c, out sin, out cos);
        if (negative)
        {
            sin = -sin;
        }
    }

    private static void ApplyQuadrant(int n, BigInteger s, BigInteger c, out BigInteger sin, out BigInteger cos)
    {
        switch (n)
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
    }

    /// <summary>Taylor series of sin and cos for a fixed-point argument of absolute value at most about 1.</summary>
    private static void SinCosSeries(BigInteger x, int bits, out BigInteger sin, out BigInteger cos)
    {
        BigInteger x2 = (x * x) >> bits;
        BigInteger term = x;
        BigInteger sum = x;
        for (int k = 1; !term.IsZero; k++)
        {
            term = -((term * x2) >> bits) / ((2 * k) * ((2 * k) + 1));
            sum += term;
        }

        sin = sum;
        term = BigInteger.One << bits;
        sum = term;
        for (int k = 1; !term.IsZero; k++)
        {
            term = -((term * x2) >> bits) / (((2 * k) - 1) * (2 * k));
            sum += term;
        }

        cos = sum;
    }

    /// <summary>Computes atan2(y, x) for finite non-zero y and x, scaled by 2^bits.</summary>
    internal static BigInteger Atan2(double y, double x, out int bits)
    {
        int ty = Math.ILogB(y);
        int tx = Math.ILogB(x);
        int top = Math.Max(ty, tx);
        int low = Math.Min(ty, tx);
        bits = 400 + (top - low);
        BigInteger ys = ToFixed(y, bits - top);
        BigInteger xs = ToFixed(x, bits - top);
        BigInteger theta = ToFixed(Math.Atan2(y, x), bits);
        for (int iteration = 0; iteration < 3; iteration++)
        {
            SinCosFixed(theta, bits, out BigInteger s, out BigInteger c);
            BigInteger numerator = ((ys * c) - (xs * s)) >> bits;
            BigInteger denominator = ((xs * c) + (ys * s)) >> bits;
            theta += (numerator << bits) / denominator;
        }

        return theta;
    }

    /// <summary>
    /// Returns the error of <paramref name="approx"/> against the exact value <paramref name="exact"/> (scaled by
    /// 2^<paramref name="bits"/>) in units of the spacing of doubles at the exact value.
    /// </summary>
    internal static double UlpError(double approx, BigInteger exact, int bits)
    {
        if (exact.IsZero)
        {
            return approx == 0.0 ? 0.0 : double.PositiveInfinity;
        }

        var diff = BigInteger.Abs(ToFixed(approx, bits) - exact);
        long exactLog2 = (long)BigInteger.Abs(exact).GetBitLength() - 1 - bits;
        long ulpExponent = Math.Max(exactLog2 - 52, -1074);
        int excess = (int)Math.Max(0, (long)diff.GetBitLength() - 900);
        double scaled = (double)(diff >> excess);
        return Math.ScaleB(scaled, (int)(excess - (ulpExponent + bits)));
    }

    /// <summary>Returns the exact ratio sin/cos as a fixed-point value scaled by 2^bits (for the tangent reference).</summary>
    internal static BigInteger Divide(BigInteger numerator, BigInteger denominator, int bits)
    {
        return (numerator << bits) / denominator;
    }
}
