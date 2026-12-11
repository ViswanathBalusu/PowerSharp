// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs;

/// <summary>What the rows of an image that were not decoded are filled with (FR-IMG-193).</summary>
internal enum PartialFill
{
    /// <summary>
    /// Every byte of the pixel is zero: transparent for the formats with alpha, index 0 for the palette formats, black for the formats
    /// that have neither.
    /// </summary>
    Transparent,

    /// <summary>
    /// The pixel is mid-gray: 128 of 255 (0x8000 of 65,535 for 16-bit samples) in every colour sample, K = 128 with C = M = Y = 0 for
    /// <see cref="PixelFormat.Cmyk32"/>, and fully opaque where the format has alpha. The palette formats have no gray to name, so they
    /// stay at index 0.
    /// </summary>
    MidGray,
}

/// <summary>
/// The shared rules for data that ends early or is damaged (spec 14 section 4.10, FR-IMG-193, FR-IMG-701, FR-IMG-704): which fill the
/// undecoded rows get, how often a decoder looks at cancellation, and the helpers that implement the fill.
/// </summary>
/// <remarks>
/// <see cref="DecodeContext"/> applies the policy; decoders do not call it directly, except for the fill of units smaller than a row
/// (for example the blocks of a JPEG whose entropy-coded data is corrupt), which use <see cref="FillRow"/>.
/// </remarks>
internal static class PartialDecodePolicy
{
    /// <summary>
    /// The number of rows between two looks at the caller's token, the time budget and the abort flag. A decoder whose unit of work is a
    /// scan, strip or tile looks once per unit instead (FR-IMG-191). At this interval a cancelled decode returns within 100 ms for any
    /// row that decodes in under 1.5 ms (FR-IMG-704).
    /// </summary>
    internal const int CancellationRowInterval = 64;

    /// <summary>Gets the fill that the format uses for the rows it could not decode: mid-gray for JPEG, transparent for every other format.</summary>
    /// <param name="format">The format of the image.</param>
    /// <returns>The fill.</returns>
    internal static PartialFill FillFor(ImageFormat format)
    {
        return format == ImageFormat.Jpeg ? PartialFill.MidGray : PartialFill.Transparent;
    }

    /// <summary>Overwrites the pixels of one row with the fill. The padding after the pixels is not part of the row and stays zero.</summary>
    /// <param name="row">The pixels of the row, as <see cref="RasterImage.GetRowSpan"/> returns them.</param>
    /// <param name="format">The pixel format of the image.</param>
    /// <param name="fill">The fill.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> or <paramref name="fill"/> is not a defined value.</exception>
    internal static void FillRow(Span<byte> row, PixelFormat format, PartialFill fill)
    {
        switch (fill)
        {
            case PartialFill.Transparent:
                _ = format.GetBitsPerPixel();
                row.Clear();
                return;
            case PartialFill.MidGray:
                FillMidGray(row, format);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(fill), fill, "The fill is not defined.");
        }
    }

    /// <summary>
    /// Reads from a decompressor into <paramref name="destination"/> without ever asking it for more than <paramref name="remaining"/>
    /// bytes, so that the output cannot exceed the size that the image header implies however much the compressed data claims to expand
    /// to (FR-IMG-701).
    /// </summary>
    /// <param name="decompressor">The stream that yields the decompressed bytes.</param>
    /// <param name="destination">The buffer to fill.</param>
    /// <param name="remaining">The bytes that the header still implies; reduced by the number of bytes returned.</param>
    /// <returns>
    /// The number of bytes written: <c>min(destination.Length, remaining)</c> unless the decompressor ends first, in which case fewer, and
    /// 0 once <paramref name="remaining"/> is 0 or the decompressor is at its end.
    /// </returns>
    internal static int ReadBounded(Stream decompressor, Span<byte> destination, ref long remaining)
    {
        ArgumentNullException.ThrowIfNull(decompressor);
        if (remaining <= 0 || destination.IsEmpty)
        {
            return 0;
        }

        Span<byte> window = destination.Length > remaining ? destination[..(int)remaining] : destination;
        int total = 0;
        while (total < window.Length)
        {
            int read = decompressor.Read(window[total..]);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        remaining -= total;
        return total;
    }

    private static void FillMidGray(Span<byte> row, PixelFormat format)
    {
        ReadOnlySpan<byte> pixel = MidGrayPixel(format);
        if (pixel.IsEmpty)
        {
            row.Clear();
            return;
        }

        int whole = row.Length / pixel.Length * pixel.Length;
        row[whole..].Clear();
        if (whole == 0)
        {
            return;
        }

        pixel.CopyTo(row);
        int filled = pixel.Length;
        while (filled < whole)
        {
            int count = Math.Min(filled, whole - filled);
            row[..count].CopyTo(row[filled..]);
            filled += count;
        }
    }

    // The bytes of one mid-gray pixel; empty for the formats that cannot hold one. 16-bit samples are little-endian (PixelFormat).
    private static ReadOnlySpan<byte> MidGrayPixel(PixelFormat format)
    {
        return format switch
        {
            PixelFormat.Gray8 => [0x80],
            PixelFormat.Gray16 => [0x00, 0x80],
            PixelFormat.GrayAlpha16 => [0x80, 0xFF],
            PixelFormat.Rgb24 => [0x80, 0x80, 0x80],
            PixelFormat.Rgb48 => [0x00, 0x80, 0x00, 0x80, 0x00, 0x80],
            PixelFormat.Rgba32 or PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied => [0x80, 0x80, 0x80, 0xFF],
            PixelFormat.Rgba64 => [0x00, 0x80, 0x00, 0x80, 0x00, 0x80, 0xFF, 0xFF],
            PixelFormat.Cmyk32 => [0x00, 0x00, 0x00, 0x80],
            PixelFormat.Indexed1 or PixelFormat.Indexed2 or PixelFormat.Indexed4 or PixelFormat.Indexed8 => default,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "The pixel format is not defined."),
        };
    }
}
