// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging;

/// <summary>Hue, saturation and lightness for the <c>hsl</c> and <c>tint</c> kernels (spec 10 section 6.14).</summary>
internal static class HslMath
{
    /// <summary>Gets the pixel of <c>hsl</c>: the hue turned, saturation and lightness moved toward their ends.</summary>
    /// <param name="pixel">The pixel.</param>
    /// <param name="hue">The turn of the hue, in full turns.</param>
    /// <param name="saturation">The change of the saturation, -1 to 1.</param>
    /// <param name="luminance">The change of the lightness, -1 to 1.</param>
    internal static EffectPixel Shift(EffectPixel pixel, double hue, double saturation, double luminance)
    {
        (double h, double s, double l) = ToHsl(pixel);
        s += saturation * (saturation >= 0 ? 1 - s : s);
        l += luminance * (luminance >= 0 ? 1 - l : l);
        return FromHsl(h + hue, s, l, pixel.A);
    }

    /// <summary>Gets the pixel of <c>tint</c>: moved toward the hue at full saturation and its own lightness.</summary>
    /// <param name="pixel">The pixel.</param>
    /// <param name="hue">The target hue in full turns.</param>
    /// <param name="amount">The share of the way, 0 to 1.</param>
    internal static EffectPixel Tint(EffectPixel pixel, double hue, double amount)
    {
        EffectPixel target = FromHsl(hue, 1, ToHsl(pixel).L, pixel.A);
        return new EffectPixel(
            pixel.R + ((target.R - pixel.R) * amount),
            pixel.G + ((target.G - pixel.G) * amount),
            pixel.B + ((target.B - pixel.B) * amount),
            pixel.A);
    }

    /// <summary>Gets hue, saturation and lightness, each from 0 to 1.</summary>
    private static (double H, double S, double L) ToHsl(EffectPixel pixel)
    {
        double max = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
        double min = Math.Min(pixel.R, Math.Min(pixel.G, pixel.B));
        double lightness = (max + min) / 2;
        double range = max - min;
        if (range == 0)
        {
            return (0, 0, lightness);
        }

        double saturation = range / (1 - Math.Abs((2 * lightness) - 1));
        double hue = max == pixel.R
            ? (pixel.G - pixel.B) / range
            : max == pixel.G ? ((pixel.B - pixel.R) / range) + 2 : ((pixel.R - pixel.G) / range) + 4;
        return (hue < 0 ? (hue / 6) + 1 : hue / 6, saturation, lightness);
    }

    /// <summary>Gets a color; the hue may have any value.</summary>
    private static EffectPixel FromHsl(double hue, double saturation, double lightness, double alpha)
    {
        double chroma = (1 - Math.Abs((2 * lightness) - 1)) * saturation;
        double low = lightness - (chroma / 2);
        return new EffectPixel(Channel(0), Channel(4), Channel(2), alpha);

        double Channel(int offset)
        {
            double sector = (hue * 6) + offset;
            sector -= 6 * Math.Floor(sector / 6);
            return low + (chroma * Math.Clamp(Math.Abs(sector - 3) - 1, 0, 1));
        }
    }
}
