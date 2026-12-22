// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster.Output.Encoding;

/// <summary>Writes JPEG files (SR-RAS-002, T25.07.03).</summary>
internal static class JpegOutput
{
    // From this quality on the colour is kept at full resolution, so that coloured text stays sharp.
    private const int FullChromaQuality = 90;

    /// <summary>Builds the options of the encoder.</summary>
    internal static JpegEncoderOptions CreateOptions(RasterOptions options, float dpi)
    {
        return new JpegEncoderOptions(
            options.JpegQuality,
            options.JpegQuality >= FullChromaQuality ? ChromaSubsampling.Yuv444 : ChromaSubsampling.Yuv420,
            Dpi: RasterEncoder.FileDpi(dpi));
    }

    /// <summary>Writes an image.</summary>
    internal static void Write(ConvertedPixels pixels, float dpi, RasterOptions options, Stream output)
    {
        pixels.Image.Encode(output, CreateOptions(options, dpi));
    }
}
