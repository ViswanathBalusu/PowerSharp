// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster.Output.Encoding;

/// <summary>Writes WebP files (FR-RAS-328, T25.22.01): without loss, unless a quality below 100 was asked for.</summary>
internal static class WebPOutput
{
    private const int LosslessQuality = 100;

    /// <summary>Builds the options of the encoder. The quality of JPEG has a default, so only a value that was set says that the picture may lose something.</summary>
    internal static WebPEncoderOptions CreateOptions(RasterOptions options)
    {
        return options.IsJpegQualitySet && options.JpegQuality < LosslessQuality
            ? new WebPEncoderOptions { Lossless = false, Quality = options.JpegQuality }
            : new WebPEncoderOptions();
    }

    /// <summary>Writes an image.</summary>
    internal static void Write(ConvertedPixels pixels, RasterOptions options, Stream output)
    {
        pixels.Image.Encode(output, CreateOptions(options));
    }
}
