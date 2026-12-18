// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>
/// A PDF date (ISO 32000-2 section 7.9.4, spec 31 FR-IMP-027): <c>D:YYYYMMDDHHmmSSOHH'mm</c>, in which everything after the year is optional.
/// </summary>
/// <remarks>
/// <para>
/// The parts that are absent take their defaults: month and day 01, hour, minute and second 00. <c>O</c> is <c>Z</c> (universal time), <c>+</c> or
/// <c>-</c>, followed by the hours and minutes of the offset; an offset whose hours or minutes are absent counts them as 00. A date without <c>O</c> says
/// nothing about its relation to universal time; section 7.9.4 of PDF 2.0 reads it as universal time, so <see cref="Value"/> has the offset zero and
/// <see cref="HasOffset"/> is <see langword="false"/>.
/// </para>
/// <para>
/// Tolerated with PS3104: a missing <c>D:</c> prefix, a missing apostrophe between the hours and minutes of the offset, white space around the date, the
/// second 60 (read as 59), <c>Z</c> followed by an offset (read as universal time), and an offset of more than 14 hours or one that would move the date
/// outside the range of <see cref="DateTimeOffset"/> (dropped). The trailing apostrophe of PDF 1.7 (<c>HH'mm'</c>) is conforming. Anything else (a year
/// that is not four digits, a part with one digit, a month, day, hour or minute out of range, other characters) makes the date unparseable: it is null with
/// PS3104.
/// </para>
/// </remarks>
/// <param name="Value">The date and time, with its offset from universal time.</param>
/// <param name="HasOffset"><see langword="true"/> when the date gave its relation to universal time (<c>Z</c>, <c>+</c> or <c>-</c>).</param>
internal readonly record struct PdfDate(DateTimeOffset Value, bool HasOffset)
{
    private const int MaxOffsetMinutes = 14 * 60;

    /// <summary>Parses a date.</summary>
    /// <param name="text">The text of the date string.</param>
    /// <param name="date">The date, when it could be parsed.</param>
    /// <param name="recovered"><see langword="true"/> when the date was not well formed: unparseable, or parsed with one of the tolerances of the remarks.</param>
    /// <returns><see langword="true"/> when the text is a date.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out PdfDate date, out bool recovered)
    {
        date = default;
        recovered = false;
        ReadOnlySpan<char> trimmed = text.Trim(" \t\r\n\f\0");
        recovered |= trimmed.Length != text.Length;
        if (trimmed.StartsWith("D:", StringComparison.Ordinal))
        {
            trimmed = trimmed.Slice(2);
        }
        else
        {
            recovered = true;
        }

        var reader = new Reader(trimmed);
        if (!reader.TryDigits(4, out int year) || year < 1)
        {
            recovered = true;
            return false;
        }

        // Each part is present only when the ones before it are; a part with one digit is not a part.
        bool parts = reader.TryOptionalPair(out int month, 1)
            & reader.TryOptionalPair(out int day, 1)
            & reader.TryOptionalPair(out int hour, 0)
            & reader.TryOptionalPair(out int minute, 0)
            & reader.TryOptionalPair(out int second, 0);
        if (!parts || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59 || second > 60)
        {
            recovered = true;
            return false;
        }

        if (second == 60)
        {
            // A leap second has no DateTime; the last second of the minute stands for it.
            second = 59;
            recovered = true;
        }

        bool hasOffset = false;
        int offsetMinutes = 0;
        if (!reader.IsAtEnd)
        {
            char sign = reader.Next();
            if (sign is not ('Z' or '+' or '-'))
            {
                recovered = true;
                return false;
            }

            hasOffset = true;
            int offsetMinute = 0;
            if (!reader.TryOptionalPair(out int offsetHours, 0))
            {
                recovered = true;
                return false;
            }

            if (!reader.IsAtEnd)
            {
                // HH'mm (PDF 2.0) or HH'mm' (PDF 1.7); a missing apostrophe is tolerated.
                if (!reader.TrySkip('\''))
                {
                    recovered = true;
                }

                if (!reader.TryOptionalPair(out offsetMinute, 0))
                {
                    recovered = true;
                    return false;
                }

                _ = reader.TrySkip('\'');
            }

            if (!reader.IsAtEnd || offsetHours > 23 || offsetMinute > 59)
            {
                recovered = true;
                return false;
            }

            if (sign == 'Z')
            {
                // Z with an offset after it: universal time wins.
                recovered |= offsetHours != 0 || offsetMinute != 0;
            }
            else
            {
                offsetMinutes = ((offsetHours * 60) + offsetMinute) * (sign == '-' ? -1 : 1);
            }
        }

        var local = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
        if (Math.Abs(offsetMinutes) > MaxOffsetMinutes || !FitsInRange(local, offsetMinutes))
        {
            recovered = true;
            hasOffset = false;
            offsetMinutes = 0;
        }

        date = new PdfDate(new DateTimeOffset(local, TimeSpan.FromMinutes(offsetMinutes)), hasOffset);
        return true;
    }

    /// <summary>Parses a date and reports PS3104 to an aggregator when it was not well formed or not a date.</summary>
    /// <param name="text">The text of the date string.</param>
    /// <param name="diagnostics">The aggregator of the unit, or <see langword="null"/>.</param>
    /// <returns>The date, or <see langword="null"/> when the text is not a date.</returns>
    public static PdfDate? Parse(ReadOnlySpan<char> text, ImportDiagnosticAggregator? diagnostics)
    {
        bool parsed = TryParse(text, out PdfDate date, out bool recovered);
        if (recovered)
        {
            diagnostics?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return parsed ? date : null;
    }

    /// <summary>
    /// Parses a date string object: its bytes are read as a text string first (<see cref="PdfTextString"/>), because producers also write dates in UTF-16,
    /// and PS3104 is reported once when the string or the date was not well formed or not a date.
    /// </summary>
    /// <param name="value">The string.</param>
    /// <param name="diagnostics">The aggregator of the unit, or <see langword="null"/>.</param>
    /// <returns>The date, or <see langword="null"/> when the string is not a date.</returns>
    public static PdfDate? Parse(PdfString value, ImportDiagnosticAggregator? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = PdfTextString.Decode(value.Bytes);
        bool parsed = TryParse(text.Text, out PdfDate date, out bool recovered);
        if (recovered || text.IsRecovered)
        {
            diagnostics?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return parsed ? date : null;
    }

    /// <summary>Writes the date in the form of PDF 2.0, every part present: <c>D:YYYYMMDDHHmmSS</c>, then <c>Z</c> or <c>+HH'mm</c> when it has an offset.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        string text = "D:" + Value.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        if (!HasOffset)
        {
            return text;
        }

        TimeSpan offset = Value.Offset;
        if (offset == TimeSpan.Zero)
        {
            return text + "Z";
        }

        TimeSpan magnitude = offset.Duration();
        return text + (offset < TimeSpan.Zero ? "-" : "+") + magnitude.Hours.ToString("00", CultureInfo.InvariantCulture) + "'"
            + magnitude.Minutes.ToString("00", CultureInfo.InvariantCulture);
    }

    // The universal time of a local time and an offset must be a DateTime too, or DateTimeOffset rejects the pair.
    private static bool FitsInRange(DateTime local, int offsetMinutes)
    {
        long utc = local.Ticks - (offsetMinutes * TimeSpan.TicksPerMinute);
        return utc >= DateTime.MinValue.Ticks && utc <= DateTime.MaxValue.Ticks;
    }

    // Reads the digits and signs of a date from left to right.
    private ref struct Reader
    {
        private readonly ReadOnlySpan<char> _text;
        private int _position;

        public Reader(ReadOnlySpan<char> text)
        {
            _text = text;
        }

        public readonly bool IsAtEnd => _position >= _text.Length;

        public char Next()
        {
            return _text[_position++];
        }

        public bool TrySkip(char value)
        {
            if (_position < _text.Length && _text[_position] == value)
            {
                _position++;
                return true;
            }

            return false;
        }

        public bool TryDigits(int count, out int value)
        {
            value = 0;
            if (_text.Length - _position < count)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                char digit = _text[_position + i];
                if (!char.IsAsciiDigit(digit))
                {
                    return false;
                }

                value = (value * 10) + (digit - '0');
            }

            _position += count;
            return true;
        }

        // A part of two digits when the next character is a digit, the default when it is not; false for a single digit.
        public bool TryOptionalPair(out int value, int absent)
        {
            if (IsAtEnd || !char.IsAsciiDigit(_text[_position]))
            {
                value = absent;
                return true;
            }

            return TryDigits(2, out value);
        }
    }
}
