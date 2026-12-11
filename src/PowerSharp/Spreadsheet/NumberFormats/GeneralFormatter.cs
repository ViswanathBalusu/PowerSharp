// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The <c>General</c> number format (spec 16 section 6.13.7, FR-CHM-366). Text shows unchanged, booleans as <c>TRUE</c> and
/// <c>FALSE</c> and errors as their literals. Numbers are rounded to 15 significant digits (<see cref="DecimalDigits"/>) and then
/// shown by one of two modes. <see cref="GeneralFormatMode.Chart"/> keeps at most 10 significant digits and shows fixed notation for
/// exponents from −5 to 9. <see cref="GeneralFormatMode.Cell"/> follows Excel's 11-character rule for a cell of standard width: fixed
/// notation when it fits and shows at least as many significant digits as the scientific form. Both modes switch to scientific
/// notation with at most 6 mantissa digits and an exponent of at least two digits, and both remove trailing zeros. The thresholds
/// are calibrated against Excel cells and PowerPoint chart labels (open question 13 of spec 16).
/// </summary>
/// <remarks>
/// Decisions where the chapter is silent: the exponent is read after rounding to the mode's digits, so 9,999,999,999.5 in Chart mode
/// rounds to 10,000,000,000 and shows as <c>1E+10</c>, as the value 10,000,000,000 itself does; a number that is not finite
/// (which no workbook can hold) shows as <c>#NUM!</c>. The minus sign is not counted by the width of Cell mode.
/// </remarks>
internal static class GeneralFormatter
{
    /// <summary>The largest number of characters any <see cref="TryFormat(double, GeneralFormatMode, Span{char}, out int)"/> result has.</summary>
    internal const int MaxLength = 24;

    /// <summary>The text shown for a number that is not finite.</summary>
    internal const string NotFinite = "#NUM!";

    private const int CellWidth = 11;
    private const int ChartDigits = 10;
    private const int ChartLowestFixedExponent = -5;
    private const int ChartHighestFixedExponent = 9;
    private const int ScientificDigits = 6;

    /// <summary>Formats a number.</summary>
    /// <param name="value">The number.</param>
    /// <param name="mode">The mode of the context.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    public static string Format(double value, GeneralFormatMode mode)
    {
        Span<char> buffer = stackalloc char[MaxLength];
        int length = Write(value, mode, buffer);
        return new string(buffer[..length]);
    }

    /// <summary>Formats a number into a buffer.</summary>
    /// <param name="value">The number.</param>
    /// <param name="mode">The mode of the context.</param>
    /// <param name="destination">The buffer. <see cref="MaxLength"/> characters always suffice.</param>
    /// <param name="charsWritten">The number of characters written, 0 when the buffer is too small.</param>
    /// <returns><see langword="true"/> when the text fits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    public static bool TryFormat(double value, GeneralFormatMode mode, Span<char> destination, out int charsWritten)
    {
        Span<char> buffer = stackalloc char[MaxLength];
        int length = Write(value, mode, buffer);
        if (length > destination.Length)
        {
            charsWritten = 0;
            return false;
        }

        buffer[..length].CopyTo(destination);
        charsWritten = length;
        return true;
    }

    /// <summary>Formats a text value: it shows unchanged.</summary>
    /// <param name="text">The text, or <see langword="null"/> for an empty value.</param>
    /// <returns>The text, or an empty string.</returns>
    public static string FormatText(string? text)
    {
        return text ?? string.Empty;
    }

    /// <summary>Formats a boolean.</summary>
    /// <param name="value">The boolean.</param>
    /// <returns><c>TRUE</c> or <c>FALSE</c>.</returns>
    public static string FormatBoolean(bool value)
    {
        return value ? "TRUE" : "FALSE";
    }

    /// <summary>Formats an error value: it shows as its literal, such as <c>#N/A</c>.</summary>
    /// <param name="literal">The error literal.</param>
    /// <returns>The literal.</returns>
    public static string FormatError(string literal)
    {
        ArgumentNullException.ThrowIfNull(literal);
        return literal;
    }

    private static int Write(double value, GeneralFormatMode mode, Span<char> buffer)
    {
        if (mode is not (GeneralFormatMode.Chart or GeneralFormatMode.Cell))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The General mode is not defined.");
        }

        if (!double.IsFinite(value))
        {
            NotFinite.AsSpan().CopyTo(buffer);
            return NotFinite.Length;
        }

        var digits = DecimalDigits.FromDouble(value);
        if (digits.IsZero)
        {
            buffer[0] = '0';
            return 1;
        }

        int length = 0;
        if (digits.IsNegative)
        {
            buffer[length++] = '-';
        }

        return length + (mode == GeneralFormatMode.Chart ? WriteChart(digits, buffer[length..]) : WriteCell(digits, buffer[length..]));
    }

    private static int WriteChart(DecimalDigits digits, Span<char> buffer)
    {
        DecimalDigits rounded = digits.RoundToSignificant(ChartDigits);
        if (rounded.Exponent >= ChartLowestFixedExponent && rounded.Exponent <= ChartHighestFixedExponent)
        {
            return WriteFixed(rounded, buffer);
        }

        return WriteScientific(digits.RoundToSignificant(ScientificDigits), buffer);
    }

    private static int WriteCell(DecimalDigits digits, Span<char> buffer)
    {
        // The scientific form: six mantissa digits, fewer when a three-digit exponent leaves no room for them in the width.
        DecimalDigits scientific = digits.RoundToSignificant(ScientificDigits);
        if (Math.Abs(scientific.Exponent) >= 100)
        {
            scientific = digits.RoundToSignificant(ScientificDigits - 1);
        }

        // The fixed form: all the places that the width leaves, below the integer digits.
        int integerDigits = digits.Exponent + 1;
        int decimals = integerDigits > 0 ? Math.Max(0, CellWidth - integerDigits - 1) : CellWidth - 2;
        bool fits = integerDigits <= CellWidth;
        DecimalDigits fixedForm = default;
        if (fits)
        {
            fixedForm = digits.RoundToDecimals(decimals);
            fits = !fixedForm.IsZero && fixedForm.Exponent + 1 <= CellWidth;
        }

        if (fits && fixedForm.TrimmedDigitCount >= scientific.TrimmedDigitCount)
        {
            return WriteFixed(fixedForm, buffer);
        }

        return WriteScientific(scientific, buffer);
    }

    private static int WriteFixed(DecimalDigits digits, Span<char> buffer)
    {
        int length = 0;
        int lowest = Math.Min(digits.LowestPosition, 0);
        for (int position = Math.Max(digits.Exponent, 0); position >= lowest; position--)
        {
            if (position == -1)
            {
                buffer[length++] = '.';
            }

            buffer[length++] = (char)('0' + digits.DigitAt(position));
        }

        return length;
    }

    private static int WriteScientific(DecimalDigits digits, Span<char> buffer)
    {
        int length = 0;
        buffer[length++] = (char)('0' + digits.DigitAt(digits.Exponent));
        if (digits.TrimmedDigitCount > 1)
        {
            buffer[length++] = '.';
            for (int position = digits.Exponent - 1; position >= digits.LowestPosition; position--)
            {
                buffer[length++] = (char)('0' + digits.DigitAt(position));
            }
        }

        buffer[length++] = 'E';
        int exponent = digits.Exponent;
        buffer[length++] = exponent < 0 ? '-' : '+';
        exponent = Math.Abs(exponent);
        if (exponent >= 100)
        {
            buffer[length++] = (char)('0' + (exponent / 100));
        }

        buffer[length++] = (char)('0' + (exponent / 10 % 10));
        buffer[length++] = (char)('0' + (exponent % 10));
        return length;
    }
}
