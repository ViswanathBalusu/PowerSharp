// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Codecs.Jpx;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>The generic refinement region decoding procedure (ITU-T T.88 section 6.3): a bitmap coded with the help of a similar one.</summary>
internal static class RefinementRegion
{
    /// <summary>The number of contexts, which is that of template 0; template 1 uses some of them.</summary>
    public const int ContextCount = 1 << 13;

    // A context holds three pixels of the decoded row above, the decoded pixel to the left, and three rows of three pixels of the reference around the pixel
    // (figure 12). Template 1 leaves four of them out (figure 13).
    private const int Template1Mask = ContextCount - 1 & ~(1 << 8 | 1 << 6 | 1 << 2);
    private const int MovedDecodedBit = 12;
    private const int MovedReferenceBit = 8;

    // Figures 14 and 15: only the pixel of the reference at the same place is 1.
    private const int PredictionContext = 1 << 4;

    private static readonly AdaptivePixel s_nominal = new(-1, -1);

    /// <summary>Decodes a bitmap.</summary>
    /// <param name="decoder">The arithmetic decoder.</param>
    /// <param name="contexts">The contexts, <see cref="ContextCount"/> of them.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="template">The template, 0 or 1.</param>
    /// <param name="reference">The reference bitmap.</param>
    /// <param name="offsetX">The column of the reference bitmap in the decoded one.</param>
    /// <param name="offsetY">The row of the reference bitmap in the decoded one.</param>
    /// <param name="pixels">The two adaptive pixels of template 0, the first in the decoded bitmap and the second in the reference; empty for template 1.</param>
    /// <param name="typicalPrediction">Whether rows are marked in which uniform parts of the reference are not coded.</param>
    /// <param name="work">Pays for the bitmap.</param>
    /// <returns>The bitmap, or <see langword="null"/> when a parameter is invalid or a limit is reached.</returns>
    public static Jbig2Bitmap? Decode(
        MqDecoder decoder,
        byte[] contexts,
        long width,
        long height,
        int template,
        Jbig2Bitmap reference,
        long offsetX,
        long offsetY,
        ReadOnlySpan<AdaptivePixel> pixels,
        bool typicalPrediction,
        Jbig2Work work)
    {
        AdaptivePixel first = pixels.IsEmpty ? s_nominal : pixels[0];
        AdaptivePixel second = pixels.IsEmpty ? s_nominal : pixels[1];
        if (!first.IsDecoded || work.Create(width, height) is not { } bitmap)
        {
            return null;
        }

        if (bitmap.Area == 0)
        {
            return bitmap;
        }

        // One pixel of margin on both sides, so the index of a column is one more than the column.
        int columns = bitmap.Width;
        byte[] above = new byte[columns + 2];
        byte[] row = new byte[columns + 2];
        byte[] before = new byte[columns + 2];
        byte[] same = new byte[columns + 2];
        byte[] after = new byte[columns + 2];
        reference.Unpack(-1 - offsetX, -1 - offsetY, before);
        reference.Unpack(-1 - offsetX, -offsetY, same);
        int mask = template == 0 ? ContextCount - 1 : Template1Mask;
        bool predicts = false;
        for (int y = 0; y < bitmap.Height; y++)
        {
            work.Guard.Tick();
            reference.Unpack(-1 - offsetX, y + 1 - offsetY, after);
            if (typicalPrediction)
            {
                predicts ^= decoder.Decode(ref contexts[PredictionContext]) != 0;
            }

            int left = 0;
            int decoded = above[1];
            int around = Column(before, same, after, 0) << 1 | Column(before, same, after, 1);
            for (int x = 0; x < columns; x++)
            {
                decoded = (decoded << 1 | above[x + 2]) & 7;
                around = ((around << 1) & 0b110_110_110) | Column(before, same, after, x + 2);
                int value;
                if (predicts && (around == 0 || around == 0x1FF))
                {
                    value = around & 1;
                }
                else
                {
                    int context = decoded << 10 | left << 9 | around;
                    if (first != s_nominal)
                    {
                        int known = first.Y == 0 ? (x + first.X >= 0 ? row[x + first.X + 1] : 0) : bitmap.Pixel(x + first.X, y + first.Y);
                        context = context & ~(1 << MovedDecodedBit) | known << MovedDecodedBit;
                    }

                    if (second != s_nominal)
                    {
                        context = context & ~(1 << MovedReferenceBit) | reference.Pixel(x - offsetX + second.X, y - offsetY + second.Y) << MovedReferenceBit;
                    }

                    value = decoder.Decode(ref contexts[context & mask]);
                }

                row[x + 1] = (byte)value;
                left = value;
            }

            bitmap.Pack(y, row.AsSpan(1));
            (above, row) = (row, above);
            (before, same, after) = (same, after, before);
        }

        return bitmap;
    }

    // The three pixels of the reference above each other, at the places that they have in the rightmost column of the context.
    private static int Column(byte[] before, byte[] same, byte[] after, int index)
    {
        return before[index] << 6 | same[index] << 3 | after[index];
    }
}
