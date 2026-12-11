// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>
/// An independent reference for the sRGB transfer functions of spec 04 section 6.5 on <see cref="decimal"/> arguments
/// (28 significant digits instead of the 15 to 17 of <c>double</c>): the logarithm by the atanh series after range reduction
/// by powers of two, the exponential by a Taylor series after range reduction by ln 2. It uses neither
/// <c>DeterministicMath</c> nor <see cref="Math.Pow(double, double)"/>, and unlike <c>ColorReference</c> it accepts any
/// decimal argument, such as the irrational linear values that appear in the middle of a transform chain.
/// </summary>
internal static class DecimalSrgbReference
{
    private const decimal Ln2 = 0.6931471805599453094172321215m;
    private const decimal SqrtHalf = 0.7071067811865475244008443621m;
    private const decimal SqrtTwo = 1.4142135623730950488016887242m;

    /// <summary>The sRGB decoding function of a component in [0, 1].</summary>
    internal static decimal Decode(decimal encoded)
    {
        decimal c = Math.Clamp(encoded, 0m, 1m);
        if (c <= 0.04045m)
        {
            return c / 12.92m;
        }

        return Pow((c + 0.055m) / 1.055m, 2.4m);
    }

    /// <summary>The sRGB encoding function of a component in [0, 1].</summary>
    internal static decimal Encode(decimal linear)
    {
        decimal l = Math.Clamp(linear, 0m, 1m);
        if (l <= 0.0031308m)
        {
            return 12.92m * l;
        }

        return (1.055m * Pow(l, 1m / 2.4m)) - 0.055m;
    }

    /// <summary>x raised to y for x &gt; 0.</summary>
    internal static decimal Pow(decimal x, decimal y)
    {
        return Exp(y * Ln(x));
    }

    /// <summary>The natural logarithm of x &gt; 0.</summary>
    internal static decimal Ln(decimal x)
    {
        int k = 0;
        while (x > SqrtTwo)
        {
            x /= 2m;
            k++;
        }

        while (x < SqrtHalf)
        {
            x *= 2m;
            k--;
        }

        decimal z = (x - 1m) / (x + 1m);
        decimal z2 = z * z;
        decimal term = z;
        decimal sum = 0m;
        for (int n = 0; n < 45; n++)
        {
            sum += term / ((2 * n) + 1);
            term *= z2;
        }

        return (2m * sum) + (k * Ln2);
    }

    /// <summary>The exponential function for arguments between about -60 and 60.</summary>
    internal static decimal Exp(decimal y)
    {
        decimal k = Math.Round(y / Ln2);
        decimal r = y - (k * Ln2);
        decimal term = 1m;
        decimal sum = 1m;
        for (int n = 1; n < 40; n++)
        {
            term = term * r / n;
            sum += term;
        }

        int steps = (int)Math.Abs(k);
        for (int i = 0; i < steps; i++)
        {
            sum = k > 0m ? sum * 2m : sum / 2m;
        }

        return sum;
    }
}
