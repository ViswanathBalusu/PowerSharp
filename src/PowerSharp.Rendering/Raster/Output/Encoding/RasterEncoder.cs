// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Rendering.Raster.Output.Tiff;

namespace PowerSharp.Rendering.Raster.Output.Encoding;

/// <summary>Writes rendered images with the encoder of a file format (FR-RAS-320..322, T25.07.01). Nothing of the environment gets into a file (SR-RAS-007).</summary>
internal static class RasterEncoder
{
    private const string Extensions = ".png, .jpg, .jpeg, .bmp, .gif, .tif, .tiff and .webp";

    /// <summary>Finds the file format of a path by its extension.</summary>
    /// <exception cref="ArgumentException">The extension is unknown.</exception>
    internal static RasterFormat FormatOf(string path)
    {
        string extension = Path.GetExtension(path);
        return extension.ToUpperInvariant() switch
        {
            ".PNG" => RasterFormat.Png,
            ".JPG" or ".JPEG" => RasterFormat.Jpeg,
            ".BMP" => RasterFormat.Bmp,
            ".GIF" => RasterFormat.Gif,
            ".TIF" or ".TIFF" => RasterFormat.Tiff,
            ".WEBP" => RasterFormat.WebP,
            _ => throw new ArgumentException($"The extension '{extension}' names no image format. The extensions are {Extensions}.", nameof(path)),
        };
    }

    /// <summary>Gives the resolution for the metadata of a file, or <see langword="null"/> when no file format can hold it (below 1 or above 100,000 dots per inch).</summary>
    internal static double? FileDpi(float dpi)
    {
        return dpi is >= 1f and <= 100_000f ? dpi : null;
    }

    /// <summary>Refuses a file format that has no encoder.</summary>
    /// <exception cref="FeatureNotSupportedException">The format cannot be written.</exception>
    internal static void RequireSupported(RasterFormat format, DiagnosticsReporter diagnostics)
    {
        if (Enum.IsDefined(format))
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.RasterFormatNotSupported;
        diagnostics.ReportAndThrow(
            descriptor,
            new FeatureNotSupportedException(descriptor.Code, $"Images cannot be written as {format} yet."),
            arguments: [new KeyValuePair<string, string>("format", format.ToString())]);
    }

    /// <summary>Writes an image, converted first when the file format does not hold its pixel format.</summary>
    internal static void Write(ConvertedPixels pixels, RasterPixelFormat stored, float dpi, RasterFormat format, RasterOptions options, DiagnosticsReporter diagnostics, Stream output)
    {
        RequireSupported(format, diagnostics);
        if (TiffPageEncoder.NeedsBilevel(format, stored, options.TiffCompression))
        {
            diagnostics.Report(DiagnosticDescriptors.PageConvertedToBilevel);
            Rgba32 onto = BackgroundPolicy.FlatteningColor(options);
            using RasterImage gray = AlphaFlatten.Flatten(pixels.Image, PixelFormat.Gray8, onto, pixels.Palette.Span);
            ConvertedPixels bilevel = BlackWhiteConverter.Convert(gray, options.BlackWhite, CancellationToken.None);
            using (bilevel.Image)
            {
                WritePixels(bilevel, RasterPixelFormat.Indexed1, dpi, format, options, output);
            }

            return;
        }

        RasterPixelFormat used = PixelFormatCompatibility.Resolve(format, stored, PixelFormatCompatibility.HasTransparentEntry(pixels.Palette.Span));
        if (used == stored)
        {
            WritePixels(pixels, used, dpi, format, options, output);
            return;
        }

        PixelFormatCompatibility.Report(diagnostics, format, stored, used, null);
        ConvertedPixels converted = PixelFormatCompatibility.Convert(pixels, stored, used, format, options, diagnostics);
        using (converted.Image)
        {
            WritePixels(converted, used, dpi, format, options, output);
        }
    }

    private static void WritePixels(ConvertedPixels pixels, RasterPixelFormat stored, float dpi, RasterFormat format, RasterOptions options, Stream output)
    {
        switch (format)
        {
            case RasterFormat.Jpeg:
                JpegOutput.Write(pixels, dpi, options, output);
                break;
            case RasterFormat.Bmp:
                BmpOutput.Write(pixels, stored, dpi, options, output);
                break;
            case RasterFormat.Tiff:
                TiffPageEncoder.Write(pixels, stored, dpi, options, output);
                break;
            case RasterFormat.WebP:
                pixels.Image.Encode(output, new WebPEncoderOptions());
                break;
            case RasterFormat.Gif:
                GifOutput.Write(pixels, stored, output);
                break;
            default:
                PngOutput.Write(pixels, stored, dpi, options, output);
                break;
        }
    }
}

