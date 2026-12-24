// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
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
    internal const int Scale = 240;

    // The hue that the conversion gives a gray.
    internal const int GrayHue = 160;

    /// <summary>
    /// Gets the colour that an effect reads: PowerPoint keeps the pixels premultiplied with 8 bits, so a translucent pixel loses precision and a
    /// transparent one loses its colour.
    /// </summary>
    internal static EffectBytes Premultiplied(EffectBytes pixel)
    {
        int alpha = pixel.A;
        return alpha switch
        {
            255 => pixel,
            0 => default,
            _ => new EffectBytes(Keep(pixel.R), Keep(pixel.G), Keep(pixel.B), pixel.A),
        };

        byte Keep(int channel)
        {
            int premultiplied = ((channel * alpha) + 127) / 255;
            return (byte)Math.Min(premultiplied * 255 / alpha, 255);
        }
    }

    /// <summary>Applies an effect that maps each pixel on its own; one that has no formula changes nothing.</summary>
    /// <param name="effect">The effect.</param>
    /// <param name="image">The image, which is changed.</param>
    /// <param name="tolerance">The tolerance of <c>clrChange</c> that the caller asks for, on top of that of PowerPoint.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    internal static void Apply(ImageEffect effect, RasterImage image, int tolerance, CancellationToken cancellationToken)
    {
        switch (effect)
        {
            case TintEffect tint:
                PixelMaps.Run(image, Tint(tint), cancellationToken);
                break;
            case HslEffect hsl:
                PixelMaps.Run(image, Hsl(hsl), cancellationToken);
                break;
            case ColorChangeEffect change:
                PixelMaps.Run(image, Change(change, tolerance), cancellationToken);
                break;
            case GrayscaleEffect or BiLevelEffect or DuotoneEffect:
                PixelMaps.Run(image, new GrayMap(Get(effect)!), cancellationToken);
                break;

            // The other formulas compute each channel from that channel only.
            default:
                if ((Get(effect) ?? AlphaKernels.Get(effect) ?? ColorKernels.Get(effect, tolerance)) is { } kernel)
                {
                    PixelMaps.Run(image, new ChannelMap(kernel), cancellationToken);
                }

                break;
        }
    }


    /// <summary>Gets the kernel of an effect that PowerPoint draws differently, or <see langword="null"/> for another effect.</summary>
    /// <param name="effect">The effect.</param>
    private static Func<EffectPixel, EffectPixel>? Get(ImageEffect effect)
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
    internal static int Gray(int red, int green, int blue)
    {
        return ((2125 * red) + (7154 * green) + (721 * blue)) / 10000;
    }

    private static int Gray(EffectPixel pixel)
    {
        return Gray(Byte(pixel.R), Byte(pixel.G), Byte(pixel.B));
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
    private static HlsMap Tint(TintEffect effect)
    {
        float target = (float)(effect.Hue.Degrees / 360);
        float amount = effect.Amount;
        return new HlsMap(
            hue =>
            {
                float start = hue / (float)Scale;
                float way = target - start;
                way = way > 0.5f ? way - 1 : way < -0.5f ? way + 1 : way;
                float turned = start + (way * amount);
                turned = turned > 1 ? turned - 1 : turned < 0 ? turned + 1 : turned;
                return (int)MathF.Floor(turned * Scale) % Scale;
            },
            static lightness => lightness,
            static saturation => saturation);
    }

    // What PowerPoint does with a:hsl: the hue turns, "sat" scales the lightness and "lum" scales the saturation; negative values give 0.
    private static HlsMap Hsl(HslEffect effect)
    {
        int turn = (int)Math.Floor((effect.Hue.Degrees * Scale / 360) + 1e-9);
        double lightnessFactor = Exact(effect.Saturation);
        double saturationFactor = Exact(effect.Luminance);
        return new HlsMap(hue => (hue + turn) % Scale, lightness => Times(lightness, lightnessFactor), saturation => Times(saturation, saturationFactor));

        static int Times(int value, double factor)
        {
            return (int)Math.Clamp(Math.Floor((value * factor) + 1e-9), 0, Scale);
        }
    }

    // With useA the colour and the alpha match within one level and take those of the new colour; without it only the exact colour matches
    // and the alpha stays.
    private static ColorChangeMap Change(ColorChangeEffect change, int tolerance)
    {
        bool useAlpha = change.UseAlpha;
        return new ColorChangeMap(Bytes(change.From), Bytes(change.To), Math.Max(tolerance, useAlpha ? 1 : 0), useAlpha);

        static EffectBytes Bytes(ColorF color)
        {
            return PixelMaps.ToBytes(new EffectPixel(color.R, color.G, color.B, color.A));
        }
    }
}
