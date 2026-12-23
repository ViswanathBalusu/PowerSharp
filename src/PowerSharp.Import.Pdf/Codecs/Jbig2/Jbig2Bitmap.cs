// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>How the pixels of a bitmap are combined with those below them (ITU-T T.88 section 7.4.1.5).</summary>
internal enum Jbig2Operator
{
    /// <summary>OR.</summary>
    Or = 0,

    /// <summary>AND.</summary>
    And = 1,

    /// <summary>XOR.</summary>
    Xor = 2,

    /// <summary>XNOR.</summary>
    Xnor = 3,

    /// <summary>The new pixel replaces the old one.</summary>
    Replace = 4,
}

/// <summary>
/// A bitmap of JBIG2 data: rows from top to bottom, eight pixels in a byte with the leftmost in the highest bit, 1 for black. Pixels outside read as 0
/// (T.88 section 6.2.5.2). <see cref="Jbig2Work.Create"/> makes bitmaps, because it checks their size first.
/// </summary>
internal sealed class Jbig2Bitmap
{
    private byte[] _data;

    /// <summary>Initializes a bitmap of zeros.</summary>
    /// <param name="width">The number of pixels in a row.</param>
    /// <param name="height">The number of rows.</param>
    public Jbig2Bitmap(int width, int height)
    {
        Width = width;
        Height = height;
        Stride = (int)(((long)width + 7) >> 3);
        _data = new byte[Stride * height];
    }

    /// <summary>Gets the number of pixels in a row.</summary>
    public int Width { get; }

    /// <summary>Gets the number of rows.</summary>
    public int Height { get; private set; }

    /// <summary>Gets the number of bytes in a row.</summary>
    public int Stride { get; }

    /// <summary>Gets the number of pixels.</summary>
    public long Area => (long)Width * Height;

    /// <summary>Gets a row.</summary>
    /// <param name="y">The index of the row, inside the bitmap.</param>
    /// <returns>The bytes; the bits past the width are zero, and a writer keeps them so.</returns>
    public Span<byte> Row(int y)
    {
        return _data.AsSpan(y * Stride, Stride);
    }

    /// <summary>Gets a pixel.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>0 or 1; 0 outside the bitmap.</returns>
    public int Pixel(long x, long y)
    {
        return x < 0 || y < 0 || x >= Width || y >= Height ? 0 : (_data[(y * Stride) + (x >> 3)] >> (7 - (int)(x & 7))) & 1;
    }

    /// <summary>Copies the pixels of a row, one to a byte.</summary>
    /// <param name="x">The column of the first pixel; it may lie outside the bitmap.</param>
    /// <param name="y">The row; it may lie outside the bitmap.</param>
    /// <param name="pixels">Receives the pixels.</param>
    public void Unpack(long x, long y, Span<byte> pixels)
    {
        pixels.Clear();
        long from = Math.Max(0, -x);
        long to = Math.Min(pixels.Length, Width - x);
        if (y < 0 || y >= Height)
        {
            return;
        }

        ReadOnlySpan<byte> row = Row((int)y);
        for (long i = from; i < to; i++)
        {
            long column = x + i;
            pixels[(int)i] = (byte)((row[(int)(column >> 3)] >> (7 - (int)(column & 7))) & 1);
        }
    }

    /// <summary>Stores the pixels of a row.</summary>
    /// <param name="y">The row, inside the bitmap.</param>
    /// <param name="pixels">The pixels, one to a byte, <see cref="Width"/> of them.</param>
    public void Pack(int y, ReadOnlySpan<byte> pixels)
    {
        Span<byte> row = Row(y);
        row.Clear();
        for (int x = 0; x < Width; x++)
        {
            row[x >> 3] |= (byte)(pixels[x] << (7 - (x & 7)));
        }
    }

    /// <summary>Sets every pixel from a row on.</summary>
    /// <param name="value">Whether the pixels become 1.</param>
    /// <param name="fromRow">The first row.</param>
    public void Fill(bool value, int fromRow = 0)
    {
        for (int y = fromRow; y < Height; y++)
        {
            Span<byte> row = Row(y);
            row.Fill(value ? (byte)0xFF : (byte)0);
            if (value && (Width & 7) != 0)
            {
                row[^1] = (byte)(0xFF << (8 - (Width & 7)));
            }
        }
    }

    /// <summary>Appends rows of zeros, or drops the last rows for good.</summary>
    /// <param name="height">The number of rows.</param>
    public void Resize(int height)
    {
        int needed = Stride * height;
        if (needed > _data.Length)
        {
            // The memory doubles, so a page that grows by a row at a time is not copied for each of them.
            Array.Resize(ref _data, (int)Math.Min(Array.MaxLength, Math.Max(needed, _data.Length * 2L)));
        }

        Height = height;
    }

    /// <summary>Combines another bitmap with this one; what lies outside is ignored.</summary>
    /// <param name="source">The other bitmap.</param>
    /// <param name="x">The column of its left edge.</param>
    /// <param name="y">The row of its top edge.</param>
    /// <param name="combination">The operator.</param>
    public void Draw(Jbig2Bitmap source, long x, long y, Jbig2Operator combination)
    {
        long left = Math.Max(0, x);
        long right = Math.Min(Width, x + source.Width) - 1;
        long bottom = Math.Min(Height, y + source.Height);
        if (right < left)
        {
            return;
        }

        int first = (int)(left >> 3);
        int last = (int)(right >> 3);
        int firstMask = 0xFF >> (int)(left & 7);
        int lastMask = 0xFF << (7 - (int)(right & 7));
        for (long line = Math.Max(0, y); line < bottom; line++)
        {
            Span<byte> target = Row((int)line);
            ReadOnlySpan<byte> pixels = source.Row((int)(line - y));
            for (int i = first; i <= last; i++)
            {
                int mask = (i == first ? firstMask : 0xFF) & (i == last ? lastMask : 0xFF);
                int above = Bits(pixels, ((long)i << 3) - x);
                int below = target[i];
                int result = combination switch
                {
                    Jbig2Operator.Or => below | above,
                    Jbig2Operator.And => below & above,
                    Jbig2Operator.Xor => below ^ above,
                    Jbig2Operator.Xnor => ~(below ^ above),
                    _ => above,
                };
                target[i] = (byte)((below & ~mask) | (result & mask));
            }
        }
    }

    // Eight pixels from any column on, zero outside the row.
    private static int Bits(ReadOnlySpan<byte> row, long column)
    {
        long index = column >> 3;
        int high = index >= 0 && index < row.Length ? row[(int)index] : 0;
        int low = index >= -1 && index + 1 < row.Length ? row[(int)(index + 1)] : 0;
        return (((high << 8) | low) >> (8 - (int)(column & 7))) & 0xFF;
    }
}
