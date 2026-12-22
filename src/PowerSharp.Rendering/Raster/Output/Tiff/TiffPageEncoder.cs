// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster.Output.Tiff;

/// <summary>Prepares pages for the TIFF encoder (FR-RAS-323, FR-RAS-324, SR-RAS-005, SR-RAS-006, T25.07.05).</summary>
internal static class TiffPageEncoder
{
    /// <summary>The most bytes of a page name.</summary>
    internal const int MaxPageNameBytes = 255;

    /// <summary>Tells whether a compression holds 1-bit images only.</summary>
    internal static bool IsCcitt(TiffOutputCompression compression)
    {
        return compression is TiffOutputCompression.CcittRle or TiffOutputCompression.CcittGroup3 or TiffOutputCompression.CcittGroup4;
    }

    /// <summary>Tells whether the compression of the options turns pages of a pixel format into 1-bit pages.</summary>
    internal static bool NeedsBilevel(RasterFormat format, RasterPixelFormat pixels, TiffOutputCompression compression)
    {
        return format == RasterFormat.Tiff && pixels != RasterPixelFormat.Indexed1 && IsCcitt(compression);
    }

    /// <summary>Builds the options of the encoder. A TIFF palette has no alpha, so its transparent colours are laid over the background.</summary>
    internal static TiffEncoderOptions CreateOptions(ConvertedPixels pixels, RasterPixelFormat format, float dpi, RasterOptions options)
    {
        byte[] palette = pixels.Palette.ToArray();
        AlphaFlatten.FlattenRow(palette, PixelFormat.Rgba32, palette, PixelFormat.Rgba32, palette.Length / 4, BackgroundPolicy.FlatteningColor(options));
        return new TiffEncoderOptions(
            options.TiffCompression switch
            {
                TiffOutputCompression.None => TiffCompression.None,
                TiffOutputCompression.PackBits => TiffCompression.PackBits,
                TiffOutputCompression.Lzw => TiffCompression.Lzw,
                TiffOutputCompression.Deflate => TiffCompression.Deflate,
                TiffOutputCompression.CcittRle => TiffCompression.CcittRle,
                TiffOutputCompression.CcittGroup3 => TiffCompression.CcittGroup3,
                TiffOutputCompression.CcittGroup4 => TiffCompression.CcittGroup4,
                _ => format == RasterPixelFormat.Indexed1 ? TiffCompression.CcittGroup4 : TiffCompression.Lzw,
            },
            Dpi: RasterEncoder.FileDpi(dpi))
        {
            Palette = palette,
        };
    }

    /// <summary>Writes a file with one image.</summary>
    internal static void Write(ConvertedPixels pixels, RasterPixelFormat format, float dpi, RasterOptions options, Stream output)
    {
        pixels.Image.Encode(output, CreateOptions(pixels, format, dpi, options));
    }
    /// <summary>Makes a page name of a title: without control characters, and cut before the character that would pass 255 bytes of UTF-8.</summary>
    /// <returns>The name, or <see langword="null"/> when nothing is left.</returns>
    internal static string? PageName(string? title)
    {
        if (string.IsNullOrEmpty(title))
        {
            return null;
        }

        var name = new StringBuilder(title.Length);
        int bytes = 0;
        foreach (Rune rune in title.EnumerateRunes())
        {
            // A line break separates words, so it becomes a space.
            Rune kept = rune.Value is '\n' or '\r' or '\v' or '\t' ? new Rune(' ') : rune;
            if (Rune.IsControl(kept))
            {
                continue;
            }

            bytes += kept.Utf8SequenceLength;
            if (bytes > MaxPageNameBytes)
            {
                break;
            }

            _ = name.Append(kept.ToString());
        }

        return name.Length == 0 ? null : name.ToString();
    }
}
