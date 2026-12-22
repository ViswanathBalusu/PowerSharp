// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Processing.Quantization;

/// <summary>
/// Maps an image to a fixed palette by nearest RGB distance, ties to the lower index (spec 14 FR-IMG-591): the palette of the caller,
/// or the 216 web colours (the levels 0, 51, ..., 255 per channel, red slowest) followed by 40 grays of the levels
/// <c>round(i × 255 ÷ 41)</c>, i from 1 to 40.
/// </summary>
internal static class FixedPalette
{
    private const int WebColours = 216;
    private const int Grays = 40;

    /// <summary>Returns the default palette, four bytes per entry.</summary>
    /// <param name="transparent">Whether the last entry is (0, 0, 0, 0) in place of the lightest gray, for an image with transparent pixels.</param>
    internal static byte[] Default(bool transparent)
    {
        byte[] palette = new byte[(WebColours + Grays) * 4];
        for (int i = 0; i < WebColours; i++)
        {
            Set(palette, i, (byte)(i / 36 * 51), (byte)(i / 6 % 6 * 51), (byte)(i % 6 * 51), 255);
        }

        for (int i = 1; i <= Grays; i++)
        {
            byte gray = (byte)(((i * 255 * 2) + 41) / 82);
            Set(palette, WebColours + i - 1, gray, gray, gray, 255);
        }

        if (transparent)
        {
            Set(palette, WebColours + Grays - 1, 0, 0, 0, 0);
        }

        return palette;
    }

    /// <summary>Reduces an image to a fixed palette.</summary>
    /// <remarks>
    /// An image with transparent pixels needs an entry of alpha 0. The default palette gives its last entry to it; a palette of the
    /// caller without one gets it appended, and a full palette of 256 colours without one maps every pixel by colour alone.
    /// </remarks>
    internal static IndexedImage Quantize(
        RasterImage source,
        IReadOnlyList<Rgba32>? colours,
        byte? alphaThreshold,
        DitherKind dither,
        ResourceBudget? budget,
        CancellationToken cancellationToken)
    {
        byte[] row = ArrayPool<byte>.Shared.Rent(checked(source.Width * 4));
        try
        {
            bool transparent = HasTransparentPixel(source, row, alphaThreshold, cancellationToken);
            byte[] palette = colours is null ? Default(transparent) : FromColours(colours, transparent);
            bool ignoreAlpha = !HasTransparentEntry(palette);
            RasterImage indices = budget is null
                ? RasterImage.Create(source.Width, source.Height, PixelFormat.Indexed8)
                : RasterImage.Create(source.Width, source.Height, PixelFormat.Indexed8, budget);
            try
            {
                indices.SetDpi(source.DpiX, source.DpiY);
                new PaletteLookup(palette, alphaBreaksTies: false).Map(source, row, alphaThreshold, ignoreAlpha, dither, indices, cancellationToken);
                return new IndexedImage(indices, palette);
            }
            catch
            {
                indices.Dispose();
                throw;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
        }
    }

    private static byte[] FromColours(IReadOnlyList<Rgba32> colours, bool transparent)
    {
        byte[] palette = new byte[colours.Count * 4];
        for (int i = 0; i < colours.Count; i++)
        {
            Rgba32 colour = colours[i];
            Set(palette, i, colour.R, colour.G, colour.B, colour.A);
        }

        if (transparent && colours.Count < 256 && !HasTransparentEntry(palette))
        {
            Array.Resize(ref palette, palette.Length + 4);
        }

        return palette;
    }

    private static bool HasTransparentEntry(byte[] palette)
    {
        for (int i = 3; i < palette.Length; i += 4)
        {
            if (palette[i] == 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasTransparentPixel(RasterImage source, byte[] row, byte? alphaThreshold, CancellationToken cancellationToken)
    {
        for (int y = 0; y < source.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<byte> rgba = PixelRows.Load(source, y, row, alphaThreshold);
            for (int i = 3; i < rgba.Length; i += 4)
            {
                if (rgba[i] == 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void Set(byte[] palette, int index, byte r, byte g, byte b, byte a)
    {
        palette[index * 4] = r;
        palette[(index * 4) + 1] = g;
        palette[(index * 4) + 2] = b;
        palette[(index * 4) + 3] = a;
    }
}
