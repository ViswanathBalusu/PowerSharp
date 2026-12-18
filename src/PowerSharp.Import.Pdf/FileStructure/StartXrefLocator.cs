// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.FileStructure;

/// <summary>
/// The <c>startxref</c> of a PDF file as <see cref="StartXrefLocator"/> found it: where the keyword is and the offset of the newest cross-reference section
/// that it states.
/// </summary>
/// <param name="Offset">
/// The offset in the file that follows the keyword: the <c>xref</c> keyword of a table or the object header of a cross-reference stream. It is within the
/// file; whether anything is there is for the cross-reference reader to find out.
/// </param>
/// <param name="KeywordOffset">The offset of the first byte of the <c>startxref</c> keyword.</param>
/// <param name="BeyondFinalWindow"><see langword="true"/> when the keyword starts before the final 1,024 bytes of the file, where the standard puts it.</param>
internal readonly record struct PdfStartXref(long Offset, long KeywordOffset, bool BeyondFinalWindow);

/// <summary>
/// Finds the last <c>startxref</c> of a PDF file (ISO 32000-2 section 7.5.5, spec 31 FR-IMP-040): a conforming file ends with the keyword, the byte offset
/// of its newest cross-reference section and <c>%%EOF</c>, and readers start there.
/// </summary>
/// <remarks>
/// <para>
/// The keyword is searched in the final <see cref="FinalWindowBytes"/> bytes of the file. When it is absent there (a producer appended padding or
/// garbage after <c>%%EOF</c>), the search goes further back, up to <see cref="PdfImportLimits.MaxTrailerScanBytes"/> bytes from the end, and the
/// result is reported as PS3104 and marked <see cref="PdfStartXref.BeyondFinalWindow"/>. A limit below <see cref="FinalWindowBytes"/> does not
/// shorten the first window, which the standard prescribes. Beyond that limit the keyword is not looked for at all: the file is then repaired by
/// scanning it (FR-IMP-050), as it is when the keyword is absent.
/// </para>
/// <para>
/// Only the last <c>startxref</c> counts. When it is not followed by a readable non-negative number that lies inside the file, the method returns
/// <see langword="false"/> and does not fall back to an earlier one: in an incrementally updated file the earlier keyword names an older section, and
/// reading it would drop the newest changes without a sign. The caller repairs the file instead, and reports PS3101 (spec 31 section 6.2); this class
/// reports nothing in that case. The offset is returned as the file states it: a file with bytes before <c>%PDF-</c> may state offsets relative to the
/// header (<see cref="PdfHeader.Offset"/>), which the caller tries when the section is not at the stated offset.
/// </para>
/// </remarks>
internal static class StartXrefLocator
{
    /// <summary>The number of bytes at the end of a file in which <c>startxref</c> must start (ISO 32000-2 section 7.5.5; spec 31 FR-IMP-040).</summary>
    public const int FinalWindowBytes = 1024;

    // The most digits of the offset: a file offset fits 19 decimal digits of a long, and more are not a file offset.
    private const int MaxOffsetDigits = 19;

    private static ReadOnlySpan<byte> Keyword => "startxref"u8;

    /// <summary>Finds the last <c>startxref</c> and the offset after it.</summary>
    /// <param name="file">The whole file.</param>
    /// <param name="limits">The limits of the import (<see cref="PdfImportLimits.MaxTrailerScanBytes"/>), or <see langword="null"/> for the defaults.</param>
    /// <param name="diagnostics">The aggregator that receives PS3104 for a keyword that is not in the final window, or <see langword="null"/>.</param>
    /// <param name="result">The keyword and its offset, when the method returns <see langword="true"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the last <c>startxref</c> within the scan limit is followed by an offset inside the file; <see langword="false"/> when
    /// there is none, or its offset is missing, too large for a file offset or not inside the file.
    /// </returns>
    public static bool TryFind(ReadOnlySpan<byte> file, PdfImportLimits? limits, ImportDiagnosticAggregator? diagnostics, out PdfStartXref result)
    {
        result = default;
        long scanLimit = Math.Max(FinalWindowBytes, (limits ?? PdfImportLimits.Default).MaxTrailerScanBytes);
        int windowStart = (int)Math.Max(0, file.Length - scanLimit);
        int keyword = file.Slice(windowStart).LastIndexOf(Keyword);
        if (keyword < 0)
        {
            return false;
        }

        keyword += windowStart;
        if (!TryReadOffset(file, keyword + Keyword.Length, out long offset) || offset >= file.Length)
        {
            return false;
        }

        bool beyond = keyword < file.Length - FinalWindowBytes;
        if (beyond)
        {
            diagnostics?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        result = new PdfStartXref(offset, keyword, beyond);
        return true;
    }

    // White space, then decimal digits; the number ends at the first other byte, which may be anything (end of line, %%EOF, junk).
    private static bool TryReadOffset(ReadOnlySpan<byte> file, int position, out long offset)
    {
        offset = 0;
        while (position < file.Length && PdfLexer.IsWhiteSpace(file[position]))
        {
            position++;
        }

        int digits = 0;
        while (position < file.Length && file[position] is >= (byte)'0' and <= (byte)'9')
        {
            if (++digits > MaxOffsetDigits)
            {
                return false;
            }

            int digit = file[position] - (byte)'0';
            if (offset > (long.MaxValue - digit) / 10)
            {
                return false;
            }

            offset = (offset * 10) + digit;
            position++;
        }

        return digits > 0;
    }
}
