// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives.Tests.Numerics;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>
/// Independent references for the color-space tests: the sRGB transfer functions computed with a 400-bit BigInteger
/// logarithm and exponential on exact rational arguments, and RGB to HSL and back in <see cref="decimal"/> arithmetic
/// on 8-bit integers. Nothing here uses <c>DeterministicMath</c>, <c>Math.Pow</c> or the double code under test.
/// </summary>
internal static class ColorReference
{
    /// <summary>(num / den) raised to the exact rational power p / q, rounded once to double.</summary>
    internal static double RationalPow(long num, long den, long p, long q)
    {
        BigInteger v = (HighPrecisionExp.LogWork(num) - HighPrecisionExp.LogWork(den)) * p / q;
        HighPrecisionExp.ExpWork(v, out BigInteger mantissa, out int exponent);
        return HighPrecisionExp.ToDouble(mantissa, exponent);
    }

    /// <summary>The sRGB decoding function of the rational c = n / d (0 &lt;= n &lt;= d), computed from exact rationals.</summary>
    internal static double Decode(long n, long d)
    {
        // c <= 0.04045  <=>  n * 10000 <= 404.5 * d  <=>  n * 20000 <= 809 * d.
        if (n * 20000 <= 809 * d)
        {
            // c / 12.92 = n * 100 / (d * 1292)
            return (double)n * 100.0 / ((double)d * 1292.0);
        }

        // (c + 0.055) / 1.055 = (1000 n + 55 d) / (1055 d)
        return RationalPow((1000 * n) + (55 * d), 1055 * d, 12, 5);
    }

    /// <summary>The sRGB encoding function of the rational l = n / d (0 &lt; n &lt;= d), computed from exact rationals.</summary>
    internal static double Encode(long n, long d)
    {
        // l <= 0.0031308  <=>  n * 10000000 <= 31308 * d
        if (n * 10_000_000 <= 31_308 * d)
        {
            return 12.92 * ((double)n / d);
        }

        double power = RationalPow(n, d, 5, 12);
        return (1.055 * power) - 0.055;
    }

    /// <summary>RGB (0..255 integers) to HSL, hue in degrees, in decimal arithmetic with integer ties order R, G, B.</summary>
    internal static (decimal H, decimal S, decimal L) RgbToHsl(int r, int g, int b)
    {
        int max = Math.Max(r, Math.Max(g, b));
        int min = Math.Min(r, Math.Min(g, b));
        decimal l = (max + min) / 510m;
        if (max == min)
        {
            return (0m, 0m, l);
        }

        decimal d = max - min;
        decimal s = max + min <= 255 ? d / (max + min) : d / (510 - max - min);
        decimal h;
        if (r == max)
        {
            h = 60m * ((g - b) / d);
            if (h < 0m)
            {
                h += 360m;
            }
        }
        else if (g == max)
        {
            h = 60m * (((b - r) / d) + 2m);
        }
        else
        {
            h = 60m * (((r - g) / d) + 4m);
        }

        return (h, s, l);
    }

    /// <summary>RGB components in [0, 1] to HSL, like the overload for integers. Components that agree in 20 digits are a gray.</summary>
    internal static (decimal H, decimal S, decimal L) RgbToHsl(decimal r, decimal g, decimal b)
    {
        decimal max = Math.Max(r, Math.Max(g, b));
        decimal min = Math.Min(r, Math.Min(g, b));
        decimal d = max - min;
        decimal l = (max + min) / 2m;
        if (d < 1e-20m)
        {
            return (0m, 0m, l);
        }

        decimal s = l <= 0.5m ? d / (max + min) : d / (2m - max - min);
        decimal h = r == max ? 60m * ((g - b) / d) : g == max ? 60m * (((b - r) / d) + 2m) : 60m * (((r - g) / d) + 4m);
        return (h < 0m ? h + 360m : h, s, l);
    }

    /// <summary>HSL (hue in degrees) to RGB components in [0, 1], in decimal arithmetic.</summary>
    internal static (decimal R, decimal G, decimal B) HslToRgb(decimal hue, decimal saturation, decimal lightness)
    {
        if (saturation == 0m)
        {
            return (lightness, lightness, lightness);
        }

        decimal q = lightness < 0.5m ? lightness * (1m + saturation) : lightness + saturation - (lightness * saturation);
        decimal p = (2m * lightness) - q;
        decimal h = hue / 360m;
        return (Channel(p, q, h + (1m / 3m)), Channel(p, q, h), Channel(p, q, h - (1m / 3m)));
    }

    private static decimal Channel(decimal p, decimal q, decimal t)
    {
        t -= Math.Floor(t);
        if (t < 1m / 6m)
        {
            return p + ((q - p) * 6m * t);
        }

        if (t < 0.5m)
        {
            return q;
        }

        if (t < 2m / 3m)
        {
            return p + ((q - p) * ((2m / 3m) - t) * 6m);
        }

        return p;
    }
}
