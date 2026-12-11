// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging;

/// <summary>
/// The layout of one pixel in the rows of a <see cref="RasterImage"/> (spec 14 section 3.5, FR-IMG-192). Multi-byte samples are stored
/// in the byte order of the name: <c>Rgba32</c> is R, G, B, A; <c>Bgra32Premultiplied</c> is B, G, R, A; 16-bit samples are
/// little-endian. The sizes of the formats are in <see cref="PixelFormatExtensions"/>.
/// </summary>
public enum PixelFormat
{
    /// <summary>One 8-bit gray sample per pixel.</summary>
    Gray8,

    /// <summary>One 16-bit gray sample per pixel.</summary>
    Gray16,

    /// <summary>An 8-bit gray sample followed by an 8-bit straight alpha sample.</summary>
    GrayAlpha16,

    /// <summary>Three 8-bit samples: red, green, blue.</summary>
    Rgb24,

    /// <summary>Three 16-bit samples: red, green, blue.</summary>
    Rgb48,

    /// <summary>Four 8-bit samples: red, green, blue and straight alpha.</summary>
    Rgba32,

    /// <summary>Four 16-bit samples: red, green, blue and straight alpha.</summary>
    Rgba64,

    /// <summary>Four 8-bit samples: red, green, blue and alpha, with the colour samples premultiplied by alpha.</summary>
    Rgba32Premultiplied,

    /// <summary>Four 8-bit samples: blue, green, red and alpha, with the colour samples premultiplied by alpha.</summary>
    Bgra32Premultiplied,

    /// <summary>Four 8-bit samples: cyan, magenta, yellow, key.</summary>
    Cmyk32,

    /// <summary>A 1-bit palette index per pixel, the leftmost pixel in the most significant bit of a byte.</summary>
    Indexed1,

    /// <summary>A 2-bit palette index per pixel, the leftmost pixel in the most significant bits of a byte.</summary>
    Indexed2,

    /// <summary>A 4-bit palette index per pixel, the leftmost pixel in the most significant bits of a byte.</summary>
    Indexed4,

    /// <summary>An 8-bit palette index per pixel.</summary>
    Indexed8,
}

/// <summary>
/// The sizes of the <see cref="PixelFormat"/> values: bits and bytes per pixel, the bytes of a row, and the stride that
/// <see cref="RasterImage"/> uses.
/// </summary>
public static class PixelFormatExtensions
{
    /// <summary>
    /// The multiple of bytes that every row of a <see cref="RasterImage"/> starts at. Four bytes keeps the rows of 24-bit and
    /// 8-bit formats compatible with the row padding of BMP and with 32-bit loads; the padding bytes are zero.
    /// </summary>
    public const int StrideAlignment = 4;

    /// <summary>Gets the number of bits that one pixel of the format takes: 1, 2 or 4 for the sub-byte indexed formats, else a multiple of 8.</summary>
    /// <param name="format">The pixel format.</param>
    /// <returns>The bits per pixel, from 1 to 64.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined value.</exception>
    public static int GetBitsPerPixel(this PixelFormat format)
    {
        return format switch
        {
            PixelFormat.Indexed1 => 1,
            PixelFormat.Indexed2 => 2,
            PixelFormat.Indexed4 => 4,
            PixelFormat.Gray8 or PixelFormat.Indexed8 => 8,
            PixelFormat.Gray16 or PixelFormat.GrayAlpha16 => 16,
            PixelFormat.Rgb24 => 24,
            PixelFormat.Rgba32 or PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied or PixelFormat.Cmyk32 => 32,
            PixelFormat.Rgb48 => 48,
            PixelFormat.Rgba64 => 64,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "The pixel format is not defined."),
        };
    }

    /// <summary>
    /// Gets the number of bytes that one pixel of the format takes, which is the bits per pixel rounded up to whole bytes: the
    /// sub-byte indexed formats report 1, although their pixels share bytes (use <see cref="GetRowBytes"/> for the size of a row).
    /// </summary>
    /// <param name="format">The pixel format.</param>
    /// <returns>The bytes per pixel, from 1 to 8.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined value.</exception>
    public static int GetBytesPerPixel(this PixelFormat format)
    {
        return (format.GetBitsPerPixel() + 7) / 8;
    }

    /// <summary>Gets the bytes that the pixels of one row take, without padding: <c>ceil(width × bits per pixel ÷ 8)</c>.</summary>
    /// <param name="format">The pixel format.</param>
    /// <param name="width">The width in pixels; zero or more.</param>
    /// <returns>The bytes of a row.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined value, or <paramref name="width"/> is negative.</exception>
    public static long GetRowBytes(this PixelFormat format, int width)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        return (((long)width * format.GetBitsPerPixel()) + 7) / 8;
    }

    /// <summary>Gets the distance in bytes between the starts of two rows: the bytes of a row rounded up to <see cref="StrideAlignment"/>.</summary>
    /// <param name="format">The pixel format.</param>
    /// <param name="width">The width in pixels; zero or more.</param>
    /// <returns>The stride in bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined value, or <paramref name="width"/> is negative.</exception>
    public static long GetStride(this PixelFormat format, int width)
    {
        long rowBytes = format.GetRowBytes(width);
        return (rowBytes + (StrideAlignment - 1)) / StrideAlignment * StrideAlignment;
    }
}
