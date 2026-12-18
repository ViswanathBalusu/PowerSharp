// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Values;

/// <summary>
/// What the value parsers of ODF attributes share (SR-ODP-001 to SR-ODP-008): the report of an invalid value, the trimming of attribute text and the
/// integer arithmetic of the writers. Nothing here depends on the current culture.
/// </summary>
internal static class OdfValueSupport
{
    /// <summary>Reports an attribute value that could not be read (PS2308, once per part and attribute name).</summary>
    /// <param name="scope">The operation scope that receives the diagnostic.</param>
    /// <param name="attribute">The qualified attribute name, for example <c>svg:width</c>; it is the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> or <paramref name="attribute"/> is <see langword="null"/>.</exception>
    public static void ReportInvalid(OperationScope scope, string attribute, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(attribute);
        scope.Diagnostics.Report(DiagnosticDescriptors.InvalidAttributeValueIgnored, location, deduplicationKey: attribute);
    }

    /// <summary>Removes the XML white space (space, tab, carriage return, line feed) around a value, as the whitespace collapsing of the XML Schema token types does.</summary>
    /// <param name="text">The attribute text.</param>
    /// <returns>The text without leading and trailing white space.</returns>
    public static ReadOnlySpan<char> Trim(ReadOnlySpan<char> text)
    {
        int start = 0;
        int end = text.Length;
        while (start < end && IsXmlSpace(text[start]))
        {
            start++;
        }

        while (end > start && IsXmlSpace(text[end - 1]))
        {
            end--;
        }

        return text[start..end];
    }

    /// <summary>Divides and rounds to the nearest integer, ties away from zero.</summary>
    /// <param name="numerator">The dividend.</param>
    /// <param name="denominator">The divisor, greater than zero.</param>
    /// <returns>The rounded quotient.</returns>
    public static Int128 RoundDivide(Int128 numerator, Int128 denominator)
    {
        Int128 quotient = numerator / denominator;
        Int128 remainder = numerator % denominator;
        if (Int128.Abs(remainder) * 2 >= denominator)
        {
            quotient += numerator < 0 ? -1 : 1;
        }

        return quotient;
    }

    /// <summary>
    /// Writes a count of 10<sup>-<paramref name="decimals"/></sup> as a decimal number without trailing zeros, so 1500000 with 6 decimals is
    /// <c>1.5</c> and zero is <c>0</c> (never <c>-0</c>).
    /// </summary>
    /// <param name="scaled">The value times 10<sup>decimals</sup>.</param>
    /// <param name="decimals">The most decimals written, 0 to 9.</param>
    /// <returns>The number, culture-invariant.</returns>
    public static string FormatScaled(Int128 scaled, int decimals)
    {
        bool negative = scaled < 0;
        UInt128 magnitude = negative ? (UInt128)(-scaled) : (UInt128)scaled;
        UInt128 unit = OdfDecimal.PowerOfTen(decimals);
        UInt128 whole = magnitude / unit;
        UInt128 fraction = magnitude % unit;

        var text = new StringBuilder(24);
        if (negative)
        {
            text.Append('-');
        }

        text.Append(whole.ToString(CultureInfo.InvariantCulture));
        if (fraction != 0)
        {
            string digits = fraction.ToString("D" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture).TrimEnd('0');
            text.Append('.').Append(digits);
        }

        return text.ToString();
    }

    private static bool IsXmlSpace(char c)
    {
        return c is ' ' or '\t' or '\r' or '\n';
    }
}

/// <summary>
/// A decimal number as ODF writes lengths, angles, percentages and times, held exactly: a sign, up to 24 significant digits and the count of
/// fraction digits. Scaling it by an integer rounds half away from zero (SR-ODP-001).
/// </summary>
internal readonly struct OdfDecimal
{
    // 10^24 times the largest factor used (3.6e10 ticks per hour) stays far below the 3.4e38 of a UInt128, so no scaling overflows.
    private const int MaxSignificantDigits = 24;

    private static readonly UInt128[] s_powersOfTen = BuildPowersOfTen();

    private OdfDecimal(bool negative, UInt128 mantissa, int scale, int integerDigits)
    {
        IsNegative = negative;
        Mantissa = mantissa;
        Scale = scale;
        IntegerDigitCount = integerDigits;
    }

    /// <summary>Gets a value indicating whether the text began with a minus sign.</summary>
    public bool IsNegative { get; }

    /// <summary>Gets the digits as one integer, without the decimal point.</summary>
    public UInt128 Mantissa { get; }

    /// <summary>Gets the number of digits after the decimal point; the value is <see cref="Mantissa"/> divided by ten to this power.</summary>
    public int Scale { get; }

    /// <summary>Gets the number of digits before the decimal point.</summary>
    public int IntegerDigitCount { get; }

    /// <summary>Gets ten to the power <paramref name="exponent"/>.</summary>
    /// <param name="exponent">The exponent, 0 to 24.</param>
    /// <returns>The power.</returns>
    public static UInt128 PowerOfTen(int exponent)
    {
        return s_powersOfTen[exponent];
    }

    /// <summary>
    /// Reads a number from the start of the text. The loose form is the one of the ODF schema, <c>-?([0-9]+(\.[0-9]*)?|\.[0-9]+)</c>; the strict form is
    /// <c>[0-9]+(\.[0-9]+)?</c>, as the ISO 8601 and SMIL grammars have it.
    /// </summary>
    /// <param name="text">The text; the number is its prefix.</param>
    /// <param name="strict">Whether the strict form is read.</param>
    /// <param name="value">The number, when the method returns <see langword="true"/>.</param>
    /// <param name="consumed">The number of characters the number takes.</param>
    /// <returns><see langword="true"/> when the text starts with a number that has at most 24 significant digits and 24 fraction digits.</returns>
    public static bool TryScan(ReadOnlySpan<char> text, bool strict, out OdfDecimal value, out int consumed)
    {
        value = default;
        consumed = 0;
        int index = 0;
        bool negative = false;
        if (!strict && index < text.Length && text[index] == '-')
        {
            negative = true;
            index++;
        }

        UInt128 mantissa = 0;
        int significant = 0;
        int integerDigits = 0;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            if (!Append(ref mantissa, ref significant, text[index]))
            {
                return false;
            }

            integerDigits++;
            index++;
        }

        int scale = 0;
        bool hasPoint = index < text.Length && text[index] == '.';
        if (hasPoint)
        {
            index++;
            while (index < text.Length && char.IsAsciiDigit(text[index]))
            {
                if (scale == MaxSignificantDigits || !Append(ref mantissa, ref significant, text[index]))
                {
                    return false;
                }

                scale++;
                index++;
            }
        }

        if (strict)
        {
            if (integerDigits == 0 || (hasPoint && scale == 0))
            {
                return false;
            }
        }
        else if (integerDigits == 0 && scale == 0)
        {
            return false;
        }

        value = new OdfDecimal(negative, mantissa, scale, integerDigits);
        consumed = index;
        return true;
    }

    /// <summary>Multiplies by a whole factor and rounds to a whole number, ties away from zero.</summary>
    /// <param name="factor">The factor, at most 3.6e10.</param>
    /// <returns>The product rounded to an integer, with the sign of the text.</returns>
    public Int128 Scale128(ulong factor)
    {
        UInt128 numerator = Mantissa * factor;
        UInt128 divisor = s_powersOfTen[Scale];
        UInt128 quotient = numerator / divisor;
        UInt128 remainder = numerator - (quotient * divisor);
        if (remainder >= divisor - remainder)
        {
            quotient++;
        }

        var magnitude = (Int128)quotient;
        return IsNegative ? -magnitude : magnitude;
    }

    /// <summary>Multiplies by a whole factor and rounds to a whole number that must fit in 64 bits.</summary>
    /// <param name="factor">The factor, at most 3.6e10.</param>
    /// <param name="result">The rounded product, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the result fits in a <see cref="long"/>.</returns>
    public bool TryScale(ulong factor, out long result)
    {
        Int128 scaled = Scale128(factor);
        if (scaled < long.MinValue || scaled > long.MaxValue)
        {
            result = 0;
            return false;
        }

        result = (long)scaled;
        return true;
    }

    private static bool Append(ref UInt128 mantissa, ref int significant, char digit)
    {
        if (mantissa != 0 || digit != '0')
        {
            if (++significant > MaxSignificantDigits)
            {
                return false;
            }
        }

        mantissa = (mantissa * 10) + (uint)(digit - '0');
        return true;
    }

    private static UInt128[] BuildPowersOfTen()
    {
        var powers = new UInt128[MaxSignificantDigits + 1];
        powers[0] = 1;
        for (int i = 1; i < powers.Length; i++)
        {
            powers[i] = powers[i - 1] * 10;
        }

        return powers;
    }
}

/// <summary>
/// Numbers of ODF attributes (SR-ODP-007): parsed and written with the invariant culture, whatever the current culture is. A decimal comma, a
/// group separator, a non-ASCII digit, an infinity and a NaN are invalid.
/// </summary>
internal static class OdfNumber
{
    // A number of this many characters cannot be a finite double or a 64-bit integer; the cap keeps the check bounded.
    private const int MaxChars = 64;

    /// <summary>Parses an <c>xsd:double</c> that is a finite number: <c>[+-]?([0-9]+(\.[0-9]*)?|\.[0-9]+)([eE][+-]?[0-9]+)?</c>.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The number, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is a finite number.</returns>
    public static bool TryParseDouble(ReadOnlySpan<char> text, out double value)
    {
        value = 0;
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        if (body.Length is 0 or > MaxChars || !IsDoubleForm(body))
        {
            return false;
        }

        if (!double.TryParse(body, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out double parsed)
            || !double.IsFinite(parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    /// <summary>Parses an <c>xsd:integer</c> that fits in 32 bits: <c>[+-]?[0-9]+</c>.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The number, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is an integer that fits.</returns>
    public static bool TryParseInt32(ReadOnlySpan<char> text, out int value)
    {
        value = 0;
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        return body.Length is > 0 and <= MaxChars && IsIntegerForm(body) && int.TryParse(body, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Parses an <c>xsd:integer</c> that fits in 64 bits: <c>[+-]?[0-9]+</c>.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The number, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is an integer that fits.</returns>
    public static bool TryParseInt64(ReadOnlySpan<char> text, out long value)
    {
        value = 0;
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        return body.Length is > 0 and <= MaxChars && IsIntegerForm(body) && long.TryParse(body, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Reads a floating-point attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The number, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryReadDouble(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out double value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = 0;
        if (text is null)
        {
            return false;
        }

        if (TryParseDouble(text, out value))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>Reads a 32-bit integer attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The number, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryReadInt32(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out int value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = 0;
        if (text is null)
        {
            return false;
        }

        if (TryParseInt32(text, out value))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>Writes a finite double with the shortest text that reads back as the same number (a plain decimal, or one with an exponent for very large and very small numbers).</summary>
    /// <param name="value">The number.</param>
    /// <returns>The invariant text; negative zero is <c>0</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or an infinity.</exception>
    public static string Format(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "An ODF number is finite.");
        }

        return value == 0 ? "0" : value.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>Writes an integer.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The invariant text.</returns>
    public static string Format(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsIntegerForm(ReadOnlySpan<char> body)
    {
        int index = body[0] is '+' or '-' ? 1 : 0;
        if (index == body.Length)
        {
            return false;
        }

        for (; index < body.Length; index++)
        {
            if (!char.IsAsciiDigit(body[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDoubleForm(ReadOnlySpan<char> body)
    {
        int index = body[0] is '+' or '-' ? 1 : 0;
        int integerDigits = 0;
        while (index < body.Length && char.IsAsciiDigit(body[index]))
        {
            integerDigits++;
            index++;
        }

        int fractionDigits = 0;
        if (index < body.Length && body[index] == '.')
        {
            index++;
            while (index < body.Length && char.IsAsciiDigit(body[index]))
            {
                fractionDigits++;
                index++;
            }
        }

        if (integerDigits == 0 && fractionDigits == 0)
        {
            return false;
        }

        if (index < body.Length && body[index] is 'e' or 'E')
        {
            index++;
            if (index < body.Length && body[index] is '+' or '-')
            {
                index++;
            }

            int exponentDigits = 0;
            while (index < body.Length && char.IsAsciiDigit(body[index]))
            {
                exponentDigits++;
                index++;
            }

            if (exponentDigits == 0)
            {
                return false;
            }
        }

        return index == body.Length;
    }
}

/// <summary>Booleans of ODF attributes (SR-ODP-007): the <c>xsd:boolean</c> forms are read, <c>true</c> and <c>false</c> are written.</summary>
internal static class OdfBoolean
{
    /// <summary>Parses <c>true</c>, <c>false</c>, <c>1</c> or <c>0</c>, case-sensitively.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The boolean, or <see langword="false"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is one of the four forms.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out bool value)
    {
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        if (body.SequenceEqual("true") || body.SequenceEqual("1"))
        {
            value = true;
            return true;
        }

        value = false;
        return body.SequenceEqual("false") || body.SequenceEqual("0");
    }

    /// <summary>Reads a boolean attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The boolean, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryRead(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out bool value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = false;
        if (text is null)
        {
            return false;
        }

        if (TryParse(text, out value))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>Writes a boolean.</summary>
    /// <param name="value">The boolean.</param>
    /// <returns><c>true</c> or <c>false</c>.</returns>
    public static string Format(bool value)
    {
        return value ? "true" : "false";
    }
}

/// <summary>
/// Style and page names (SR-ODP-008). Names are compared as given, case-sensitively and without normalization. A name that is written is an
/// NCName: every character that an NCName cannot have is written as <c>_HH_</c>, the Unicode code point in at least two uppercase hexadecimal
/// digits, so <c>Heading 1</c> is <c>Heading_20_1</c>. An underscore that would begin such a sequence is itself written <c>_5F_</c>, so the
/// encoding never produces the same name for two different texts and <see cref="Decode"/> restores the text. The user-visible text goes in
/// <c>style:display-name</c> whenever it differs from the name.
/// </summary>
internal static class OdfName
{
    private const int MaxEscapeDigits = 6;

    /// <summary>Gets the comparer of style and page names: ordinal, so case matters and no normalization is applied.</summary>
    public static StringComparer Comparer => StringComparer.Ordinal;

    /// <summary>Tells whether two names are the same name.</summary>
    /// <param name="left">The first name.</param>
    /// <param name="right">The second name.</param>
    /// <returns><see langword="true"/> when the names are equal character by character.</returns>
    public static bool AreEqual(string? left, string? right)
    {
        return string.Equals(left, right, StringComparison.Ordinal);
    }

    /// <summary>Tells whether a text is an NCName (XML Namespaces 1.0 production 4).</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the text is not empty, starts with a name start character and has only name characters, none of them a colon.</returns>
    public static bool IsNCName(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        int index = 0;
        bool first = true;
        while (index < text.Length)
        {
            if (!TryReadCodePoint(text[index..], out int codePoint, out int used) || !(first ? IsNameStart(codePoint) : IsNameChar(codePoint)))
            {
                return false;
            }

            index += used;
            first = false;
        }

        return true;
    }

    /// <summary>Reads a style or page name attribute and reports PS2308 when it is empty.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="name">The name exactly as given (not trimmed), when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and not empty.</returns>
    public static bool TryRead(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out string name)
    {
        ArgumentNullException.ThrowIfNull(scope);
        name = string.Empty;
        if (text is null)
        {
            return false;
        }

        if (text.Length == 0)
        {
            OdfValueSupport.ReportInvalid(scope, attribute, location);
            return false;
        }

        name = text;
        return true;
    }

    /// <summary>Makes the NCName that is written as a style or page name for a user-visible text.</summary>
    /// <param name="userVisible">The name the user sees.</param>
    /// <param name="displayName">The value of <c>style:display-name</c>: <paramref name="userVisible"/> when it differs from the returned name, otherwise <see langword="null"/>.</param>
    /// <returns>The NCName; <paramref name="userVisible"/> itself when it already is one that no escape applies to.</returns>
    /// <exception cref="ArgumentException"><paramref name="userVisible"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="userVisible"/> is <see langword="null"/>.</exception>
    public static string Encode(string userVisible, out string? displayName)
    {
        ArgumentException.ThrowIfNullOrEmpty(userVisible);
        var encoded = new StringBuilder(userVisible.Length + 8);
        List<int>? underscores = null;
        int index = 0;
        bool first = true;
        while (index < userVisible.Length)
        {
            bool valid = TryReadCodePoint(userVisible.AsSpan(index), out int codePoint, out int used);
            if (!valid)
            {
                // A lone surrogate is escaped as the code unit it is.
                codePoint = userVisible[index];
                used = 1;
            }

            if (valid && (first ? IsNameStart(codePoint) : IsNameChar(codePoint)))
            {
                if (codePoint == '_')
                {
                    (underscores ??= []).Add(encoded.Length);
                }

                encoded.Append(userVisible, index, used);
            }
            else
            {
                AppendEscape(encoded, codePoint);
            }

            index += used;
            first = false;
        }

        if (underscores is not null)
        {
            for (int i = underscores.Count - 1; i >= 0; i--)
            {
                int position = underscores[i];
                if (BeginsEscape(encoded, position))
                {
                    encoded.Remove(position, 1).Insert(position, "_5F_");
                }
            }
        }

        string name = encoded.ToString();
        displayName = string.Equals(name, userVisible, StringComparison.Ordinal) ? null : userVisible;
        return name;
    }

    /// <summary>Restores the text of a name that <see cref="Encode"/> made; every <c>_HH_</c> sequence of two to six uppercase hexadecimal digits becomes its character.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public static string Decode(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.IndexOf('_', StringComparison.Ordinal) < 0)
        {
            return name;
        }

        var text = new StringBuilder(name.Length);
        int index = 0;
        while (index < name.Length)
        {
            if (name[index] == '_' && TryReadEscape(name, index, out int codePoint, out int length))
            {
                if (codePoint > 0xFFFF)
                {
                    text.Append(char.ConvertFromUtf32(codePoint));
                }
                else
                {
                    text.Append((char)codePoint);
                }

                index += length;
            }
            else
            {
                text.Append(name[index]);
                index++;
            }
        }

        return text.ToString();
    }

    private static void AppendEscape(StringBuilder text, int codePoint)
    {
        text.Append('_').Append(codePoint.ToString("X2", CultureInfo.InvariantCulture)).Append('_');
    }

    // The underscore at the position is followed by two to six uppercase hexadecimal digits and another underscore.
    private static bool BeginsEscape(StringBuilder text, int position)
    {
        int digits = 0;
        int index = position + 1;
        while (index < text.Length && digits <= MaxEscapeDigits && IsUpperHex(text[index]))
        {
            digits++;
            index++;
        }

        return digits is >= 2 and <= MaxEscapeDigits && index < text.Length && text[index] == '_';
    }

    private static bool TryReadEscape(string name, int position, out int codePoint, out int length)
    {
        codePoint = 0;
        length = 0;
        int digits = 0;
        int index = position + 1;
        int value = 0;
        while (index < name.Length && digits <= MaxEscapeDigits && IsUpperHex(name[index]))
        {
            value = (value << 4) | (name[index] <= '9' ? name[index] - '0' : name[index] - 'A' + 10);
            digits++;
            index++;
        }

        if (digits is < 2 or > MaxEscapeDigits || index >= name.Length || name[index] != '_' || value > 0x10FFFF)
        {
            return false;
        }

        codePoint = value;
        length = index + 1 - position;
        return true;
    }

    private static bool IsUpperHex(char c)
    {
        return c is (>= '0' and <= '9') or (>= 'A' and <= 'F');
    }

    // Reads the character at the start of the text: a scalar value, or false for a lone surrogate.
    private static bool TryReadCodePoint(ReadOnlySpan<char> text, out int codePoint, out int used)
    {
        if (Rune.DecodeFromUtf16(text, out Rune rune, out used) == OperationStatus.Done)
        {
            codePoint = rune.Value;
            return true;
        }

        codePoint = 0;
        used = 1;
        return false;
    }

    // NameStartChar of XML 1.0 (fifth edition) without the colon.
    private static bool IsNameStart(int c)
    {
        return c is (>= 'A' and <= 'Z') or '_' or (>= 'a' and <= 'z')
            or (>= 0xC0 and <= 0xD6) or (>= 0xD8 and <= 0xF6) or (>= 0xF8 and <= 0x2FF)
            or (>= 0x370 and <= 0x37D) or (>= 0x37F and <= 0x1FFF) or (>= 0x200C and <= 0x200D)
            or (>= 0x2070 and <= 0x218F) or (>= 0x2C00 and <= 0x2FEF) or (>= 0x3001 and <= 0xD7FF)
            or (>= 0xF900 and <= 0xFDCF) or (>= 0xFDF0 and <= 0xFFFD) or (>= 0x10000 and <= 0xEFFFF);
    }

    private static bool IsNameChar(int c)
    {
        return IsNameStart(c) || c is '-' or '.' or (>= '0' and <= '9') or 0xB7 or (>= 0x300 and <= 0x36F) or (>= 0x203F and <= 0x2040);
    }
}
