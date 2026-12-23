// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Animation;

/// <summary>Colors between two colors (FR-ANI-414).</summary>
internal static class ColorInterpolator
{
    /// <summary>Gets a color on the way between two.</summary>
    /// <param name="from">The first color.</param>
    /// <param name="to">The last color.</param>
    /// <param name="progress">The part of the way.</param>
    /// <param name="space">The space in which the way is straight.</param>
    /// <param name="direction">The way around the circle of hues: with the hours the hue grows.</param>
    /// <returns>The color.</returns>
    public static ColorF Between(ColorF from, ColorF to, double progress, ColorAnimationSpace space, ColorAnimationDirection direction)
    {
        if (progress <= 0)
        {
            return from;
        }

        if (progress >= 1)
        {
            return to;
        }

        if (space != ColorAnimationSpace.Hsl)
        {
            return Make(Mix(from.R, to.R, progress), Mix(from.G, to.G, progress), Mix(from.B, to.B, progress), Mix(from.A, to.A, progress));
        }

        HslConversion.RgbToHsl(from.R, from.G, from.B, out double hue, out double saturation, out double lightness);
        HslConversion.RgbToHsl(to.R, to.G, to.B, out double hueTo, out double saturationTo, out double lightnessTo);

        // A gray has no hue of its own and takes that of the other color.
        hue = saturation == 0 ? hueTo : hue;
        hueTo = saturationTo == 0 ? hue : hueTo;
        double turn = hueTo - hue;
        turn = direction == ColorAnimationDirection.CounterClockwise ? turn > 0 ? turn - 360 : turn : turn < 0 ? turn + 360 : turn;
        return FromHsl(hue + (turn * progress), Mix(saturation, saturationTo, progress), Mix(lightness, lightnessTo, progress), Mix(from.A, to.A, progress));
    }

    /// <summary>Adds an offset to a color.</summary>
    /// <param name="from">The color.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="part">How much of the offset is added.</param>
    /// <returns>The color.</returns>
    public static ColorF Add(ColorF from, ColorOffset offset, double part)
    {
        if (offset is HslOffset hsl)
        {
            HslConversion.RgbToHsl(from.R, from.G, from.B, out double hue, out double saturation, out double lightness);
            return FromHsl(hue + (hsl.Hue.Degrees * part), saturation + (Fraction(hsl.Saturation) * part), lightness + (Fraction(hsl.Luminance) * part), from.A);
        }

        var rgb = (RgbOffset)offset;
        return Make(from.R + (Fraction(rgb.Red) * part), from.G + (Fraction(rgb.Green) * part), from.B + (Fraction(rgb.Blue) * part), from.A);
    }

    private static double Fraction(Primitives.Ratio ratio)
    {
        return ratio.Units / (double)Primitives.Ratio.UnitsPerWhole;
    }

    private static double Mix(double from, double to, double progress)
    {
        return from + ((to - from) * progress);
    }

    private static ColorF FromHsl(double hue, double saturation, double lightness, double alpha)
    {
        HslConversion.HslToRgb(hue, Math.Clamp(saturation, 0, 1), Math.Clamp(lightness, 0, 1), out double r, out double g, out double b);
        return Make(r, g, b, alpha);
    }

    private static ColorF Make(double r, double g, double b, double a)
    {
        return new ColorF((float)Math.Clamp(r, 0, 1), (float)Math.Clamp(g, 0, 1), (float)Math.Clamp(b, 0, 1), (float)Math.Clamp(a, 0, 1));
    }
}
