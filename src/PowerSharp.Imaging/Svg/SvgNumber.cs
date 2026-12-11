// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The scanner of numbers and separators of SVG attribute values (SVG 1.1 section 4.2 and appendix on the basic data types): the
/// building block of lengths, <c>viewBox</c>, transform lists and, later, path data and point lists.
/// </summary>
/// <remarks>
/// A number is <c>[+-]? (digits [. digits?]? | . digits) ([eE] [+-]? digits)?</c>; the exponent counts only when digits follow it, so
/// that <c>1em</c> and <c>1ex</c> are a number and a unit. Text is read by position and never beyond its end, nothing allocates, and
/// the conversion is culture-invariant. Numbers outside the range of <see cref="double"/> are not numbers.
/// </remarks>
internal static class SvgNumber
{
    /// <summary>Tells whether a character is XML whitespace as SVG data uses it (space, tab, line feed, carriage return) or a form feed (CSS).</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for whitespace.</returns>
    internal static bool IsWhitespace(char c)
    {
        return c is ' ' or '\t' or '\n' or '\r' or '\f';
    }

    /// <summary>Moves the position past whitespace.</summary>
    /// <param name="text">The text.</param>
    /// <param name="position">The position, which is moved to the first character that is not whitespace, or to the end.</param>
    internal static void SkipWhitespace(ReadOnlySpan<char> text, ref int position)
    {
        while (position < text.Length && IsWhitespace(text[position]))
        {
            position++;
        }
    }

    /// <summary>Moves the position past the separator of a list (<c>wsp* ","? wsp*</c>).</summary>
    /// <param name="text">The text.</param>
    /// <param name="position">The position.</param>
    /// <returns><see langword="true"/> when a comma was skipped.</returns>
    internal static bool SkipSeparator(ReadOnlySpan<char> text, ref int position)
    {
        SkipWhitespace(text, ref position);
        bool comma = position < text.Length && text[position] == ',';
        if (comma)
        {
            position++;
            SkipWhitespace(text, ref position);
        }

        return comma;
    }

    /// <summary>Reads a number at the position.</summary>
    /// <param name="text">The text.</param>
    /// <param name="position">The position; moved past the number when one was read, unchanged otherwise.</param>
    /// <param name="value">The value; a finite number.</param>
    /// <returns><see langword="true"/> when a number was read.</returns>
    internal static bool TryRead(ReadOnlySpan<char> text, ref int position, out double value)
    {
        int index = position;
        if (index < text.Length && text[index] is '+' or '-')
        {
            index++;
        }

        int digits = 0;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            index++;
            digits++;
        }

        if (index < text.Length && text[index] == '.')
        {
            int afterPoint = index + 1;
            int fraction = 0;
            while (afterPoint < text.Length && char.IsAsciiDigit(text[afterPoint]))
            {
                afterPoint++;
                fraction++;
            }

            // '.5' and '1.5' are numbers, and '1.' is one too; a point alone is not.
            if (digits > 0 || fraction > 0)
            {
                index = afterPoint;
                digits += fraction;
            }
        }

        if (digits == 0)
        {
            value = 0;
            return false;
        }

        if (index < text.Length && text[index] is 'e' or 'E')
        {
            int exponent = index + 1;
            if (exponent < text.Length && text[exponent] is '+' or '-')
            {
                exponent++;
            }

            if (exponent < text.Length && char.IsAsciiDigit(text[exponent]))
            {
                while (exponent < text.Length && char.IsAsciiDigit(text[exponent]))
                {
                    exponent++;
                }

                index = exponent;
            }
        }

        if (!double.TryParse(text[position..index], NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
        {
            value = 0;
            return false;
        }

        position = index;
        return true;
    }
}
