// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// The <c>DCTDecode</c> filter (ISO 32000-2 section 7.4.8, spec 31 FR-IMP-067): the samples of a JPEG image as the JPEG codec of PowerSharp.Imaging
/// decodes it, with one, three or four components of 8 bits.
/// </summary>
/// <remarks>
/// The transform of an Adobe APP14 segment wins over <c>/ColorTransform</c>; without both, three components are YCbCr unless their identifiers are R, G and
/// B, and four are CMYK. CMYK samples are given as the stream stores them; the <c>/Decode</c> array says when they are inverted. An image above
/// <see cref="PdfImportLimits.MaxImagePixels"/> is decoded at a half, a quarter or an eighth of its size with PS3119. To pass the JPEG file through
/// unchanged, decode the stream with <see cref="FilterPipeline.DecodeImageData"/>, which stops in front of this filter.
/// </remarks>
internal static class DctFilter
{
    /// <summary>Reads the <c>/ColorTransform</c> parameter (ISO 32000-2 table 13).</summary>
    /// <param name="parameters">The <c>/DecodeParms</c> dictionary, or <see langword="null"/>.</param>
    /// <param name="resolve">Resolves an indirect value.</param>
    /// <returns>Whether the components were transformed, or <see langword="null"/> when the parameter is absent.</returns>
    public static bool? ReadColorTransform(PdfDictionary? parameters, Func<PdfObject?, PdfObject> resolve)
    {
        return resolve(parameters?.Get("ColorTransform"u8)).AsNumber() is { } value ? value != 0 : null;
    }

    /// <summary>Decodes a stream.</summary>
    /// <param name="input">The JPEG file.</param>
    /// <param name="colorTransform">The <c>/ColorTransform</c> parameter.</param>
    /// <param name="output">Receives the samples.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <returns>The image, or <see langword="null"/> when nothing could be decoded (PS3106, or PS3119 when it is too large to reduce).</returns>
    public static PdfImageSamples? Decode(ReadOnlySpan<byte> input, bool? colorTransform, FilterOutput output, LimitGuard guard, PdfImportLimits limits)
    {
        if (!input.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]))
        {
            // Not a JPEG file; the codec table would try other formats.
            output.MarkDamaged();
            return null;
        }

        var options = new DecodeOptions
        {
            Color = ColorConversion.None,
            Limits = CodecDiagnostics.LimitsOf(limits),
            Diagnostics = new CodecDiagnostics(output, guard, limits),
            JpegSamples = new JpegSampleRequest(colorTransform),
        };

        try
        {
            using var image = RasterImage.Decode(input, options, guard.CancellationToken);
            int components = image.PixelFormat.GetBytesPerPixel();
            int height = 0;
            for (int y = 0; y < image.Height; y++)
            {
                guard.Tick();
                if (!output.Write(image.GetRowSpan(y)[..(image.Width * components)]))
                {
                    break;
                }

                height++;
            }

            return new PdfImageSamples(output.Complete(), image.Width, height, components, 8);
        }
        catch (ImageDecodeException)
        {
            output.MarkDamaged();
            return null;
        }
    }
}
