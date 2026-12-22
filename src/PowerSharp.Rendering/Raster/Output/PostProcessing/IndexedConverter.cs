// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;

namespace PowerSharp.Rendering.Raster.Output.PostProcessing;

/// <summary>Reduces images to a palette (FR-RAS-302, T25.09.05).</summary>
internal static class IndexedConverter
{
    // A pixel with less alpha than this is transparent in an output whose palette has one transparent entry.
    private const byte AlphaThreshold = 128;

    /// <summary>Quantizes an image with Wu's method and dithers it.</summary>
    /// <param name="source">The image in straight alpha, opaque unless <paramref name="transparency"/> is set.</param>
    /// <param name="format"><see cref="PixelFormat.Indexed8"/> for 256 colours or <see cref="PixelFormat.Indexed4"/> for 16.</param>
    /// <param name="dither">The dithering.</param>
    /// <param name="transparency">Whether pixels with alpha below 128 get a transparent entry, which is the last of the palette.</param>
    /// <param name="ct">The token that stops the work.</param>
    /// <returns>The indices, with the resolution of the source, and the palette; the caller disposes the image.</returns>
    internal static ConvertedPixels Quantize(RasterImage source, PixelFormat format, DitherKind dither, bool transparency, CancellationToken ct)
    {
        var options = new QuantizeOptions
        {
            MaxColors = format == PixelFormat.Indexed4 ? 16 : 256,
            Dither = dither,
            AlphaThreshold = transparency ? AlphaThreshold : null,
        };
        IndexedImage indexed = ImageProcessor.Quantize(source, options, ct);
        if (format == PixelFormat.Indexed8)
        {
            // The indexed image is a wrapper: its indices are the only thing it owns.
            return new ConvertedPixels(indexed.Indices, indexed.Palette);
        }

        using (indexed)
        {
            return new ConvertedPixels(PackNibbles(indexed.Indices), indexed.Palette);
        }
    }

    /// <summary>Gives the pixels of a grey image a palette of 256 greys.</summary>
    /// <param name="gray">An image of <see cref="PixelFormat.Gray8"/>.</param>
    /// <returns>The indices, which are the grey values, and the palette; the caller disposes the image.</returns>
    internal static ConvertedPixels FromGray(RasterImage gray)
    {
        var indices = RasterImage.Create(gray.Width, gray.Height, PixelFormat.Indexed8, gray.DpiX, gray.DpiY, budget: null);
        for (int y = 0; y < gray.Height; y++)
        {
            gray.GetRowSpan(y).CopyTo(indices.GetRowSpan(y));
        }

        byte[] palette = new byte[256 * 4];
        for (int i = 0; i < 256; i++)
        {
            palette.AsSpan(i * 4, 3).Fill((byte)i);
            palette[(i * 4) + 3] = 255;
        }

        return new ConvertedPixels(indices, palette);
    }

    // The first pixel of a byte is in its high half.
    private static RasterImage PackNibbles(RasterImage indices)
    {
        var packed = RasterImage.Create(indices.Width, indices.Height, PixelFormat.Indexed4, indices.DpiX, indices.DpiY, budget: null);
        for (int y = 0; y < indices.Height; y++)
        {
            ReadOnlySpan<byte> from = indices.GetRowSpan(y);
            Span<byte> to = packed.GetRowSpan(y);
            for (int x = 0; x < from.Length; x++)
            {
                to[x >> 1] |= (byte)((x & 1) == 0 ? from[x] << 4 : from[x]);
            }
        }

        return packed;
    }
}

/// <summary>The pixels of an output image.</summary>
/// <param name="Image">The pixels in straight alpha, or the palette indices.</param>
/// <param name="Palette">The colours of the indices, four bytes per entry (<c>R, G, B, A</c>, straight alpha); empty for the other formats.</param>
/// <param name="BlackWhite">The conversion that made a 1-bit image, never <see cref="BlackWhiteConversion.Auto"/>; otherwise <see langword="null"/>.</param>
internal readonly record struct ConvertedPixels(RasterImage Image, ReadOnlyMemory<byte> Palette = default, BlackWhiteConversion? BlackWhite = null);
