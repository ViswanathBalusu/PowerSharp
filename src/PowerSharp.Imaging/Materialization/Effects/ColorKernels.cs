// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging;

/// <summary>The kernels that change colour, with the formulas of spec 10 section 6.14 (spec 14 T14.15.04, FR-IMG-633). The colours are already resolved.</summary>
internal static class ColorKernels
{
    /// <summary>Gets the kernel of an effect of this group, or <see langword="null"/> for another effect.</summary>
    /// <param name="effect">The effect.</param>
    /// <param name="tolerance">How far each 8-bit channel of a pixel may lie from the colour that <c>clrChange</c> replaces (FR-FMT-160).</param>
    internal static Func<EffectPixel, EffectPixel>? Get(ImageEffect effect, int tolerance)
    {
        switch (effect)
        {
            case GrayscaleEffect:
                return static pixel => EffectPixel.Gray(pixel.Luma, pixel.A);
            case ColorChangeEffect change:
                return Change(change, tolerance);
            case ColorReplaceEffect { Color: var color }:
                return pixel => new EffectPixel(color.R, color.G, color.B, pixel.A * color.A);
            case DuotoneEffect { Color1: var dark, Color2: var light }:
                return pixel => new EffectPixel(
                    dark.R + ((light.R - dark.R) * pixel.Luma),
                    dark.G + ((light.G - dark.G) * pixel.Luma),
                    dark.B + ((light.B - dark.B) * pixel.Luma),
                    pixel.A);
            case HslEffect hsl:
                return pixel => HslMath.Shift(pixel, hsl.Hue.Degrees / 360, hsl.Saturation, hsl.Luminance);
            case LuminanceEffect { Brightness: var brightness, Contrast: var contrast }:
                double factor = contrast >= 0 ? 1 / Math.Max(1 - (double)contrast, 0.001) : 1 + (double)contrast;
                return pixel => new EffectPixel(
                    ((pixel.R - 0.5) * factor) + 0.5 + brightness,
                    ((pixel.G - 0.5) * factor) + 0.5 + brightness,
                    ((pixel.B - 0.5) * factor) + 0.5 + brightness,
                    pixel.A);
            case TintEffect tint:
                double hue = (tint.Hue.Degrees / 360) + (tint.Amount < 0 ? 0.5 : 0);
                return pixel => HslMath.Tint(pixel, hue, Math.Abs((double)tint.Amount));
            default:
                return null;
        }
    }

    private static Func<EffectPixel, EffectPixel> Change(ColorChangeEffect change, int tolerance)
    {
        ColorF from = change.From;
        ColorF to = change.To;
        (byte r, byte g, byte b) = (ImageEffectKernels.ToByte(from.R), ImageEffectKernels.ToByte(from.G), ImageEffectKernels.ToByte(from.B));
        return pixel => Near(pixel.R, r, tolerance) && Near(pixel.G, g, tolerance) && Near(pixel.B, b, tolerance)
            ? new EffectPixel(to.R, to.G, to.B, change.UseAlpha ? to.A : pixel.A)
            : pixel;

        static bool Near(double channel, byte target, int tolerance)
        {
            return Math.Abs(ImageEffectKernels.ToByte(channel) - target) <= tolerance;
        }
    }
}
