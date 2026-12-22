// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster.Output.Encoding;

/// <summary>Writes GIF files of one picture (SR-RAS-004, T25.07.04): one global palette, and no loop, comment or application extension.</summary>
internal static class GifOutput
{
    /// <summary>Builds the options of the encoder.</summary>
    internal static GifEncoderOptions CreateOptions(RasterPixelFormat format)
    {
        return new GifEncoderOptions(
            MaxColors: format switch
            {
                RasterPixelFormat.Indexed1 => 2,
                RasterPixelFormat.Indexed4 => 16,
                _ => 256,
            },
            Dither: DitherKind.None,
            LoopCount: 1);
    }

    /// <summary>Writes an indexed image. The colours were reduced before, so the encoder keeps every one of them.</summary>
    internal static void Write(ConvertedPixels pixels, RasterPixelFormat format, Stream output)
    {
        using RasterImage colours = PixelConverter.Convert(pixels.Image, PixelFormat.Rgba32, pixels.Palette.Span);
        colours.Encode(output, CreateOptions(format));
    }
}
