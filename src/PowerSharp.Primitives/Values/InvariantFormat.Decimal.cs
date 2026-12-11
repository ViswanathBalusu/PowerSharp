// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

public static partial class InvariantFormat
{
    /// <summary>The length of the longest text of a <see cref="decimal"/>: a sign, "0", a point and 28 digits.</summary>
    internal const int MaxDecimalLength = 31;

    private const ulong TenPow19 = 10_000_000_000_000_000_000UL;

    /// <summary>Formats a <see cref="decimal"/> as UTF-16 text in the canonical form of <c>xsd:decimal</c> (FR-CORE-303).</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <remarks>
    /// The text is fixed notation without an exponent, without group separators and without a plus sign. A
    /// <see cref="decimal"/> remembers a scale ("1.50m"), but the scale is formatting history and not part of the
    /// value, so trailing zeros of the fraction and a trailing point are not written ("1.5", "2"), the same rule
    /// as <c>DoubleField.XsdDecimal</c> (spec 04 section 6.12). Zero, including a zero that carries the
    /// sign bit or a scale (<c>-0.00m</c>), is written as "0".
    /// </remarks>
    public static bool TryFormat(decimal value, Span<char> destination, out int written)
    {
        Span<byte> text = stackalloc byte[MaxDecimalLength];
        int length = FormatDecimal(value, text);
        return TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Formats a <see cref="decimal"/> as UTF-8 text in the canonical form of <c>xsd:decimal</c> (FR-CORE-303).</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <remarks>See <see cref="TryFormat(decimal, Span{char}, out int)"/> for the form of the text.</remarks>
    public static bool TryFormat(decimal value, Span<byte> destination, out int written)
    {
        Span<byte> text = stackalloc byte[MaxDecimalLength];
        int length = FormatDecimal(value, text);
        return TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Writes the ASCII text of <paramref name="value"/> to the start of <paramref name="buffer"/>.</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="buffer">A buffer of at least <see cref="MaxDecimalLength"/> bytes.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int FormatDecimal(decimal value, Span<byte> buffer)
    {
        Span<int> bits = stackalloc int[4];
        _ = decimal.GetBits(value, bits);
        uint low = (uint)bits[0];
        uint middle = (uint)bits[1];
        uint high = (uint)bits[2];
        int flags = bits[3];
        int scale = (flags >> 16) & 0xFF;
        bool negative = flags < 0;

        if ((low | middle | high) == 0)
        {
            // Zero in every scale and with either sign.
            buffer[0] = (byte)'0';
            return 1;
        }

        // The 96-bit coefficient is at most 7.9e28: split once at 10^19 so that both parts fit into a ulong.
        UInt128 coefficient = ((UInt128)high << 64) | ((UInt128)middle << 32) | low;
        (UInt128 upper, UInt128 lower) = UInt128.DivRem(coefficient, TenPow19);
        ulong upperPart = (ulong)upper;
        ulong lowerPart = (ulong)lower;

        // Digits of the coefficient, most significant first.
        Span<byte> digits = stackalloc byte[29];
        int digitCount = 0;
        if (upperPart != 0)
        {
            digitCount = CountDigits(upperPart) + 19;
            WriteDigits(upperPart, digits.Slice(0, digitCount - 19));
            WriteDigits(lowerPart, digits.Slice(digitCount - 19, 19));
        }
        else
        {
            digitCount = CountDigits(lowerPart);
            WriteDigits(lowerPart, digits.Slice(0, digitCount));
        }

        // Trailing zeros of the fraction carry no information (the canonical xsd:decimal form).
        while (scale > 0 && digits[digitCount - 1] == (byte)'0')
        {
            digitCount--;
            scale--;
        }

        int position = 0;
        if (negative)
        {
            buffer[position++] = (byte)'-';
        }

        if (scale == 0)
        {
            digits.Slice(0, digitCount).CopyTo(buffer.Slice(position));
            return position + digitCount;
        }

        if (digitCount > scale)
        {
            int integerDigits = digitCount - scale;
            digits.Slice(0, integerDigits).CopyTo(buffer.Slice(position));
            position += integerDigits;
            buffer[position++] = (byte)'.';
            digits.Slice(integerDigits, scale).CopyTo(buffer.Slice(position));
            return position + scale;
        }

        buffer[position++] = (byte)'0';
        buffer[position++] = (byte)'.';
        for (int zeros = scale - digitCount; zeros > 0; zeros--)
        {
            buffer[position++] = (byte)'0';
        }

        digits.Slice(0, digitCount).CopyTo(buffer.Slice(position));
        return position + digitCount;
    }

    /// <summary>Writes <paramref name="value"/> into <paramref name="destination"/>, padded with leading zeros to its length.</summary>
    /// <param name="value">The value to write.</param>
    /// <param name="destination">The digits; its length is at least the digit count of <paramref name="value"/>.</param>
    private static void WriteDigits(ulong value, Span<byte> destination)
    {
        for (int i = destination.Length - 1; i >= 0; i--)
        {
            ulong quotient = value / 10;
            destination[i] = (byte)('0' + (int)(value - (quotient * 10)));
            value = quotient;
        }
    }
}
