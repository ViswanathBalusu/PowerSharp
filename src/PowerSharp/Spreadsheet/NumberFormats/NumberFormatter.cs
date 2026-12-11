// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Formats values with a <see cref="NumberFormatCode"/> as Excel does (spec 16 sections 3.17 and 6.13, FR-CHM-362, FR-CHM-371,
/// IR-CHM-006). The methods are pure and safe for concurrent use. They never read the host culture or time zone: separators come
/// from <see cref="NumberFormatContext.Culture"/>. The <c>TryFormat</c> overloads write into a caller-supplied buffer without
/// allocating.
/// </summary>
/// <remarks>
/// A text value uses the text section of the code and otherwise shows unchanged. A number uses the section that spec 16 section
/// 6.13.3 selects. A number that no conditional section accepts, and a number that is not finite (which no workbook holds),
/// shows as <c>General</c> with <see cref="FormattedValue.Overflow"/> set. The overloads for <c>CellValue</c> and
/// <c>ChartValue</c> of section 3.17 follow when those types exist; they call the overloads of this class.
/// </remarks>
public static class NumberFormatter
{
    // The text of a result is built in a buffer on the stack when it fits, and in an exactly sized array otherwise.
    private const int StackBufferLength = 256;

    /// <summary>Formats a number.</summary>
    /// <param name="value">The number. The section is chosen from the unrounded value.</param>
    /// <param name="code">The format code.</param>
    /// <param name="context">The context: culture, date system and General mode.</param>
    /// <returns>The text, the color of the section, <see cref="FormattedValue.IsNumber"/> set and <see cref="FormattedValue.Overflow"/> when no section applies.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    public static FormattedValue Format(double value, NumberFormatCode code, NumberFormatContext context)
    {
        ValidateArguments(code, context);
        Span<char> buffer = stackalloc char[StackBufferLength];
        var writer = new CharWriter(buffer);
        FormatNumber(value, code, context, ref writer, out NumberFormatColor? color, out bool overflow);
        if (writer.Fits)
        {
            return new FormattedValue(new string(buffer[..writer.Length]), color, true, overflow);
        }

        char[] large = new char[writer.Length];
        writer = new CharWriter(large);
        FormatNumber(value, code, context, ref writer, out color, out overflow);
        return new FormattedValue(new string(large), color, true, overflow);
    }

    /// <summary>Formats a number into a buffer.</summary>
    /// <param name="value">The number.</param>
    /// <param name="code">The format code.</param>
    /// <param name="context">The context.</param>
    /// <param name="destination">The buffer that receives the text.</param>
    /// <param name="charsWritten">The number of characters written, 0 when the buffer is too small.</param>
    /// <returns><see langword="true"/> when the text fits <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    public static bool TryFormat(double value, NumberFormatCode code, NumberFormatContext context, Span<char> destination, out int charsWritten)
    {
        return TryFormat(value, code, context, destination, out charsWritten, out _, out _);
    }

    /// <summary>Formats a number into a buffer and reports the color of the section and whether it overflowed.</summary>
    /// <param name="value">The number.</param>
    /// <param name="code">The format code.</param>
    /// <param name="context">The context.</param>
    /// <param name="destination">The buffer that receives the text.</param>
    /// <param name="charsWritten">The number of characters written, 0 when the buffer is too small.</param>
    /// <param name="color">The color of the section, or <see langword="null"/>.</param>
    /// <param name="overflow"><see langword="true"/> when no section applies and the text is the number as <c>General</c> (see <see cref="FormattedValue.Overflow"/>).</param>
    /// <returns><see langword="true"/> when the text fits <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    public static bool TryFormat(
        double value,
        NumberFormatCode code,
        NumberFormatContext context,
        Span<char> destination,
        out int charsWritten,
        out NumberFormatColor? color,
        out bool overflow)
    {
        ValidateArguments(code, context);
        var writer = new CharWriter(destination);
        FormatNumber(value, code, context, ref writer, out color, out overflow);
        charsWritten = writer.Fits ? writer.Length : 0;
        return writer.Fits;
    }

    /// <summary>Formats a text value into a buffer: the text section applies, and a code without one shows the text unchanged.</summary>
    /// <param name="text">The text.</param>
    /// <param name="code">The format code.</param>
    /// <param name="context">The context.</param>
    /// <param name="destination">The buffer that receives the text.</param>
    /// <param name="charsWritten">The number of characters written, 0 when the buffer is too small.</param>
    /// <returns><see langword="true"/> when the text fits <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    public static bool TryFormat(ReadOnlySpan<char> text, NumberFormatCode code, NumberFormatContext context, Span<char> destination, out int charsWritten)
    {
        return TryFormat(text, code, context, destination, out charsWritten, out _);
    }

    /// <summary>Formats a text value into a buffer and reports the color of the text section.</summary>
    /// <param name="text">The text.</param>
    /// <param name="code">The format code.</param>
    /// <param name="context">The context.</param>
    /// <param name="destination">The buffer that receives the text.</param>
    /// <param name="charsWritten">The number of characters written, 0 when the buffer is too small.</param>
    /// <param name="color">The color of the text section, or <see langword="null"/> when the code has no text section or the section has no color.</param>
    /// <returns><see langword="true"/> when the text fits <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    public static bool TryFormat(
        ReadOnlySpan<char> text,
        NumberFormatCode code,
        NumberFormatContext context,
        Span<char> destination,
        out int charsWritten,
        out NumberFormatColor? color)
    {
        ValidateArguments(code, context);
        var writer = new CharWriter(destination);
        FormatText(text, code, ref writer, out color);
        charsWritten = writer.Fits ? writer.Length : 0;
        return writer.Fits;
    }

    /// <summary>Formats a text value (the <c>CellValue</c> and <c>ChartValue</c> overloads call this).</summary>
    /// <param name="text">The text, or <see langword="null"/> for an empty value.</param>
    /// <param name="code">The format code.</param>
    /// <param name="context">The context.</param>
    /// <returns>The text; <see cref="FormattedValue.IsNumber"/> is <see langword="false"/>.</returns>
    internal static FormattedValue FormatText(string? text, NumberFormatCode code, NumberFormatContext context)
    {
        ValidateArguments(code, context);
        ReadOnlySpan<char> source = text.AsSpan();
        Span<char> buffer = stackalloc char[StackBufferLength];
        var writer = new CharWriter(buffer);
        FormatText(source, code, ref writer, out NumberFormatColor? color);
        if (writer.Fits)
        {
            return new FormattedValue(new string(buffer[..writer.Length]), color, false, false);
        }

        char[] large = new char[writer.Length];
        writer = new CharWriter(large);
        FormatText(source, code, ref writer, out color);
        return new FormattedValue(new string(large), color, false, false);
    }

    /// <summary>Formats a boolean: <c>TRUE</c> or <c>FALSE</c>, without a section (spec 16 section 6.13.3, rule 1).</summary>
    /// <param name="value">The boolean.</param>
    /// <returns>The text; <see cref="FormattedValue.IsNumber"/> is <see langword="false"/>.</returns>
    internal static FormattedValue FormatBoolean(bool value)
    {
        return new FormattedValue(GeneralFormatter.FormatBoolean(value), null, false, false);
    }

    /// <summary>Formats an error value: its literal, without a section (spec 16 section 6.13.3, rule 1).</summary>
    /// <param name="literal">The error literal, such as <c>#N/A</c>.</param>
    /// <returns>The text; <see cref="FormattedValue.IsNumber"/> is <see langword="false"/>.</returns>
    internal static FormattedValue FormatError(string literal)
    {
        return new FormattedValue(GeneralFormatter.FormatError(literal), null, false, false);
    }

    private static void ValidateArguments(NumberFormatCode code, NumberFormatContext context)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Culture);
    }

    private static void FormatNumber(
        double value,
        NumberFormatCode code,
        NumberFormatContext context,
        ref CharWriter writer,
        out NumberFormatColor? color,
        out bool overflow)
    {
        color = null;
        if (!double.IsFinite(value))
        {
            // A workbook cannot hold NaN or an infinity; the engine shows the error literal of the General format.
            writer.Write(GeneralFormatter.NotFinite);
            overflow = true;
            return;
        }

        SectionSelection selection = SectionSelector.Select(code, value);
        if (selection.Section is not { } section)
        {
            NumericSectionFormatter.WriteGeneral(Math.Abs(value), value < 0, context, ref writer);
            overflow = true;
            return;
        }

        if (section.Kind == NumberFormatSectionKind.DateTime && !DateTimeSectionFormatter.Accepts(section, value, context.DateSystem))
        {
            // A serial below 0 or outside the date system (section 6.13.9, step 1) shows as General, like a value that no section accepts.
            NumericSectionFormatter.WriteGeneral(Math.Abs(value), value < 0, context, ref writer);
            overflow = true;
            return;
        }

        overflow = false;
        if (section.ColorNumber is { } number)
        {
            color = new NumberFormatColor(number);
        }

        bool negative = value < 0 && !selection.SuppressSign;
        NumericSectionFormatter.Write(section, Math.Abs(value), negative, context, ref writer);
    }

    private static void FormatText(ReadOnlySpan<char> text, NumberFormatCode code, ref CharWriter writer, out NumberFormatColor? color)
    {
        color = null;
        if (code.TextSection is not { } section)
        {
            writer.Write(text);
            return;
        }

        if (section.ColorNumber is { } number)
        {
            color = new NumberFormatColor(number);
        }

        foreach (NumberFormatToken token in section.Tokens)
        {
            switch (token.Kind)
            {
                case NumberFormatTokenKind.TextValue:
                case NumberFormatTokenKind.General:
                    writer.Write(text);
                    break;
                case NumberFormatTokenKind.Literal:
                case NumberFormatTokenKind.Locale when token.Char == '\0':
                    writer.Write(token.Text.AsSpan());
                    break;
                case NumberFormatTokenKind.Percent:
                    writer.Write('%');
                    break;
                default:
                    break;
            }
        }
    }
}
