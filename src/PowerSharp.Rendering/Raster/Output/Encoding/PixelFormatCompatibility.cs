// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster.Output.Encoding;

/// <summary>Which pixel formats each file format holds, and what replaces the others (FR-RAS-320, FR-RAS-321, T25.07.02).</summary>
internal static class PixelFormatCompatibility
{
    /// <summary>Finds the pixel format to write.</summary>
    /// <param name="format">The file format.</param>
    /// <param name="requested">The pixel format that was asked for.</param>
    /// <param name="transparency">Whether transparency has to be kept; only WebP depends on it.</param>
    /// <returns><paramref name="requested"/> when the file format holds it, otherwise the nearest one that it holds.</returns>
    internal static RasterPixelFormat Resolve(RasterFormat format, RasterPixelFormat requested, bool transparency)
    {
        return (format, requested) switch
        {
            (RasterFormat.Jpeg, RasterPixelFormat.Indexed1) => RasterPixelFormat.Gray8,
            (RasterFormat.Jpeg, not (RasterPixelFormat.Gray8 or RasterPixelFormat.Rgb24)) => RasterPixelFormat.Rgb24,
            (RasterFormat.Bmp, RasterPixelFormat.Gray8) => RasterPixelFormat.Indexed8,
            (RasterFormat.Gif, RasterPixelFormat.Gray8 or RasterPixelFormat.Rgb24 or RasterPixelFormat.Rgba32) => RasterPixelFormat.Indexed8,
            (RasterFormat.WebP, not (RasterPixelFormat.Rgb24 or RasterPixelFormat.Rgba32)) => transparency ? RasterPixelFormat.Rgba32 : RasterPixelFormat.Rgb24,
            _ => requested,
        };
    }

    /// <summary>Reports <c>PS2508</c> when another pixel format than the requested one is used.</summary>
    internal static void Report(DiagnosticsReporter diagnostics, RasterFormat format, RasterPixelFormat requested, RasterPixelFormat used, DiagnosticLocation? location)
    {
        if (requested != used)
        {
            diagnostics.Report(
                DiagnosticDescriptors.OutputPixelFormatAdjusted,
                location,
                [
                    new KeyValuePair<string, string>("format", format.ToString()),
                    new KeyValuePair<string, string>("requested", requested.ToString()),
                    new KeyValuePair<string, string>("used", used.ToString()),
                ]);
        }
    }

    /// <summary>Converts the pixels of a finished image for another file format than the one it was rendered for.</summary>
    /// <param name="source">The pixels of the image, which are not changed.</param>
    /// <param name="stored">The pixel format of the image.</param>
    /// <param name="used">The pixel format to produce, from <see cref="Resolve"/>.</param>
    /// <param name="format">The file format.</param>
    /// <param name="options">The options that the image was rendered with: the dithering and the background colour.</param>
    /// <param name="diagnostics">The reporter.</param>
    /// <returns>New pixels; the caller disposes the image.</returns>
    internal static ConvertedPixels Convert(ConvertedPixels source, RasterPixelFormat stored, RasterPixelFormat used, RasterFormat format, RasterOptions options, DiagnosticsReporter diagnostics)
    {
        switch (used)
        {
            case RasterPixelFormat.Rgba32:
                return new ConvertedPixels(PixelConverter.Convert(source.Image, PixelFormat.Rgba32, source.Palette.Span));
            case RasterPixelFormat.Indexed8 when stored == RasterPixelFormat.Gray8:
                return IndexedConverter.FromGray(source.Image);
            case RasterPixelFormat.Indexed8:
                using (RasterImage straight = PixelConverter.Convert(source.Image, PixelFormat.Rgba32, source.Palette.Span))
                {
                    return IndexedConverter.Quantize(straight, PixelFormat.Indexed8, options.IndexedDither, transparency: format == RasterFormat.Gif, CancellationToken.None);
                }

            default:
                if (stored == RasterPixelFormat.Rgba32 ? HasTransparency(source.Image) : HasTransparentEntry(source.Palette.Span))
                {
                    diagnostics.Report(DiagnosticDescriptors.OutputAlphaFlattened);
                }

                Rgba32 onto = BackgroundPolicy.FlatteningColor(options);
                PixelFormat pixels = used == RasterPixelFormat.Gray8 ? PixelFormat.Gray8 : PixelFormat.Rgb24;
                return new ConvertedPixels(AlphaFlatten.Flatten(source.Image, pixels, onto, source.Palette.Span));
        }
    }

    /// <summary>Tells whether a palette has an entry that is not opaque.</summary>
    internal static bool HasTransparentEntry(ReadOnlySpan<byte> palette)
    {
        for (int i = 3; i < palette.Length; i += 4)
        {
            if (palette[i] != 255)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasTransparency(RasterImage rgba)
    {
        for (int y = 0; y < rgba.Height; y++)
        {
            if (HasTransparentEntry(rgba.GetRowSpan(y)))
            {
                return true;
            }
        }

        return false;
    }
}
