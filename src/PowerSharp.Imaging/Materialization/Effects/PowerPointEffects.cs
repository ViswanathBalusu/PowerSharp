// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging;

/// <summary>
/// The colour effects as PowerPoint draws them, where that differs from the plain formulas (spec 14 section 6.13.3). Every formula was derived
/// from colour swatches that PowerPoint 16.0 build 20625 exported and checked on swatches and parameters that did not take part in the derivation;
/// the tests keep a sample of them. <see cref="EffectContext.FollowPowerPoint"/> switches all of them off.
/// </summary>
internal static class PowerPointEffects
{
    // PowerPoint converts to hue, lightness and saturation on the integer scale of Windows, where each runs from 0 to 240.
    private const int Scale = 240;

    // The hue that the conversion gives a gray.
    private const int GrayHue = 160;

    /// <summary>
    /// Gets the colour that an effect reads: PowerPoint keeps the pixels premultiplied with 8 bits, so a translucent pixel loses precision and a
    /// transparent one loses its colour.
    /// </summary>
    internal static EffectPixel Premultiplied(EffectPixel pixel)
    {
        int alpha = Byte(pixel.A);
        if (alpha == 255)
        {
            return pixel;
        }

        if (alpha == 0)
        {
            return new EffectPixel(0, 0, 0, 0);
        }

        return new EffectPixel(Keep(pixel.R), Keep(pixel.G), Keep(pixel.B), pixel.A);

        double Keep(double channel)
        {
            int premultiplied = ((Byte(channel) * alpha) + 127) / 255;
            return Math.Min(premultiplied * 255 / alpha, 255) / 255.0;
        }
    }

    /// <summary>Gets the kernel of an effect that PowerPoint draws differently, or <see langword="null"/> for another effect.</summary>
    /// <param name="effect">The effect.</param>
    /// <param name="tolerance">The tolerance of <c>clrChange</c> that the caller asks for, on top of that of PowerPoint.</param>
    internal static Func<EffectPixel, EffectPixel>? Get(ImageEffect effect, int tolerance)
    {
        switch (effect)
        {
            case GrayscaleEffect:
                return static pixel => EffectPixel.Gray(Gray(pixel) / 255.0, pixel.A);
            case BiLevelEffect level:
                double threshold = (Exact(level.Threshold) * 255) - 1e-9;
                return pixel => EffectPixel.Gray(Gray(pixel) >= threshold ? 1 : 0, pixel.A);
            case DuotoneEffect duotone:
                return Duotone(duotone);
            case LuminanceEffect luminance:
                return Luminance(luminance);
            case TintEffect tint:
                return Tint(tint);
            case HslEffect hsl:
                return Hsl(hsl);
            case ColorChangeEffect change:
                return Change(change, tolerance);
            case ColorReplaceEffect { Color: var color }:
                // The alpha of the new colour does not count.
                return pixel => new EffectPixel(color.R, color.G, color.B, pixel.A);
            case AlphaInverseEffect { Color: null }:
                // Without a colour the pixel turns black.
                return static pixel => new EffectPixel(0, 0, 0, 1 - pixel.A);
            case AlphaModulateFixedEffect { Amount: > 1 }:
                // An amount above 100 percent changes nothing.
                return static pixel => pixel;
            default:
                return null;
        }
    }

    // The luma of the gray and bi-level effects and of duotone, truncated to a byte.
    private static int Gray(EffectPixel pixel)
    {
        return ((2125 * Byte(pixel.R)) + (7154 * Byte(pixel.G)) + (721 * Byte(pixel.B))) / 10000;
    }

    private static int Byte(double value)
    {
        return ImageEffectKernels.ToByte(value);
    }

    // A percentage of the file has five decimals; the single precision that carries it must not move an exact value.
    private static double Exact(float value)
    {
        return Math.Round((double)value, 5);
    }

    private static Func<EffectPixel, EffectPixel> Duotone(DuotoneEffect effect)
    {
        (int r1, int g1, int b1) = (Byte(effect.Color1.R), Byte(effect.Color1.G), Byte(effect.Color1.B));
        (int r2, int g2, int b2) = (Byte(effect.Color2.R), Byte(effect.Color2.G), Byte(effect.Color2.B));
        return pixel =>
        {
            int gray = Gray(pixel);
            return new EffectPixel(Mix(r1, r2), Mix(g1, g2), Mix(b1, b2), pixel.A);

            double Mix(int dark, int light)
            {
                return ((dark * (255 - gray)) + (light * gray) + 127) / 255 / 255.0;
            }
        };
    }

    // Half of the brightness is added before the contrast and half after it, and the result is truncated.
    private static Func<EffectPixel, EffectPixel> Luminance(LuminanceEffect effect)
    {
        double half = Exact(effect.Brightness) * 127.5;
        double contrast = Exact(effect.Contrast);
        double factor = (float)(contrast >= 0 ? 1 / Math.Max(1 - contrast, 0.001) : 1 + contrast);
        return pixel => new EffectPixel(Channel(pixel.R), Channel(pixel.G), Channel(pixel.B), pixel.A);

        double Channel(double value)
        {
            double result = ((Byte(value) + half - 127.5) * factor) + 127.5 + half;
            return Math.Clamp(Math.Floor(result + 1e-6), 0, 255) / 255;
        }
    }

    // The hue moves the given share of the shorter way to the hue of the effect (away from it for a negative amount); saturation and
    // lightness stay. The sum is made in single precision on the scale of one turn, as the measured truncation asks for.
    private static Func<EffectPixel, EffectPixel> Tint(TintEffect effect)
    {
        float target = (float)(effect.Hue.Degrees / 360);
        float amount = effect.Amount;
        return pixel =>
        {
            (int hue, int lightness, int saturation) = ToHls(pixel);
            if (saturation == 0)
            {
                return FromHls(0, lightness, 0, pixel.A);
            }

            float start = hue / (float)Scale;
            float way = target - start;
            way = way > 0.5f ? way - 1 : way < -0.5f ? way + 1 : way;
            float turned = start + (way * amount);
            turned = turned > 1 ? turned - 1 : turned < 0 ? turned + 1 : turned;
            return FromHls((int)MathF.Floor(turned * Scale) % Scale, lightness, saturation, pixel.A);
        };
    }

    // What PowerPoint does with a:hsl: the hue turns, "sat" scales the lightness and "lum" scales the saturation; negative values give 0.
    private static Func<EffectPixel, EffectPixel> Hsl(HslEffect effect)
    {
        int turn = (int)Math.Floor((effect.Hue.Degrees * Scale / 360) + 1e-9);
        double lightnessFactor = Exact(effect.Saturation);
        double saturationFactor = Exact(effect.Luminance);
        return pixel =>
        {
            (int hue, int lightness, int saturation) = ToHls(pixel);
            return FromHls((hue + turn) % Scale, Times(lightness, lightnessFactor), Times(saturation, saturationFactor), pixel.A);
        };

        static int Times(int value, double factor)
        {
            return (int)Math.Clamp(Math.Floor((value * factor) + 1e-9), 0, Scale);
        }
    }

    // With useA the colour and the alpha match within one level and take those of the new colour; without it only the exact colour matches
    // and the alpha stays.
    private static Func<EffectPixel, EffectPixel> Change(ColorChangeEffect change, int tolerance)
    {
        ColorF to = change.To;
        (int r, int g, int b, int a) = (Byte(change.From.R), Byte(change.From.G), Byte(change.From.B), Byte(change.From.A));
        bool useAlpha = change.UseAlpha;
        int near = Math.Max(tolerance, useAlpha ? 1 : 0);
        return pixel => Math.Abs(Byte(pixel.R) - r) <= near
            && Math.Abs(Byte(pixel.G) - g) <= near
            && Math.Abs(Byte(pixel.B) - b) <= near
            && (!useAlpha || Math.Abs(Byte(pixel.A) - a) <= near)
                ? new EffectPixel(to.R, to.G, to.B, useAlpha ? to.A : pixel.A)
                : pixel;
    }

    // The integer conversion of Windows colours (RGB 0 to 255, hue, lightness and saturation 0 to 240).
    private static (int Hue, int Lightness, int Saturation) ToHls(EffectPixel pixel)
    {
        (int r, int g, int b) = (Byte(pixel.R), Byte(pixel.G), Byte(pixel.B));
        int max = Math.Max(r, Math.Max(g, b));
        int min = Math.Min(r, Math.Min(g, b));
        int lightness = (((max + min) * Scale) + 255) / 510;
        if (max == min)
        {
            return (GrayHue, lightness, 0);
        }

        int range = max - min;
        int saturation = lightness <= Scale / 2
            ? ((range * Scale) + ((max + min) / 2)) / (max + min)
            : ((range * Scale) + ((510 - max - min) / 2)) / (510 - max - min);
        int red = (((max - r) * (Scale / 6)) + (range / 2)) / range;
        int green = (((max - g) * (Scale / 6)) + (range / 2)) / range;
        int blue = (((max - b) * (Scale / 6)) + (range / 2)) / range;
        int hue = r == max ? blue - green : g == max ? (Scale / 3) + red - blue : (2 * Scale / 3) + green - red;
        return (((hue % Scale) + Scale) % Scale, lightness, saturation);
    }

    private static EffectPixel FromHls(int hue, int lightness, int saturation, double alpha)
    {
        if (saturation == 0)
        {
            double gray = lightness * 255 / Scale / 255.0;
            return new EffectPixel(gray, gray, gray, alpha);
        }

        int upper = lightness <= Scale / 2
            ? ((lightness * (Scale + saturation)) + (Scale / 2)) / Scale
            : lightness + saturation - (((lightness * saturation) + (Scale / 2)) / Scale);
        int lower = (2 * lightness) - upper;
        return new EffectPixel(Channel(hue + (Scale / 3)), Channel(hue), Channel(hue - (Scale / 3)), alpha);

        double Channel(int at)
        {
            at = ((at % Scale) + Scale) % Scale;
            int value = at < Scale / 6 ? lower + ((((upper - lower) * at) + (Scale / 12)) / (Scale / 6))
                : at < Scale / 2 ? upper
                : at < 2 * Scale / 3 ? lower + ((((upper - lower) * ((2 * Scale / 3) - at)) + (Scale / 12)) / (Scale / 6))
                : lower;
            return ((value * 255) + (Scale / 2)) / Scale / 255.0;
        }
    }
}
