// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <summary>Decimal, alphabetic and Roman counting (spec 11 section 6.3). Each method writes at the start of a span and returns the length written.</summary>
internal static class LatinCounters
{
    /// <summary>Writes a positive number with the ten digits that start at <paramref name="zero"/> (ASCII, full-width, Thai or Devanagari).</summary>
    internal static int WriteDecimal(Span<char> destination, int value, char zero = '0')
    {
        int length = 1;
        for (int rest = value / 10; rest > 0; rest /= 10)
        {
            length++;
        }

        for (int i = length - 1; i >= 0; i--)
        {
            destination[i] = (char)(zero + (value % 10));
            value /= 10;
        }

        return length;
    }

    /// <summary>Writes the repeated-letter form: letter <c>(n-1) mod k</c>, <c>(n-1) div k + 1</c> times.</summary>
    internal static int WriteRepeated(Span<char> destination, ReadOnlySpan<char> alphabet, int value)
    {
        int length = ((value - 1) / alphabet.Length) + 1;
        destination[..length].Fill(alphabet[(value - 1) % alphabet.Length]);
        return length;
    }

    /// <summary>Writes a subtractive Roman numeral, with one <c>m</c> for every thousand.</summary>
    internal static int WriteRoman(Span<char> destination, int value, bool upper)
    {
        int length = value / 1000;
        destination[..length].Fill(upper ? 'M' : 'm');
        AppendPlace(destination, ref length, value / 100 % 10, upper ? "CDM" : "cdm");
        AppendPlace(destination, ref length, value / 10 % 10, upper ? "XLC" : "xlc");
        AppendPlace(destination, ref length, value % 10, upper ? "IVX" : "ivx");
        return length;
    }

    // The symbols of one decimal place: the unit, the five and the ten.
    private static void AppendPlace(Span<char> destination, ref int length, int digit, ReadOnlySpan<char> symbols)
    {
        if (digit is 4 or 9)
        {
            destination[length++] = symbols[0];
            destination[length++] = symbols[digit == 4 ? 1 : 2];
            return;
        }

        if (digit >= 5)
        {
            destination[length++] = symbols[1];
            digit -= 5;
        }

        destination.Slice(length, digit).Fill(symbols[0]);
        length += digit;
    }
}
