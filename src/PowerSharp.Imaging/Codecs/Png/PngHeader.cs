// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>The colour type of a PNG image: the value of the IHDR field (W3C PNG Third Edition, section 11.2.2, table 7).</summary>
internal enum PngColorType : byte
{
    /// <summary>Colour type 0: one gray sample per pixel; bit depths 1, 2, 4, 8 and 16.</summary>
    Grayscale = 0,

    /// <summary>Colour type 2: red, green and blue samples; bit depths 8 and 16.</summary>
    Truecolor = 2,

    /// <summary>Colour type 3: one palette index per pixel; bit depths 1, 2, 4 and 8.</summary>
    Indexed = 3,

    /// <summary>Colour type 4: a gray and an alpha sample; bit depths 8 and 16.</summary>
    GrayscaleAlpha = 4,

    /// <summary>Colour type 6: red, green, blue and alpha samples; bit depths 8 and 16.</summary>
    TruecolorAlpha = 6,
}

/// <summary>
/// The validated content of the IHDR chunk (W3C PNG Third Edition, section 11.2.2; FR-IMG-210): the size, the bit depth, the colour
/// type and the interlace method, with what the decoder derives from them: the bytes of a row, the filter unit and the number of
/// decompressed bytes that the header implies (FR-IMG-213, FR-IMG-701).
/// </summary>
/// <remarks>
/// <see cref="Read"/> checks the fields that make a file invalid: the size is 1 to 2^31 - 1 in both directions, the bit depth is one
/// that the colour type permits, the compression and filter methods are 0 and the interlace method is 0 or 1. Whether the size is
/// within <c>MaxImagePixels</c> and <c>MaxImageDimension</c> is decided by <see cref="DecodeRequest.CheckSize"/>, which the decoder
/// calls once it knows the pixel format that it produces.
/// </remarks>
/// <param name="Width">The width in pixels, 1 to 2^31 - 1.</param>
/// <param name="Height">The height in pixels, 1 to 2^31 - 1.</param>
/// <param name="BitDepth">The bits per sample: 1, 2, 4, 8 or 16, as the colour type permits.</param>
/// <param name="ColorType">The colour type.</param>
/// <param name="IsInterlaced">Whether the image is Adam7 interlaced (interlace method 1).</param>
internal readonly record struct PngHeader(int Width, int Height, int BitDepth, PngColorType ColorType, bool IsInterlaced)
{
    /// <summary>The length of the IHDR chunk data in bytes.</summary>
    internal const int DataLength = 13;

    // The seven passes of Adam7 (PNG section 8.2): first column and row, and the distance between columns and rows.
    private static ReadOnlySpan<byte> PassStartX => [0, 4, 0, 2, 0, 1, 0];

    private static ReadOnlySpan<byte> PassStartY => [0, 0, 4, 0, 2, 0, 1];

    private static ReadOnlySpan<byte> PassStepX => [8, 8, 4, 4, 2, 2, 1];

    private static ReadOnlySpan<byte> PassStepY => [8, 8, 8, 4, 4, 2, 2];

    /// <summary>Gets the number of samples of one pixel: 1 for gray and palette, 2 for gray and alpha, 3 for colour, 4 for colour and alpha.</summary>
    internal int SamplesPerPixel => ColorType switch
    {
        PngColorType.Truecolor => 3,
        PngColorType.GrayscaleAlpha => 2,
        PngColorType.TruecolorAlpha => 4,
        _ => 1,
    };

    /// <summary>Gets the bits of one pixel in the decompressed data.</summary>
    internal int BitsPerPixel => SamplesPerPixel * BitDepth;

    /// <summary>
    /// Gets the distance in bytes to the corresponding byte of the previous pixel that the filters use ("bpp" in PNG section 9.2): the
    /// bytes of a pixel, and 1 when a pixel is smaller than a byte.
    /// </summary>
    internal int FilterUnitBytes => Math.Max(1, BitsPerPixel / 8);

    /// <summary>Gets a value that tells whether the pixels carry an alpha sample of their own (colour types 4 and 6).</summary>
    internal bool HasAlphaChannel => ColorType is PngColorType.GrayscaleAlpha or PngColorType.TruecolorAlpha;

    /// <summary>Gets the number of passes whose data the image has: 1 for a plain image, 7 for Adam7 (some of them may be empty).</summary>
    internal int PassCount => IsInterlaced ? 7 : 1;

    /// <summary>Gets the number of decompressed bytes that this header implies: one filter byte and the packed samples for every row of every non-empty pass.</summary>
    /// <remarks>The value saturates at <see cref="long.MaxValue"/> where a hostile header would overflow it.</remarks>
    internal long ImpliedDataLength
    {
        get
        {
            long total = 0;
            for (int pass = 0; pass < PassCount; pass++)
            {
                (int width, int height) = GetPassSize(pass);
                if (width == 0 || height == 0)
                {
                    continue;
                }

                total = SaturatingAdd(total, SaturatingMultiply(height, 1 + GetRowBytes(width)));
            }

            return total;
        }
    }

    /// <summary>
    /// Tells whether a bit depth is one that the colour type permits (PNG section 11.2.2, table 7; FR-IMG-211).
    /// </summary>
    /// <param name="colorType">The colour type.</param>
    /// <param name="bitDepth">The bit depth.</param>
    /// <returns><see langword="true"/> for a permitted combination.</returns>
    internal static bool IsPermitted(PngColorType colorType, int bitDepth)
    {
        return colorType switch
        {
            PngColorType.Grayscale => bitDepth is 1 or 2 or 4 or 8 or 16,
            PngColorType.Indexed => bitDepth is 1 or 2 or 4 or 8,
            PngColorType.Truecolor or PngColorType.GrayscaleAlpha or PngColorType.TruecolorAlpha => bitDepth is 8 or 16,
            _ => false,
        };
    }

    /// <summary>
    /// Reads and validates the data of an IHDR chunk (FR-IMG-210). The decode fails with PS1402 and an <see cref="ImageDecodeException"/>
    /// when the chunk has the wrong length, a size outside 1 to 2^31 - 1, a colour type or bit depth that PNG does not define, a bit
    /// depth that the colour type does not permit, a compression or filter method other than 0, or an interlace method other than 0 and 1.
    /// </summary>
    /// <param name="request">The request of the decode, which reports the failure.</param>
    /// <param name="data">The data of the IHDR chunk.</param>
    /// <param name="offset">The byte offset of <paramref name="data"/> in the file, for the diagnostic.</param>
    /// <returns>The header.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ImageDecodeException">The header is invalid.</exception>
    internal static PngHeader Read(DecodeRequest request, ReadOnlySpan<byte> data, long offset)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (data.Length != DataLength)
        {
            request.Fail(ImageFormat.Png, Invariant($"The IHDR chunk has {data.Length} bytes of data instead of {DataLength}."), offset);
        }

        uint width = BinaryPrimitives.ReadUInt32BigEndian(data);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        byte bitDepth = data[8];
        byte colorType = data[9];
        byte compression = data[10];
        byte filter = data[11];
        byte interlace = data[12];

        if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
        {
            request.Fail(ImageFormat.Png, Invariant($"The IHDR size {width} x {height} is outside 1 to {int.MaxValue}."), offset);
        }

        if (colorType is not (0 or 2 or 3 or 4 or 6))
        {
            request.Fail(ImageFormat.Png, Invariant($"The IHDR colour type {colorType} is not defined."), offset + 9);
        }

        if (!IsPermitted((PngColorType)colorType, bitDepth))
        {
            request.Fail(ImageFormat.Png, Invariant($"The IHDR bit depth {bitDepth} is not permitted for colour type {colorType}."), offset + 8);
        }

        if (compression != 0)
        {
            request.Fail(ImageFormat.Png, Invariant($"The IHDR compression method {compression} is not defined."), offset + 10);
        }

        if (filter != 0)
        {
            request.Fail(ImageFormat.Png, Invariant($"The IHDR filter method {filter} is not defined."), offset + 11);
        }

        if (interlace > 1)
        {
            request.Fail(ImageFormat.Png, Invariant($"The IHDR interlace method {interlace} is not defined."), offset + 12);
        }

        return new PngHeader((int)width, (int)height, bitDepth, (PngColorType)colorType, interlace == 1);
    }

    /// <summary>Gets the bytes of one row of <paramref name="width"/> pixels, without its filter byte: the samples packed to a whole number of bytes.</summary>
    /// <param name="width">The width in pixels of the image or of a pass.</param>
    /// <returns>The bytes of the row.</returns>
    internal long GetRowBytes(int width)
    {
        return (((long)width * BitsPerPixel) + 7) / 8;
    }

    /// <summary>Gets the size of one pass: for a plain image the size of the image, for Adam7 the size of the pass (PNG section 8.2), where an empty pass has width or height 0.</summary>
    /// <param name="pass">The pass, 0 to <see cref="PassCount"/> minus 1.</param>
    /// <returns>The width and height of the pass in pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pass"/> is outside the passes of the image.</exception>
    internal (int Width, int Height) GetPassSize(int pass)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pass);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pass, PassCount);
        if (!IsInterlaced)
        {
            return (Width, Height);
        }

        int stepX = PassStepX[pass];
        int stepY = PassStepY[pass];
        int width = (int)(((long)Width - PassStartX[pass] + stepX - 1) / stepX);
        int height = (int)(((long)Height - PassStartY[pass] + stepY - 1) / stepY);
        return (Math.Max(width, 0), Math.Max(height, 0));
    }

    private static string Invariant(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    private static long SaturatingMultiply(long left, long right)
    {
        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }

    private static long SaturatingAdd(long left, long right)
    {
        return left > long.MaxValue - right ? long.MaxValue : left + right;
    }
}
