// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging;

/// <summary>Applies image effects to straight RGBA pixels, with the formulas of spec 10 section 6.14 (FR-IMG-633, FR-IMG-634).</summary>
/// <remarks>Every effect is computed in double precision from the bytes that the one before it left, and rounded half to even.</remarks>
internal static class ImageEffectKernels
{
    /// <summary>Applies the effects in their order. <see cref="BlurImageEffect"/> and <see cref="FillOverlayImageEffect"/> are skipped.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="image">The image, in <see cref="PixelFormat.Rgba32"/>; it is changed.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    internal static void Apply(IReadOnlyList<ImageEffect> effects, RasterImage image, CancellationToken cancellationToken)
    {
        foreach (ImageEffect effect in effects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (effect is AlphaModulateEffect modulate)
            {
                ApplyModulate(modulate, image, cancellationToken);
            }
            else if (Get(effect) is { } kernel)
            {
                for (int y = 0; y < image.Height; y++)
                {
                    Span<byte> row = image.GetRowSpan(y);
                    for (int i = 0; i < row.Length; i += 4)
                    {
                        Pixel pixel = kernel(new Pixel(row[i] / 255.0, row[i + 1] / 255.0, row[i + 2] / 255.0, row[i + 3] / 255.0));
                        row[i] = ToByte(pixel.R);
                        row[i + 1] = ToByte(pixel.G);
                        row[i + 2] = ToByte(pixel.B);
                        row[i + 3] = ToByte(pixel.A);
                    }
                }
            }
        }
    }

    private static void ApplyModulate(AlphaModulateEffect effect, RasterImage image, CancellationToken cancellationToken)
    {
        using var content = RasterImage.Create(image.Width, image.Height, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y).CopyTo(content.GetRowSpan(y));
        }

        Apply(effect.Content, content, cancellationToken);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            ReadOnlySpan<byte> other = content.GetRowSpan(y);
            for (int i = 3; i < row.Length; i += 4)
            {
                row[i] = ToByte(row[i] * other[i] / (255.0 * 255.0));
            }
        }
    }

    private static Func<Pixel, Pixel>? Get(ImageEffect effect)
    {
        switch (effect)
        {
            case AlphaBiLevelEffect level:
                return pixel => pixel with { A = pixel.A >= level.Threshold ? 1 : 0 };
            case AlphaCeilingEffect:
                return static pixel => pixel with { A = pixel.A > 0 ? 1 : 0 };
            case AlphaFloorEffect:
                return static pixel => pixel with { A = pixel.A < 1 ? 0 : 1 };
            case AlphaInverseEffect { Color: { } color }:
                return pixel => new Pixel(color.R, color.G, color.B, 1 - pixel.A);
            case AlphaInverseEffect:
                return static pixel => pixel with { A = 1 - pixel.A };
            case AlphaModulateFixedEffect modulate:
                return pixel => pixel with { A = pixel.A * modulate.Amount };
            case AlphaReplaceEffect replace:
                return pixel => pixel with { A = replace.Alpha };
            case BiLevelEffect level:
                return pixel => Gray(pixel.Luma >= level.Threshold ? 1 : 0, pixel.A);
            case GrayscaleEffect:
                return static pixel => Gray(pixel.Luma, pixel.A);
            case ColorChangeEffect change:
                return Change(change);
            case ColorReplaceEffect { Color: var color }:
                return pixel => new Pixel(color.R, color.G, color.B, pixel.A * color.A);
            case DuotoneEffect { Color1: var dark, Color2: var light }:
                return pixel => new Pixel(
                    dark.R + ((light.R - dark.R) * pixel.Luma),
                    dark.G + ((light.G - dark.G) * pixel.Luma),
                    dark.B + ((light.B - dark.B) * pixel.Luma),
                    pixel.A);
            case HslEffect hsl:
                return pixel => ChangeHsl(pixel, hsl.Hue.Degrees / 360, hsl.Saturation, hsl.Luminance);
            case LuminanceEffect { Brightness: var brightness, Contrast: var contrast }:
                double factor = contrast >= 0 ? 1 / Math.Max(1 - (double)contrast, 0.001) : 1 + (double)contrast;
                return pixel => new Pixel(
                    ((pixel.R - 0.5) * factor) + 0.5 + brightness,
                    ((pixel.G - 0.5) * factor) + 0.5 + brightness,
                    ((pixel.B - 0.5) * factor) + 0.5 + brightness,
                    pixel.A);
            case TintEffect tint:
                double hue = (tint.Hue.Degrees / 360) + (tint.Amount < 0 ? 0.5 : 0);
                return pixel => Tint(pixel, hue, Math.Abs((double)tint.Amount));
            default:
                return null;
        }
    }

    private static Func<Pixel, Pixel> Change(ColorChangeEffect change)
    {
        ColorF from = change.From;
        ColorF to = change.To;
        (byte r, byte g, byte b) = (ToByte(from.R), ToByte(from.G), ToByte(from.B));
        return pixel => ToByte(pixel.R) == r && ToByte(pixel.G) == g && ToByte(pixel.B) == b
            ? new Pixel(to.R, to.G, to.B, change.UseAlpha ? to.A : pixel.A)
            : pixel;
    }

    private static Pixel ChangeHsl(Pixel pixel, double hue, double saturation, double luminance)
    {
        (double h, double s, double l) = ToHsl(pixel);
        s += saturation * (saturation >= 0 ? 1 - s : s);
        l += luminance * (luminance >= 0 ? 1 - l : l);
        return FromHsl(h + hue, s, l, pixel.A);
    }

    private static Pixel Tint(Pixel pixel, double hue, double amount)
    {
        Pixel target = FromHsl(hue, 1, ToHsl(pixel).L, pixel.A);
        return new Pixel(
            pixel.R + ((target.R - pixel.R) * amount),
            pixel.G + ((target.G - pixel.G) * amount),
            pixel.B + ((target.B - pixel.B) * amount),
            pixel.A);
    }

    /// <summary>Gets hue, saturation and lightness, each from 0 to 1.</summary>
    private static (double H, double S, double L) ToHsl(Pixel pixel)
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
    private static Pixel FromHsl(double hue, double saturation, double lightness, double alpha)
    {
        double chroma = (1 - Math.Abs((2 * lightness) - 1)) * saturation;
        double low = lightness - (chroma / 2);
        return new Pixel(Channel(0), Channel(4), Channel(2), alpha);

        double Channel(int offset)
        {
            double sector = (hue * 6) + offset;
            sector -= 6 * Math.Floor(sector / 6);
            return low + (chroma * Math.Clamp(Math.Abs(sector - 3) - 1, 0, 1));
        }
    }

    private static Pixel Gray(double value, double alpha)
    {
        return new Pixel(value, value, value, alpha);
    }

    private static byte ToByte(double value)
    {
        return (byte)Math.Round(Math.Clamp(value, 0, 1) * 255, MidpointRounding.ToEven);
    }

    /// <summary>A pixel with straight alpha, each part from 0 to 1.</summary>
    private readonly record struct Pixel(double R, double G, double B, double A)
    {
        internal double Luma => (0.299 * R) + (0.587 * G) + (0.114 * B);
    }
}