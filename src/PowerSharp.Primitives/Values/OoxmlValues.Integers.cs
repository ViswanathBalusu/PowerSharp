// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The codecs for the simple types of ECMA-376 and XML Schema (spec 04 sections 4.11 to 4.13). Every method takes the
/// text of an attribute or element, applies the <c>whiteSpace</c> facet of its type (FR-CORE-230), never throws on
/// malformed text, and returns a <see cref="ValueParseResult{T}"/> that carries the status and the diagnostic code
/// the reader reports (FR-CORE-231).
/// </summary>
/// <remarks>
/// This is a partial class: each family of codecs lives in its own file. The numeric codecs reject texts longer than
/// <see cref="MaxNumericTextLength"/> characters without scanning them (FR-CORE-239) and run in linear time (FR-CORE-340).
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static partial class OoxmlValues
{
    /// <summary>The longest numeric text, in characters including whitespace, that a codec scans (FR-CORE-239).</summary>
    internal const int MaxNumericTextLength = 256;

    /// <summary>
    /// Parses an <c>xsd:integer</c>-derived value (<c>xsd:int</c>, <c>xsd:long</c>, <c>xsd:unsignedInt</c> and the
    /// restrictions built on them) into a <see cref="long"/> in the range <paramref name="min"/> to <paramref name="max"/>
    /// (FR-CORE-235, FR-CORE-236).
    /// </summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace inside makes the text invalid.</param>
    /// <param name="min">The smallest valid value of the target type.</param>
    /// <param name="max">The largest valid value of the target type.</param>
    /// <param name="strictness">
    /// <see cref="ParseStrictness.Lenient"/> accepts a fractional form; <see cref="ParseStrictness.Strict"/> reports it as invalid.
    /// </param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: an optional '+' or '-' and ASCII digits, inside the range. "+5" is a valid <c>xsd:int</c>.</description></item>
    /// <item><description><see cref="ValueParseStatus.Clamped"/> (PS0411): a valid integer outside the range, or beyond the range of <see cref="long"/>; the value is the nearest bound.</description></item>
    /// <item><description><see cref="ValueParseStatus.Rounded"/> (PS0412, lenient only): the text has a decimal point ("12.0", "12.5", ".5", "12."); the value is rounded to nearest, ties away from zero.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0410): anything else, including other Unicode digits, group separators, hex digits, exponents, inner whitespace, a lone sign and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace (FR-CORE-240).</description></item>
    /// </list>
    /// When clamping and rounding both apply, the more severe status, <see cref="ValueParseStatus.Clamped"/>, is reported.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="min"/> is greater than <paramref name="max"/>.</exception>
    public static ValueParseResult<long> ParseInteger(ReadOnlySpan<char> s, long min, long max, ParseStrictness strictness)
    {
        if (min > max)
        {
            throw new ArgumentOutOfRangeException(nameof(min), min, "The minimum is greater than the maximum.");
        }

        return TryReadPlainInteger(s, out long plain) && plain >= min && plain <= max
            ? ValueParseResult<long>.Ok(plain)
            : ParseIntegerInAnyForm(s, min, max, strictness);
    }

    /// <summary>The general parser behind <see cref="ParseInteger"/>, for a range that is one.</summary>
    internal static ValueParseResult<long> ParseIntegerInAnyForm(ReadOnlySpan<char> s, long min, long max, ParseStrictness strictness)
    {
        if (s.Length > MaxNumericTextLength)
        {
            return ValueParseResult<long>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<long>.Empty();
        }

        int index = 0;
        bool negative = false;
        if (text[0] == '-' || text[0] == '+')
        {
            negative = text[0] == '-';
            index = 1;
        }

        // The magnitude saturates instead of wrapping; only the digits that follow still have to be validated.
        ulong magnitude = 0;
        bool overflow = false;
        int digitCount = 0;
        while (index < text.Length && IsAsciiDigit(text[index]))
        {
            ulong digit = (ulong)(text[index] - '0');
            if (!overflow)
            {
                if (magnitude > (ulong.MaxValue - digit) / 10)
                {
                    overflow = true;
                }
                else
                {
                    magnitude = (magnitude * 10) + digit;
                }
            }

            digitCount++;
            index++;
        }

        bool fractional = false;
        bool roundAway = false;
        if (index < text.Length && text[index] == '.')
        {
            fractional = true;
            index++;
            while (index < text.Length && IsAsciiDigit(text[index]))
            {
                // Nearest with ties away from zero depends on the first fraction digit alone: 0.5 and more goes away.
                if (text[index - 1] == '.')
                {
                    roundAway = text[index] >= '5';
                }

                digitCount++;
                index++;
            }
        }

        if (digitCount == 0 || index != text.Length)
        {
            return ValueParseResult<long>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        if (fractional && strictness == ParseStrictness.Strict)
        {
            return ValueParseResult<long>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        if (roundAway && !overflow)
        {
            if (magnitude == ulong.MaxValue)
            {
                overflow = true;
            }
            else
            {
                magnitude++;
            }
        }

        long value;
        bool beyondLong;
        if (overflow)
        {
            value = 0;
            beyondLong = true;
        }
        else if (negative)
        {
            beyondLong = magnitude > (ulong)long.MaxValue + 1;
            value = beyondLong ? 0 : (long)(0UL - magnitude);
        }
        else
        {
            beyondLong = magnitude > long.MaxValue;
            value = beyondLong ? 0 : (long)magnitude;
        }

        bool clamped = false;
        if (beyondLong)
        {
            value = negative ? min : max;
            clamped = true;
        }
        else if (value < min)
        {
            value = min;
            clamped = true;
        }
        else if (value > max)
        {
            value = max;
            clamped = true;
        }

        if (clamped)
        {
            return new ValueParseResult<long>(value, ValueParseStatus.Clamped, ValueDiagnosticCodes.ValueClamped);
        }

        if (fractional)
        {
            return new ValueParseResult<long>(value, ValueParseStatus.Rounded, ValueDiagnosticCodes.NonCanonicalValue);
        }

        return ValueParseResult<long>.Ok(value);
    }

    /// <summary>Tells whether a character is an ASCII digit; other Unicode digits (U+0660 and others) are not accepted (FR-CORE-235).</summary>
    /// <param name="value">The character.</param>
    /// <returns><see langword="true"/> for U+0030 to U+0039.</returns>
    internal static bool IsAsciiDigit(char value)
    {
        return (uint)(value - '0') <= 9;
    }
}
