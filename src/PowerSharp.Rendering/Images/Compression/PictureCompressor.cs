// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Rendering.Images.Compression;

/// <summary>The re-encoding rules of picture compression (spec 14 section 6.5.3, FR-IMG-135): the format is kept and alpha is never lost.</summary>
internal static class PictureCompressor
{
    /// <summary>Encodes a changed image by the rules for the format that it was read from.</summary>
    /// <param name="image">The changed pixels.</param>
    /// <param name="source">The encoded image that the pixels come from.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>The encoded image.</returns>
    internal static byte[] Encode(RasterImage image, ReadOnlySpan<byte> source, RecodeOptions options, CancellationToken cancellationToken)
    {
        EncoderOptions encoder = ImageSniffer.DetectFormat(source) switch
        {
            ImageFormat.Jpeg => new JpegEncoderOptions(options.JpegQuality),
            ImageFormat.Bmp or ImageFormat.Dib when !options.ConvertUncompressedToPng && !HasAlpha(image) => new BmpEncoderOptions(),
            ImageFormat.Tiff => Tiff(source, options),
            ImageFormat.Gif => new GifEncoderOptions(),
            ImageFormat.WebP => new WebPEncoderOptions(),
            _ => new PngEncoderOptions(),
        };
        byte[] result = Encode(image, encoder, cancellationToken);
        if (!options.ContentAware || !ContentClassifier.IsOpaque(image, cancellationToken))
        {
            return result;
        }

        // FR-IMG-137: the format that suits the content, when it saves a tenth of the bytes or more.
        EncoderOptions suited = ContentClassifier.IsGraphic(image, cancellationToken) ? new PngEncoderOptions() : new JpegEncoderOptions(options.JpegQuality);
        if (suited.GetType() == encoder.GetType())
        {
            return result;
        }

        byte[] other = Encode(image, suited, cancellationToken);
        return other.Length * 10L <= result.Length * 9L ? other : result;
    }

    private static byte[] Encode(RasterImage image, EncoderOptions encoder, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        image.Encode(output, encoder, cancellationToken);
        return output.ToArray();
    }

    private static EncoderOptions Tiff(ReadOnlySpan<byte> source, RecodeOptions options)
    {
        if (!IsUncompressedTiff(source))
        {
            return new TiffEncoderOptions(TiffCompression.Deflate);
        }

        return options.ConvertUncompressedToPng ? new PngEncoderOptions() : new TiffEncoderOptions(TiffCompression.None, HorizontalPredictor: false);
    }

    private static bool HasAlpha(RasterImage image)
    {
        return image.PixelFormat is not (PixelFormat.Rgb24 or PixelFormat.Gray8);
    }

    // The Compression tag (259) of the first directory of a classic TIFF file; 1, also when absent, means none (TIFF 6.0, sections 2 and 8).
    private static bool IsUncompressedTiff(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8)
        {
            return false;
        }

        bool little = data[0] == 'I';
        if (Read16(data[2..], little) != 42)
        {
            return false;
        }

        uint directory = little ? BinaryPrimitives.ReadUInt32LittleEndian(data[4..]) : BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        if (directory > (uint)data.Length - 2)
        {
            return false;
        }

        int count = Read16(data[(int)directory..], little);
        for (long entry = directory + 2L; count > 0 && entry + 12 <= data.Length; count--, entry += 12)
        {
            if (Read16(data[(int)entry..], little) == 259)
            {
                return Read16(data[(int)(entry + 8)..], little) == 1;
            }
        }

        return true;
    }

    private static int Read16(ReadOnlySpan<byte> data, bool little)
    {
        return little ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);
    }
}
