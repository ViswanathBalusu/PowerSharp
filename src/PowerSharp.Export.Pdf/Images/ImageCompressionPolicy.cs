// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using PowerSharp.Imaging;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>The encodings that are tried for an image.</summary>
[Flags]
internal enum ImageEncodings
{
    None = 0,
    PassThrough = 1,
    Flate = 2,
    Jpeg = 4,
}

/// <summary>What the compression modes do (spec 27 FR-PDF-146 to FR-PDF-148, FR-PDF-159, FR-PDF-392).</summary>
internal static class ImageCompressionPolicy
{
    /// <summary>Gets the encodings of an image in a mode. With more than one, the smallest is kept.</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="jpegSource">Whether the picture came from a JPEG file.</param>
    /// <param name="canPassThrough">Whether the file can be embedded unchanged.</param>
    /// <param name="opaque">Whether no pixel is transparent.</param>
    /// <returns>The encodings. The alpha values are always encoded without loss.</returns>
    public static ImageEncodings Candidates(PdfImageCompression mode, bool jpegSource, bool canPassThrough, bool opaque)
    {
        ImageEncodings pass = canPassThrough ? ImageEncodings.PassThrough : ImageEncodings.None;
        return mode switch
        {
            PdfImageCompression.Smallest => pass | ImageEncodings.Flate | (opaque ? ImageEncodings.Jpeg : ImageEncodings.None),
            _ when canPassThrough => pass,
            PdfImageCompression.Jpeg => opaque ? ImageEncodings.Jpeg : ImageEncodings.Flate,
            PdfImageCompression.Auto when jpegSource => ImageEncodings.Jpeg,
            _ => ImageEncodings.Flate,
        };
    }

    /// <summary>Picks the smallest of the encodings that there are; Flate wins a tie.</summary>
    /// <param name="flate">The bytes with Flate, or <see langword="null"/>.</param>
    /// <param name="jpeg">The bytes as JPEG, or <see langword="null"/>.</param>
    /// <param name="passThrough">The bytes of the file, or <see langword="null"/>.</param>
    /// <returns>The encoding.</returns>
    public static ImageEncodings Smallest(long? flate, long? jpeg, long? passThrough)
    {
        ImageEncodings best = ImageEncodings.None;
        long size = long.MaxValue;
        foreach ((ImageEncodings encoding, long? length) in
            (ReadOnlySpan<(ImageEncodings, long?)>)[(ImageEncodings.Flate, flate), (ImageEncodings.PassThrough, passThrough), (ImageEncodings.Jpeg, jpeg)])
        {
            if (length < size)
            {
                best = encoding;
                size = length.Value;
            }
        }

        return best;
    }

    /// <summary>Gets the settings of the JPEG encoder: optimized Huffman tables, and chroma at half resolution below quality 90.</summary>
    /// <param name="quality">The quality, 1 to 100.</param>
    /// <returns>The settings.</returns>
    public static JpegEncoderOptions JpegOptions(int quality)
    {
        return new JpegEncoderOptions(quality, quality < 90 ? ChromaSubsampling.Yuv420 : ChromaSubsampling.Yuv444, OptimizeHuffman: true, EmbedProfile: false);
    }

    /// <summary>Gets the Flate effort of image streams.</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="level">The effort of the other streams.</param>
    /// <returns>The effort.</returns>
    public static CompressionLevel Level(PdfImageCompression mode, CompressionLevel level)
    {
        return mode == PdfImageCompression.Smallest ? CompressionLevel.SmallestSize : level;
    }
}
