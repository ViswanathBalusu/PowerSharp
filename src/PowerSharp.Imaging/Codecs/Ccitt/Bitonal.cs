// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging;

/// <summary>
/// A bilevel image of rows packed eight pixels to the byte: what <see cref="CcittFax.Decode"/>
/// returns and <c>CcittFax.Encode</c> takes (spec 14 section 3.5 and section 4.15.1, FR-IMG-348, FR-IMG-349).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Rows"/> holds <see cref="Height"/> rows of <see cref="Stride"/> bytes with 1 = black and the leftmost pixel in the most
/// significant bit of the first byte of a row. The bits after the last pixel of a row (up to the byte boundary) are always zero.
/// <see cref="CopyRows"/> writes the same pixels with the polarity that a container asks for.
/// </para>
/// <para>
/// A <see cref="Bitonal"/> is immutable. The one that the decoder returns has at least one row.
/// </para>
/// </remarks>
public sealed class Bitonal
{
    private readonly byte[] _rows;

    /// <summary>Creates an image from rows with 1 = black, the leftmost pixel in the most significant bit, and the rows packed one after the other.</summary>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The number of rows, at least 1.</param>
    /// <param name="rows">
    /// The pixels: <paramref name="height"/> rows of <c>(width + 7) / 8</c> bytes. The bits after the last pixel of a row are ignored and
    /// stored as zero. The bytes are copied.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is below 1, the rows would not fit in one array, or <paramref name="rows"/>
    /// does not have exactly <c>height × stride</c> bytes.
    /// </exception>
    public Bitonal(int width, int height, ReadOnlySpan<byte> rows)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        int stride = StrideOf(width);
        long length = (long)stride * height;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, (long)Array.MaxLength, nameof(height));
        ArgumentOutOfRangeException.ThrowIfNotEqual(rows.Length, (int)length, nameof(rows));

        byte[] copy = rows.ToArray();
        MaskPadding(copy, width, stride, height);
        _rows = copy;
        Width = width;
        Height = height;
        Stride = stride;
    }

    // The decoder hands over its own buffer: pixels in the first height × stride bytes, padding bits already zero.
    internal Bitonal(int width, int height, byte[] rows, int damagedRows)
    {
        _rows = rows;
        Width = width;
        Height = height;
        Stride = StrideOf(width);
        DamagedRows = damagedRows;
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the number of rows.</summary>
    public int Height { get; }

    /// <summary>Gets the number of bytes of one row: <c>(Width + 7) / 8</c>.</summary>
    public int Stride { get; }

    /// <summary>
    /// Gets the pixels: <see cref="Height"/> rows of <see cref="Stride"/> bytes, 1 = black, the leftmost pixel in the most significant
    /// bit; the bits after the last pixel of a row are zero.
    /// </summary>
    public ReadOnlySpan<byte> Rows => new(_rows, 0, Height * Stride);

    /// <summary>
    /// Gets the number of rows of a decode that were damaged and were filled from the row before them (white for the first row); each
    /// was reported with PS1402 (FR-IMG-349). Zero for an image that was not decoded.
    /// </summary>
    public int DamagedRows { get; }

    /// <summary>
    /// Writes the rows to <paramref name="destination"/> with the polarity that the caller asks for (FR-IMG-348). The padding bits after
    /// the last pixel of each row are zero in both polarities.
    /// </summary>
    /// <param name="destination">The buffer for <see cref="Height"/> rows of <see cref="Stride"/> bytes; it may be longer.</param>
    /// <param name="blackIs1">
    /// <see langword="true"/> to write 1 for a black pixel, as <see cref="Rows"/> holds them; <see langword="false"/> to write 0 for a
    /// black pixel (the default of the PDF <c>CCITTFaxDecode</c> filter and of TIFF WhiteIsZero).
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="destination"/> is shorter than <c>Height × Stride</c> bytes.</exception>
    public void CopyRows(Span<byte> destination, bool blackIs1)
    {
        int length = Height * Stride;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        ReadOnlySpan<byte> source = Rows;
        Span<byte> target = destination[..length];
        if (blackIs1)
        {
            source.CopyTo(target);
            return;
        }

        Invert(source, target);
        MaskPadding(target, Width, Stride, Height);
    }

    private static int StrideOf(int width)
    {
        return (int)(((long)width + 7) / 8);
    }

    // Clears the bits after the last pixel of every row.
    private static void MaskPadding(Span<byte> rows, int width, int stride, int height)
    {
        int used = width & 7;
        if (used == 0)
        {
            return;
        }

        byte mask = (byte)(0xFF << (8 - used));
        for (int y = 0; y < height; y++)
        {
            rows[(y * stride) + stride - 1] &= mask;
        }
    }

    private static void Invert(ReadOnlySpan<byte> source, Span<byte> target)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            int width = Vector<byte>.Count;
            for (; i <= source.Length - width; i += width)
            {
                Vector.OnesComplement(new Vector<byte>(source[i..])).CopyTo(target[i..]);
            }
        }

        for (; i < source.Length; i++)
        {
            target[i] = (byte)~source[i];
        }
    }
}
