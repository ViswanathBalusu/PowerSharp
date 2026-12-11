// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Layers.Reference;

/// <summary>
/// The blend functions B(Cb, Cs) of W3C Compositing and Blending Level 1 (sections 10.1 and 10.2) in double precision: the 11
/// separable functions per channel and the 4 non-separable functions on hue, saturation and luminosity (FR-DLS-042, FR-DLS-047).
/// </summary>
/// <remarks>
/// The colors are straight (not premultiplied) and in [0, 1]. The functions use only <c>+ - * /</c>, comparisons and
/// <see cref="Math.Sqrt(double)"/>, whose result is correctly rounded on every platform, in a fixed order of operations, so the
/// results are bit-identical everywhere. <see cref="BlendMode.Normal"/> is B(Cb, Cs) = Cs.
/// </remarks>
internal static class BlendFunctions
{
    /// <summary>Evaluates a blend function.</summary>
    /// <param name="mode">The blend mode, which the caller has validated.</param>
    /// <param name="backdrop">The straight backdrop color Cb.</param>
    /// <param name="source">The straight source color Cs.</param>
    /// <returns>The blended color B(Cb, Cs), in [0, 1] for inputs in [0, 1] up to rounding.</returns>
    internal static Rgb Blend(BlendMode mode, Rgb backdrop, Rgb source)
    {
        switch (mode)
        {
            case BlendMode.Hue:
                return SetLum(SetSat(source, Sat(backdrop)), Lum(backdrop));
            case BlendMode.Saturation:
                return SetLum(SetSat(backdrop, Sat(source)), Lum(backdrop));
            case BlendMode.Color:
                return SetLum(source, Lum(backdrop));
            case BlendMode.Luminosity:
                return SetLum(backdrop, Lum(source));
            default:
                return new Rgb(
                    Separable(mode, backdrop.R, source.R),
                    Separable(mode, backdrop.G, source.G),
                    Separable(mode, backdrop.B, source.B));
        }
    }

    /// <summary>Evaluates a separable blend function on one channel.</summary>
    /// <param name="mode">The blend mode.</param>
    /// <param name="cb">The straight backdrop channel in [0, 1].</param>
    /// <param name="cs">The straight source channel in [0, 1].</param>
    /// <returns>The blended channel in [0, 1].</returns>
    /// <remarks>The non-separable modes are not defined per channel; for them the function returns the source channel.</remarks>
    internal static double Separable(BlendMode mode, double cb, double cs)
    {
        switch (mode)
        {
            case BlendMode.Multiply:
                return cb * cs;
            case BlendMode.Screen:
                return cb + cs - (cb * cs);
            case BlendMode.Overlay:
                return HardLight(cs, cb);
            case BlendMode.Darken:
                return Math.Min(cb, cs);
            case BlendMode.Lighten:
                return Math.Max(cb, cs);
            case BlendMode.ColorDodge:
                if (cb == 0.0)
                {
                    return 0.0;
                }

                return cs == 1.0 ? 1.0 : Math.Min(1.0, cb / (1.0 - cs));
            case BlendMode.ColorBurn:
                if (cb == 1.0)
                {
                    return 1.0;
                }

                return cs == 0.0 ? 0.0 : 1.0 - Math.Min(1.0, (1.0 - cb) / cs);
            case BlendMode.HardLight:
                return HardLight(cb, cs);
            case BlendMode.SoftLight:
                return SoftLight(cb, cs);
            case BlendMode.Difference:
                return Math.Abs(cb - cs);
            case BlendMode.Exclusion:
                return cb + cs - (2.0 * cb * cs);
            default:
                return cs;
        }
    }

    /// <summary>Gets the luminosity of a color: <c>0.3 R + 0.59 G + 0.11 B</c>.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The luminosity.</returns>
    internal static double Lum(Rgb color)
    {
        return (0.3 * color.R) + (0.59 * color.G) + (0.11 * color.B);
    }

    /// <summary>Gets the saturation of a color: the largest minus the smallest component.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The saturation.</returns>
    internal static double Sat(Rgb color)
    {
        return Math.Max(color.R, Math.Max(color.G, color.B)) - Math.Min(color.R, Math.Min(color.G, color.B));
    }

    /// <summary>Moves a color along the gray axis to a luminosity and clips the result into the color cube.</summary>
    /// <param name="color">The color.</param>
    /// <param name="luminosity">The wanted luminosity.</param>
    /// <returns>The color with that luminosity.</returns>
    internal static Rgb SetLum(Rgb color, double luminosity)
    {
        double d = luminosity - Lum(color);
        return ClipColor(new Rgb(color.R + d, color.G + d, color.B + d));
    }

    /// <summary>Gives a color a saturation, keeping the order of its components.</summary>
    /// <param name="color">The color.</param>
    /// <param name="saturation">The wanted saturation.</param>
    /// <returns>The color: the largest component equals <paramref name="saturation"/>, the smallest is 0, the middle one is scaled; black when all components are equal.</returns>
    internal static Rgb SetSat(Rgb color, double saturation)
    {
        double max = Math.Max(color.R, Math.Max(color.G, color.B));
        double min = Math.Min(color.R, Math.Min(color.G, color.B));
        if (!(max > min))
        {
            return default;
        }

        double range = max - min;
        return new Rgb(
            ScaleChannel(color.R, min, max, range, saturation),
            ScaleChannel(color.G, min, max, range, saturation),
            ScaleChannel(color.B, min, max, range, saturation));
    }

    private static double ScaleChannel(double value, double min, double max, double range, double saturation)
    {
        if (value == max)
        {
            return saturation;
        }

        return value == min ? 0.0 : (value - min) * saturation / range;
    }

    private static Rgb ClipColor(Rgb color)
    {
        double l = Lum(color);
        double n = Math.Min(color.R, Math.Min(color.G, color.B));
        double x = Math.Max(color.R, Math.Max(color.G, color.B));
        if (n < 0.0)
        {
            double divisor = l - n;
            color = new Rgb(
                l + ((color.R - l) * l / divisor),
                l + ((color.G - l) * l / divisor),
                l + ((color.B - l) * l / divisor));
        }

        if (x > 1.0)
        {
            double divisor = x - l;
            double room = 1.0 - l;
            color = new Rgb(
                l + ((color.R - l) * room / divisor),
                l + ((color.G - l) * room / divisor),
                l + ((color.B - l) * room / divisor));
        }

        return color;
    }

    private static double HardLight(double cb, double cs)
    {
        if (cs <= 0.5)
        {
            return cb * (2.0 * cs);
        }

        double s = (2.0 * cs) - 1.0;
        return cb + s - (cb * s);
    }

    private static double SoftLight(double cb, double cs)
    {
        if (cs <= 0.5)
        {
            return cb - ((1.0 - (2.0 * cs)) * cb * (1.0 - cb));
        }

        double d = cb <= 0.25 ? ((((16.0 * cb) - 12.0) * cb) + 4.0) * cb : Math.Sqrt(cb);
        return cb + (((2.0 * cs) - 1.0) * (d - cb));
    }

    /// <summary>A straight RGB triple in double precision.</summary>
    /// <param name="R">The red channel.</param>
    /// <param name="G">The green channel.</param>
    /// <param name="B">The blue channel.</param>
    internal readonly record struct Rgb(double R, double G, double B);
}
