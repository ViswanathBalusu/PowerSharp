// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster.Output.Encoding;

/// <summary>Writes BMP files (SR-RAS-003, T25.07.04): the pixel format decides the bits per pixel, and only 32 bits have alpha.</summary>
internal static class BmpOutput
{
    /// <summary>Builds the options of the encoder.</summary>
    internal static BmpEncoderOptions CreateOptions(RasterPixelFormat format, float dpi)
    {
        return new BmpEncoderOptions(
            format switch
            {
                RasterPixelFormat.Rgba32 => BmpBitsPerPixel.Bpp32,
                RasterPixelFormat.Rgb24 => BmpBitsPerPixel.Bpp24,
                RasterPixelFormat.Indexed4 => BmpBitsPerPixel.Bpp4,
                RasterPixelFormat.Indexed1 => BmpBitsPerPixel.Bpp1,
                _ => BmpBitsPerPixel.Bpp8,
            },
            RasterEncoder.FileDpi(dpi));
    }

    /// <summary>Writes an image.</summary>
    internal static void Write(ConvertedPixels pixels, RasterPixelFormat format, float dpi, RasterOptions options, Stream output)
    {
        BmpEncoderOptions encoder = CreateOptions(format, dpi);
        if (pixels.Palette.IsEmpty)
        {
            pixels.Image.Encode(output, encoder);
            return;
        }

        // The encoder builds the palette from the colours, which fit it. A BMP palette has no alpha, so the transparent entry becomes the background.
        Rgba32 onto = BackgroundPolicy.FlatteningColor(options);
        using RasterImage colours = AlphaFlatten.Flatten(pixels.Image, PixelFormat.Rgb24, onto, pixels.Palette.Span);
        colours.Encode(output, encoder);
    }
}
