// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Colors;

// The color-difference part of ColorMetrics (FR-CORE-212); the other parts carry the type documentation.
public static partial class ColorMetrics
{
    private const double DegreesToRadians = Math.PI / 180.0;
    private const double RadiansToDegrees = 180.0 / Math.PI;

    // 25^7, exact in a double.
    private const double Pow25To7 = 6103515625.0;

    /// <summary>
    /// Computes the CIEDE2000 color difference between two CIELAB colors with the parametric weights
    /// kL = kC = kH = 1 (FR-CORE-212, ISO/CIE 11664-6:2022).
    /// </summary>
    /// <param name="first">The first color.</param>
    /// <param name="second">The second color.</param>
    /// <returns>
    /// The difference, 0 or more. It is 0 for equal colors and the same in both argument orders. The computation follows
    /// the implementation notes of Sharma, Wu and Dalal (2005), including the hue rules for zero chroma and for the wrap
    /// at 360 degrees, with <see cref="DeterministicMath"/> for the transcendental functions and plain double arithmetic
    /// otherwise, so the result is bit-identical on every platform. A NaN component gives NaN.
    /// </returns>
    public static double DeltaE2000(Cielab first, Cielab second)
    {
        double l1 = first.L;
        double a1 = first.A;
        double b1 = first.B;
        double l2 = second.L;
        double a2 = second.A;
        double b2 = second.B;

        // Step 1: chroma-dependent scaling of the a axis.
        double c1 = Math.Sqrt((a1 * a1) + (b1 * b1));
        double c2 = Math.Sqrt((a2 * a2) + (b2 * b2));
        double meanC = (c1 + c2) / 2.0;
        double meanC7 = Power7(meanC);
        double g = 0.5 * (1.0 - Math.Sqrt(meanC7 / (meanC7 + Pow25To7)));
        double scaledA1 = (1.0 + g) * a1;
        double scaledA2 = (1.0 + g) * a2;
        double chroma1 = Math.Sqrt((scaledA1 * scaledA1) + (b1 * b1));
        double chroma2 = Math.Sqrt((scaledA2 * scaledA2) + (b2 * b2));
        double hue1 = HueDegrees(b1, scaledA1);
        double hue2 = HueDegrees(b2, scaledA2);

        // Step 2: differences.
        double deltaL = l2 - l1;
        double deltaC = chroma2 - chroma1;
        double chromaProduct = chroma1 * chroma2;
        double deltaHue = 0.0;
        if (chromaProduct != 0.0)
        {
            deltaHue = hue2 - hue1;
            if (deltaHue > 180.0)
            {
                deltaHue -= 360.0;
            }
            else if (deltaHue < -180.0)
            {
                deltaHue += 360.0;
            }
        }

        double deltaH = 2.0 * Math.Sqrt(chromaProduct) * DeterministicMath.Sin(deltaHue / 2.0 * DegreesToRadians);

        // Step 3: means.
        double meanL = (l1 + l2) / 2.0;
        double meanChroma = (chroma1 + chroma2) / 2.0;
        double meanHue;
        if (chromaProduct == 0.0)
        {
            meanHue = hue1 + hue2;
        }
        else if (Math.Abs(hue1 - hue2) <= 180.0)
        {
            meanHue = (hue1 + hue2) / 2.0;
        }
        else if (hue1 + hue2 < 360.0)
        {
            meanHue = (hue1 + hue2 + 360.0) / 2.0;
        }
        else
        {
            meanHue = (hue1 + hue2 - 360.0) / 2.0;
        }

        double t = 1.0
            - (0.17 * DeterministicMath.Cos((meanHue - 30.0) * DegreesToRadians))
            + (0.24 * DeterministicMath.Cos(2.0 * meanHue * DegreesToRadians))
            + (0.32 * DeterministicMath.Cos(((3.0 * meanHue) + 6.0) * DegreesToRadians))
            - (0.20 * DeterministicMath.Cos(((4.0 * meanHue) - 63.0) * DegreesToRadians));
        double hueOffset = (meanHue - 275.0) / 25.0;
        double rotationAngle = 30.0 * DeterministicMath.Exp(-(hueOffset * hueOffset));
        double meanChroma7 = Power7(meanChroma);
        double rotationChroma = 2.0 * Math.Sqrt(meanChroma7 / (meanChroma7 + Pow25To7));
        double lightnessOffset = (meanL - 50.0) * (meanL - 50.0);
        double sl = 1.0 + (0.015 * lightnessOffset / Math.Sqrt(20.0 + lightnessOffset));
        double sc = 1.0 + (0.045 * meanChroma);
        double sh = 1.0 + (0.015 * meanChroma * t);
        double rt = -DeterministicMath.Sin(2.0 * rotationAngle * DegreesToRadians) * rotationChroma;

        // Step 4: combination with kL = kC = kH = 1.
        double lightnessTerm = deltaL / sl;
        double chromaTerm = deltaC / sc;
        double hueTerm = deltaH / sh;
        double sum = (lightnessTerm * lightnessTerm) + (chromaTerm * chromaTerm) + (hueTerm * hueTerm) + (rt * chromaTerm * hueTerm);
        return Math.Sqrt(Math.Max(0.0, sum));
    }

    /// <summary>Computes the CIEDE2000 difference of two gamma-encoded sRGB colors (FR-CORE-212); the alpha is ignored.</summary>
    /// <param name="first">The first color.</param>
    /// <param name="second">The second color.</param>
    /// <returns>The difference, see <see cref="DeltaE2000(Cielab, Cielab)"/>. Components outside [0, 1] are clamped.</returns>
    public static double DeltaE2000(ColorF first, ColorF second)
    {
        return DeltaE2000(Cielab.FromSrgb(first), Cielab.FromSrgb(second));
    }

    /// <summary>Computes the CIEDE2000 difference of two 8-bit sRGB colors (FR-CORE-212).</summary>
    /// <param name="first">The first color.</param>
    /// <param name="second">The second color.</param>
    /// <returns>The difference, see <see cref="DeltaE2000(Cielab, Cielab)"/>.</returns>
    public static double DeltaE2000(Rgb24 first, Rgb24 second)
    {
        return DeltaE2000(Cielab.FromSrgb(first), Cielab.FromSrgb(second));
    }

    // The hue angle of the point (a, b) in degrees in [0, 360); 0 for the origin.
    private static double HueDegrees(double b, double a)
    {
        if (a == 0.0 && b == 0.0)
        {
            return 0.0;
        }

        double degrees = DeterministicMath.Atan2(b, a) * RadiansToDegrees;
        if (degrees < 0.0)
        {
            degrees += 360.0;
        }

        return degrees >= 360.0 ? 0.0 : degrees;
    }

    // x^7 with a fixed multiplication order.
    private static double Power7(double x)
    {
        double x2 = x * x;
        double x3 = x2 * x;
        return x3 * x3 * x;
    }
}
