// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering;

/// <summary>Pictures of the tiles of preset patterns, for example for a pattern picker (FR-FMT-043).</summary>
public static class PatternTiles
{
    /// <summary>The largest size of a cell in pixels.</summary>
    public const int MaxPixelsPerCell = 512;

    /// <summary>Draws one tile of 8 × 8 cells; tiles side by side show the pattern as a slide does.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="foreground">The foreground color.</param>
    /// <param name="background">The background color.</param>
    /// <param name="pixelsPerCell">The width and height of a cell in pixels; at 1 the tile has the size of the pattern at 96 DPI.</param>
    /// <returns>The picture, with straight alpha. The caller disposes it.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="preset"/> is <see cref="PresetPattern.Unknown"/> or no member of the enumeration, or <paramref name="pixelsPerCell"/> is not between 1
    /// and <see cref="MaxPixelsPerCell"/>.
    /// </exception>
    public static RasterImage Render(PresetPattern preset, ColorF foreground, ColorF background, int pixelsPerCell = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelsPerCell, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixelsPerCell, MaxPixelsPerCell);
        PatternMask mask = PatternMasks.Get(preset);
        int size = PatternMask.Size * pixelsPerCell;
        double dpi = 96.0 * pixelsPerCell;
        var image = RasterImage.Create(size, size, PixelFormat.Rgba32, dpi, dpi, budget: null);
        for (int y = 0; y < size; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < size; x++)
            {
                ColorF color = Mix(foreground, background, mask.GetCoverage(x / pixelsPerCell, y / pixelsPerCell));
                row[4 * x] = ToByte(color.R);
                row[(4 * x) + 1] = ToByte(color.G);
                row[(4 * x) + 2] = ToByte(color.B);
                row[(4 * x) + 3] = ToByte(color.A);
            }
        }

        return image;
    }

    /// <summary>Mixes the colors as they are seen: a transparent one counts less.</summary>
    internal static ColorF Mix(ColorF front, ColorF back, float share)
    {
        if (share is 0 or 1)
        {
            return share == 0 ? back : front;
        }

        float alpha = (front.A * share) + (back.A * (1 - share));
        return alpha <= 0
            ? default
            : new ColorF(Channel(front.R, back.R), Channel(front.G, back.G), Channel(front.B, back.B), alpha);

        float Channel(float a, float b)
        {
            return ((a * front.A * share) + (b * back.A * (1 - share))) / alpha;
        }
    }

    private static byte ToByte(float value)
    {
        return (byte)MathF.Round(Math.Clamp(value, 0, 1) * 255, MidpointRounding.AwayFromZero);
    }
}
