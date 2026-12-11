// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Primitives;

// Shared writer of the text forms of Length, Angle and Ratio (FR-CORE-007, FR-CORE-045, FR-CORE-063).
//
// Every form is a decimal number followed by a lowercase unit suffix, produced from exact integer arithmetic:
// value / divisor is rounded to a maximum number of decimals with ties away from zero, and trailing zeros of the
// fraction are removed. The text is ASCII and does not depend on the culture, the provider or InvariantGlobalization.
internal static class UnitText
{
    /// <summary>The size of a buffer that holds every text <see cref="WriteQuotient"/> and the unit formatters produce.</summary>
    internal const int MaxLength = 40;

    /// <summary>The largest decimal count a format suffix can request.</summary>
    internal const int MaxDecimals = 9;

    private static ReadOnlySpan<long> PowersOfTen =>
    [
        1L,
        10L,
        100L,
        1_000L,
        10_000L,
        100_000L,
        1_000_000L,
        10_000_000L,
        100_000_000L,
        1_000_000_000L,
    ];

    /// <summary>Reads the optional decimal-count suffix of a format string ("2" in "pt2").</summary>
    /// <param name="text">The characters after the unit token: empty or one digit.</param>
    /// <param name="defaultDecimals">The count used when <paramref name="text"/> is empty.</param>
    /// <param name="decimals">The decimal count.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is empty or a single ASCII digit.</returns>
    internal static bool TryParseDecimals(ReadOnlySpan<char> text, int defaultDecimals, out int decimals)
    {
        if (text.IsEmpty)
        {
            decimals = defaultDecimals;
            return true;
        }

        if (text.Length == 1 && text[0] >= '0' && text[0] <= '9')
        {
            decimals = text[0] - '0';
            return true;
        }

        decimals = 0;
        return false;
    }

    /// <summary>Writes <c>value / divisor</c> with at most <paramref name="decimals"/> decimals, followed by <paramref name="suffix"/>.</summary>
    /// <remarks>
    /// The quotient is rounded to the nearest multiple of 10^-decimals with ties away from zero, computed exactly in
    /// unsigned 64-bit arithmetic (the remainder is smaller than <paramref name="divisor"/>, at most 360,000, so
    /// <c>remainder × 10^9 × 2</c> fits). Trailing zeros of the fraction and the point are removed, and a result that
    /// rounds to zero is written without a sign.
    /// </remarks>
    /// <param name="buffer">A buffer of at least <see cref="MaxLength"/> bytes.</param>
    /// <param name="value">The dividend.</param>
    /// <param name="divisor">The divisor, at least 2 and at most 1,000,000.</param>
    /// <param name="decimals">The maximum decimal count, 0 to <see cref="MaxDecimals"/>.</param>
    /// <param name="suffix">The ASCII unit suffix.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int WriteQuotient(Span<byte> buffer, long value, long divisor, int decimals, ReadOnlySpan<byte> suffix)
    {
        bool negative = value < 0;
        ulong magnitude = negative ? 0UL - (ulong)value : (ulong)value;
        ulong unsignedDivisor = (ulong)divisor;
        ulong power = (ulong)PowersOfTen[decimals];

        ulong whole = magnitude / unsignedDivisor;
        ulong remainder = magnitude % unsignedDivisor;
        ulong fraction = (((remainder * power) * 2) + unsignedDivisor) / (unsignedDivisor * 2);
        whole += fraction / power;
        fraction %= power;

        int position = 0;
        if (negative && (whole != 0 || fraction != 0))
        {
            buffer[position++] = (byte)'-';
        }

        position += InvariantFormat.FormatInt64((long)whole, buffer.Slice(position));

        if (fraction != 0)
        {
            // Digits of the fraction, zero padded to the decimal count, then trailing zeros removed.
            int digitCount = decimals;
            while (fraction % 10 == 0)
            {
                fraction /= 10;
                digitCount--;
            }

            buffer[position++] = (byte)'.';
            for (int i = digitCount - 1; i >= 0; i--)
            {
                ulong quotient = fraction / 10;
                buffer[position + i] = (byte)('0' + (int)(fraction - (quotient * 10)));
                fraction = quotient;
            }

            position += digitCount;
        }

        suffix.CopyTo(buffer.Slice(position));
        return position + suffix.Length;
    }

    /// <summary>Creates the exception for a format string a type does not support.</summary>
    /// <param name="format">The format string.</param>
    /// <param name="typeName">The name of the type.</param>
    /// <returns>A <see cref="FormatException"/>.</returns>
    internal static FormatException InvalidFormat(ReadOnlySpan<char> format, string typeName)
    {
        return new FormatException(
            string.Create(CultureInfo.InvariantCulture, $"The format string '{format}' is not supported by {typeName}."));
    }

    /// <summary>Converts ASCII text to a string.</summary>
    /// <param name="text">The ASCII bytes.</param>
    /// <returns>The string.</returns>
    internal static string ToAsciiString(ReadOnlySpan<byte> text)
    {
        return Encoding.ASCII.GetString(text);
    }
}
