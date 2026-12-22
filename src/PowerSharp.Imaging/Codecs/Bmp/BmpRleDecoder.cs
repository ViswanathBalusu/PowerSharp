// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Bmp;

/// <summary>
/// The run-length decoding of BI_RLE8 and BI_RLE4 (Windows "Bitmap Compression"; spec 14 FR-IMG-314). Pixels that a delta or an end of
/// line skips stay as the image was created: transparent. Every two bytes give at most 255 pixels, so the time is linear.
/// </summary>
internal static class BmpRleDecoder
{
    /// <summary>Decodes the runs into an RGBA image whose rows are <paramref name="height"/> rows of the file.</summary>
    /// <param name="data">The compressed pixels.</param>
    /// <param name="four">RLE4 instead of RLE8.</param>
    /// <param name="width">The width of the file in pixels.</param>
    /// <param name="height">The height of the file in pixels.</param>
    /// <param name="shift">The power of two that the image is smaller than the file.</param>
    /// <param name="palette">256 colours of four bytes each (R, G, B, A).</param>
    /// <param name="context">The context of the decode.</param>
    /// <param name="wrote">Whether any pixel was decoded or the end of the bitmap was reached.</param>
    /// <returns><see langword="true"/> when the data ended properly.</returns>
    internal static bool Decode(
        ReadOnlySpan<byte> data,
        bool four,
        long width,
        long height,
        int shift,
        ReadOnlySpan<byte> palette,
        DecodeContext context,
        out bool wrote)
    {
        wrote = false;
        long x = 0;
        long row = 0;
        long mask = (1L << shift) - 1;
        int at = 0;
        int step = 0;
        while (at + 2 <= data.Length)
        {
            if ((++step & 1023) == 0)
            {
                context.CheckCancellation();
            }

            int count = data[at];
            int value = data[at + 1];
            at += 2;
            if (count > 0)
            {
                for (int i = 0; i < count; i++, x++)
                {
                    int index = four ? (i & 1) == 0 ? value >> 4 : value & 15 : value;
                    wrote |= Put(context, x, row, width, height, shift, mask, palette, index);
                }
            }
            else if (value == 0)
            {
                x = 0;
                row++;
            }
            else if (value == 1)
            {
                wrote = true;
                return true;
            }
            else if (value == 2)
            {
                if (at + 2 > data.Length)
                {
                    return false;
                }

                x += data[at];
                row += data[at + 1];
                at += 2;
            }
            else
            {
                // Absolute mode: the pixels follow, padded to a 16-bit boundary.
                int bytes = four ? (value + 1) / 2 : value;
                for (int i = 0; i < value; i++, x++)
                {
                    int source = at + (four ? i / 2 : i);
                    if (source >= data.Length)
                    {
                        return false;
                    }

                    int index = four ? (i & 1) == 0 ? data[source] >> 4 : data[source] & 15 : data[source];
                    wrote |= Put(context, x, row, width, height, shift, mask, palette, index);
                }

                at += bytes + (bytes & 1);
            }
        }

        return false;
    }

    // Writes one pixel; rows of the file count from the bottom.
    private static bool Put(DecodeContext context, long x, long row, long width, long height, int shift, long mask, ReadOnlySpan<byte> palette, int index)
    {
        if (x >= width || row >= height)
        {
            return false;
        }

        long y = height - 1 - row;
        if (((x | y) & mask) == 0)
        {
            palette.Slice(index * 4, 4).CopyTo(context.GetRow((int)(y >> shift))[(int)((x >> shift) * 4)..]);
        }

        return true;
    }
}
