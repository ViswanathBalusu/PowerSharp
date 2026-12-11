// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Colors.Spaces;

/// <summary>
/// The conversions between gamma-encoded sRGB and the HSL hexcone model, exactly as spec 04 section 6.7 defines them
/// (FR-CORE-173, FR-CORE-174). All arithmetic is IEEE 754 double arithmetic in the order of the specification's formulas.
/// Hue is in degrees; saturation, lightness and the RGB components are in [0, 1]. Neither method clamps its input: the
/// transform engine clamps after each step.
/// </summary>
public static class HslConversion
{
    private const double OneSixth = 1.0 / 6.0;
    private const double OneThird = 1.0 / 3.0;
    private const double TwoThirds = 2.0 / 3.0;

    /// <summary>Converts gamma-encoded RGB components in [0, 1] to hue, saturation and lightness.</summary>
    /// <param name="r">The red component.</param>
    /// <param name="g">The green component.</param>
    /// <param name="b">The blue component.</param>
    /// <param name="hue">
    /// The hue in degrees, in [0, 360). It is 0 for an achromatic color (FR-CORE-174). Ties for the maximum component are
    /// resolved in the order red, green, blue.
    /// </param>
    /// <param name="saturation">The saturation, 0 for an achromatic color.</param>
    /// <param name="lightness">The lightness, <c>(max + min) / 2</c>.</param>
    public static void RgbToHsl(double r, double g, double b, out double hue, out double saturation, out double lightness)
    {
        double max;
        double min;
        int maxChannel;
        if (r >= g && r >= b)
        {
            max = r;
            maxChannel = 0;
        }
        else if (g >= b)
        {
            max = g;
            maxChannel = 1;
        }
        else
        {
            max = b;
            maxChannel = 2;
        }

        min = Math.Min(r, Math.Min(g, b));
        lightness = (max + min) / 2.0;
        if (max == min)
        {
            hue = 0.0;
            saturation = 0.0;
            return;
        }

        double d = max - min;
        saturation = lightness <= 0.5 ? d / (max + min) : d / (2.0 - max - min);
        double h;
        if (maxChannel == 0)
        {
            h = 60.0 * ((g - b) / d);
            if (h < 0.0)
            {
                h += 360.0;
            }
        }
        else if (maxChannel == 1)
        {
            h = 60.0 * (((b - r) / d) + 2.0);
        }
        else
        {
            h = 60.0 * (((r - g) / d) + 4.0);
        }

        // Adding 360 to a hue a hair below zero rounds to exactly 360; the interval is half-open.
        hue = h >= 360.0 ? 0.0 : h;
    }

    /// <summary>Converts hue, saturation and lightness to gamma-encoded RGB components.</summary>
    /// <param name="hue">The hue in degrees. Any finite value is accepted; the fraction of a full turn is used.</param>
    /// <param name="saturation">The saturation. With 0 the color is the gray of the given lightness.</param>
    /// <param name="lightness">The lightness.</param>
    /// <param name="r">The red component.</param>
    /// <param name="g">The green component.</param>
    /// <param name="b">The blue component.</param>
    public static void HslToRgb(double hue, double saturation, double lightness, out double r, out double g, out double b)
    {
        if (saturation == 0.0)
        {
            r = lightness;
            g = lightness;
            b = lightness;
            return;
        }

        double q = lightness < 0.5 ? lightness * (1.0 + saturation) : lightness + saturation - (lightness * saturation);
        double p = (2.0 * lightness) - q;
        double h = hue / 360.0;
        r = Channel(p, q, h + OneThird);
        g = Channel(p, q, h);
        b = Channel(p, q, h - OneThird);
    }

    private static double Channel(double p, double q, double t)
    {
        t -= Math.Floor(t);
        if (t < OneSixth)
        {
            return p + ((q - p) * 6.0 * t);
        }

        if (t < 0.5)
        {
            return q;
        }

        if (t < TwoThirds)
        {
            return p + ((q - p) * (TwoThirds - t) * 6.0);
        }

        return p;
    }
}
