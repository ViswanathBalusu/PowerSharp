// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Codecs.Ccitt;
using PowerSharp.Import.Pdf.Codecs.Jpx;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>The place of an adaptive template pixel relative to the pixel that is decoded.</summary>
/// <param name="X">The columns to the right.</param>
/// <param name="Y">The rows down.</param>
internal readonly record struct AdaptivePixel(int X, int Y)
{
    /// <summary>Gets a value that tells whether the pixel comes before the one that is decoded, so its value is known.</summary>
    public bool IsDecoded => Y < 0 || (Y == 0 && X < 0);
}

/// <summary>
/// The generic region decoding procedure (ITU-T T.88 section 6.2): bitmaps coded pixel by pixel with an arithmetic coder and one of four templates, or by
/// rows with MMR, which is the Group 4 coding of the fax standards.
/// </summary>
internal static class GenericRegion
{
    /// <summary>The number of contexts, which is that of the largest template.</summary>
    public const int ContextCount = 1 << 16;

    // The templates of figures 3 to 6 with the adaptive pixels at their nominal places, where each row of a template is one run of pixels. A context holds the
    // runs from the top to the current row.
    private static readonly Template[] s_templates =
    [
        new(2, 5, 3, 7, 4, 0b10011_0110010_0101, [4, 10, 11, 15], [new(3, -1), new(-3, -1), new(2, -2), new(-2, -2)]),
        new(2, 4, 3, 6, 3, 0b0011_110010_101, [3], [new(3, -1)]),
        new(1, 3, 2, 5, 2, 0b001_11001_01, [2], [new(2, -1)]),
        new(0, 0, 2, 6, 4, 0b011001_0101, [4], [new(2, -1)]),
    ];

    /// <summary>Gets the nominal places of the adaptive pixels of a template: four for template 0, one for the others.</summary>
    /// <param name="template">The template, 0 to 3.</param>
    /// <returns>The places.</returns>
    public static ReadOnlySpan<AdaptivePixel> NominalPixels(int template)
    {
        return s_templates[template].Nominal;
    }

    /// <summary>Reads the places of the adaptive pixels of a segment.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="count">The number of pixels.</param>
    /// <returns>The places.</returns>
    public static AdaptivePixel[] ReadPixels(Jbig2BitReader reader, int count)
    {
        var pixels = new AdaptivePixel[count];
        for (int i = 0; i < count; i++)
        {
            pixels[i] = new AdaptivePixel((sbyte)reader.Read(8), (sbyte)reader.Read(8));
        }

        return pixels;
    }

    /// <summary>Decodes a bitmap with a template (section 6.2.5).</summary>
    /// <param name="decoder">The arithmetic decoder.</param>
    /// <param name="contexts">The contexts, <see cref="ContextCount"/> of them.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="template">The template, 0 to 3.</param>
    /// <param name="pixels">The places of the adaptive pixels, as many as <see cref="NominalPixels"/> has.</param>
    /// <param name="typicalPrediction">Whether rows that repeat the one above are marked.</param>
    /// <param name="skip">The pixels that are not coded and are 0, or <see langword="null"/>.</param>
    /// <param name="work">Pays for the bitmap.</param>
    /// <returns>The bitmap, or <see langword="null"/> when a parameter is invalid or a limit is reached.</returns>
    public static Jbig2Bitmap? Decode(
        MqDecoder decoder,
        byte[] contexts,
        long width,
        long height,
        int template,
        ReadOnlySpan<AdaptivePixel> pixels,
        bool typicalPrediction,
        Jbig2Bitmap? skip,
        Jbig2Work work)
    {
        foreach (AdaptivePixel pixel in pixels)
        {
            if (!pixel.IsDecoded)
            {
                return null;
            }
        }

        if (work.Create(width, height) is not { } bitmap)
        {
            return null;
        }

        if (bitmap.Area == 0)
        {
            return bitmap;
        }

        Template shape = s_templates[template];
        int moved = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            moved |= pixels[i] == shape.Nominal[i] ? 0 : 1 << shape.Positions[i];
        }

        int columns = bitmap.Width;
        const int Margin = 4;
        byte[] above2 = new byte[columns + Margin];
        byte[] above = new byte[columns + Margin];
        byte[] row = new byte[columns + Margin];
        int topMask = (1 << shape.TopCount) - 1;
        int aboveMask = (1 << shape.AboveCount) - 1;
        int rowMask = (1 << shape.RowCount) - 1;
        int topShift = shape.AboveCount + shape.RowCount;
        bool repeats = false;
        for (int y = 0; y < bitmap.Height; y++)
        {
            work.Guard.Tick();
            if (typicalPrediction)
            {
                repeats ^= decoder.Decode(ref contexts[shape.PredictionContext]) != 0;
                if (repeats)
                {
                    if (y > 0)
                    {
                        bitmap.Row(y - 1).CopyTo(bitmap.Row(y));
                    }

                    above.CopyTo(above2, 0);
                    continue;
                }
            }

            int top = Lead(above2, shape.TopAhead);
            int middle = Lead(above, shape.AboveAhead);
            int current = 0;
            for (int x = 0; x < columns; x++)
            {
                top = ((top << 1) | above2[x + shape.TopAhead]) & topMask;
                middle = ((middle << 1) | above[x + shape.AboveAhead]) & aboveMask;
                int value = 0;
                if (skip is null || skip.Pixel(x, y) == 0)
                {
                    int context = (top << topShift) | (middle << shape.RowCount) | current;
                    if (moved != 0)
                    {
                        context &= ~moved;
                        for (int i = 0; i < pixels.Length; i++)
                        {
                            if ((moved >> shape.Positions[i] & 1) != 0)
                            {
                                AdaptivePixel pixel = pixels[i];
                                int known = pixel.Y == 0 ? (x + pixel.X >= 0 ? row[x + pixel.X] : 0) : bitmap.Pixel(x + pixel.X, y + pixel.Y);
                                context |= known << shape.Positions[i];
                            }
                        }
                    }

                    value = decoder.Decode(ref contexts[context]);
                }

                row[x] = (byte)value;
                current = ((current << 1) | value) & rowMask;
            }

            bitmap.Pack(y, row);
            (above2, above, row) = (above, row, above2);
        }

        return bitmap;
    }

    /// <summary>Decodes a bitmap that is coded with MMR (section 6.2.6).</summary>
    /// <param name="data">The data; it may go on after the bitmap.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="work">Pays for the bitmap.</param>
    /// <param name="consumed">The number of bytes of the bitmap, with an end-of-block code when there is one.</param>
    /// <param name="damaged">Whether the data ended or was invalid; the rows from there on are white.</param>
    /// <returns>The bitmap, or <see langword="null"/> when a limit is reached.</returns>
    public static Jbig2Bitmap? DecodeMmr(ReadOnlySpan<byte> data, long width, long height, Jbig2Work work, out int consumed, out bool damaged)
    {
        const int EndOfBlockBits = 24;
        const uint EndOfBlock = 0x001001;
        consumed = 0;
        damaged = false;
        if (work.Create(width, height) is not { } bitmap)
        {
            return null;
        }

        if (bitmap.Area == 0)
        {
            return bitmap;
        }

        var decoder = new CcittDecoder(data, new CcittDecoderOptions(K: -1, Columns: bitmap.Width, Rows: bitmap.Height));
        for (int y = 0; y < bitmap.Height; y++)
        {
            work.Guard.Tick();
            CcittRowStatus status = decoder.ReadRow(bitmap.Row(y));
            if (status != CcittRowStatus.Row)
            {
                damaged = true;
                break;
            }
        }

        long end = decoder.BitPosition;
        var reader = new CcittBitReader(data);
        if (!damaged && reader.TrySeek(end) && reader.BitsRemaining >= EndOfBlockBits && reader.Peek(EndOfBlockBits) == EndOfBlock)
        {
            end += EndOfBlockBits;
        }

        consumed = (int)Math.Min(data.Length, (end + 7) >> 3);
        return bitmap;
    }

    private static int Lead(byte[] row, int count)
    {
        int value = 0;
        for (int i = 0; i < count; i++)
        {
            value = (value << 1) | row[i];
        }

        return value;
    }

    // The columns that the runs of the two rows above reach ahead of the current pixel and the pixels in each run, the context of the prediction bit
    // (figures 8 to 11), and the bits of the adaptive pixels.
    private sealed record Template(
        int TopAhead,
        int TopCount,
        int AboveAhead,
        int AboveCount,
        int RowCount,
        int PredictionContext,
        int[] Positions,
        AdaptivePixel[] Nominal);
}
