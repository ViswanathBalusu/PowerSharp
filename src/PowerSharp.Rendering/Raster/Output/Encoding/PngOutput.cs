// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster.Output.Encoding;

/// <summary>Writes PNG files (SR-RAS-001, T25.07.03): the pixel format decides the colour type, and no time or text is written.</summary>
internal static class PngOutput
{
    /// <summary>Builds the options of the encoder.</summary>
    internal static PngEncoderOptions CreateOptions(RasterOptions options, RasterPixelFormat format, float dpi)
    {
        return new PngEncoderOptions(
            format switch
            {
                RasterPixelFormat.Rgba32 => PngColorMode.Rgba,
                RasterPixelFormat.Rgb24 => PngColorMode.Rgb,
                RasterPixelFormat.Gray8 => PngColorMode.Gray,
                _ => PngColorMode.Palette,
            },
            Level: options.PngCompression,
            Dpi: RasterEncoder.FileDpi(dpi));
    }

    /// <summary>Writes an image.</summary>
    internal static void Write(ConvertedPixels pixels, RasterPixelFormat format, float dpi, RasterOptions options, Stream output)
    {
        PngEncoderOptions encoder = CreateOptions(options, format, dpi);
        if (encoder.ColorMode != PngColorMode.Palette)
        {
            pixels.Image.Encode(output, encoder);
            return;
        }

        // The encoder builds palettes from colours. There are no more of them than palette entries, so it keeps every one.
        using RasterImage colours = PixelConverter.Convert(pixels.Image, PixelFormat.Rgba32, pixels.Palette.Span);
        colours.Encode(output, encoder);
    }
}
