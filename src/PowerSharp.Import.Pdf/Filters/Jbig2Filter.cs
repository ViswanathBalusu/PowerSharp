// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Codecs.Jbig2;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// Decodes the data of <c>JBIG2Decode</c> streams (ISO 32000-2 section 7.4.7; spec 31 FR-IMP-069): one page of black-and-white pixels in the embedded
/// organization of ITU-T T.88, with the global segments of <c>/JBIG2Globals</c>.
/// </summary>
internal static class Jbig2Filter
{
    /// <summary>Decodes a stream.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="globals">The decoded bytes of the global stream, or nothing.</param>
    /// <param name="output">Receives the rows, with 0 for black as PDF requires; JBIG2 itself has 1 for black.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import. The caller reduces an image above the pixel limit; one that is even larger than <see cref="Jbig2Work.MaxPixels"/> keeps the rows that fit (PS3119).</param>
    /// <returns>The image, or <see langword="null"/> when there is no page. What is invalid is left out and marks the output as damaged (PS3106).</returns>
    public static PdfImageSamples? Decode(ReadOnlyMemory<byte> input, ReadOnlyMemory<byte> globals, FilterOutput output, LimitGuard guard, PdfImportLimits limits)
    {
        var work = new Jbig2Work(guard, limits);
        Jbig2Bitmap? page = Jbig2Decoder.Decode(input, globals, work, out bool damaged);
        if (work.IsExceeded)
        {
            new CodecDiagnostics(output, guard, limits).ReportLimit();
        }

        if (damaged || page is null)
        {
            output.MarkDamaged();
        }

        if (page is null)
        {
            return null;
        }

        int last = 0xFF << ((page.Stride * 8) - page.Width);
        int height = 0;
        for (; height < page.Height; height++)
        {
            Span<byte> row = page.Row(height);
            foreach (ref byte value in row)
            {
                value = (byte)~value;
            }

            row[^1] &= (byte)last;
            if (!output.Write(row))
            {
                break;
            }
        }

        return height == 0 ? null : new PdfImageSamples(output.Complete(), page.Width, height, 1, 1);
    }
}
