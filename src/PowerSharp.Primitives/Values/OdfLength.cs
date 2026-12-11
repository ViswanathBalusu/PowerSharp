// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The codec of ODF and CSS length strings, a decimal number followed by cm, mm, in, pt, pc or px (ODF 1.4 data type
/// <c>length</c>; FR-CORE-288). A pixel is 1/96 inch, 9,525 EMU. Formatting is
/// <see cref="InvariantFormat.TryFormatLength(Length, LengthUnit, int, Span{char}, out int)"/>.
/// </summary>
public static class OdfLength
{
    /// <summary>
    /// Parses an ODF or CSS length string into a <see cref="Length"/> with exact decimal arithmetic, rounded to the
    /// nearest EMU with ties away from zero (FR-CORE-288).
    /// </summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace between the number and the unit is not allowed.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: the ODF pattern <c>-?([0-9]+(\.[0-9]*)?|\.[0-9]+)</c> followed by a lower-case unit ("1.27cm", "96px", ".5in", "5.mm"). The value is rounded to the nearest EMU, ties away from zero; that rounding is not reported.</description></item>
    /// <item><description><see cref="ValueParseStatus.NonCanonical"/> (PS0412): CSS forms that the ODF pattern does not allow but readers tolerate: a leading '+' and an upper-case or mixed-case unit ("1.5CM").</description></item>
    /// <item><description><see cref="ValueParseStatus.Clamped"/> (PS0411): the value is outside the range of <see cref="long"/> EMU; the value is the nearest bound.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0410): a missing or unknown unit (including em, ex and %), whitespace before the unit, an exponent, and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace.</description></item>
    /// </list>
    /// </returns>
    public static ValueParseResult<Length> Parse(ReadOnlySpan<char> s)
    {
        if (s.Length > OoxmlValues.MaxNumericTextLength)
        {
            return ValueParseResult<Length>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<Length>.Empty();
        }

        if (!DecimalText.TryScan(text, out DecimalText number) || !TryGetUnitFactor(text.Slice(number.SuffixStart), out long factor, out bool lowerCase))
        {
            return ValueParseResult<Length>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        ScaledDecimal scaled = number.Scale(factor, 1);
        if (scaled.IsOverflow)
        {
            return new ValueParseResult<Length>(new Length(scaled.Value), ValueParseStatus.Clamped, ValueDiagnosticCodes.ValueClamped);
        }

        if (number.HasPlusSign || !lowerCase)
        {
            return new ValueParseResult<Length>(new Length(scaled.Value), ValueParseStatus.NonCanonical, ValueDiagnosticCodes.NonCanonicalValue);
        }

        return ValueParseResult<Length>.Ok(new Length(scaled.Value));
    }

    private static bool TryGetUnitFactor(ReadOnlySpan<char> suffix, out long factor, out bool lowerCase)
    {
        factor = 0;
        lowerCase = false;
        if (suffix.Length != 2)
        {
            return false;
        }

        char first = suffix[0];
        char second = suffix[1];
        lowerCase = !(first >= 'A' && first <= 'Z') && !(second >= 'A' && second <= 'Z');
        first = FoldAscii(first);
        second = FoldAscii(second);
        if (first == 'c' && second == 'm')
        {
            factor = Length.EmuPerCentimeter;
        }
        else if (first == 'm' && second == 'm')
        {
            factor = Length.EmuPerMillimeter;
        }
        else if (first == 'i' && second == 'n')
        {
            factor = Length.EmuPerInch;
        }
        else if (first == 'p' && second == 't')
        {
            factor = Length.EmuPerPoint;
        }
        else if (first == 'p' && second == 'c')
        {
            factor = Length.EmuPerPica;
        }
        else if (first == 'p' && second == 'x')
        {
            factor = Length.EmuPerPixelAt96Dpi;
        }
        else
        {
            return false;
        }

        return true;
    }

    // Folds only A-Z, so no culture (Turkish dotless i, Kelvin sign) can make another character match.
    private static char FoldAscii(char c)
    {
        return c >= 'A' && c <= 'Z' ? (char)(c + ('a' - 'A')) : c;
    }
}

public static partial class InvariantFormat
{
    /// <summary>
    /// Formats a length as an ODF or CSS length string in a caller-selected unit: the value in that unit with at most
    /// <paramref name="maxDecimals"/> decimals, ties away from zero, trailing zeros and a bare decimal point removed, and
    /// the lower-case unit ("1.27cm", "96px", "0pt") as UTF-16 text (FR-CORE-288).
    /// </summary>
    /// <param name="value">The length. A value that rounds to zero is written without a sign.</param>
    /// <param name="unit">The unit: <see cref="LengthUnit.Centimeter"/>, <see cref="LengthUnit.Millimeter"/>, <see cref="LengthUnit.Inch"/>, <see cref="LengthUnit.Point"/>, <see cref="LengthUnit.Pica"/> or <see cref="LengthUnit.Pixel"/> (1/96 inch).</param>
    /// <param name="maxDecimals">The largest number of decimals, 0 to 9; ODF writers use 4.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> is not one of the six units, or <paramref name="maxDecimals"/> is outside 0 to 9.</exception>
    public static bool TryFormatLength(Length value, LengthUnit unit, int maxDecimals, Span<char> destination, out int written)
    {
        Span<byte> text = stackalloc byte[UnitText.MaxLength];
        int length = FormatLength(value, unit, maxDecimals, text);
        return TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Formats a length as an ODF or CSS length string as UTF-8 text; see <see cref="TryFormatLength(Length, LengthUnit, int, Span{char}, out int)"/>.</summary>
    /// <param name="value">The length. A value that rounds to zero is written without a sign.</param>
    /// <param name="unit">The unit: centimeter, millimeter, inch, point, pica or pixel (1/96 inch).</param>
    /// <param name="maxDecimals">The largest number of decimals, 0 to 9; ODF writers use 4.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> is not one of the six units, or <paramref name="maxDecimals"/> is outside 0 to 9.</exception>
    public static bool TryFormatLength(Length value, LengthUnit unit, int maxDecimals, Span<byte> destination, out int written)
    {
        Span<byte> text = stackalloc byte[UnitText.MaxLength];
        int length = FormatLength(value, unit, maxDecimals, text);
        return TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    private static int FormatLength(Length value, LengthUnit unit, int maxDecimals, Span<byte> buffer)
    {
        if (maxDecimals < 0 || maxDecimals > UnitText.MaxDecimals)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDecimals), maxDecimals, "The decimal count must be between 0 and 9.");
        }

        switch (unit)
        {
            case LengthUnit.Centimeter:
                return UnitText.WriteQuotient(buffer, value.Emu, Length.EmuPerCentimeter, maxDecimals, "cm"u8);
            case LengthUnit.Millimeter:
                return UnitText.WriteQuotient(buffer, value.Emu, Length.EmuPerMillimeter, maxDecimals, "mm"u8);
            case LengthUnit.Inch:
                return UnitText.WriteQuotient(buffer, value.Emu, Length.EmuPerInch, maxDecimals, "in"u8);
            case LengthUnit.Point:
                return UnitText.WriteQuotient(buffer, value.Emu, Length.EmuPerPoint, maxDecimals, "pt"u8);
            case LengthUnit.Pica:
                return UnitText.WriteQuotient(buffer, value.Emu, Length.EmuPerPica, maxDecimals, "pc"u8);
            case LengthUnit.Pixel:
                return UnitText.WriteQuotient(buffer, value.Emu, Length.EmuPerPixelAt96Dpi, maxDecimals, "px"u8);
            default:
                throw new ArgumentOutOfRangeException(nameof(unit), unit, "An ODF length is written in cm, mm, in, pt, pc or px.");
        }
    }
}
