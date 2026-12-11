// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>The spelling of the time-zone offset in a PDF date (spec 27 FR-PDF-034).</summary>
internal enum PdfDateForm
{
    /// <summary>PDF 1.x (ISO 32000-1 section 7.9.4): the offset is <c>+HH'mm'</c>, with the closing apostrophe.</summary>
    Pdf1,

    /// <summary>PDF 2.0 (ISO 32000-2 section 7.9.4): the offset is <c>+HH'mm</c>, without the closing apostrophe.</summary>
    Pdf2,
}

/// <summary>
/// Formats PDF dates: <c>D:YYYYMMDDHHmmSS</c> followed by <c>Z</c> for an offset of zero or by the sign, the hours, an apostrophe and the
/// minutes of the offset (spec 27 FR-PDF-034). The Gregorian calendar, four-digit years and ASCII digits are used whatever the culture.
/// </summary>
/// <remarks>Fractions of a second are cut off, not rounded. The text is the content of a literal string; <see cref="PdfValueWriter.WriteDate"/> adds the parentheses.</remarks>
internal static class PdfDate
{
    /// <summary>The most bytes that <see cref="TryFormat"/> writes: <c>D:</c>, fourteen digits, the sign, two hour digits, an apostrophe, two minute digits and an apostrophe.</summary>
    public const int MaxLength = 2 + 14 + 1 + 2 + 1 + 2 + 1;

    /// <summary>Formats a date as ASCII bytes.</summary>
    /// <param name="value">The date and its offset from UTC.</param>
    /// <param name="form">The spelling of the offset.</param>
    /// <param name="destination">Receives the bytes; <see cref="MaxLength"/> bytes always suffice.</param>
    /// <param name="written">The number of bytes written, 0 when <paramref name="destination"/> is too short.</param>
    /// <returns><see langword="true"/> when the date fits; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="form"/> is not a defined value.</exception>
    public static bool TryFormat(DateTimeOffset value, PdfDateForm form, Span<byte> destination, out int written)
    {
        if (form is not (PdfDateForm.Pdf1 or PdfDateForm.Pdf2))
        {
            throw new ArgumentOutOfRangeException(nameof(form), form, "The date form is not defined.");
        }

        written = 0;
        if (destination.Length < MaxLength)
        {
            return false;
        }

        // DateTimeOffset components are proleptic Gregorian and independent of the culture; the year is 1 to 9999.
        int position = 0;
        destination[position++] = (byte)'D';
        destination[position++] = (byte)':';
        position = WriteDigits(destination, position, value.Year, 4);
        position = WriteDigits(destination, position, value.Month, 2);
        position = WriteDigits(destination, position, value.Day, 2);
        position = WriteDigits(destination, position, value.Hour, 2);
        position = WriteDigits(destination, position, value.Minute, 2);
        position = WriteDigits(destination, position, value.Second, 2);

        TimeSpan offset = value.Offset;
        if (offset == TimeSpan.Zero)
        {
            destination[position++] = (byte)'Z';
        }
        else
        {
            int totalMinutes = (int)(Math.Abs(offset.Ticks) / TimeSpan.TicksPerMinute);
            destination[position++] = offset < TimeSpan.Zero ? (byte)'-' : (byte)'+';
            position = WriteDigits(destination, position, totalMinutes / 60, 2);
            destination[position++] = (byte)'\'';
            position = WriteDigits(destination, position, totalMinutes % 60, 2);
            if (form == PdfDateForm.Pdf1)
            {
                destination[position++] = (byte)'\'';
            }
        }

        written = position;
        return true;
    }

    private static int WriteDigits(Span<byte> destination, int position, int value, int width)
    {
        for (int index = width - 1; index >= 0; index--)
        {
            destination[position + index] = (byte)('0' + (value % 10));
            value /= 10;
        }

        return position + width;
    }
}
